using System;
using System.Collections.Generic;
using Luna.Aoi;
using UnityEngine;
using UnityEngine.AI;

namespace Luna.Combat
{
    /// <summary>
    /// Visual representation of a server-authoritative monster entity.
    /// Supports real Asset Store / FPS Prefabs (auto-stripping local offline AI scripts inside
    /// an inactive holder) and stylized fallbacks, with real Animator auto-binding, URP emissive
    /// tint/hit-flash, procedural idle/attack-lunge/hit-stagger motion, ground aura, target reticle,
    /// and FrostSlow / Burn buff overlays.
    /// </summary>
    public sealed class MonsterEntityView : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public ulong MonsterId { get; private set; }
        public uint TemplateId { get; private set; }
        public string DisplayName { get; private set; } = "";
        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsBoss => TemplateId == 2001 || TemplateId == 2002 || TemplateId == 1545;
        public bool IsElite => TemplateId == 1101 || TemplateId == 1102 || TemplateId == 1103 || TemplateId is 1506 or 1509 or 1513 or 1517 or 1521 or 1525 or 1526 or 1527 or 1528 or 1529 or 1531;
        public float HpBarHeight { get; private set; } = 3.2f;

        struct PoseSample
        {
            public float Time;
            public long ServerTimeMs;
            public Vector3 Pos;
            public float Yaw;
            public Vector3 Vel;
        }

        const float InterpDelaySec = 0.23f;
        const float MaxCoastSec = 0.16f;
        const float TeleportSnapDistSq = 64f;

        Vector3 _targetPos;
        float _targetYaw;
        bool _hasTargetPose;
        ulong _lastSampleSeq;
        float _smoothedAnimSpeed;
        readonly List<PoseSample> _poseBuffer = new List<PoseSample>(16);

        Color _strikeTint = Color.white;
        float _hitFlashUntil;
        float _hitFlashDuration = 0.16f;
        float _hitPunchTime = -10f;
        float _hitPunchStrength = 1f;
        float _hitRollSign = 1f;
        Vector3 _hitRecoilDir;
        float _attackLungeTime = -10f;
        float _deathTime;
        bool _floatingModel;
        float _bobPhase;
        float _baseModelScale = 1f;
        float _modelBaseY;
        bool _hasPrefabModel;
        bool _hasFrostSlow;
        bool _hasBurn;

        Transform _modelRoot;
        Animator _animator;
        VaultRegalia _regalia;
        Transform _hpBarAnchor;
        Transform _hitAnchor;
        MonsterVisualEntry _visual;
        GameObject _selectionRing;
        GameObject _auraObj;
        GameObject _frostBuffObj;
        GameObject _burnBuffObj;

        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Material> _instanceMats = new List<Material>();
        readonly List<Color> _baseColors = new List<Color>();
        readonly List<Color> _baseEmissions = new List<Color>();

        public Vector3 HpBarWorldPosition =>
            _hpBarAnchor != null ? _hpBarAnchor.position : transform.position + Vector3.up * HpBarHeight;

        public Vector3 HitWorldPosition =>
            _hitAnchor != null ? _hitAnchor.position : transform.position + Vector3.up * (HpBarHeight * 0.52f);

        public static MonsterEntityView Spawn(RemoteEntityState state, CombatVisualCatalog catalog,
            Vector3 seatedPos)
        {
            var entry = catalog != null ? catalog.FindMonster(state.TemplateId) :
                SpringMonsterPose.Handles(state.TemplateId) ? SpringMonsterPose.Entry(state.TemplateId) : new MonsterVisualEntry();
            if (state.TemplateId==1301)
                entry=new MonsterVisualEntry {TemplateId=1301,DisplayName="缚盾黑钉",
                    Scale=1,HpBarHeight=3.45f,TintColor=new Color(.64f,.17f,.78f)};
            if (state.TemplateId==1549)
                entry=new MonsterVisualEntry {TemplateId=1549,DisplayName="熔岩硬石盘",
                    Scale=1f,HpBarHeight=2.2f,TintColor=new Color(1f,.66f,.18f)};
            if (state.TemplateId==1545)
                entry=new MonsterVisualEntry {
                    TemplateId=1545, DisplayName="熔岩统帅·试炼首领",
                    Prefab=Resources.Load<GameObject>("FieldUnits/Footman"),
                    Scale=1.65f, HpBarHeight=3.6f, TintColor=new Color(1f,.42f,.14f),
                    AttackTrigger="Attack", CastTrigger="Cast", HitTrigger="Hit"
                };
            if (state.TemplateId==1201 || state.TemplateId==1500)
                entry=new MonsterVisualEntry {
                    TemplateId=state.TemplateId, DisplayName="赤鬃獠兽",
                    Prefab=Resources.Load<GameObject>("Campaign/RescueBoar"),
                    Scale=.89f, HpBarHeight=2.9f, TintColor=new Color(.91f,.28f,.08f),
                    AttackTrigger="Basic Attack", CastTrigger="Scream", HitTrigger="Get Hit"
                };
            if (state.TemplateId==1514)
                entry=new MonsterVisualEntry {
                    TemplateId=1514, DisplayName="霜獠",
                    Prefab=Resources.Load<GameObject>("FieldUnits/BoarBlue"),
                    Scale=.89f, HpBarHeight=2.9f, TintColor=new Color(.42f,.76f,.98f),
                    AttackTrigger="Attack", CastTrigger="Cast", HitTrigger="Hit"
                };
            if (state.TemplateId is 1505 or 1520) entry=SpringMonsterPose.Entry(state.TemplateId);
            if (state.TemplateId is 1501 or 1502 or 1503 or 1504 or (>=1506 and <=1513) or (>=1515 and <=1519) or 1521 or (>=1522 and <=1529) or 1531){
                var (asset,label,scale,tint)=state.TemplateId switch {
                    1501=>("Slime","潮泥",1.65f,new Color(.18f,.75f,.92f)),
                    1502=>("Turtle","潮龟",1.45f,new Color(.15f,.75f,.63f)),
                    1503=>("Eye","观潮眼",1.5f,new Color(.8f,.34f,.9f)),
                    1504=>("Footman","枫卒",1.12f,new Color(.98f,.32f,.16f)),
                    1507=>("Mushroom","怒菇",1.2f,new Color(.93f,.4f,.25f)),
                    1508=>("Widow","幼蛛",1.2f,new Color(.93f,.4f,.25f)),
                    1509=>("Widow","织网者",1.75f,new Color(1f,.72f,.15f)),
                    1510=>("Cactus","棘球",1.2f,new Color(.93f,.4f,.25f)),
                    1511=>("Chest","宝箱怪",1.2f,new Color(.93f,.4f,.25f)),
                    1512=>("Sand","沙蛛",1.2f,new Color(.93f,.4f,.25f)),
                    1513=>("Sand","尾卫",1.75f,new Color(1f,.72f,.15f)),
                    1515=>("Eye","寒眼",1.5f,new Color(.93f,.4f,.25f)),
                    1516=>("Footman","霜卒",1.12f,new Color(.93f,.4f,.25f)),
                    1517=>("Footman","霜卫",1.5f,new Color(1f,.72f,.15f)),
                    1518=>("Footman","锁卫",1.12f,new Color(.93f,.4f,.25f)),
                    1519=>("Eye","咒眼",1.5f,new Color(.93f,.4f,.25f)),
                    1521=>("Footman","铸卫",1.5f,new Color(1f,.72f,.15f)),
                    1522=>("MushroomSmile","笑菇",1.25f,new Color(.95f,.72f,.35f)),
                    1523=>("Swarm08","芦苇群兽",1.35f,new Color(.42f,.82f,.52f)),
                    1524=>("Swarm09","雨翅群兽",1.40f,new Color(.35f,.75f,.95f)),
                    1525=>("DragonNightmare","梦魇幼龙",0.58f,new Color(.48f,.42f,.95f)),
                    1526=>("Lich","残旗巫妖",1.30f,new Color(.75f,.32f,.95f)),
                    1527=>("DragonTerrorBringer","赤砂翼兽",0.48f,new Color(.96f,.42f,.18f)),
                    1528=>("DragonSoulEaterBlue","噬魂幼龙",0.60f,new Color(.36f,.78f,1f)),
                    1529=>("DragonUsurper","王庭翼卫",0.45f,new Color(.78f,.26f,.92f)),
                    1531=>("Turtle","闸卫",1.85f,new Color(.22f,.85f,.92f)),
                    _=>("Footman","旗尉",1.5f,new Color(1f,.72f,.15f))
                };
                entry=new MonsterVisualEntry {TemplateId=state.TemplateId,DisplayName=label,
                    Prefab=Resources.Load<GameObject>("FieldUnits/"+asset),Scale=scale,
                    TintColor=tint,HpBarHeight=state.TemplateId is 1506 or 1509 or 1513 or 1517 or 1521 or 1525 or 1526 or 1527 or 1528 or 1529 or 1531?3.6f:2.35f,
                    CastTrigger=state.TemplateId is 1502 or 1503 or (>=1507 and <=1513) or 1515 or 1519?"Attack":"Cast"};
            }
            var go = new GameObject($"Monster_{state.TemplateId}_{state.EntityId}");
            go.transform.position = seatedPos;
            go.transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
            var view = go.AddComponent<MonsterEntityView>();
            view.Initialize(state, entry, seatedPos);
            bool inVault = go.scene.name == Luna.Player.MoonVault.SceneName;
            if (inVault) view.DressVaultMonster();
            // 野外统领沿用副本的局部透明处理，冲锋越过镜头时保留角色身形和脚下预警。
            if (inVault || view.TemplateId == 2002)
                go.AddComponent<VaultSightline>().Bind(view._renderers);
            return view;
        }

        internal void VaultBurst(Vector3 center, float radius)
        {
            if (_regalia && IsBoss) _regalia.Erupt(center,radius);
        }

        void DressVaultMonster()
        {
            if (!Application.isPlaying || !_hasPrefabModel || _instanceMats.Count != 1 || !_instanceMats[0]) return;
            var prefab = _visual.Prefab.name;
            if (prefab != (IsBoss ? "LunaBossFootman" : "LunaSlime")) return;
            var shader = Resources.Load<Shader>("VaultSightline");
            if (!shader || !shader.isSupported) return;
            _baseColors[0] = Color.white;
            _baseEmissions[0] = Color.black;
            _regalia = gameObject.AddComponent<VaultRegalia>();
            _regalia.Bind(this,_modelRoot,_instanceMats[0],shader,_renderers);
        }

        void Initialize(RemoteEntityState state, MonsterVisualEntry entry, Vector3 seatedPos)
        {
            MonsterId = state.EntityId != 0 ? state.EntityId : state.PlayerId;
            TemplateId = state.TemplateId;
            _visual = entry ?? new MonsterVisualEntry { TemplateId = TemplateId };
            DisplayName = !string.IsNullOrEmpty(state.Name)
                ? state.Name
                : (!string.IsNullOrEmpty(_visual.DisplayName) ? _visual.DisplayName : $"Monster {TemplateId}");
            HpBarHeight = _visual.HpBarHeight > 0.5f ? _visual.HpBarHeight : (IsBoss ? 5.6f : 3.4f);
            _targetPos = seatedPos;
            _targetYaw = state.Yaw;
            _hasTargetPose = true;
            _bobPhase = (MonsterId % 17UL) * 0.45f;

            // 模型在创建后固定。缓存浮空类型，避免逐帧跨引擎读取预制件名称。
            _floatingModel = !_visual.Prefab || _visual.Prefab.name.Contains("HoverBot");
            BuildVisualModel();
            EnsureClickCollider();
            BuildAuraAndReticle();
            ApplyState(state, seatedPos);
        }

        bool IsFieldTemplate => TemplateId is 1401 or 1402 or (>=1500 and <=1529) or 1531 or 1545 or 1549;
        float FieldRadius => TemplateId is 1500 or 1514 ? .85f : TemplateId == 1545 ? 1.25f : IsElite ? 1.05f : Mathf.Clamp(.52f * _baseModelScale,.5f,.82f);

        void BuildVisualModel()
        {
            // The extra enlargement belongs to legacy encounters only.
            bool field = IsFieldTemplate;
            float factor = field ? TemplateId switch {
                1500 or 1514 => .86f,
                1501 or 1522 or 1507 => 1.02f,
                1525 or 1527 or 1528 or 1529 => 1.04f,
                1545 or 1549 => 1.0f,
                _ => IsElite ? 1.19f : 1.1f
            } : 3f;
            _baseModelScale = Mathf.Max(.4f, _visual.Scale) * factor;
            HpBarHeight *= field ? factor : 2.4f;
            if (TemplateId == 1003 || TemplateId == 1103)
            {
                float size = IsElite ? .76f : .55f;
                _baseModelScale *= size;
                HpBarHeight *= size;
            }
            if (_visual.Prefab != null)
            {
                GameObject holder = null;
                try
                {
                    // Instantiate under an inactive holder so offline Unity.FPS.* scripts
                    // (e.g. CompassElement / EnemyController) NEVER fire Awake()/OnEnable()
                    // before StripOfflineGameplayScripts synchronously removes them.
                    holder = new GameObject("__MonsterStripHolder");
                    holder.SetActive(false);

                    var inst = Instantiate(_visual.Prefab, holder.transform);
                    inst.name = "MonsterModel";
                    StripOfflineGameplayScripts(inst);

                    inst.transform.SetParent(transform, false);
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one * _baseModelScale;
                    DestroyImmediate(holder);
                    holder = null;

                    _modelRoot = inst.transform;
                    _animator = inst.GetComponentInChildren<Animator>();
                    WakeUpAnimatorDefaults();

                    _hpBarAnchor = FindChildRecursive(inst.transform, _visual.HpBarAnchorName);
                    _hitAnchor = FindChildRecursive(inst.transform, _visual.HitAnchorName);
                    _hasPrefabModel = true;
                    CacheAndTintRenderers(inst);
                    SeatModelBoundsToGround(inst);
                    return;
                }
                catch (Exception ex)
                {
                    if (holder != null)
                        DestroyImmediate(holder);
                    Debug.LogWarning($"[LunaCombat] Failed to instantiate monster prefab for template {TemplateId}, falling back to greybox: {ex.Message}");
                }
            }

            _hasPrefabModel = false;
            var root = new GameObject("GreyboxModel");
            root.transform.SetParent(transform, false);
            root.transform.localScale = Vector3.one * _baseModelScale;
            _modelRoot = root.transform;

            if (TemplateId==1301)
            {
                root.name="Ember spike";
                _floatingModel=false;
                var iron=new Color(.13f,.07f,.22f);
                var violet=new Color(.92f,.15f,.54f);
                CreatePart(PrimitiveType.Cylinder,root.transform,new Vector3(0,1.15f,0),new Vector3(.43f,1.15f,.43f),iron);
                for(int i=0;i<3;i++)
                    CreatePart(PrimitiveType.Cylinder,root.transform,new Vector3(0,.37f+.71f*i,0),new Vector3(.51f,.05f,.51f),violet);
                for(int i=0;i<4;i++) {
                    var turn=Quaternion.Euler(0,90*i,0);
                    CreatePart(PrimitiveType.Cube,root.transform,new Vector3(0,2.21f,0)+turn*Vector3.forward*.36f,
                        new Vector3(.28f,1.45f,.28f),iron).transform.localRotation=turn*Quaternion.Euler(24,0,0);
                }
                CreatePart(PrimitiveType.Cube,root.transform,Vector3.up*2.56f,Vector3.one*.65f,violet)
                    .transform.localRotation=Quaternion.Euler(45,35,45);
            }
            else if (TemplateId==1549)
            {
                root.name="HardStoneDisc";
                _floatingModel=false;
                var stone=new Color(.24f,.21f,.20f);
                var rune=new Color(1f,.68f,.16f);
                // 宽厚硬石盘底座 + 金橙符文环 + 中心导引晶柱（吸引玩家将 Boss 坠石/冲锋引至此盘破防）
                CreatePart(PrimitiveType.Cylinder,root.transform,new Vector3(0,.18f,0),new Vector3(3.4f,.18f,3.4f),stone);
                CreatePart(PrimitiveType.Cylinder,root.transform,new Vector3(0,.37f,0),new Vector3(2.85f,.05f,2.85f),rune);
                CreatePart(PrimitiveType.Cylinder,root.transform,new Vector3(0,.42f,0),new Vector3(2.15f,.06f,2.15f),stone);
                CreatePart(PrimitiveType.Cube,root.transform,new Vector3(0,1.05f,0),new Vector3(.55f,.55f,.55f),rune)
                    .transform.localRotation=Quaternion.Euler(45,35,45);
            }
            else if (TemplateId == 1001 || TemplateId == 1101)
            {
                var body = CreatePart(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0.55f, 0f),
                    new Vector3(1.25f, 0.95f, 1.25f), _visual.TintColor);
                CreatePart(PrimitiveType.Sphere, body.transform, new Vector3(-0.22f, 0.16f, 0.42f),
                    new Vector3(0.16f, 0.16f, 0.16f), new Color(0.95f, 0.2f, 0.15f));
                CreatePart(PrimitiveType.Sphere, body.transform, new Vector3(0.22f, 0.16f, 0.42f),
                    new Vector3(0.16f, 0.16f, 0.16f), new Color(0.95f, 0.2f, 0.15f));
            }
            else if (TemplateId == 1002 || TemplateId == 1102)
            {
                CreatePart(PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.0f, 0f),
                    new Vector3(0.75f, 0.9f, 0.75f), _visual.TintColor);
                CreatePart(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.75f, 0f),
                    new Vector3(0.55f, 0.55f, 0.55f), new Color(0.15f, 0.1f, 0.22f));
                CreatePart(PrimitiveType.Cylinder, root.transform, new Vector3(0.55f, 1.05f, 0.25f),
                    new Vector3(0.08f, 0.9f, 0.08f), new Color(0.45f, 0.3f, 0.2f));
                CreatePart(PrimitiveType.Sphere, root.transform, new Vector3(0.55f, 1.98f, 0.25f),
                    new Vector3(0.28f, 0.28f, 0.28f), new Color(0.85f, 0.35f, 1f));
            }
            else
            {
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0f, 1.05f, 0f),
                    new Vector3(1.1f, 1.35f, 0.75f), _visual.TintColor);
                CreatePart(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.95f, 0f),
                    new Vector3(0.65f, 0.65f, 0.65f), new Color(0.35f, 0.08f, 0.08f));
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(-0.78f, 1.45f, 0f),
                    new Vector3(0.45f, 0.45f, 0.55f), new Color(0.95f, 0.65f, 0.15f));
                CreatePart(PrimitiveType.Cube, root.transform, new Vector3(0.78f, 1.45f, 0f),
                    new Vector3(0.45f, 0.45f, 0.55f), new Color(0.95f, 0.65f, 0.15f));
                CreatePart(PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.25f, 0.4f),
                    new Vector3(0.32f, 0.32f, 0.22f), new Color(1f, 0.75f, 0.15f));
            }

            CacheAndTintRenderers(root);
            SeatModelBoundsToGround(root);
        }

        void WakeUpAnimatorDefaults()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null)
                return;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Turret_AnimationController stays folded until IsActive=true; HoverBot uses Alerted
            TrySetAnimatorBool("IsActive", true);
            TrySetAnimatorBool("Alerted", true);
        }

        /// <summary>
        /// Strips local single-player FPS/NavMesh scripts so imported prefabs (e.g. Enemy_HoverBot)
        /// run strictly under server authority without local AI or physics interference.
        /// </summary>
        static void StripOfflineGameplayScripts(GameObject root)
        {
            var audioSources = root.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < audioSources.Length; i++)
                audioSources[i].playOnAwake = false;

            for (var pass = 0; pass < 8; pass++)
            {
                var all = root.GetComponentsInChildren<Component>(true);
                var anyRemoved = false;
                for (var i = 0; i < all.Length; i++)
                {
                    var mb = all[i] as MonoBehaviour;
                    if (mb == null)
                        continue;
                    var ns = mb.GetType().Namespace ?? "";
                    if (!ns.StartsWith("Unity.FPS", StringComparison.Ordinal))
                        continue;
                    mb.enabled = false;
                    if (IsRequiredBySibling(mb))
                        continue;
                    DestroyImmediate(mb);
                    anyRemoved = true;
                }
                if (!anyRemoved)
                    break;
            }

            var navAgents = root.GetComponentsInChildren<NavMeshAgent>(true);
            for (var i = 0; i < navAgents.Length; i++)
                if (!IsRequiredBySibling(navAgents[i]))
                    DestroyImmediate(navAgents[i]);

            var bodies = root.GetComponentsInChildren<Rigidbody>(true);
            for (var i = 0; i < bodies.Length; i++)
                if (!IsRequiredBySibling(bodies[i]))
                    DestroyImmediate(bodies[i]);

            var cols = root.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < cols.Length; i++)
                if (!IsRequiredBySibling(cols[i]))
                    DestroyImmediate(cols[i]);

            var canvases = root.GetComponentsInChildren<Canvas>(true);
            for (var i = 0; i < canvases.Length; i++)
                canvases[i].gameObject.SetActive(false);
        }

        static bool IsRequiredBySibling(Component target)
        {
            if (target == null)
                return false;
            var targetType = target.GetType();
            var siblings = target.gameObject.GetComponents<Component>();
            for (var i = 0; i < siblings.Length; i++)
            {
                var sib = siblings[i];
                if (sib == null || sib == target)
                    continue;
                var attrs = sib.GetType().GetCustomAttributes(typeof(RequireComponent), true);
                for (var a = 0; a < attrs.Length; a++)
                {
                    var rc = attrs[a] as RequireComponent;
                    if (rc == null)
                        continue;
                    if ((rc.m_Type0 != null && rc.m_Type0.IsAssignableFrom(targetType)) ||
                        (rc.m_Type1 != null && rc.m_Type1.IsAssignableFrom(targetType)) ||
                        (rc.m_Type2 != null && rc.m_Type2.IsAssignableFrom(targetType)))
                        return true;
                }
            }
            return false;
        }

        static void DestroyComponentSafe(Component c)
        {
            if (c == null)
                return;
            if (Application.isPlaying)
                Destroy(c);
            else
                DestroyImmediate(c);
        }

        static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null || string.IsNullOrEmpty(targetName))
                return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return child;
                var nested = FindChildRecursive(child, targetName);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        void SeatModelBoundsToGround(GameObject root)
        {
            if (_renderers.Count == 0)
                return;
            var bounds = _renderers[0].bounds;
            for (var i = 1; i < _renderers.Count; i++)
            {
                if (_renderers[i] != null)
                    bounds.Encapsulate(_renderers[i].bounds);
            }

            if (SpringMonsterPose.Handles(TemplateId))
            {
                // The importer keeps each Avatar's floor pivot. Its animated bounds are not foot positions.
                _modelBaseY=0f;
                _modelRoot.localPosition=Vector3.zero;
                if (_animator) _animator.applyRootMotion=false;
                return;
            }
            if ((TemplateId==1201 || TemplateId is 1500 or 1514))
            {
                // RedBoarPBR has a ground-level root. Its skinned mesh has a large
                // imported bind-space offset and its animation AABB reaches below ground.
                // Keep the authored pivot on terrain; do not align against either box.
                _modelBaseY=0;
                _modelRoot.localPosition=Vector3.zero;
                if (_animator) _animator.applyRootMotion=false;
                return;
            }
            var isHoverBot = _visual.Prefab != null && _visual.Prefab.name.Contains("HoverBot");
            var minOffset = bounds.min.y - transform.position.y;
            if (minOffset < -0.05f && minOffset > -4.0f)
            {
                _modelBaseY = -minOffset + (isHoverBot ? 0.18f : 0.0f);
                if (_modelRoot != null)
                    _modelRoot.localPosition = new Vector3(0f, _modelBaseY, 0f);
            }
            else if (isHoverBot)
            {
                _modelBaseY = 0.22f;
                if (_modelRoot != null)
                    _modelRoot.localPosition = new Vector3(0f, _modelBaseY, 0f);
            }

            if (_hpBarAnchor == null)
            {
                var measured = (bounds.max.y - transform.position.y) + _modelBaseY + 0.65f;
                if (measured > 1.2f && measured < 16f)
                    HpBarHeight = Mathf.Max(HpBarHeight, measured);
            }
        }

        void EnsureClickCollider()
        {
            if (GetComponent<Collider>() != null)
                return;
            var cap = gameObject.AddComponent<CapsuleCollider>();
            cap.isTrigger = true;
            cap.radius = IsFieldTemplate ? FieldRadius : IsBoss ? 2.1f : (IsElite ? 1.85f : Mathf.Clamp(0.65f * _baseModelScale, 0.9f, 1.65f));
            cap.height = IsFieldTemplate ? Mathf.Max(2*cap.radius,HpBarHeight-.2f) : Mathf.Max(2.2f, HpBarHeight);
            cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
        }

        Light _auraLight;
        float _auraIntensity;

        internal void UpdateAuraLight(Vector3 eye)
        {
            if (!_auraLight) return;
            // 仅淡出远处的装饰点光。脚环、选中标记、受击与技能预警均保留。
            float dist2 = (transform.position - eye).sqrMagnitude;
            float gain = 1f - Mathf.InverseLerp(22f * 22f, 34f * 34f, dist2);
            bool lit = gain > 0;
            if (_auraLight.enabled != lit) _auraLight.enabled = lit;
            if (lit && !Mathf.Approximately(_auraLight.intensity, gain * _auraIntensity))
                _auraLight.intensity = gain * _auraIntensity;
        }

        void BuildAuraAndReticle()
        {
            _auraObj = CombatVfxFactory.CreateMonsterAura(transform, TemplateId, _baseModelScale, _visual.TintColor);
            if (_auraObj && gameObject.scene.name == "TerrainDemoScene" &&
                SystemInfo.graphicsMemorySize > 0 && SystemInfo.graphicsMemorySize <= 4096)
            {
                _auraLight = _auraObj.GetComponentInChildren<Light>();
                if (_auraLight) _auraIntensity = _auraLight.intensity;
            }
            var reticleRadius = IsFieldTemplate ? FieldRadius+.17f : IsBoss ? 2.85f : (IsElite ? 2.35f : Mathf.Clamp(0.75f * _baseModelScale, 1.15f, 1.85f));
            _selectionRing = CombatVfxFactory.CreateTargetReticle(transform, reticleRadius);
        }

        static GameObject CreatePart(PrimitiveType type, Transform parent, Vector3 localPos,
            Vector3 localScale, Color color)
        {
            var part = GameObject.CreatePrimitive(type);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            var col = part.GetComponent<Collider>();
            DestroyComponentSafe(col);
            var r = part.GetComponent<Renderer>();
            if (r != null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var mat = new Material(shader);
                CombatVfxFactory.SetMaterialColor(mat, color);
                if (Application.isPlaying)
                    r.material = mat;
                else
                    r.sharedMaterial = mat;
            }
            return part;
        }

        // 运行时材质由怪物视图持有。装备和半透明遮挡组件只借用它，不随换装单独释放。
        void OnDestroy()
        {
            if (!Application.isPlaying) return;
            foreach (var instance in _instanceMats)
                if (instance) Destroy(instance);
        }

        void CacheAndTintRenderers(GameObject root)
        {
            _renderers.Clear();
            _instanceMats.Clear();
            _baseColors.Clear();
            _baseEmissions.Clear();

            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null || r is ParticleSystemRenderer)
                    continue;
                _renderers.Add(r);

                var mat = Application.isPlaying ? r.material : r.sharedMaterial;
                _instanceMats.Add(mat);

                var origColor = Color.white;
                if (mat != null)
                {
                    if (mat.HasProperty(BaseColorId))
                        origColor = mat.GetColor(BaseColorId);
                    else if (mat.HasProperty(ColorId))
                        origColor = mat.GetColor(ColorId);
                }

                // Preserve hand-painted PBR albedo on fantasy monster prefabs; only apply
                // heavy color tinting on fallback grey FPS robot models or subtle Boss magma glow.
                var isRobotFallback = root.name.Contains("HoverBot") || root.name.Contains("Turret") ||
                                      (_visual.Prefab != null && (_visual.Prefab.name.Contains("HoverBot") || _visual.Prefab.name.Contains("Turret")));
                var tintStrength = isRobotFallback ? (IsBoss ? 0.55f : 0.38f) : (IsBoss ? 0.22f : 0.0f);
                var tinted = _hasPrefabModel
                    ? Color.Lerp(origColor, _visual.TintColor, tintStrength)
                    : origColor;
                var baseEmiss = isRobotFallback
                    ? _visual.TintColor * (IsBoss ? 0.42f : 0.18f)
                    : (IsBoss ? _visual.TintColor * 0.22f : Color.black);

                _baseColors.Add(tinted);
                _baseEmissions.Add(baseEmiss);

                if (Application.isPlaying && mat != null)
                {
                    CombatVfxFactory.SetMaterialColor(mat, tinted);
                    if (mat.HasProperty(EmissionColorId))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor(EmissionColorId, baseEmiss);
                    }
                }
            }
        }

        public void SetSelected(bool selected)
        {
            if (_selectionRing != null)
                _selectionRing.SetActive(selected && !IsDead);
        }

        public void SyncBuffVisuals(bool hasFrostSlow, bool hasBurn)
        {
            if (!Application.isPlaying)
                return;
            _hasFrostSlow = hasFrostSlow && !IsDead;
            _hasBurn = hasBurn && !IsDead;

            var radius = IsBoss ? 2.2f : Mathf.Clamp(0.68f * _baseModelScale, 1.0f, 1.65f);
            if (_hasFrostSlow && _frostBuffObj == null)
                _frostBuffObj = CombatVfxFactory.CreateBuffVfx(transform, 1001u, radius);
            else if (!_hasFrostSlow && _frostBuffObj != null)
            {
                Destroy(_frostBuffObj);
                _frostBuffObj = null;
            }

            if (_hasBurn && _burnBuffObj == null)
                _burnBuffObj = CombatVfxFactory.CreateBuffVfx(transform, 1002u, radius);
            else if (!_hasBurn && _burnBuffObj != null)
            {
                Destroy(_burnBuffObj);
                _burnBuffObj = null;
            }
        }

        public void ApplyState(RemoteEntityState state, Vector3 seatedPos)
        {
            if (state == null)
                return;
            if (!string.IsNullOrEmpty(state.Name))
                DisplayName = TemplateId switch
                {
                    1001 when state.Name == "教学史莱姆" => state.Name,
                    1001 => "赤露史莱姆", 1101 => "熔核史莱姆", 1002 => "暮影巫妖",
                    1102 => "缚魂巫妖", 2001 => "遗迹守卫", _ => state.Name
                };
            Hp = state.Hp;
            if (state.MaxHp > 0f)
                MaxHp = state.MaxHp;
            _targetPos = seatedPos;
            _targetYaw = state.Yaw;
            _hasTargetPose = true;

            PushPoseSample(state, seatedPos);

            var nowDead = string.Equals(state.LifeState, "DEAD", StringComparison.OrdinalIgnoreCase) ||
                          (MaxHp > 0f && Hp <= 0f);
            if (nowDead && !IsDead)
                TriggerDeath();
            else if (!nowDead && IsDead)
                ReviveVisual();
        }

        void PushPoseSample(RemoteEntityState state, Vector3 seatedPos)
        {
            var now = Time.unscaledTime;
            var vel = new Vector3(state.Vx, 0f, state.Vz);

            if (_poseBuffer.Count == 0)
            {
                _poseBuffer.Add(new PoseSample
                {
                    Time = now,
                    ServerTimeMs = state.ServerTimeMs,
                    Pos = seatedPos,
                    Yaw = state.Yaw,
                    Vel = vel
                });
                _lastSampleSeq = state.StateSeq;
                return;
            }

            var last = _poseBuffer[_poseBuffer.Count - 1];
            var dx = seatedPos.x - last.Pos.x;
            var dz = seatedPos.z - last.Pos.z;
            var distSq = dx * dx + dz * dz;

            // Snap cleanly on respawn/teleport (> 8m jump)
            if (distSq > TeleportSnapDistSq)
            {
                _poseBuffer.Clear();
                transform.position = seatedPos;
                transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
                _poseBuffer.Add(new PoseSample
                {
                    Time = now,
                    ServerTimeMs = state.ServerTimeMs,
                    Pos = seatedPos,
                    Yaw = state.Yaw,
                    Vel = vel
                });
                _lastSampleSeq = state.StateSeq;
                return;
            }

            var seqChanged = state.StateSeq != 0 && state.StateSeq != _lastSampleSeq;
            var posChanged = distSq > 0.0004f;
            var yawChanged = Mathf.Abs(Mathf.DeltaAngle(state.Yaw, last.Yaw)) > 1.0f;
            var velChanged = (vel - last.Vel).sqrMagnitude > 0.04f;
            if (!seqChanged && !posChanged && !yawChanged && !velChanged)
                return;

            // Preserve server tick spacing across WAN TCP bursts while staying anchored to local clock
            var sampleTime = now;
            if (state.ServerTimeMs > last.ServerTimeMs && last.ServerTimeMs > 0)
            {
                var srvDt = (state.ServerTimeMs - last.ServerTimeMs) * 0.001f;
                if (srvDt >= 0.04f && srvDt <= 0.6f)
                {
                    var predicted = last.Time + srvDt;
                    var drift = now - predicted;
                    sampleTime = Mathf.Abs(drift) > 0.25f ? now : predicted + drift * 0.2f;
                }
            }
            if (sampleTime <= last.Time + 0.01f)
                sampleTime = last.Time + 0.01f;

            _poseBuffer.Add(new PoseSample
            {
                Time = sampleTime,
                ServerTimeMs = state.ServerTimeMs,
                Pos = seatedPos,
                Yaw = state.Yaw,
                Vel = vel
            });
            _lastSampleSeq = state.StateSeq;

            while (_poseBuffer.Count > 12)
                _poseBuffer.RemoveAt(0);
        }

        public void TriggerHitFlash()
        {
            TriggerHitFlash(Vector3.zero, false, false);
        }

        public void TriggerHitFlash(Vector3 attackerPos)
        {
            TriggerHitFlash(attackerPos, false, false);
        }

        public void TriggerHitFlash(Vector3 attackerPos, bool isCrit, bool isHeavy)
        {
            _strikeTint = isCrit ? new Color(1f,.62f,.17f) :
                (isHeavy ? new Color(1f,.82f,.49f) : new Color(.68f,.89f,1f));
            _hitFlashDuration = isCrit ? 0.20f : (isHeavy ? 0.16f : 0.13f);
            _hitFlashUntil = Time.unscaledTime + _hitFlashDuration;
            _hitPunchTime = Time.unscaledTime;
            if (_regalia) _regalia.Impact(attackerPos,isCrit || isHeavy);
            _hitPunchStrength = isCrit ? 1.55f : (isHeavy ? 1.22f : 1.0f);
            _hitRollSign = -_hitRollSign;
            if (attackerPos.sqrMagnitude > 0.01f)
            {
                var away = transform.position - attackerPos;
                away.y = 0f;
                _hitRecoilDir = away.sqrMagnitude > 0.001f ? away.normalized : -transform.forward;
            }
            else
            {
                _hitRecoilDir = -transform.forward;
            }

            if (!TrySetAnimatorTrigger(_visual.HitTrigger))
                TrySetAnimatorTrigger("OnDamaged");

            if (_visual.HitVfxPrefab != null && Application.isPlaying)
            {
                CombatVfxFactory.InstantiateTamedVfx(_visual.HitVfxPrefab, HitWorldPosition,
                    Quaternion.identity, IsBoss ? 1.65f : (isCrit ? 1.45f : 1.15f), 1.5f);
            }
            if (_visual.HitSfx != null && Application.isPlaying)
                CombatVfxFactory.PlayPitchedClip(_visual.HitSfx, HitWorldPosition, isCrit ? 0.85f : 0.65f, isCrit ? 0.88f : 0.94f, isCrit ? 1.04f : 1.10f);
        }

        public void TriggerAttack()
        {
            if (TemplateId is 1500 or 1514) RescueAnimation("Basic Attack");
            if (_regalia) _regalia.Strike();
            _attackLungeTime = Time.unscaledTime;
            if (!TrySetAnimatorTrigger(_visual.AttackTrigger))
                TrySetAnimatorTrigger("Attack");
            if (_visual.AttackSfx != null && Application.isPlaying)
                AudioSource.PlayClipAtPoint(_visual.AttackSfx, HitWorldPosition, 0.75f);
        }

        float _fractureEnd;
        public void Stagger(float seconds)
        {
            _fractureEnd = Mathf.Max(_fractureEnd, Time.unscaledTime + seconds);
            if (_regalia) _regalia.CancelWindup();
            TrySetAnimatorTrigger("OnDamaged");
        }

        public void TriggerCast(ActiveTelegraphState warning = null)
        {
            if (_regalia && warning != null) _regalia.Windup(warning);
            else _attackLungeTime = Time.unscaledTime;
            if (!TrySetAnimatorTrigger(_visual.CastTrigger))
                TrySetAnimatorTrigger(_visual.AttackTrigger);
            if (_visual.AttackSfx != null && Application.isPlaying)
                AudioSource.PlayClipAtPoint(_visual.AttackSfx, HitWorldPosition, 0.85f);
        }

        public void TriggerDeath()
        {
            // 同一次死亡可能先到 AOI 状态，再到伤害回调。复活会清除此标记。
            if (IsDead) return;
            IsDead = true;
            _deathTime = Time.unscaledTime;
            SetSelected(false);
            SyncBuffVisuals(false, false);
            if (_auraObj != null)
                _auraObj.SetActive(false);

            TrySetAnimatorBool(_visual.DeadBool, true);
            if ((TemplateId==1201 || TemplateId is 1500 or 1514)) RescueAnimation("Die");
            else TrySetAnimatorTrigger("Death");
            TrySetAnimatorBool("IsActive", false);

            if (Application.isPlaying)
            {
                if (_visual.DeathVfxPrefab != null)
                {
                    CombatVfxFactory.InstantiateTamedVfx(_visual.DeathVfxPrefab, HitWorldPosition,
                        Quaternion.identity, IsBoss ? 2.2f : 1.45f, 2.8f);
                }
                CombatVfxFactory.SpawnShockwaveRing(transform.position + Vector3.up * 0.15f,
                    0.5f, IsBoss ? 5.0f : 2.8f, 0.45f, _visual.TintColor);
                if (_visual.DeathSfx != null)
                    AudioSource.PlayClipAtPoint(_visual.DeathSfx, HitWorldPosition, 0.85f);
            }
        }

        void ReviveVisual()
        {
            IsDead = false;
            if ((TemplateId==1201 || TemplateId is 1500 or 1514)) {
                rescueDown=boarRunning=false;
                RescueAnimation("Idle");
            }
            transform.localRotation = Quaternion.Euler(0f, _targetYaw, 0f);
            if (_auraObj != null)
                _auraObj.SetActive(true);
            if (_modelRoot != null)
            {
                _modelRoot.localScale = Vector3.one * _baseModelScale;
                _modelRoot.localPosition = new Vector3(0f, _modelBaseY, 0f);
                _modelRoot.localRotation = Quaternion.identity;
            }
            TrySetAnimatorBool(_visual.DeadBool, false);
            if (_modelRoot && _modelRoot.TryGetComponent<SpringMonsterPose>(out var pose)) pose.ResetPose();
            WakeUpAnimatorDefaults();
        }

        // 每帧查询 GetParameter 会在托管堆创建参数对象。控制器被替换时才重建索引。
        RuntimeAnimatorController _indexedController;
        readonly Dictionary<string, AnimatorControllerParameterType> _parameters =
            new Dictionary<string, AnimatorControllerParameterType>(StringComparer.Ordinal);

        bool HasParameter(string param, AnimatorControllerParameterType expected)
        {
            if (!_animator || string.IsNullOrEmpty(param)) return false;
            var controller = _animator.runtimeAnimatorController;
            if (!controller) return false;
            if (_indexedController != controller)
            {
                _parameters.Clear();
                foreach (var entry in _animator.parameters)
                    _parameters[entry.name] = entry.type;
                _indexedController = controller;
            }
            return _parameters.TryGetValue(param, out var type) && type == expected;
        }

        bool TrySetAnimatorTrigger(string param)
        {
            if (!HasParameter(param, AnimatorControllerParameterType.Trigger)) return false;
            _animator.SetTrigger(param);
            return true;
        }

        bool TrySetAnimatorBool(string param, bool val)
        {
            if (!HasAnimatorBool(param)) return false;
            _animator.SetBool(param, val);
            return true;
        }

        void TrySetAnimatorFloat(string param, float val)
        {
            if (HasParameter(param, AnimatorControllerParameterType.Float))
                _animator.SetFloat(param, val);
        }

        bool HasAnimatorBool(string param) => HasParameter(param, AnimatorControllerParameterType.Bool);

        bool boarRunning, rescueDown;
        public void RescueAnimation(string state)
        {
            if ((TemplateId==1201 || TemplateId is 1500 or 1514) && _animator && _animator.isActiveAndEnabled)
            {
                if(state=="Die") rescueDown=true;
                if(!rescueDown || state=="Die") _animator.CrossFadeInFixedTime("Base Layer."+state,.08f);
            }
        }

        void Update()
        {
            var moveSpeed = 0f;
            if (_hasTargetPose)
            {
                var dt = Time.deltaTime;
                var prev = transform.position;
                Vector3 desiredPos;
                float desiredYaw;
                float targetAnimSpeed;

                SampleInterpolatedPose(out desiredPos, out desiredYaw, out targetAnimSpeed);

                // Smoothly seat on terrain at the exact interpolated XZ every frame so hills never step
                desiredPos.y = SampleTerrainY(desiredPos.x, desiredPos.z, desiredPos.y);

                // Frame-rate-independent light smoothing eliminates micro-hitches at coast transitions
                var smoothT = 1f - Mathf.Exp(-18f * dt);
                transform.position = Vector3.Lerp(prev, desiredPos, smoothT);

                if (!IsDead)
                {
                    var rotT = 1f - Mathf.Exp(-14f * dt);
                    var rot = Quaternion.Euler(0f, desiredYaw, 0f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, rot, rotT);
                }

                var frameSpeed = new Vector2(transform.position.x - prev.x, transform.position.z - prev.z).magnitude
                                 / Mathf.Max(0.001f, dt);
                var rawSpeed = Mathf.Max(targetAnimSpeed, frameSpeed);
                if (rawSpeed < 0.12f)
                    rawSpeed = 0f;
                _smoothedAnimSpeed = Mathf.Lerp(_smoothedAnimSpeed, IsDead ? 0f : rawSpeed,
                    1f - Mathf.Exp(-10f * dt));
                moveSpeed = _smoothedAnimSpeed;

                if ((TemplateId==1201 || TemplateId is 1500 or 1514) && !IsDead && boarRunning!=(moveSpeed>1f))
                {
                    boarRunning=moveSpeed>1f;
                    RescueAnimation(boarRunning ? "Run" : "Idle");
                }
                TrySetAnimatorFloat(_visual.SpeedParam, moveSpeed);
                if (!string.Equals(_visual.SpeedParam, "MoveSpeed", StringComparison.Ordinal))
                    TrySetAnimatorFloat("MoveSpeed", moveSpeed);
            }

            UpdateProceduralMotion(moveSpeed);
            UpdateMaterialFeedback();
        }

        void SampleInterpolatedPose(out Vector3 pos, out float yaw, out float speed)
        {
            if (_poseBuffer.Count == 0)
            {
                pos = _targetPos;
                yaw = _targetYaw;
                speed = 0f;
                return;
            }

            if (_poseBuffer.Count == 1)
            {
                var only = _poseBuffer[0];
                pos = only.Pos;
                yaw = only.Yaw;
                speed = only.Vel.magnitude;
                return;
            }

            var renderTime = Time.unscaledTime - InterpDelaySec;

            // Prune samples older than the bracketing pair
            while (_poseBuffer.Count > 2 && _poseBuffer[1].Time <= renderTime)
                _poseBuffer.RemoveAt(0);

            var a = _poseBuffer[0];
            var b = _poseBuffer[1];

            if (renderTime <= b.Time)
            {
                var span = Mathf.Max(0.001f, b.Time - a.Time);
                var t = Mathf.Clamp01((renderTime - a.Time) / span);
                pos = Vector3.Lerp(a.Pos, b.Pos, t);
                yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
                var segDist = new Vector2(b.Pos.x - a.Pos.x, b.Pos.z - a.Pos.z).magnitude;
                speed = segDist / span;
                return;
            }

            // Render clock slightly ahead of latest sample (mild WAN jitter): gently coast along velocity
            var last = _poseBuffer[_poseBuffer.Count - 1];
            var extra = Mathf.Clamp(renderTime - last.Time, 0f, MaxCoastSec);
            var decel = 1f - 0.5f * (extra / MaxCoastSec);
            pos = last.Pos + last.Vel * (extra * decel);
            yaw = last.Yaw;
            speed = extra < MaxCoastSec ? last.Vel.magnitude * decel : 0f;
        }

        // 怪物的 Update 在主线程逐个执行，同一帧共享地形列表，下一帧重新取活动地形。
        static readonly List<Terrain> terrains = new List<Terrain>(8);
        static int terrainFrame = -1;

        internal static float SampleTerrainY(float x, float z, float fallbackY)
        {
            if (!Application.isPlaying || terrainFrame != Time.frameCount)
            {
                Terrain.GetActiveTerrains(terrains);
                terrainFrame = Time.frameCount;
            }
            if (terrains.Count > 0)
            {
                var best = float.NegativeInfinity;
                var found = false;
                for (var i = 0; i < terrains.Count; i++)
                {
                    var terrain = terrains[i];
                    if (terrain == null || terrain.terrainData == null)
                        continue;
                    var origin = terrain.GetPosition();
                    var size = terrain.terrainData.size;
                    if (x < origin.x || z < origin.z || x > origin.x + size.x || z > origin.z + size.z)
                        continue;
                    var y = terrain.SampleHeight(new Vector3(x, 0f, z)) + origin.y;
                    if (!found || y > best)
                    {
                        best = y;
                        found = true;
                    }
                }
                if (found)
                    return best;
            }
            return fallbackY;
        }

        void UpdateProceduralMotion(float moveSpeed)
        {
            // Do not double-tilt an authored humanoid swing or collapse a grounded corpse.
            if (_hasPrefabModel && SpringMonsterPose.Handles(TemplateId)) return;
            if (_modelRoot == null)
                return;

            if (IsDead)
            {
                if ((TemplateId==1201 || TemplateId is 1500 or 1514) && rescueDown) return;
                if (!_hasPrefabModel || !HasAnimatorBool(_visual.DeadBool))
                {
                    var t = Mathf.Clamp01((Time.unscaledTime - _deathTime) / 0.45f);
                    transform.rotation = Quaternion.Slerp(
                        Quaternion.Euler(0f, _targetYaw, 0f),
                        Quaternion.Euler(82f, _targetYaw, 0f), t);
                    var shrink = Mathf.Lerp(1f, 0.35f, t);
                    _modelRoot.localScale = Vector3.one * (_baseModelScale * shrink);
                }
                else
                {
                    _modelRoot.localPosition = new Vector3(0f, _modelBaseY, 0f);
                    _modelRoot.localRotation = Quaternion.identity;
                    _modelRoot.localScale = Vector3.one * _baseModelScale;
                }
                return;
            }

            var now = Time.unscaledTime;
            var isFloatingModel = _floatingModel;
            var bob = isFloatingModel
                ? Mathf.Sin(now * (IsBoss ? 2.1f : 2.9f) + _bobPhase) * (IsBoss ? 0.16f : 0.11f)
                : 0f;
            var localOffset = new Vector3(0f, _modelBaseY + bob, 0f);
            var scaleMul = Vector3.one;
            var pitchLean = isFloatingModel ? Mathf.Clamp(moveSpeed * 2.2f, 0f, 12f) : 0f;

            // 蓄力只抬起上身。攻击推送到达后再出手，不预判伤害或移动实体根节点。
            if (!IsDead && Time.unscaledTime < _fractureEnd)
            {
                float weight = Mathf.SmoothStep(0, 1, (_fractureEnd-Time.unscaledTime)*4);
                pitchLean += 19f*weight;
                localOffset.y -= .23f*weight;
            }
            if (_regalia && _regalia.Power > 0)
            {
                pitchLean -= 11f * _regalia.Power;
                localOffset.y += .14f * _regalia.Power;
            }

            // Attack forward lunge & brief power flare
            var atkElapsed = now - _attackLungeTime;
            if (atkElapsed >= 0f && atkElapsed < 0.32f)
            {
                var lunge = atkElapsed < 0.10f
                    ? Mathf.Lerp(0f, 1f, atkElapsed / 0.10f)
                    : Mathf.Lerp(1f, 0f, (atkElapsed - 0.10f) / 0.22f);
                localOffset += Vector3.forward * (lunge * (IsBoss ? 1.3f : 0.85f));
                if (_regalia && !IsBoss)
                {
                    localOffset.y += .44f * Mathf.Sin(atkElapsed * Mathf.PI / .32f);
                    scaleMul = new Vector3(1-.13f*lunge,1+.20f*lunge,1+.12f*lunge);
                }
                else scaleMul *= (1f + lunge * (_regalia ? .035f : .12f));
                pitchLean += lunge * 16f;
            }

            // Hit stagger recoil + high-frequency impact shudder + elastic squash-and-stretch punch
            var rollLean = 0f;
            var hitElapsed = now - _hitPunchTime;
            var hitDur = 0.28f;
            if (hitElapsed >= 0f && hitElapsed < hitDur)
            {
                var p = 1f - (hitElapsed / hitDur);
                var punch = p * p * _hitPunchStrength;
                var localRecoil = transform.InverseTransformDirection(_hitRecoilDir);
                localRecoil.y = 0f;
                localOffset += localRecoil * (punch * (IsBoss ? 0.36f : 0.66f));

                // Crisp 48Hz hit-shudder in the first 0.09s for visceral weapon-bite feel
                if (hitElapsed < 0.09f)
                {
                    var vibAmp = (1f - hitElapsed / 0.09f) * (IsBoss ? 0.08f : 0.14f) * _hitPunchStrength;
                    var vib = Mathf.Sin(hitElapsed * 300f) * vibAmp;
                    localOffset += Vector3.right * vib;
                }

                // Elastic squash on impact -> brief vertical rebound
                var squash = Mathf.Min(0.32f, punch * 0.24f) * (_regalia && IsBoss ? .23f : 1f);
                scaleMul = new Vector3(
                    scaleMul.x * (1f + squash),
                    scaleMul.y * (1f - squash * 0.85f),
                    scaleMul.z * (1f + squash));
                pitchLean -= Mathf.Min(28f, punch * 20f);
                rollLean = _hitRollSign * Mathf.Min(16f, punch * 11f);
            }

            _modelRoot.localPosition = localOffset;
            _modelRoot.localRotation = Quaternion.Euler(pitchLean, 0f, rollLean);
            _modelRoot.localScale = Vector3.Scale(Vector3.one * _baseModelScale, scaleMul);
        }

        void UpdateMaterialFeedback()
        {
            if (!Application.isPlaying)
                return;

            var flashRem = Mathf.Clamp01((_hitFlashUntil - Time.unscaledTime) / Mathf.Max(0.05f, _hitFlashDuration));
            for (var i = 0; i < _instanceMats.Count; i++)
            {
                var mat = _instanceMats[i];
                if (mat == null)
                    continue;

                var targetCol = _baseColors[i];
                var targetEmiss = _baseEmissions[i];

                if (_hasFrostSlow)
                {
                    targetCol = Color.Lerp(targetCol, new Color(0.38f, 0.86f, 1.0f), 0.62f);
                    targetEmiss = Color.Lerp(targetEmiss, new Color(0.18f, 0.72f, 1.0f) * 0.85f, 0.75f);
                }
                else if (_hasBurn)
                {
                    targetEmiss = Color.Lerp(targetEmiss, new Color(1.0f, 0.35f, 0.06f) * 0.90f, 0.65f);
                }

                if (flashRem > 0f)
                {
                    // 起手短白闪，随后按实际命中类型回落，保留怪物原有的状态色。
                    var glint = Color.Lerp(_strikeTint, Color.white, .28f * Mathf.InverseLerp(.68f, 1, flashRem));
                    targetCol = Color.Lerp(targetCol, glint, flashRem * .32f);
                    targetEmiss = Color.Lerp(targetEmiss, glint * .14f, flashRem * flashRem);
                }

                CombatVfxFactory.SetMaterialColor(mat, targetCol);
                if (mat.HasProperty(EmissionColorId))
                    mat.SetColor(EmissionColorId, targetEmiss);
            }
        }
    }
}
