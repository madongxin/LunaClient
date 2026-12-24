using System;
using System.Collections.Generic;
using UnityEngine;
using Luna.Bootstrap;

namespace Luna.UI
{
    public static class FieldPath
    {
        public const float ActivationRadius = 14f;
        public const float SafeObserveRadius = 15.5f;
        public const float PortalStopRadius = 4.5f;

        [Serializable]
        public class Mob
        {
            public int x, z;
            public bool elite;
            public string name;
        }

        [Serializable]
        public class Group
        {
            public string key, team, title, enemies, region;
            public int zone, order;
            public int x, z;
            public Mob[] mobs;
            public Vector2 Center => new Vector2(x, z);
            public int Layer => team == "路" ? 1 : team == "营" || team == "稀" ? 2 : 0;
            public string Kind => team == "路" ? "沿途游群" : team == "营" ? "野外营地" : team == "稀" ? "稀有精英" : "野外怪群";
            public bool IsPortal => string.IsNullOrEmpty(team);
            public string UniqueId => IsPortal ? key : key + ":" + team;
        }

        [Serializable] class Data { public Group[] groups = null; }
        static Group[] groups;
        public static Group[] Groups => groups ??= JsonUtility.FromJson<Data>(Resources.Load<TextAsset>("Fields").text).groups;

#if UNITY_EDITOR
        public static void SetGroupsForTest(Group[] overrideGroups)
        {
            groups = overrideGroups;
        }

        public static void ReloadFromResources()
        {
            groups = null;
            grid = null;
        }
#endif

        public const int W = 2001, H = 2001;
        static byte[] grid;
        public static byte[] Terrain => grid ??= Resources.Load<TextAsset>("FieldNav").bytes;
        static readonly int[] dist = new int[W * H], parent = new int[W * H];
        static readonly List<Vector2> route = new List<Vector2>();
        static readonly HashSet<int> blocked = new HashSet<int>();
        static readonly byte[] risk = new byte[W * H];

        // Entries with an improved cost are inserted again. Skip stale nodes on pop.
        static (int cost, int node)[] heap = new (int, int)[8192];
        static int count;

        static void Push(int cost, int node)
        {
            if (++count == heap.Length) Array.Resize(ref heap, heap.Length * 2);
            int i = count;
            while (i > 1 && heap[i / 2].cost > cost) { heap[i] = heap[i / 2]; i /= 2; }
            heap[i] = (cost, node);
        }

        static int Pop()
        {
            int n = heap[1].node, i = 1;
            var tail = heap[count--];
            while (2 * i <= count)
            {
                int child = 2 * i;
                if (child < count && heap[child + 1].cost < heap[child].cost) child++;
                if (heap[child].cost >= tail.cost) break;
                heap[i] = heap[child]; i = child;
            }
            heap[i] = tail; return n;
        }

        static int Cell(Vector2 v) => Mathf.RoundToInt((v.x + 2000) / 2) + W * Mathf.RoundToInt((v.y + 2000) / 2);
        static Vector2 Point(int n) => new Vector2(n % W * 2 - 2000, n / W * 2 - 2000);

        static int Score(int n, int goal)
        {
            int x = Math.Abs(n % W - goal % W), z = Math.Abs(n / W - goal / W);
            return 16 * Math.Max(x, z) + 6 * Math.Min(x, z);
        }

        static bool Clear(int i) => i >= 0 && i < W * H && Terrain[i] != 0 && (blocked.Count == 0 || !blocked.Contains(i));

        static int Near(Vector2 pos)
        {
            if (Math.Abs(pos.x) > 2000 || Math.Abs(pos.y) > 2000) return -1;
            int c = Cell(pos), best = -1; float sq = 65;
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
            {
                int n = c + x + y * W; if (!Clear(n)) continue;
                float d = (Point(n) - pos).sqrMagnitude;
                if (d < sq) { sq = d; best = n; }
            }
            return best;
        }

        public static bool IsOutsideTargetActivation(Vector2 pos, Group group, float minDist = SafeObserveRadius)
        {
            if (group == null || group.IsPortal) return true;
            float sq = minDist * minDist;
            if ((pos - group.Center).sqrMagnitude < sq) return false;
            if (group.mobs != null)
            {
                for (int i = 0; i < group.mobs.Length; i++)
                {
                    var mob = group.mobs[i];
                    if ((pos - new Vector2(mob.x, mob.z)).sqrMagnitude < sq) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Real terrain steepness and collider blockers baked at 2 m, intersected with the server grid.
        /// Outdoor target routes automatically trim to a safe observation point strictly outside the
        /// 14 m activation circle (SafeObserveRadius = 15.5 m) while avoiding non-target groups.
        /// </summary>
        public static bool Plan(Vector2 from, Group group)
        {
            route.Clear(); count = 0;
            if (group == null) return false;
            int start = Near(from), goal = Near(group.Center);
            if (start < 0 || goal < 0) return false;

            Array.Clear(risk, 0, risk.Length);
            foreach (var other in Groups)
            {
                if (other == group || other.mobs == null) continue;
                foreach (var mob in other.mobs)
                {
                    int center = Cell(new Vector2(mob.x, mob.z));
                    for (int y = -8; y <= 8; y++)
                    for (int x = -8; x <= 8; x++)
                    {
                        if (x * x + y * y <= 64) // 16m avoidance buffer around non-target mobs
                        {
                            int idx = center + x + y * W;
                            if (idx >= 0 && idx < W * H) risk[idx] = 120;
                        }
                    }
                }
            }

            Array.Fill(dist, int.MaxValue); dist[start] = 0;
            Push(Score(start, goal), start);
            while (count > 0)
            {
                int n = Pop();
                if (risk[n] == 255) continue;
                risk[n] = 255;
                if (n == goal)
                {
                    for (int i = n; i != start; i = parent[i]) route.Add(Point(i));
                    route.Reverse();
                    TrimToSafeObservationPoint(from, group);
                    return true;
                }
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    if ((x == 0 && y == 0) || n % W + x < 0 || n % W + x >= W) continue;
                    int m = n + y * W + x;
                    if (!Clear(m) || risk[m] == 255) continue;
                    bool diag = x * y != 0;
                    if (diag && (!Clear(n + x) || !Clear(n + y * W))) continue;
                    int d = dist[n] + Terrain[m] + risk[m] + (diag ? 4 : 0);
                    if (d >= dist[m]) continue;
                    int h = Score(m, goal);
                    dist[m] = d; parent[m] = n; Push(d + h, m);
                }
            }
            return false;
        }

        static void TrimToSafeObservationPoint(Vector2 from, Group group)
        {
            if (route.Count == 0) return;
            if (group.IsPortal)
            {
                float stopSq = PortalStopRadius * PortalStopRadius;
                int lastOut = -1;
                for (int i = route.Count - 1; i >= 0; i--)
                {
                    if ((route[i] - group.Center).sqrMagnitude >= stopSq)
                    {
                        lastOut = i;
                        break;
                    }
                }
                if (lastOut >= 0 && lastOut < route.Count - 1)
                    route.RemoveRange(lastOut + 1, route.Count - (lastOut + 1));
                return;
            }

            // Outdoor group: stop strictly outside the 14m activation radius (15.5m safe observation point).
            // Stop before the first approach, even when a path loops around an obstacle.
            for (int i = 0; i < route.Count; i++)
                if (!IsOutsideTargetActivation(route[i], group))
                {
                    route.RemoveRange(i, route.Count - i);
                    break;
                }
        }

        public static Group Target { get; private set; }
        public static IReadOnlyList<Vector2> Route => route;
        public static int Next => step;
        static int step, retries;
        static float last, hp;
        static Vector2 previous;
        static ulong map;

        public static void Stop() { Target = null; route.Clear(); blocked.Clear(); }

        public static bool Start(LunaClient c, Vector3 p, Group group)
        {
            Stop(); previous = new Vector2(p.x, p.z);
            if (!Plan(previous, group)) return false;
            Target = group; step = retries = 0; hp = c.Session.Attributes.Hp;
            map = (ulong)c.Session.MapInstanceId; last = Time.unscaledTime; return true;
        }

        public static bool ShouldAbortByInput(bool manual)
        {
            if (manual) return true;
            if (!FieldMap.OwnsClick && (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(0))) return true;
            // Dodge / Jump / Roll
            if (Input.GetKey(KeyCode.Space) || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.LeftShift)) return true;
            // Skills / Attacks (Q/1, 2, 3, 4/R, 5/E, 6/F)
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) ||
                Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Alpha3) ||
                Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Alpha6))
                return true;
            return false;
        }

        public static Vector2 Move(Vector3 p, bool manual)
        {
            if (Target == null) return default;
            var c = LunaClient.Instance;
            if (!c || !c.IsOnMap || c.Session.IsDead || c.Session.MapTemplateId != 1002 ||
                map != (ulong)c.Session.MapInstanceId || c.Session.Attributes.Hp < hp ||
                ShouldAbortByInput(manual))
            {
                Stop(); return default;
            }
            hp = c.Session.Attributes.Hp;
            var pos = new Vector2(p.x, p.z);

            // Stop outside portal or outside the 14m activation circle (15.5m observation point).
            if (Target.IsPortal && (pos - Target.Center).sqrMagnitude <= PortalStopRadius * PortalStopRadius)
            {
                Stop(); LunaUiPopup.ShowToast("已到达副本入口附近"); return default;
            }
            if (!Target.IsPortal && !IsOutsideTargetActivation(pos, Target, SafeObserveRadius))
            {
                Stop(); LunaUiPopup.ShowToast("已到达怪群安全观察点（14m激活圈外）"); return default;
            }

            while (step < route.Count && (route[step] - pos).sqrMagnitude < 2.56f) step++;
            if (step >= route.Count)
            {
                string msg = Target.IsPortal ? "已到达副本入口附近" : "已到达怪群安全观察点（14m激活圈外）";
                Stop(); LunaUiPopup.ShowToast(msg); return default;
            }
            if ((previous - pos).sqrMagnitude > 1) { previous = pos; last = Time.unscaledTime; }
            if (Time.unscaledTime - last > 1.3f)
            {
                blocked.Add(Cell(route[step]));
                if (++retries > 4 || !Plan(pos, Target) || route.Count == 0)
                {
                    Stop(); LunaUiPopup.ShowToast("前方受阻，请绕开后重新选点"); return default;
                }
                last = Time.unscaledTime; step = 0;
            }
            var dir = (route[step] - pos).normalized;
            var cam = Camera.main; if (!cam) return default;
            var axis = Quaternion.Euler(0, -cam.transform.eulerAngles.y, 0) * new Vector3(dir.x, 0, dir.y);
            return new Vector2(axis.x, axis.z);
        }
    }
}
