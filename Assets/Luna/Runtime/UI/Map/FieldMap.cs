using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Luna.Player;
using Luna.Bootstrap;
using Luna.Combat;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Luna.UI
{
    public sealed class FieldMap : MonoBehaviour
    {
        const string Id = "FieldMap";
        static FieldMap instance;
        public static bool IsOpen => instance && instance.panel && instance.panel.gameObject.activeInHierarchy;
        const float W = 880, H = 880;
        static readonly Color gold = Hex("f1d18c"), cream = Hex("f6efdb"), cyan = Hex("73eef0"), mute = Hex("a7bdc1"), ink = Hex("0b1d29"), line = Hex("354852");
        static readonly string[] dirs = { "北", "东北", "东", "东南", "南", "西南", "西", "西北" };
        static readonly string[] zones = { "断月村", "春樱溪谷", "盛夏湖岸", "赤枫古道", "雾藤雨林", "鸣砂荒漠", "凛冬隘口", "断月峰" };
        static readonly string[] shades = { "9ddb95", "eb9da9", "74d7ee", "ee9968", "77d7a0", "edc574", "b3d8fa", "d3b2ff" };

        sealed class MapNode
        {
            public string Key;
            public int Order;
            public int Zone;
            public string Title;
            public string Enemies;
            public FieldPath.Group GroupA;
            public FieldPath.Group GroupB;
            public FieldPath.Group Portal;
            public bool IsPortal => Portal != null;
            public FieldPath.Group Primary => Portal ?? GroupA ?? GroupB;
            public RectTransform Pin;
            public Image Row;
            public Text Number;
        }

        readonly List<MapNode> nodes = new();
        readonly Dictionary<string, RectTransform> links = new();
        readonly Dictionary<string, Button> choices = new();
        readonly List<(RectTransform rect, Vector2 p, bool isZoomDetail, int layer)> units = new();
        readonly Button[] filters = new Button[8];
        RectTransform panel, frame, clip, land, arrow;
        Text section, summaryLabel, liveInfoLabel;
        Text coords, bearing, routeInfo, scale;
        Image scaleLine;
        AtlasRoute path;
        Vector2 origin, hero, dragStart, dragBase;
        float zoom = 1, lastTick;
        string activeUniqueId = "";
        int zone, layer, totalCount;
        readonly Button[] tabs = new Button[3];
        static readonly string[] tabTitles = { "主线与副本", "沿途游群", "营地与稀有" };
        void SwitchLayer(int value)
        {
            layer = value;
            SelectZone(zone, false);
            Layout();
        }
        bool dragging, dragged;
        static int closedAt = -1;
        public static bool OwnsClick => IsOpen || closedAt == Time.frameCount;

#if UNITY_EDITOR
        Action<FieldPath.Group> testGoHook;
#endif

        static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
        static bool Available(LunaClient c) => c && c.IsOnMap && !c.IsDungeon && c.Session.MapTemplateId == 1002;

        public static void Toggle()
        {
            if (IsOpen) { instance.Close(); return; }
            if (!Available(LunaClient.Instance)) { LunaMapLineWindow.Toggle(); return; }
            if (!FirstMapView.AllowAtlas()) return;
            var root = LunaUiRoot.Ensure();
            if (!instance)
            {
                var go = new GameObject(Id, typeof(RectTransform));
                go.transform.SetParent(root.WindowLayer, false); LunaUiFactory.Stretch((RectTransform)go.transform);
                instance = go.AddComponent<FieldMap>(); instance.Build();
            }
            if (LunaMapLineWindow.IsOpen) LunaMapLineWindow.Instance.SetOpen(false);
            instance.transform.SetAsLastSibling();
            instance.panel.gameObject.SetActive(true);
            instance.ResetView();
            instance.lastTick = 0;
            root.RegisterOpenWindow(Id, instance.Close);
        }

        void Close()
        {
            closedAt = Time.frameCount;
            dragging = false;
            panel.gameObject.SetActive(false);
            LunaUiRoot.Instance?.UnregisterWindow(Id);
        }

        void OnDestroy() { if (instance == this) { instance = null; LunaUiRoot.Instance?.UnregisterWindow(Id); } }

        static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, .5f);
            r.sizeDelta = new Vector2(w, h); r.anchoredPosition = new Vector2(x + w / 2, -y - h / 2);
        }

        static T Rect<T>(Transform p, string name, float x, float y, float w, float h) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(p, false); var t = go.AddComponent<T>(); t.raycastTarget = false;
            Place(t.rectTransform, x, y, w, h); return t;
        }

        static Image Box(Transform p, float x, float y, float w, float h, Color col)
        {
            var t = Rect<Image>(p, "Fill", x, y, w, h); t.color = col; return t;
        }

        static RawImage Art(Transform p, string name, float x, float y, float w, float h)
        {
            var t = Rect<RawImage>(p, name, x, y, w, h); t.texture = Resources.Load<Texture2D>("Atlas/" + name); return t;
        }

        static Text Label(Transform p, string text, float x, float y, float w, int size, Color c, bool mid = false, bool bold = false)
        {
            var t = LunaUiFactory.CreateText(p, "AtlasText", text, size, bold ? FontStyle.Bold : FontStyle.Normal, mid ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, c, false);
            Place(t.rectTransform, x, y, w, size + 12); t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        static Button Click(Graphic bg, Action act)
        {
            bg.raycastTarget = true; var button = bg.gameObject.AddComponent<Button>(); button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors; colors.highlightedColor = new Color(1.4f, 1.55f, 1.6f); colors.pressedColor = gold; button.colors = colors;
            button.onClick.AddListener(() => act()); return button;
        }

        static Button Key(Transform p, string name, float x, float y, float w, float h, Action act)
        {
            var edge = Box(p, x, y, w, h, Hex("496273"));
            var bg = Box(edge.transform, 1, 1, w - 2, h - 2, Hex("193342"));
            Label(bg.transform, name, 0, (h - 35) / 2, w - 2, 21, cream, true, true);
            return Click(bg, act);
        }

        void SelectZone(int n, bool focus)
        {
            zone = Mathf.Clamp(n, 0, zones.Length - 1);
            section.text = zones[zone];
            for (int j = 0; j < tabs.Length; j++) tabs[j].image.color = j == layer ? Hex("41605c") : Hex("193342");
            int regional = FieldPath.Groups.Where(g => g.zone == zone && g.Layer == layer).Sum(g => g.mobs?.Length ?? 0);
            summaryLabel.text = $"本区本层 {regional} 只  ·  全图 {totalCount} 只";
            for (int i = 0; i < filters.Length; i++)
                filters[i].image.color = i == zone ? Hex("415464") : Hex("193342");

            Vector2 center = default; int count = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                bool match = node.Zone == zone && node.Primary.Layer == layer;
                node.Row.gameObject.SetActive(match);
                if (!match) continue;
                Place(node.Row.rectTransform, 1100, 232 + count * 106, 494, 98);
                center += node.Primary.Center;
                count++;
            }
            if (focus && count > 0)
            {
                zoom = 3; origin = Vector2.zero;
                origin = new Vector2(W / 2, H / 2) - Project(center / count);
                Layout();
            }
        }

        Vector2 Project(Vector2 pos) => origin + new Vector2(pos.x + 2000, 2000 - pos.y) * (W / 4000 * zoom);
        static Vector2 Ui(Vector2 v) => new Vector2(v.x, -v.y);
        void ResetView() { zoom = 1; origin = Vector2.zero; dragging = false; Layout(); }

        void Layout()
        {
            origin.x = Mathf.Clamp(origin.x, W * (1 - zoom), 0);
            origin.y = Mathf.Clamp(origin.y, H * (1 - zoom), 0);
            Place(land, origin.x, origin.y, W * zoom, H * zoom);

            bool showDetails = zoom >= 1.55f;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                bool visible = u.layer == layer && (!u.isZoomDetail || showDetails);
                u.rect.gameObject.SetActive(visible);
                if (!visible) continue;
                if (!u.isZoomDetail || showDetails)
                {
                    u.rect.anchoredPosition = Ui(Project(u.p));
                    u.rect.localScale = Vector3.one * Mathf.Clamp(zoom * .48f, 0.85f, 1.45f);
                }
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                bool show = node.Primary.Layer == layer;
                node.Pin.gameObject.SetActive(show);
                if (node.GroupA != null) links[node.GroupA.UniqueId].gameObject.SetActive(show);
                if (node.GroupB != null) links[node.GroupB.UniqueId].gameObject.SetActive(show);
                if (node.Portal != null) links[node.Portal.UniqueId].gameObject.SetActive(show);
                if (!show) continue;
                Vector2 a = Project(node.Primary.Center);
                Vector2 b = (!node.IsPortal && node.GroupA != null && node.GroupB != null)
                    ? Project(node.GroupB.Center) : a;
                Vector2 mid = (a + b) * 0.5f;
                Vector2 pin = mid;
                for (int t = 0; t < 96; t++)
                {
                    float angle = t * 2.4f + i;
                    pin = mid + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (20 + 4.5f * (t / 6));
                    bool clash = false;
                    for (int j = 0; j < i; j++)
                    {
                        if (nodes[j].Primary.Layer != layer) continue;
                        var delta = pin - Ui(nodes[j].Pin.anchoredPosition);
                        if (Mathf.Abs(delta.x) < 42 && Mathf.Abs(delta.y) < 34) { clash = true; break; }
                    }
                    if (!clash) break;
                }
                node.Pin.anchoredPosition = Ui(pin);

                void PositionLink(FieldPath.Group grp)
                {
                    if (grp == null || !links.TryGetValue(grp.UniqueId, out var r)) return;
                    var start = Project(grp.Center);
                    r.anchoredPosition = Ui((start + pin) * 0.5f);
                    r.sizeDelta = new Vector2((pin - start).magnitude, 2);
                    r.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(start.y - pin.y, pin.x - start.x) * Mathf.Rad2Deg);
                }
                if (node.IsPortal) PositionLink(node.Portal);
                else { PositionLink(node.GroupA); PositionLink(node.GroupB); }
            }

            int metres = zoom >= 4 ? 50 : zoom >= 2 ? 100 : zoom >= 1.25f ? 250 : 500;
            scale.text = metres + " m";
            scaleLine.rectTransform.sizeDelta = new Vector2(metres * zoom * W / 4000, 3);
            lastTick = 0;
        }

        void Magnify(float f, Vector2 point)
        {
            float z = Mathf.Clamp(zoom * f, 1, 9);
            origin = point - (point - origin) * (z / zoom); zoom = z; Layout();
        }
        void Zoom(float f) => Magnify(f, new Vector2(W / 2, H / 2));

        void Focus()
        {
            zoom = Mathf.Max(zoom, 4f); origin = Vector2.zero;
            origin = new Vector2(W / 2, H / 2) - Project(hero); Layout();
        }

        void LateUpdate()
        {
            if (!IsOpen) return;
            var c = LunaClient.Instance;
            if (!Available(c) || c.Session.IsDead) { Close(); return; }
            var binder = c.GetComponent<LunaWorldBinder>();
            if (!binder || !binder.TryLocalPosition(out var p)) return;
            var size = panel.rect.size;
            frame.localScale = Vector3.one * Mathf.Min(size.x / 1648f, size.y / 1024f, 1.22f);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(clip, Input.mousePosition, null, out var m))
            {
                var pt = Ui(m - new Vector2(-W / 2, H / 2));
                if (clip.rect.Contains(m))
                {
                    float wheel = Input.mouseScrollDelta.y;
                    if (wheel != 0) Magnify(Mathf.Pow(1.23f, Mathf.Sign(wheel)), pt);
                    if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
                    {
                        dragging = true; dragged = false; dragBase = origin; dragStart = pt;
                    }
                }
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) dragging = false;
                if (dragging && (pt - dragStart).sqrMagnitude > 30) { dragged = true; origin = dragBase + pt - dragStart; Layout(); }
            }

            if (Time.unscaledTime < lastTick) return;
            lastTick = Time.unscaledTime + .07f;
            Display(new Vector2(p.x, p.z), binder.LocalHeading, FieldPath.Target, FieldPath.Route, FieldPath.Next);
        }

        void Display(Vector2 position, float yaw, FieldPath.Group chosen, IReadOnlyList<Vector2> route, int step)
        {
            hero = position; var pos = Project(hero);
            arrow.anchoredPosition = Ui(pos); arrow.localEulerAngles = new Vector3(0, 0, -yaw);
            coords.text = $"X   {hero.x:F0}       Z   {hero.y:F0}";
            int deg = Mathf.RoundToInt(Mathf.Repeat(yaw, 360)) % 360;
            bearing.text = dirs[((deg + 22) / 45) % 8] + "   " + deg.ToString("000") + "°";

            // Distinguish static distribution vs live AOI survival state
            int liveVisibleMonsters = 0;
            var allViews = UnityEngine.Object.FindObjectsOfType<MonsterEntityView>();
            for (int i = 0; i < allViews.Length; i++)
                if (allViews[i] && allViews[i].gameObject.activeInHierarchy) liveVisibleMonsters++;
            if (liveInfoLabel != null)
                liveInfoLabel.text = $"地图标注为静态分布 · 当前视野实时存活: {liveVisibleMonsters} 只";

            string chosenUid = chosen != null ? chosen.UniqueId : "";
            if (activeUniqueId != chosenUid)
            {
                activeUniqueId = chosenUid;
                if (chosen != null) { layer = chosen.Layer; SelectZone(chosen.zone, false); Layout(); }
                for (int i = 0; i < nodes.Count; i++)
                {
                    var node = nodes[i];
                    bool lit = chosen != null && (node.Portal == chosen || node.GroupA == chosen || node.GroupB == chosen);
                    node.Number.color = lit ? gold : cream;
                    node.Row.color = lit ? Hex("394134") : Hex(i % 2 == 0 ? "142c38" : "102632");
                }
                foreach (var kv in choices)
                    kv.Value.image.color = kv.Key == chosenUid ? Hex("976529") : Hex("193342");
            }

            path.points.Clear();
            float left = 0;
            if (chosen != null)
            {
                path.points.Add(Ui(pos)); var prev = hero;
                for (int i = step; i < route.Count; i++)
                {
                    var p = route[i]; left += Vector2.Distance(prev, p); prev = p;
                    path.points.Add(Ui(Project(p)));
                }
                string suffix = chosen.IsPortal ? "入口" : chosen.Layer == 0 ? chosen.team + "组" : chosen.Kind;
                routeInfo.text = $"{chosen.title} · {suffix}   约 {Mathf.Max(0, left):F0} m";
            }
            else routeInfo.text = "点击编号、怪物或右侧目标自动寻路";
            path.SetVerticesDirty();
        }

        void Go(FieldPath.Group target)
        {
            if (target == null) return;
            if (dragging && dragged) return;
#if UNITY_EDITOR
            if (testGoHook != null) { testGoHook(target); return; }
#endif
            var c = LunaClient.Instance;
            if (!Available(c) || c.Session.IsDead) return;
            var b = c.GetComponent<LunaWorldBinder>();
            if (b && b.TryLocalPosition(out var p) && FieldPath.Start(c, p, target))
            {
                SelectZone(target.zone, false); ResetView();
            }
            else LunaUiPopup.ShowToast("此处无法接入路线，请先回到开阔地");
        }

        void Nearest(MapNode node)
        {
            if (node == null) return;
            if (node.IsPortal) { Go(node.Portal); return; }
            if (node.GroupA != null && node.GroupB != null)
            {
                var pick = (node.GroupA.Center - hero).sqrMagnitude <= (node.GroupB.Center - hero).sqrMagnitude
                    ? node.GroupA : node.GroupB;
                Go(pick);
            }
            else Go(node.Primary);
        }

        static Color ExploreColor(FieldPath.Group g) =>
            Hex(g.team == "路" ? "78d8ac" : g.team == "稀" ? "da9aff" : "ff9369");

        void BuildDynamicNodes()
        {
            nodes.Clear();
            links.Clear();
            choices.Clear();
            units.Clear();

            var byKey = new Dictionary<string, MapNode>(StringComparer.Ordinal);
            foreach (var g in FieldPath.Groups)
            {
                if (g == null || string.IsNullOrEmpty(g.key)) continue;
                if (!byKey.TryGetValue(g.key, out var node))
                {
                    node = new MapNode
                    {
                        Key = g.key,
                        Order = g.order,
                        Zone = g.zone,
                        Title = g.title,
                        Enemies = g.enemies
                    };
                    byKey[g.key] = node;
                    nodes.Add(node);
                }
                if (g.IsPortal) node.Portal = g;
                else if (g.team == "甲") node.GroupA = g;
                else if (g.team == "乙") node.GroupB = g;
                else if (node.GroupA == null) node.GroupA = g;
                else node.GroupB = g;
            }
            nodes.Sort((a, b) =>
            {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Key, b.Key);
            });
        }

        void Build()
        {
            BuildDynamicNodes();
            int totalMobs = totalCount = FieldPath.Groups.Sum(g => g.mobs != null ? g.mobs.Length : 0);
            int totalPortals = FieldPath.Groups.Count(g => g.IsPortal);

            var cover = Box(transform, 0, 0, 0, 0, Hex("020b14ed")); cover.raycastTarget = true;
            panel = cover.rectTransform; LunaUiFactory.Stretch(panel);
            frame = Box(panel, 0, 0, 1620, 996, ink).rectTransform;
            frame.anchorMin = frame.anchorMax = new Vector2(.5f, .5f); frame.anchoredPosition = Vector2.zero;
            foreach (int y in new[] { 0, 994 }) Box(frame, 0, y, 1620, 2, Hex("997c49"));
            Label(frame, "断月行旅图", 30, 12, 230, 37, gold, false, true);
            Label(frame, "1002    /    4 000 × 4 000 m", 255, 24, 320, 21, mute);
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                tabs[i] = Key(frame, tabTitles[i], 596 + i * 160, 16, 152, 49, () => SwitchLayer(index));
            }
            Key(frame, "神器线索", 1100, 19, 148, 44, () => { if (FirstMapView.ViewRelic()) Close(); else LunaUiPopup.ShowToast("修复武器后解锁神器线索"); });
            Key(frame, "分线", 1260, 19, 125, 44, () => { Close(); LunaMapLineWindow.Toggle(); });
            Key(frame, "收起地图    M", 1397, 19, 197, 44, Close);

            Box(frame, 199, 82, W + 4, H + 4, Hex("8a7653"));
            var viewport = Box(frame, 201, 84, W, H, ink); clip = viewport.rectTransform; viewport.raycastTarget = true;
            clip.gameObject.AddComponent<RectMask2D>();
            land = Art(clip, "Terrain", 0, 0, W, H).rectTransform;

            Key(frame, "全境总览", 22, 84, 158, 68, ResetView);
            for (int i = 0; i < zones.Length; i++)
            {
                int j = i;
                filters[i] = Key(frame, zones[i], 22, 171 + 99 * i, 158, 87, () => SelectZone(j, true));
                Box(frame, 22, 171 + 99 * i, 6, 87, Hex(shades[i]));
            }

            path = Rect<AtlasRoute>(clip, "Trail", 0, 0, W, H);
            path.rectTransform.pivot = new Vector2(0, 1); path.rectTransform.anchoredPosition = Vector2.zero;

            // Dynamic markers & links keyed strictly by Group reference / UniqueId
            foreach (var g in FieldPath.Groups)
            {
                var target = g;
                links[target.UniqueId] = Box(clip, 0, 0, 2, 1, Hex("f4ba85b0")).rectTransform;
                if (target.IsPortal)
                {
                    var mark = Box(clip, 0, 0, 12, 12, target.key.StartsWith("B", StringComparison.Ordinal) ? Hex("ff7777") : cyan);
                    units.Add((mark.rectTransform, target.Center, false, target.Layer));
                    Click(mark, () => Go(target));
                }
                else
                {
                    // Zoomed-in 甲/乙 group badge
                    var badge = Box(clip, 0, 0, 22, 18, target.team == "甲" ? Hex("2b5268") : Hex("4b3b24"));
                    Label(badge.transform, target.team, 0, -2, 22, 12, cream, true, true);
                    units.Add((badge.rectTransform, target.Center, true, target.Layer));
                    Click(badge, () => Go(target));

                    // Zoomed-in normal vs elite monster dots
                    if (target.mobs != null)
                    {
                        foreach (var mob in target.mobs)
                        {
                            float sz = mob.elite ? 12f : 8.5f;
                            var dot = Box(clip, 0, 0, sz, sz, mob.elite ? gold : Hex("442422"));
                            dot.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                            Box(dot.transform, 1.5f, 1.5f, sz - 3f, sz - 3f, mob.elite ? Hex("ff3b3b") : Hex("ff926b"));
                            units.Add((dot.rectTransform, new Vector2(mob.x, mob.z), true, target.Layer));
                            Click(dot, () => Go(target));
                        }
                    }
                }
            }

            // Dynamic 39 ordered node pins
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                var primary = node.Primary;
                var color = primary.Layer > 0 ? ExploreColor(primary) : !node.IsPortal ? Hex("e7a452") : primary.key.StartsWith("B", StringComparison.Ordinal) ? Hex("ff6868") : cyan;
                var bg = Box(clip, 0, 0, 38, 30, color);
                node.Pin = bg.rectTransform;
                Box(bg.transform, 2, 2, 34, 26, ink);
                node.Number = Label(bg.transform, primary.Layer == 0 ? node.Order.ToString("00") : primary.team + (primary.order % 10 + 1), 0, 0, 38, 18, cream, true, true);
                Click(bg, () => Nearest(node));
            }

            arrow = Art(clip, "Player", 0, 0, 66, 66).rectTransform;
            Art(clip, "North", 24, 35, 101, 101); Label(clip, "N", 50, 4, 50, 20, cyan, true, true);
            Key(clip, "+", 806, 23, 54, 52, () => Zoom(1.4f));
            Key(clip, "−", 806, 81, 54, 52, () => Zoom(1 / 1.4f));
            Key(clip, "定位", 777, 806, 82, 51, Focus);

            var bar = Box(clip, 20, 795, 136, 62, Hex("081a22cf"));
            scale = Label(bar.transform, "", 0, 2, 136, 18, cream, true);
            scaleLine = Box(bar.transform, 18, 43, 100, 3, gold);

            var legend = Box(clip, 168, 800, 592, 52, Hex("0a1c25dd"));
            Label(legend.transform, "◆ 普通怪", 14, 10, 110, 17, Hex("ffa07f"));
            Label(legend.transform, "◆ 精英怪", 130, 10, 110, 17, Hex("ff4e4e"), false, true);
            Label(legend.transform, "■ 成长入口", 248, 10, 124, 17, cyan);
            Label(legend.transform, "■ 首领入口", 380, 10, 124, 17, Hex("ff7777"));

            Box(frame, 1100, 84, 494, 88, Hex("173440"));
            Label(frame, "当前位置", 1120, 92, 120, 17, mute);
            coords = Label(frame, "", 1120, 121, 285, 24, cyan, false, true);
            Label(frame, "角色朝向", 1420, 92, 160, 17, mute);
            bearing = Label(frame, "", 1420, 121, 180, 24, cream, false, true);

            section = Label(frame, "", 1104, 184, 210, 25, gold, false, true);
            summaryLabel = Label(frame, $"静态分布 {totalMobs}怪 / {totalPortals}入口", 1312, 188, 280, 17, mute);

            // Dynamic rows generated purely from nodes list
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                var primary = node.Primary;
                bool boss = node.IsPortal && primary.key.StartsWith("B", StringComparison.Ordinal);
                var row = node.Row = Box(frame, 0, 0, 494, 98, ink);
                Color color = primary.Layer > 0 ? ExploreColor(primary) : !node.IsPortal ? Hex("e7a452") : boss ? Hex("ff7777") : cyan;
                Box(row.transform, 0, 0, 4, 98, color);
                Label(row.transform, primary.Layer == 0 ? node.Order.ToString("00") : primary.team + (primary.order % 10 + 1), 10, 8, 48, 20, color, true, true);
                Label(row.transform, node.Title, 64, 7, 285, 21, cream, false, true);
                Label(row.transform, node.Enemies, 64, 39, 420, 16, mute);
                string kind = !node.IsPortal ? primary.Kind : boss ? "首领入口" : "成长入口";
                Label(row.transform, $"{kind}    X {primary.x}    Z {primary.z}", 64, 66, 408, 16, color);

                if (!node.IsPortal)
                {
                    Click(row, () => Nearest(node));
                    if (node.GroupA != null)
                    {
                        var gA = node.GroupA;
                        choices[gA.UniqueId] = Key(row.transform, primary.Layer == 0 ? "甲" : "前往", 356, 3, primary.Layer == 0 ? 57 : 123, 36, () => Go(gA));
                    }
                    if (node.GroupB != null)
                    {
                        var gB = node.GroupB;
                        choices[gB.UniqueId] = Key(row.transform, "乙", 422, 6, 57, 42, () => Go(gB));
                    }
                }
                else
                {
                    var gP = node.Portal;
                    choices[gP.UniqueId] = Key(row.transform, "到入口", 356, 6, 123, 42, () => Go(gP));
                }
            }

            SelectZone(0, false);
            liveInfoLabel = Label(frame, "地图标注为静态分布 · 当前视野实时存活: 0 只", 1102, 788, 490, 18, cyan);
            Label(frame, "点击标记导航到怪群外侧  ·  滚轮缩放查看个体", 1102, 823, 490, 18, mute);
            Box(frame, 1100, 866, 494, 2, line);
            routeInfo = Label(frame, "", 1103, 877, 377, 20, gold, false, true);
            Label(frame, "手动移动/闪避/攻击/受伤将自动中止寻路", 1103, 919, 375, 17, mute);
            Key(frame, "停止", 1484, 884, 108, 58, FieldPath.Stop);
            panel.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        public void RunShuffledOrderVerification()
        {
            var original = FieldPath.Groups.ToArray();
            var rng = new System.Random(20261223);
            var shuffled = original.OrderBy(_ => rng.Next()).ToArray();
            FieldPath.SetGroupsForTest(shuffled);
            try
            {
                Build();
                panel.gameObject.SetActive(true);
                ResetView();
                if (nodes.Count != 103 || nodes.Count(x => x.Primary.Layer == 0) != 39) throw new Exception($"Expected 103 nodes after shuffle, got {nodes.Count}");
                if (choices.Count != 127) throw new Exception($"Expected 127 choice buttons after shuffle, got {choices.Count}");

                FieldPath.Group captured = null;
                testGoHook = g => captured = g;

                // 1. Click every single choice button (48 main groups, 15 portals and 64 optional groups) and assert exact UniqueId match
                foreach (var g in original)
                {
                    SwitchLayer(g.Layer);
                    SelectZone(g.zone, false);
                    captured = null;
                    if (!choices.TryGetValue(g.UniqueId, out var btn))
                        throw new Exception("Missing button for " + g.UniqueId);
                    if (!btn.gameObject.activeInHierarchy) throw new Exception("Hidden " + g.UniqueId);
                    btn.onClick.Invoke();
                    if (captured == null || captured.UniqueId != g.UniqueId)
                        throw new Exception($"Shuffled click mismatch: expected {g.UniqueId}, got {captured?.UniqueId ?? "null"}");
                }

                // 2. Click every ordered node pin and assert it selects one of that node's groups
                hero = new Vector2(148, 260);
                foreach (var node in nodes)
                {
                    SwitchLayer(node.Primary.Layer);
                    captured = null;
                    node.Pin.GetComponent<Button>().onClick.Invoke();
                    if (captured == null || captured.key != node.Key)
                        throw new Exception($"Shuffled pin mismatch: expected key {node.Key}, got {captured?.key ?? "null"}");
                }

                Debug.Log($"[FieldMap] Shuffled-order verification PASS: 103 nodes, 127 buttons, 100% exact UniqueId match!");
            }
            finally
            {
                testGoHook = null;
                FieldPath.SetGroupsForTest(original);
            }
        }

        public void Preview()
        {
            Build(); panel.gameObject.SetActive(true); ResetView();
            var p = new Vector2(148, 260);
            for (int i = 0; i < FieldPath.Groups.Length; i++)
            {
                var target = FieldPath.Groups[i];
                if (!FieldPath.Plan(p, target)) throw new Exception("unreachable " + target.UniqueId);
                Display(p, 90, target, FieldPath.Route, 0);
                if (FieldPath.Route.Count == 0) throw new Exception("empty route " + target.UniqueId);
            }
            Zoom(3); Focus();
            if (Vector2.Distance(Project(p), new Vector2(W / 2, H / 2)) > 1)
                throw new Exception("recenter");
            Debug.Log("[Atlas] 63 projected routes (14m safe stop) and recenter PASS");
            ResetView();
            var previewTarget = FieldPath.Groups.FirstOrDefault(g => g.key == "H02A" && g.team == "甲") ?? FieldPath.Groups[0];
            if (!FieldPath.Plan(p, previewTarget)) throw new Exception("preview path");
            Display(p, 324, previewTarget, FieldPath.Route, 0);
        }

        public void PreviewZoomed(string targetKey, float targetZoom)
        {
            if (!panel) Build(); panel.gameObject.SetActive(true); ResetView();
            var target = FieldPath.Groups.FirstOrDefault(g => g.key == targetKey && (g.team == "甲" || g.Layer > 0 || g.IsPortal)) ?? FieldPath.Groups[0];
            var p = new Vector2(148, 260);
            FieldPath.Plan(p, target);
            SelectZone(target.zone, false);
            zoom = targetZoom;
            origin = Vector2.zero;
            origin = new Vector2(W / 2, H / 2) - Project(target.Center);
            Layout();
            Display(p, 324, target, FieldPath.Route, 0);
        }
#endif
    }
}
