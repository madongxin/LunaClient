using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// 弓箭手专属对象池与弹道/特效/音效调度器（零热路径 Resources.Load 与 Instantiate/Destroy GC）。
    /// - 统一管理所有在飞箭矢（301普攻 / 302穿透箭 / 303多重箭 / 304箭雨 / 305冰霜箭 / 306蓄力重箭）
    /// - 限制并发活跃实例上限，避免多人同屏特效爆量与掉帧
    /// - 复用防爆光规则（关闭内嵌点光、抑制极端 HDR 粒子亮度）
    /// - 接入从 BossRoom 提取的 9 个官方弓箭手 WAV 音效
    /// </summary>
    public sealed class ArcherVfxPool : MonoBehaviour
    {
        public const int MaxActiveArrows = 32;
        public const int MaxRemoteOneShotVfx = 16;

        static ArcherVfxPool _instance;
        public static ArcherVfxPool Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("LunaArcherVfxPool");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<ArcherVfxPool>();
                }
                return _instance;
            }
        }

        struct PooledVfx
        {
            public string Key;
            public GameObject Go;
            public float ReturnAt;
            public bool IsRemote;
        }

        struct ActiveArrow
        {
            public string Key;
            public GameObject Go;
            public Vector3 Start;
            public Vector3 End;
            public float Elapsed;
            public float Duration;
            public float ArcHeight;
            public string ImpactKey;
            public float ImpactScale;
            public bool SpawnImpact;
            public bool IsRemote;
        }

        struct ActiveFollowerVfx
        {
            public string Key;
            public GameObject Go;
            public Transform Target;
            public Vector3 LocalOffset;
            public float ReturnAt;
            public bool IsRemote;
        }

        readonly Dictionary<string, GameObject> _prefabCache = new Dictionary<string, GameObject>();
        readonly Dictionary<string, AudioClip> _audioCache = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, Stack<GameObject>> _pools = new Dictionary<string, Stack<GameObject>>();
        readonly List<PooledVfx> _activeVfx = new List<PooledVfx>(32);
        readonly List<ActiveArrow> _activeArrows = new List<ActiveArrow>(MaxActiveArrows);
        readonly List<ActiveFollowerVfx> _followers = new List<ActiveFollowerVfx>(16);

        int _remoteVfxActive;
        bool _prewarmed;

        // BossRoom 官方弓箭手特效资源路径
        public const string KeyArrow = "LunaArcher/fx_ArrowGraphics";
        public const string KeyCast1 = "LunaArcher/FX_Archer_skill1_cast_1";
        public const string KeyCast2 = "LunaArcher/FX_Archer_skill1_cast_2";
        public const string KeyCast3 = "LunaArcher/FX_Archer_skill1_cast_3";
        public const string KeyHit1 = "LunaArcher/FX_Archer_skill1_hit_1";
        public const string KeyHit2 = "LunaArcher/FX_Archer_skill1_hit_2";
        public const string KeyHit3 = "LunaArcher/FX_Archer_skill1_hit_3";
        public const string KeySlowCast = "LunaArcher/FX_Archer_skill2_cast_slow";
        public const string KeyVolleyStart = "LunaArcher/FX_Archer_skill3_start";
        public const string KeyChargeUp = "LunaArcher/fx_ChargingUpArrowFX";

        // BossRoom 官方弓箭手音效路径
        public const string SfxAttackA = "LunaArcher/Audio/archer_attk_a";
        public const string SfxAttackB = "LunaArcher/Audio/archer_attk_b";
        public const string SfxPowerStart = "LunaArcher/Audio/archer_powershot_start";
        public const string SfxPowerEnd = "LunaArcher/Audio/archer_powershot_end";
        public const string SfxPowerShot = "LunaArcher/Audio/archer_powershot";
        public const string SfxSlowShot = "LunaArcher/Audio/archer_slowing_shot";
        public const string SfxVolley = "LunaArcher/Audio/archer_volley";

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            ClearAll();
        }

        public void Prewarm()
        {
            if (_prewarmed)
                return;
            _prewarmed = true;
            PrewarmKey(KeyArrow, 8);
            PrewarmKey(KeyCast1, 4);
            PrewarmKey(KeyHit1, 4);
            PrewarmKey(KeySlowCast, 2);
            PrewarmKey(KeyVolleyStart, 2);
            LoadClip(SfxAttackA);
            LoadClip(SfxAttackB);
            LoadClip(SfxPowerStart);
            LoadClip(SfxPowerEnd);
            LoadClip(SfxSlowShot);
            LoadClip(SfxVolley);
        }

        void PrewarmKey(string key, int count)
        {
            var prefab = LoadPrefab(key);
            if (prefab == null)
                return;
            var stack = GetPool(key);
            for (var i = stack.Count; i < count; i++)
            {
                var go = CreateTamedInstance(prefab, key);
                if (go == null)
                    break;
                go.SetActive(false);
                stack.Push(go);
            }
        }

        GameObject LoadPrefab(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;
            if (_prefabCache.TryGetValue(key, out var cached))
                return cached;
            var loaded = Resources.Load<GameObject>(key);
            _prefabCache[key] = loaded;
            return loaded;
        }

        AudioClip LoadClip(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;
            if (_audioCache.TryGetValue(key, out var cached))
                return cached;
            var loaded = Resources.Load<AudioClip>(key);
            _audioCache[key] = loaded;
            return loaded;
        }

        public void PlaySfx(string key, Vector3 pos, float volume = 0.85f)
        {
            var clip = LoadClip(key);
            if (clip != null)
                AudioSource.PlayClipAtPoint(clip, pos, Mathf.Clamp01(volume));
        }

        Stack<GameObject> GetPool(string key)
        {
            if (!_pools.TryGetValue(key, out var stack))
            {
                stack = new Stack<GameObject>(8);
                _pools[key] = stack;
            }
            return stack;
        }

        GameObject Rent(string key, Vector3 pos, Quaternion rot, float scale)
        {
            var stack = GetPool(key);
            GameObject go = null;
            while (stack.Count > 0 && go == null)
                go = stack.Pop();

            if (go == null)
            {
                var prefab = LoadPrefab(key);
                if (prefab == null)
                    return null;
                go = CreateTamedInstance(prefab, key);
            }

            if (go == null)
                return null;

            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * Mathf.Max(0.05f, scale);
            go.SetActive(true);
            RestartParticlesAndTrails(go);
            return go;
        }

        void Return(string key, GameObject go)
        {
            if (go == null)
                return;
            StopAndClearParticles(go);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var stack = GetPool(key);
            if (stack.Count < 24)
                stack.Push(go);
            else
                Destroy(go);
        }

        GameObject CreateTamedInstance(GameObject prefab, string key)
        {
            var inst = Instantiate(prefab, transform);
            inst.name = "Pool_" + System.IO.Path.GetFileName(key);
            TameOverexposure(inst);
            return inst;
        }

        /// <summary>
        /// 抑制内嵌强点光与过高 HDR 粒子颜色，防止日间 URP Bloom 爆白。
        /// </summary>
        static void TameOverexposure(GameObject go)
        {
            var lights = go.GetComponentsInChildren<Light>(true);
            for (var i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].intensity = 0f;
                    lights[i].enabled = false;
                }
            }

            var systems = go.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null)
                    continue;
                var main = ps.main;
                if (main.startColor.mode == ParticleSystemGradientMode.Color)
                {
                    var c = main.startColor.color;
                    var peak = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    if (peak > 1.35f)
                    {
                        var s = 1.35f / peak;
                        main.startColor = new Color(c.r * s, c.g * s, c.b * s, c.a);
                    }
                }
            }
        }

        static void RestartParticlesAndTrails(GameObject go)
        {
            var systems = go.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null)
                    continue;
                systems[i].Clear(true);
                systems[i].Play(true);
            }
            var trails = go.GetComponentsInChildren<TrailRenderer>(true);
            for (var i = 0; i < trails.Length; i++)
            {
                if (trails[i] != null)
                    trails[i].Clear();
            }
        }

        static void StopAndClearParticles(GameObject go)
        {
            var systems = go.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null)
                    continue;
                systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            var trails = go.GetComponentsInChildren<TrailRenderer>(true);
            for (var i = 0; i < trails.Length; i++)
            {
                if (trails[i] != null)
                    trails[i].Clear();
            }
        }

        public void SpawnOneShot(string key, Vector3 pos, Quaternion rot, float scale = 1.2f,
            float lifetime = 1.8f, bool isRemote = false)
        {
            if (isRemote && _remoteVfxActive >= MaxRemoteOneShotVfx)
                return;
            var go = Rent(key, pos, rot, scale);
            if (go == null)
                return;
            if (isRemote)
                _remoteVfxActive++;
            _activeVfx.Add(new PooledVfx
            {
                Key = key,
                Go = go,
                ReturnAt = Time.unscaledTime + Mathf.Clamp(lifetime, 0.2f, 5f),
                IsRemote = isRemote
            });
        }

        public void SpawnFollower(string key, Transform target, Vector3 localOffset, float scale = 1.2f,
            float lifetime = 1.2f, bool isRemote = false)
        {
            if (target == null)
                return;
            if (isRemote && _remoteVfxActive >= MaxRemoteOneShotVfx)
                return;
            var pos = target.TransformPoint(localOffset);
            var go = Rent(key, pos, target.rotation, scale);
            if (go == null)
                return;
            if (isRemote)
                _remoteVfxActive++;
            _followers.Add(new ActiveFollowerVfx
            {
                Key = key,
                Go = go,
                Target = target,
                LocalOffset = localOffset,
                ReturnAt = Time.unscaledTime + Mathf.Clamp(lifetime, 0.15f, 8.5f),
                IsRemote = isRemote
            });
        }

        public void LaunchArrow(Vector3 from, Vector3 to, float speed = 42f, float scale = 1.35f,
            float arcHeight = 0.25f, string impactKey = KeyHit1, float impactScale = 1.25f,
            bool spawnImpact = true, bool isRemote = false)
        {
            if (_activeArrows.Count >= MaxActiveArrows)
            {
                if (isRemote)
                    return;
                // 本地玩家优先：回收最早的一支远端或老箭矢
                var recycleIdx = 0;
                for (var i = 0; i < _activeArrows.Count; i++)
                {
                    if (_activeArrows[i].IsRemote)
                    {
                        recycleIdx = i;
                        break;
                    }
                }
                Return(_activeArrows[recycleIdx].Key, _activeArrows[recycleIdx].Go);
                _activeArrows.RemoveAt(recycleIdx);
            }

            var delta = to - from;
            var dist = Mathf.Max(0.5f, delta.magnitude);
            var dir = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.forward;
            var rot = Quaternion.LookRotation(dir);
            var go = Rent(KeyArrow, from, rot, scale);
            if (go == null)
                return;

            var dur = Mathf.Clamp(dist / Mathf.Max(12f, speed), 0.06f, 0.9f);
            _activeArrows.Add(new ActiveArrow
            {
                Key = KeyArrow,
                Go = go,
                Start = from,
                End = to,
                Elapsed = 0f,
                Duration = dur,
                ArcHeight = arcHeight,
                ImpactKey = impactKey,
                ImpactScale = impactScale,
                SpawnImpact = spawnImpact,
                IsRemote = isRemote
            });
        }

        /// <summary>
        /// 303 多重箭：沿朝向扇形齐射多支箭矢（纯表现，服务端已按扇形单目标仅结算一次）。
        /// </summary>
        public void LaunchMultiShot(Vector3 muzzle, Vector3 forwardFlat, float range, bool isRemote)
        {
            var count = isRemote ? 3 : 5;
            const float spreadTotalDeg = 50f;
            var fwd = forwardFlat.sqrMagnitude > 0.001f ? forwardFlat.normalized : Vector3.forward;
            for (var i = 0; i < count; i++)
            {
                var t = count > 1 ? (i / (float)(count - 1)) - 0.5f : 0f;
                var ang = t * spreadTotalDeg;
                var dir = Quaternion.Euler(0f, ang, 0f) * fwd;
                var target = muzzle + dir * Mathf.Clamp(range, 8f, 20f);
                LaunchArrow(muzzle, target, 40f, 1.25f, 0.2f, KeyHit1, 1.0f, i == count / 2, isRemote);
            }
        }

        /// <summary>
        /// 304 箭雨：在目标落点生成区域光环并从空中倾泻多支箭矢。
        /// </summary>
        public void LaunchArrowVolley(Vector3 center, float radius, bool isRemote)
        {
            var groundY = CombatVfxFactory.SampleGroundHeight(center, center.y);
            var groundCenter = new Vector3(center.x, groundY + 0.08f, center.z);
            SpawnOneShot(KeyVolleyStart, groundCenter, Quaternion.identity, Mathf.Max(1.2f, radius * 0.35f), 2.2f, isRemote);
            CombatVfxFactory.SpawnShockwaveRing(groundCenter, radius * 0.72f, radius, 1.45f,
                new Color(0.95f, 0.62f, 0.18f, 0.85f), false);

            var arrowCount = isRemote ? 6 : 12;
            var r = Mathf.Clamp(radius, 2.5f, 8f);
            for (var i = 0; i < arrowCount; i++)
            {
                var ang = (i / (float)arrowCount) * Mathf.PI * 2f + (i % 3) * 0.4f;
                var rad = r * (0.22f + 0.72f * ((i * 37 % 10) / 10f));
                var land = new Vector3(
                    groundCenter.x + Mathf.Cos(ang) * rad,
                    groundY + 0.1f,
                    groundCenter.z + Mathf.Sin(ang) * rad);
                var skyStart = land + new Vector3(-1.4f, 13.5f + (i % 4) * 2.2f, -1.0f);
                LaunchArrow(skyStart, land, 38f, 1.35f, 0f, KeyHit2, 0.95f, i % 3 == 0, isRemote);
            }
        }

        public void ClearAll()
        {
            for (var i = 0; i < _activeVfx.Count; i++)
                Return(_activeVfx[i].Key, _activeVfx[i].Go);
            _activeVfx.Clear();
            _remoteVfxActive = 0;

            for (var i = 0; i < _activeArrows.Count; i++)
                Return(_activeArrows[i].Key, _activeArrows[i].Go);
            _activeArrows.Clear();

            for (var i = 0; i < _followers.Count; i++)
                Return(_followers[i].Key, _followers[i].Go);
            _followers.Clear();
        }

        void Update()
        {
            var now = Time.unscaledTime;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // 1. 回收超时一次性特效
            for (var i = _activeVfx.Count - 1; i >= 0; i--)
            {
                if (now >= _activeVfx[i].ReturnAt || _activeVfx[i].Go == null)
                {
                    if (_activeVfx[i].IsRemote && _remoteVfxActive > 0)
                        _remoteVfxActive--;
                    Return(_activeVfx[i].Key, _activeVfx[i].Go);
                    _activeVfx.RemoveAt(i);
                }
            }

            // 2. 更新跟随类特效（蓄力聚能 / 鹰眼增益）
            for (var i = _followers.Count - 1; i >= 0; i--)
            {
                var f = _followers[i];
                if (now >= f.ReturnAt || f.Go == null || f.Target == null || !f.Target.gameObject.activeInHierarchy)
                {
                    if (f.IsRemote && _remoteVfxActive > 0)
                        _remoteVfxActive--;
                    Return(f.Key, f.Go);
                    _followers.RemoveAt(i);
                    continue;
                }
                f.Go.transform.position = f.Target.TransformPoint(f.LocalOffset);
                f.Go.transform.rotation = f.Target.rotation;
            }

            // 3. 推进所有在飞箭矢
            for (var i = _activeArrows.Count - 1; i >= 0; i--)
            {
                var a = _activeArrows[i];
                if (a.Go == null)
                {
                    _activeArrows.RemoveAt(i);
                    continue;
                }
                a.Elapsed += dt;
                var u = Mathf.Clamp01(a.Elapsed / a.Duration);
                var prevPos = a.Go.transform.position;
                var pos = Vector3.Lerp(a.Start, a.End, u);
                if (a.ArcHeight > 0.01f)
                    pos.y += Mathf.Sin(u * Mathf.PI) * a.ArcHeight;
                a.Go.transform.position = pos;
                var step = pos - prevPos;
                if (step.sqrMagnitude > 0.0001f)
                    a.Go.transform.rotation = Quaternion.LookRotation(step.normalized);

                if (u >= 1f)
                {
                    if (a.SpawnImpact && !string.IsNullOrEmpty(a.ImpactKey))
                        SpawnOneShot(a.ImpactKey, a.End, Quaternion.identity, a.ImpactScale, 1.3f, a.IsRemote);
                    Return(a.Key, a.Go);
                    _activeArrows.RemoveAt(i);
                }
                else
                {
                    _activeArrows[i] = a;
                }
            }
        }
    }
}
