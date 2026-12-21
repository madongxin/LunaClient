using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.Combat
{
    // 每个池跟随当前场景卸载。只限制闲置数量，满载时仍然播放全部命中特效。
    internal sealed class CombatEffectPool : MonoBehaviour
    {
        internal enum Kind { Sparks, Light, Ring, Billboard, Alpha, Sigil, Bolt, Sound, Whirlwind, Lance, Nova, Satellite, MeteorShard, Count }
        static CombatEffectPool current;
        readonly Stack<GameObject>[] idle = new Stack<GameObject>[(int)Kind.Count];
        readonly List<Lease> active = new List<Lease>(48);

        struct Lease
        {
            public GameObject go;
            public Kind kind;
            public float expires;
            public AudioSource voice;
            public float level;
        }

        internal static CombatEffectPool Current
        {
            get
            {
                if (!current || current.gameObject.scene != SceneManager.GetActiveScene())
                    current = new GameObject("CombatEffectPool").AddComponent<CombatEffectPool>();
                return current;
            }
        }

        // 只预建未播放的实例，不回收第三方脚本。禁用父节点避免预热播放光效或声音。
        sealed class Reserve
        {
            public readonly Stack<GameObject> Ready = new Stack<GameObject>(3);
            public int Capacity;
        }

        readonly Dictionary<GameObject, Reserve> staged = new Dictionary<GameObject, Reserve>();
        readonly Queue<GameObject> refill = new Queue<GameObject>(24);
        Transform staging;
        bool filling;

        internal void Prepare(GameObject prefab, int capacity = 1)
        {
            if (!prefab) return;
            if (!staged.TryGetValue(prefab, out var slot))
            {
                if (staged.Count >= 24) return;
                staged.Add(prefab, slot = new Reserve());
            }
            // 每个名额要么已有实例，要么在构建队列中。不足时真实播放仍可直接创建。
            while (slot.Capacity < capacity)
            {
                slot.Capacity++;
                Enqueue(prefab);
            }
        }

        void Enqueue(GameObject prefab)
        {
            refill.Enqueue(prefab);
            if (filling) return;
            filling = true;
            StartCoroutine(Refill());
        }

        System.Collections.IEnumerator Refill()
        {
            if (!staging)
            {
                staging = new GameObject("PendingSkillEffects").transform;
                staging.SetParent(transform, false);
                staging.gameObject.SetActive(false);
            }
            while (refill.Count > 0)
            {
                yield return null;
                var prefab = refill.Dequeue();
                if (prefab) staged[prefab].Ready.Push(Instantiate(prefab, staging, false));
            }
            filling = false;
        }

        internal static GameObject TakePrepared(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
        {
            if (!current || current.gameObject.scene != SceneManager.GetActiveScene() ||
                !current.staged.TryGetValue(prefab, out var slot) || slot.Ready.Count == 0) return null;
            var instance = slot.Ready.Pop();
            current.Enqueue(prefab);
            if (!instance) return null;
            // 父节点激活时第三方脚本会执行 OnEnable，先放到实际世界坐标，避免拖尾从原点划入。
            instance.transform.SetPositionAndRotation(position, rotation);
            var scale = instance.transform.localScale;
            instance.transform.SetParent(parent, true);
            if (parent) instance.transform.localScale = scale;
            return instance;
        }

        internal static void WarmScene(Luna.Player.ProfessionKind profession)
        {
            var pool = Current;
            if (pool.warmed) return;
            pool.warmed = true;
            pool.StartCoroutine(CombatVfxFactory.WarmEffects(pool, profession));
        }

        bool warmed;
        internal int Created { get; private set; }
        internal int Reused { get; private set; }

        internal GameObject Rent(Kind kind, string label, Vector3 pos)
        {
            var stack = idle[(int)kind];
            GameObject go = null;
            while (!go && stack != null && stack.Count > 0) go = stack.Pop();
            if (!go)
            {
                Created++;
                go = new GameObject(label);
                go.transform.SetParent(transform,false);
            }
            else Reused++;
            go.transform.SetPositionAndRotation(pos,Quaternion.identity);
            go.transform.localScale = Vector3.one;
            go.SetActive(true);
            return go;
        }

        internal void Return(Kind kind, GameObject go)
        {
            if (!go) return;
            if (kind == Kind.Light) lights--;
            var stack = idle[(int)kind] ?? (idle[(int)kind] = new Stack<GameObject>());
            go.SetActive(false);
            // 大型特效保留两套以覆盖连续命中，避免团战峰值常驻到离图。
            int limit = kind == Kind.Nova || kind == Kind.Lance ? 2 : kind == Kind.Satellite ? 3 :
                kind == Kind.MeteorShard ? 33 : 16;
            if (stack.Count >= limit) Destroy(go);
            else stack.Push(go);
        }

        // 近距离群攻不再为每个受击者叠一盏点光。同位置仍保留火花、命中环与伤害数字。
        int lights;
        internal bool TryLight()
        {
            if (lights >= 3) return false;
            lights++;
            return true;
        }

        internal void Schedule(GameObject go, Kind kind, float lifetime)
        {
            active.Add(new Lease {go=go, kind=kind, expires=Time.time+lifetime});
        }

        internal void Play(AudioClip clip, Vector3 pos, float volume, float pitch)
        {
            var go = Rent(Kind.Sound,"CombatSfxOneShot",pos);
            if (!go.TryGetComponent<AudioSource>(out var voice))
            {
                voice = go.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = .55f;
                voice.minDistance = 4;
                voice.maxDistance = 45;
            }
            voice.pitch = pitch;
            voice.clip = clip;
            float level = Mathf.Clamp01(volume);
            voice.volume = level * gain;
            active.Add(new Lease {go=go, kind=Kind.Sound, voice=voice, level=level,
                expires=Time.unscaledTime+clip.length/Mathf.Max(.25f,Mathf.Abs(voice.pitch))+.15f});
            Mix();
            voice.Play();
        }

        // 只控制短战斗音，不改变系统、音乐和预警音量。多声部同时起音时快速压低，释放时缓慢恢复。
        float gain = .82f;
        float target = .82f;
        void Mix()
        {
            float energy = 0;
            foreach (var item in active)
                if (item.voice) energy += item.level * item.level;
            target = .82f / Mathf.Sqrt(Mathf.Max(1, energy * 1.28f));
            if (gain > target) SetGain(target);
        }

        void SetGain(float value)
        {
            gain = value;
            foreach (var item in active)
                if (item.voice) item.voice.volume = item.level * gain;
        }

        void Update()
        {
            bool changed = false;
            for (int i=active.Count-1;i>=0;i--)
            {
                var item = active[i];
                bool sound = item.kind == Kind.Sound;
                if (item.go && (sound ? Time.unscaledTime : Time.time) < item.expires) continue;
                if (sound)
                {
                    changed = true;
                    if (item.voice)
                    {
                        item.voice.Stop();
                        item.voice.clip = null;
                    }
                }
                else if (item.go && item.go.TryGetComponent<ParticleSystem>(out var ps))
                    ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                Return(item.kind,item.go);
                int last = active.Count-1;
                active[i] = active[last];
                active.RemoveAt(last);
            }
            if (changed) Mix();
            if (gain < target) SetGain(Mathf.MoveTowards(gain,target,Time.unscaledDeltaTime*1.9f));
        }

        void OnDestroy()
        {
            if (current == this) current = null;
        }
    }
}
