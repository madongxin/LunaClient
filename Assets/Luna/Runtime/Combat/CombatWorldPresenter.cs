using System.Collections.Generic;
using Luna.Aoi;
using Luna.Bootstrap;
using Luna.Player;
using Luna.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.Combat
{
    /// <summary>
    /// Renders authoritative monster entities from AoiWorld, seats them on terrain,
    /// syncs live Buff overlays (FrostSlow / Burn), and drives rich procedural + catalog
    /// URP 3D VFX & camera hit-feel for all player and monster skills.
    /// </summary>
    public sealed class CombatWorldPresenter : MonoBehaviour
    {
        public static CombatWorldPresenter Instance { get; private set; }

        readonly Dictionary<ulong, MonsterEntityView> _monsters = new Dictionary<ulong, MonsterEntityView>();
        readonly HashSet<ulong> _seenIds = new HashSet<ulong>();
        readonly List<ulong> _staleIds = new List<ulong>();
        readonly Dictionary<ulong, GameObject> _telegraphDisks = new Dictionary<ulong, GameObject>();

        CombatVisualCatalog _catalog;
        CombatClient _hookedCombat;
        ulong _lastMapInstanceId;

        public IReadOnlyDictionary<ulong, MonsterEntityView> Monsters => _monsters;
        public CombatVisualCatalog Catalog => _catalog ?? (_catalog = CombatVisualCatalog.LoadOrDefault());
        public float PlayerHurtFlashUntil { get; private set; }

        // 合成音效要在主线程创建 AudioClip。营地阶段分帧填充已有缓存，战斗仍可按需取用。
        System.Collections.IEnumerator Start()
        {
            yield return null;
            for (uint id = 101; id <= 107; id++)
            {
                ProceduralCombatSfx.GetCastClip(id);
                yield return null;
            }
            ProceduralCombatSfx.GetCastClip(101,true);
            yield return null;
            ProceduralCombatSfx.GetImpactClip(102);
            yield return null;
            ProceduralCombatSfx.GetImpactClip(104);
            yield return null;
            // 各音色独立缓存，避免第一次暴击、击杀和首领施法时同步合成 PCM。
            foreach (uint skill in new uint[] { 2001, 2101, 2102 })
            {
                ProceduralCombatSfx.GetCastClip(skill);
                yield return null;
            }
            ProceduralCombatSfx.GetImpactClip(2001);
            yield return null;
            ProceduralCombatSfx.GetHitClip(false, true);
            yield return null;
            foreach (bool critical in new[] { false, true })
            {
                ProceduralCombatSfx.GetHitClip(critical, false);
                yield return null;
                for (int tone = 0; tone < 4; tone++)
                {
                    ProceduralCombatSfx.HeroContact(tone == 1, tone == 2, tone == 3, critical);
                    yield return null;
                }
            }
        }

        void OnEnable()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryHookCombat();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UnhookCombat();
            ClearAllViews();
            if (Instance == this)
                Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ClearAllViews();
        }

        void TryHookCombat()
        {
            var combat = LunaClient.Instance?.Combat;
            if (combat == null || combat == _hookedCombat)
                return;
            UnhookCombat();
            _hookedCombat = combat;
            _hookedCombat.SkillCastReceived += OnSkillCast;
            _hookedCombat.DamageReceived += OnDamage;
            _hookedCombat.TelegraphReceived += OnTelegraph;
            _hookedCombat.BuffReceived += OnBuff;
            _hookedCombat.LootReceived += OnLoot;
        }

        void UnhookCombat()
        {
            if (_hookedCombat == null)
                return;
            _hookedCombat.SkillCastReceived -= OnSkillCast;
            _hookedCombat.DamageReceived -= OnDamage;
            _hookedCombat.TelegraphReceived -= OnTelegraph;
            _hookedCombat.BuffReceived -= OnBuff;
            _hookedCombat.LootReceived -= OnLoot;
            _hookedCombat = null;
        }

        void LateUpdate()
        {
            var client = LunaClient.Instance;
            if (client == null)
                return;
            TryHookCombat();

            if (!client.IsOnMap)
            {
                if (_monsters.Count > 0)
                    ClearAllViews();
                return;
            }

            if (_lastMapInstanceId != 0 && _lastMapInstanceId != client.Session.MapInstanceId)
            {
                ClearAllViews();
                client.Combat?.ResetForMapChange();
            }
            if (_lastMapInstanceId != client.Session.MapInstanceId)
            {
                var attrs = client.Session.Attributes;
                CombatEffectPool.WarmScene(HeroCatalog.ResolveProfession(attrs.HeroId, attrs.ProfessionId));
            }
            _lastMapInstanceId = client.Session.MapInstanceId;

            client.Combat?.State.PruneExpired();
            SyncLocalHeroState(client);
            SyncMonsters(client);
            SyncTelegraphs(client);
        }

#if ENABLE_MONO && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Windows Mono 首次执行会同步编译方法。分帧请求编译入口，不调用技能、不构造请求或消耗序号。
        static bool codeReady;
        static void PrepareEntry(System.Delegate entry)
        {
            // 仅要求 Mono 解析托管入口，不保存或调用原生指针。
            var method = entry.Method;
            method.MethodHandle.GetFunctionPointer();
            // async 方法的主体由编译器生成的状态机执行。只读取元数据，绝不推进状态机。
            var state = System.Attribute.GetCustomAttribute(method,
                typeof(System.Runtime.CompilerServices.StateMachineAttribute))
                as System.Runtime.CompilerServices.StateMachineAttribute;
            var step = state?.StateMachineType.GetMethod("MoveNext", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (step != null) step.MethodHandle.GetFunctionPointer();
        }

        System.Collections.IEnumerator PrepareCombatCode(PlayerCombatController controller,
            HeroCombatAnimator hero, CombatClient combat)
        {
            yield return null;
            if (!controller || !hero) yield break;
            PrepareEntry((System.Action<uint, bool>)controller.TryCastSkill);
            yield return null;
            if (!hero) yield break;
            PrepareEntry((System.Action<uint, bool, Vector3, float, bool, CombatVisualCatalog, bool>)hero.PlaySkillChoreography);
            yield return null;
            PrepareEntry((System.Func<uint, ulong, Vector3, float, System.Threading.CancellationToken,
                System.Threading.Tasks.Task<ReleaseSkillRsp>>)combat.CastSkillAsync);
            PrepareEntry((System.Func<uint, ulong, Vector3, float, System.Threading.CancellationToken, bool,
                System.Threading.Tasks.Task<ReleaseSkillRsp>>)combat.CastSkillAsync);
            yield return null;
            PrepareEntry((System.Action<CombatSkillCastPush>)OnSkillCast);
            yield return null;
            PrepareEntry((System.Action<CombatDamagePush>)OnDamage);
            yield return null;
            PrepareEntry((System.Action<CombatBuffPush>)OnBuff);
            yield return null;
            PrepareEntry((System.Action<CombatLootPush>)OnLoot);
            yield return null;
            PrepareEntry((System.Func<ulong, string>)CombatClient.FormatItemName);
            foreach (var view in _monsters.Values)
            {
                if (!view) continue;
                PrepareEntry((System.Action)view.TriggerDeath);
                break;
            }
            codeReady = true;
        }
#endif

        Transform _preparedPawn;

        void SyncLocalHeroState(LunaClient client)
        {
            var binder = client.GetComponent<LunaWorldBinder>();
            var pawn = binder != null ? binder.LocalPawn : null;
            if (pawn == null)
                return;
            var heroAnim = pawn.GetComponent<HeroCombatAnimator>()
                           ?? pawn.gameObject.AddComponent<HeroCombatAnimator>();
            // 在本地模型绑定后准备骨骼、动态网格和材质，不播放动作或预发技能。
            if (pawn != _preparedPawn)
            {
                if (!pawn.TryGetComponent<HeroStrikeAccent>(out var accent))
                    accent = pawn.gameObject.AddComponent<HeroStrikeAccent>();
                var attrs = client.Session.Attributes;
                var profession = HeroCatalog.ResolveProfession(attrs.HeroId, attrs.ProfessionId);
                if (profession == ProfessionKind.Warrior)
                    accent.PrepareShape(101, false, false);
#if ENABLE_MONO && UNITY_STANDALONE_WIN && !UNITY_EDITOR
                if (!codeReady && PlayerCombatController.Instance != null && client.Combat != null)
                    StartCoroutine(PrepareCombatCode(PlayerCombatController.Instance, heroAnim, client.Combat));
#endif
                _preparedPawn = pawn;
            }
            heroAnim.SyncDeadState(client.Session.IsDead);
        }

        public bool TryGetMonster(ulong monsterId, out MonsterEntityView view)
        {
            return _monsters.TryGetValue(monsterId, out view) && view != null;
        }

        public MonsterEntityView FindNearestAliveMonster(Vector3 origin, float maxRange)
        {
            MonsterEntityView best = null;
            var bestSq = maxRange * maxRange;
            foreach (var kv in _monsters)
            {
                var v = kv.Value;
                if (v == null || v.IsDead)
                    continue;
                var d = v.transform.position - origin;
                d.y = 0f;
                var d2 = d.sqrMagnitude;
                if (d2 < bestSq)
                {
                    bestSq = d2;
                    best = v;
                }
            }
            return best;
        }

        void SyncMonsters(LunaClient client)
        {
            var selectedId = client.Combat != null ? client.Combat.State.SelectedTargetId : 0UL;
            var camera = Camera.main;
            var eye = camera ? camera.transform.position : Vector3.zero;
            var entityBuffs = client.Combat?.State.EntityBuffs;
            _seenIds.Clear();

            // 一轮同步内共享地形列表，避免为每只怪物重复分配 Terrain 数组。
            var tiles = ActiveTiles();
            foreach (var kv in client.Aoi.Entities)
            {
                var ent = kv.Value;
                if (ent == null || !ent.IsMonster)
                    continue;
                var id = AoiWorld.BodyId(ent.EntityId, ent.PlayerId);
                if (id == 0)
                    id = kv.Key;
                _seenIds.Add(id);

                var seated = SeatOnGround(new Vector3(ent.X, ent.Y, ent.Z),tiles);
                if (!_monsters.TryGetValue(id, out var view) || view == null)
                {
                    view = MonsterEntityView.Spawn(ent, Catalog, seated);
                    _monsters[id] = view;
                    // 怪物进入本地视野后才准备它的反馈资源。同种预制件不按怪物数量重复排队。
                    var visual = Catalog.FindMonster(view.TemplateId);
                    if (visual != null)
                    {
                        var pool = CombatEffectPool.Current;
                        pool.Prepare(visual.HitVfxPrefab, 3);
                        pool.Prepare(visual.DeathVfxPrefab);
                    }
                }
                else
                {
                    view.ApplyState(ent, seated);
                }

                view.SetSelected(selectedId == id);

                if (camera) view.UpdateAuraLight(eye);
                var hasFrost = false;
                var hasBurn = false;
                if (entityBuffs != null && entityBuffs.TryGetValue(id, out var buffs))
                {
                    for (var i = 0; i < buffs.Count; i++)
                    {
                        uint idBuff=buffs[i].BuffId;
                        if (idBuff==1001 || idBuff==1201 || idBuff==1202 || idBuff==1203) hasFrost=true;
                        else if (idBuff==1002 || (idBuff>=1210 && idBuff<=1212)) hasBurn=true;
                    }
                }
                view.SyncBuffVisuals(hasFrost, hasBurn);
            }

            _staleIds.Clear();
            foreach (var kv in _monsters)
            {
                if (!_seenIds.Contains(kv.Key))
                    _staleIds.Add(kv.Key);
            }

            for (var i = 0; i < _staleIds.Count; i++)
            {
                var id = _staleIds[i];
                if (_monsters.TryGetValue(id, out var view) && view != null)
                    Destroy(view.gameObject);
                _monsters.Remove(id);
                if (client.Combat != null && client.Combat.State.SelectedTargetId == id)
                    client.Combat.State.SelectedTargetId = 0;
            }
        }

        readonly HashSet<ulong> _activeWarnings = new HashSet<ulong>();
        readonly List<ulong> _expiredWarnings = new List<ulong>();

        void SyncTelegraphs(LunaClient client)
        {
            if (client.Combat == null)
                return;
            var list = client.Combat.State.Telegraphs;
            var activeIds = _activeWarnings;
            activeIds.Clear();
            for (var i = 0; i < list.Count; i++)
            {
                var t = list[i];
                activeIds.Add(t.TelegraphId);
                if (!_telegraphDisks.TryGetValue(t.TelegraphId, out var disk) || disk == null)
                {
                    disk = t.SkillId == 2313
                        ? CombatVfxFactory.CreateTelegraphRing(SeatOnGround(t.Center), 4.0f, t.Radius)
                        : CombatVfxFactory.CreateTelegraphDisk(SeatOnGround(t.Center), t.Radius);
                    _telegraphDisks[t.TelegraphId] = disk;
                }

                var fill = disk.transform.Find("FillDisk");
                if (fill != null)
                {
                    var progress = Mathf.Clamp01((Time.unscaledTime - t.StartAt) /
                        Mathf.Max(0.1f, t.TriggerAt - t.StartAt));
                    var s = Mathf.Lerp(0.15f, 1.0f, progress) * t.Radius;
                    fill.localScale = new Vector3(s, 1f, s);
                }
            }

            var toRemove = _expiredWarnings;
            toRemove.Clear();
            foreach (var kv in _telegraphDisks)
            {
                if (!activeIds.Contains(kv.Key))
                    toRemove.Add(kv.Key);
            }
            for (var i = 0; i < toRemove.Count; i++)
            {
                if (_telegraphDisks.TryGetValue(toRemove[i], out var disk) && disk != null)
                    Destroy(disk);
                _telegraphDisks.Remove(toRemove[i]);
            }
        }

        void OnTelegraph(CombatTelegraphPush push)
        {
            if (push == null)
                return;
            // 一次组合预警只触发一次读条动作与音效，所有圆圈仍各自计时。
            var warnings = _hookedCombat?.State.Telegraphs;
            if (warnings != null)
                foreach (var t in warnings)
                    if (t.CasterId == push.CasterId && t.TelegraphId != push.TelegraphId &&
                        Mathf.Abs(t.StartAt-Time.unscaledTime)<.3f) return;
            if (TryGetMonster(push.CasterId, out var mview))
            {
                mview.TriggerCast(warnings?.Find(t => t.TelegraphId == push.TelegraphId));
            }
            if ((push.SkillId == 2001 || push.SkillId / 10 == 222 || (push.SkillId >= 2311 && push.SkillId <= 2316)) && Catalog.BossWarningSfx != null)
            {
                var pos = SeatOnGround(new Vector3(push.CenterX, 0f, push.CenterZ));
                AudioSource.PlayClipAtPoint(Catalog.BossWarningSfx, pos, 0.9f);
            }
        }

        void OnBuff(CombatBuffPush push)
        {
            if (push == null)
                return;
            var client = LunaClient.Instance;
            if (push.TargetType==0 && client && (push.BuffId==1006 || push.BuffId>=1204))
            {
                var world=client.GetComponent<LunaWorldBinder>();
                Transform owner=null;
                if(world && push.TargetId==client.Session.PlayerId) owner=world.LocalPawn;
                else if(world) world.TryGetRemoteTransform(push.TargetId,out owner);
                if(owner) owner.GetComponentInChildren<Luna.Gallery.LiveHero>()?.Receive(push);
            }
            if (!push.Active)
            {
                // 1099 只取消被服务端打断的施法，不能返还蓝量或提前解锁下一次输入。
                if (push.BuffId == 1099 && push.TargetType == 0 && client?.Combat != null)
                {
                    var world = client.GetComponent<LunaWorldBinder>();
                    Transform actor = null;
                    if (world && push.TargetId == client.Session.PlayerId)
                        actor = world.LocalPawn;
                    else if (world)
                        world.TryGetRemoteTransform(push.TargetId, out actor);
                    if (actor)
                    {
                        actor.GetComponentInChildren<Luna.Gallery.LiveHero>()?.Interrupt();
                        client.Combat.State.AddFloatingText(actor.position + Vector3.up * 2.2f,
                            "施法中断", new Color(1f, .54f, .27f), false, .85f);
                    }
                }
                return;
            }
            if (client?.Combat == null)
                return;
            if (push.TargetType == 1 && TryGetMonster(push.TargetId, out var mv))
            {
                if ((push.BuffId == 1114 || push.BuffId == 1208) && push.ExpireAtMs > push.ServerTimeMs)
                    mv.Stagger((push.ExpireAtMs-push.ServerTimeMs)/1000f);
                var label = push.BuffId == 1001 ? "减速 -35%" : (push.BuffId == 1002 ? "灼烧!" : CombatClient.FormatBuffName(push.BuffId));
                var col = push.BuffId == 1208 ? new Color(1f,.86f,.25f) : push.BuffId == 1001 ? new Color(0.45f, 0.92f, 1f) : new Color(1f, 0.45f, 0.15f);
                client.Combat.State.AddFloatingText(mv.HpBarWorldPosition + Vector3.up * 0.55f,
                    label, col, false, 1.3f);
            }
            else if (push.TargetType == 0 && push.TargetId == client.Session.PlayerId)
            {
                var binder = client.GetComponent<LunaWorldBinder>();
                if (binder != null && binder.TryLocalPosition(out var ppos))
                {
                    var label = push.BuffId == 1003
                        ? "圣光护盾 +35"
                        : (push.BuffId == 1004 ? "闪避 · 鹰眼" : CombatClient.FormatBuffName(push.BuffId));
                    var col = (push.BuffId == 1003 || push.BuffId == 1004)
                        ? new Color(1.0f, 0.90f, 0.25f)
                        : new Color(0.45f, 0.92f, 1f);
                    client.Combat.State.AddFloatingText(ppos + Vector3.up * 2.55f, label, col, true, 1.55f);
                }
                if (push.BuffId == 1004 && binder != null && binder.LocalPawn != null &&
                    !binder.LocalPawn.GetComponentInChildren<Luna.Gallery.LiveHero>())
                {
                    ArcherVfxPool.Instance.SpawnFollower(ArcherVfxPool.KeyVolleyStart, binder.LocalPawn,
                        new Vector3(0f, 0.1f, 0f), 1.4f, isRemote: false);
                }
            }
            else if (push.TargetType == 0 && push.TargetId != client.Session.PlayerId)
            {
                var binder = client.GetComponent<LunaWorldBinder>();
                if (push.BuffId == 1004 && binder != null && binder.TryGetRemoteTransform(push.TargetId, out var rtf) &&
                    !rtf.GetComponentInChildren<Luna.Gallery.LiveHero>())
                {
                    ArcherVfxPool.Instance.SpawnFollower(ArcherVfxPool.KeyVolleyStart, rtf,
                        new Vector3(0f, 0.1f, 0f), 1.2f, isRemote: true);
                }
            }
        }

        void OnSkillCast(CombatSkillCastPush push)
        {
            if (push == null)
                return;
            var client = LunaClient.Instance;
            var isLocalCaster = client != null && push.CasterType == 0 && push.CasterId == client.Session.PlayerId;
            var skillVis = Catalog.FindSkill(push.SkillId);
            var color = skillVis != null ? skillVis.AccentColor : new Color(1f, 0.8f, 0.25f, 1f);

            var originGround = SeatOnGround(new Vector3(push.OriginX, 0f, push.OriginZ));
            var origin = originGround + Vector3.up * 1.15f;
            var targetGround = SeatOnGround(new Vector3(push.TargetX, 0f, push.TargetZ));
            var target = targetGround + Vector3.up * 1.25f;

            // If target is a live monster, aim projectile/impact directly at its center hit anchor
            if (push.TargetEntityId != 0 && TryGetMonster(push.TargetEntityId, out var targetMonster))
                target = targetMonster.HitWorldPosition;

            if (push.CasterType == 1)
            {
                if (!TryGetMonster(push.CasterId, out var mview) || mview.IsDead)
                    return;
                origin = mview.HitWorldPosition;
                if (ValleyAttacks.Known(push.SkillId))
                {
                    // 预警已播过整套动作，多圆技能不能在每个落点反复重置骨骼动画。
                    if (push.SkillId != 2001 && (push.SkillId < 2311 || push.SkillId > 2316))
                    {
                        ValleyAttacks.Impact(push.SkillId,targetGround,_hookedCombat.State.Telegraphs,push.CasterId);
                        return;
                    }
                }
                else mview.TriggerAttack();
            }
            else if (push.CasterType == 0 && client != null)
            {
                // Player cast (local or remote multiplayer player): run HeroCombatAnimator choreography
                // so animation, sword trail, and exact-frame skill VFX stay 100% synchronized!
                var binder = client.GetComponent<LunaWorldBinder>();
                Transform casterTr = null;
                if (isLocalCaster && binder != null)
                    casterTr = binder.LocalPawn;
                else if (binder != null)
                    binder.TryGetRemoteTransform(push.CasterId, out casterTr);

                if (casterTr != null)
                {
                    var ctrl = PlayerCombatController.Instance;
                    var isQuick = isLocalCaster && ctrl != null &&
                                  (Time.unscaledTime - ctrl.LastQuickComboAt) < 0.85f;
                    var heroAnim = casterTr.GetComponent<HeroCombatAnimator>()
                                   ?? casterTr.gameObject.AddComponent<HeroCombatAnimator>();
                    heroAnim.PlaySkillChoreography(push.SkillId, isQuick, target, push.Yaw,
                        isLocalCaster, Catalog, true);
                    return;
                }

                // 战斗包不能创建实体，避免旧地图或视野外的施法生成悬空特效。
                if (!isLocalCaster)
                {
                    if (binder && binder.TryLocalPosition(out var position))
                        client.ObserveMissingCaster(push.CasterId, origin, position);
                    return;
                }
            }

            var castClip = ProceduralCombatSfx.GetCastClip(push.SkillId, false);
            if (castClip != null)
                CombatVfxFactory.PlayPitchedClip(castClip, origin, isLocalCaster ? 0.88f : 0.62f, 0.94f, 1.06f);
            else if (skillVis != null && skillVis.CastSfx != null)
                AudioSource.PlayClipAtPoint(skillVis.CastSfx, origin, 0.8f);

            switch (push.SkillId)
            {
                case 101: // Forward Sword-Wave AOE ([1]) / Quick Basic Slash ([Q])
                {
                    var ctrl = PlayerCombatController.Instance;
                    var isQuick = isLocalCaster && ctrl != null &&
                                  (Time.unscaledTime - ctrl.LastQuickComboAt) < 0.85f;
                    if (isQuick)
                    {
                        CombatVfxFactory.SpawnSlashEffect(origin, push.Yaw, true, color, skillVis?.CastVfxPrefab);
                        if (isLocalCaster)
                            CombatCameraFeedback.AddTrauma(0.12f);
                    }
                    else
                    {
                        var waveRange = skillVis != null && skillVis.Range > 4f ? skillVis.Range : 12.0f;
                        CombatVfxFactory.SpawnForwardSwordWave(originGround, push.Yaw, waveRange,
                            skillVis?.CastVfxPrefab, skillVis?.ImpactVfxPrefab, isLocalCaster);
                    }
                    break;
                }
                case 102: // Frost Nova Lance (solid 3D ice lance + 6m Glacial Spike AOE)
                {
                    var speed = skillVis != null && skillVis.ProjectileSpeed > 1f ? skillVis.ProjectileSpeed : 30f;
                    var radius = skillVis != null && skillVis.Radius > 2.5f ? skillVis.Radius : 6.0f;
                    CombatVfxFactory.SpawnFrostbolt(origin, target, speed, radius,
                        skillVis?.ProjectilePrefab, skillVis?.ImpactVfxPrefab);
                    if (isLocalCaster)
                        CombatCameraFeedback.AddTrauma(0.22f);
                    break;
                }
                case 103: // Tempest Whirlwind (6.5m 3D blade-cyclone tornado)
                {
                    Transform follow = null;
                    if (isLocalCaster)
                    {
                        var pawn = FindObjectOfType<Unity.FPS.Gameplay.PlayerCharacterController>();
                        if (pawn != null)
                            follow = pawn.transform;
                    }
                    var radius = skillVis != null && skillVis.Radius > 1.0f ? skillVis.Radius : 6.5f;
                    CombatVfxFactory.SpawnWhirlwind(follow, originGround, radius,
                        skillVis?.CastVfxPrefab, skillVis?.ImpactVfxPrefab);
                    if (isLocalCaster)
                        CombatCameraFeedback.AddTrauma(0.55f);
                    break;
                }
                case 104: // Starfall Meteor (explosive ranged cataclysm AOE)
                {
                    var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 6.0f;
                    CombatVfxFactory.SpawnStarfallCataclysm(
                        originGround, targetGround, radius, isLocalCaster,
                        skillVis?.CastVfxPrefab,
                        skillVis?.ProjectilePrefab,
                        skillVis?.ImpactVfxPrefab,
                        skillVis?.HitVfxPrefab,
                        skillVis?.QuickCastVfxPrefab,
                        skillVis?.QuickHitVfxPrefab,
                        skillVis?.HitSfx);
                    break;
                }
                case 105: // Thunder Nova (8.5m 360-degree high-voltage lightning ring)
                {
                    var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 8.5f;
                    CombatVfxFactory.SpawnThunderNova(
                        originGround, radius, isLocalCaster,
                        skillVis?.CastVfxPrefab,
                        skillVis?.ImpactVfxPrefab,
                        skillVis?.ProjectilePrefab);
                    break;
                }
                case 106: // Soul Eruption (eerie ghosts + crimson blood burst AOE)
                {
                    var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 6.5f;
                    CombatVfxFactory.SpawnSoulEruption(
                        originGround, targetGround, radius, isLocalCaster,
                        skillVis?.CastVfxPrefab,
                        skillVis?.ImpactVfxPrefab,
                        skillVis?.ProjectilePrefab,
                        skillVis?.HitVfxPrefab,
                        skillVis?.QuickCastVfxPrefab);
                    break;
                }
                case 107: // Radiant Judgment (golden starburst ring + falling stars + Holy Shield)
                {
                    var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 7.5f;
                    CombatVfxFactory.SpawnRadiantJudgment(
                        null, targetGround, radius, isLocalCaster,
                        skillVis?.CastVfxPrefab,
                        skillVis?.ImpactVfxPrefab,
                        skillVis?.ProjectilePrefab,
                        skillVis?.QuickCastVfxPrefab);
                    break;
                }
                case 2311: // 熔岩重拳 (CONE 110° 5.5m)
                {
                    var lava = new Color(1f, 0.36f, 0.08f, 1f);
                    CombatVfxFactory.SpawnSlashEffect(origin, push.Yaw, false, lava, skillVis?.CastVfxPrefab);
                    var dir = Quaternion.Euler(0f, push.Yaw, 0f) * Vector3.forward;
                    var slamPos = SeatOnGround(originGround + dir * 3.0f);
                    CombatVfxFactory.SpawnShockwaveRing(slamPos + Vector3.up * 0.14f, 0.35f, 5.5f, 0.35f, lava);
                    CombatVfxFactory.SpawnHitImpact(slamPos + Vector3.up * 0.6f, lava, true, null);
                    CombatCameraFeedback.AddTrauma(0.32f);
                    break;
                }
                case 2312: // 熔岩冲锋 (RECT 位移冲撞)
                {
                    var blaze = new Color(1f, 0.45f, 0.10f, 1f);
                    CombatVfxFactory.SpawnBossFlameShock(originGround, 3.2f, skillVis?.ImpactVfxPrefab);
                    CombatVfxFactory.SpawnShockwaveRing(originGround + Vector3.up * 0.18f, 0.4f, 4.2f, 0.32f, blaze);
                    CombatCameraFeedback.AddTrauma(0.38f);
                    break;
                }
                case 2313: // 环形震波 (RING 4-10m 空心火环爆发)
                {
                    var magma = new Color(1f, 0.24f, 0.06f, 1f);
                    var gold = new Color(1f, 0.72f, 0.16f, 1f);
                    CombatVfxFactory.SpawnShockwaveRing(targetGround + Vector3.up * 0.16f, 4.0f, 10.2f, 0.48f, magma);
                    CombatVfxFactory.SpawnShockwaveRing(targetGround + Vector3.up * 0.38f, 4.2f, 9.8f, 0.55f, gold);
                    for (int k = 0; k < 6; k++)
                    {
                        float ang = k * Mathf.PI * 2f / 6f;
                        var p = SeatOnGround(targetGround + new Vector3(Mathf.Cos(ang) * 7.0f, 0f, Mathf.Sin(ang) * 7.0f));
                        CombatVfxFactory.SpawnBossFlameShock(p, 2.2f, skillVis?.ImpactVfxPrefab);
                    }
                    CombatCameraFeedback.AddTrauma(0.58f);
                    break;
                }
                case 2314: // 日轮坠石 (CIRCLE 3.5m 陨石爆裂)
                {
                    var molten = new Color(1f, 0.38f, 0.08f, 1f);
                    CombatVfxFactory.SpawnBossFlameShock(targetGround, 3.8f, skillVis?.ImpactVfxPrefab);
                    CombatVfxFactory.SpawnShockwaveRing(targetGround + Vector3.up * 0.15f, 0.3f, 4.4f, 0.38f, molten);
                    CombatVfxFactory.SpawnHitImpact(targetGround + Vector3.up * 0.8f, molten, true, null);
                    CombatCameraFeedback.AddTrauma(0.48f);
                    break;
                }
                case 2315: // 熔核裂阵 (fork)
                case 2316: // 日轮陨爆 (crown)
                {
                    var crimson = new Color(1f, 0.22f, 0.12f, 1f);
                    CombatVfxFactory.SpawnBossFlameShock(targetGround, 3.0f, skillVis?.ImpactVfxPrefab);
                    CombatVfxFactory.SpawnShockwaveRing(targetGround + Vector3.up * 0.15f, 0.3f, 3.4f, 0.34f, crimson);
                    CombatCameraFeedback.AddTrauma(0.40f);
                    break;
                }
                case 2001: // Boss FlameShock detonation
                {
                    var radius = skillVis != null && skillVis.Radius > 0.5f ? skillVis.Radius : 4.5f;
                    if (push.CasterType == 1 && TryGetMonster(push.CasterId, out var guardian))
                        guardian.VaultBurst(targetGround,radius);
                    CombatVfxFactory.SpawnBossFlameShock(targetGround, radius, skillVis?.ImpactVfxPrefab);
                    CombatCameraFeedback.AddTrauma(0.55f);
                    break;
                }
                case 2101: // Monster melee lunge slash
                {
                    CombatVfxFactory.SpawnMonsterMeleeSlash(origin, push.Yaw);
                    break;
                }
                case 2102: // Shadow Mage ranged bolt
                {
                    var speed = skillVis != null && skillVis.ProjectileSpeed > 1f ? skillVis.ProjectileSpeed : 20f;
                    CombatVfxFactory.SpawnShadowBolt(origin, target, speed);
                    break;
                }
                default:
                {
                    CombatVfxFactory.SpawnSlashEffect(origin, push.Yaw, false, color, skillVis?.CastVfxPrefab);
                    break;
                }
            }
        }

        float _contactAt = -1f;
        uint _contactSkill;
        int _contactRank;

        // 每个目标仍独立结算表现，同一技能短时间命中多个目标时只突出最强的一声。
        bool PlayContact(uint skill, int rank)
        {
            var now = Time.unscaledTime;
            if (skill == _contactSkill && now-_contactAt < .065f && rank <= _contactRank) return false;
            _contactSkill = skill;
            _contactAt = now;
            _contactRank = rank;
            return true;
        }

        void OnDamage(CombatDamagePush push)
        {
            if (push == null)
                return;
            var client = LunaClient.Instance;
            if (client?.Combat == null)
                return;

            var attackerPos = ResolveEntityWorldPos(client, push.AttackerType, push.AttackerId);
            Vector3 popupPos = Vector3.zero;
            var hasPos = false;
            var isLocalAttacker = push.AttackerType == 0 && push.AttackerId == client.Session.PlayerId;
            if (isLocalAttacker && push.TargetType == 1 && push.Damage > 0)
                PlayerCombatController.Instance?.ConfirmContact(push.SkillId);

            if (push.TargetType == 1 && TryGetMonster(push.TargetId, out var mview))
            {
                var skVis = Catalog.FindSkill(push.SkillId);
                var ctrl = PlayerCombatController.Instance;
                var isQuick = push.SkillId == 101 && isLocalAttacker && ctrl != null &&
                              (Time.unscaledTime - ctrl.LastQuickComboAt) < 0.85f;
                var isHeavySkill = push.SkillId != 101 || !isQuick;

                mview.TriggerHitFlash(attackerPos, push.IsCrit || push.TargetKilled, isHeavySkill);
                if (push.TargetKilled)
                    mview.TriggerDeath();
                popupPos = mview.HpBarWorldPosition + Vector3.up * 0.45f;
                hasPos = true;

                var hitPrefab = isQuick && skVis?.QuickHitVfxPrefab != null
                    ? skVis.QuickHitVfxPrefab
                    : skVis?.HitVfxPrefab;

                if (push.SkillId==403 && push.AttackerType==0)
                {
                    var binder=client.GetComponent<LunaWorldBinder>();
                    Transform owner=null;
                    if(binder && isLocalAttacker) owner=binder.LocalPawn;
                    else if(binder) binder.TryGetRemoteTransform(push.AttackerId,out owner);
                    if(owner) owner.GetComponentInChildren<Luna.Gallery.LiveHero>()?.TraceBolt(mview.HitWorldPosition);
                }
                var hitColor = push.SkillId switch
                {
                    401 or 403 or 406 => new Color(.23f,.64f,1),
                    402 => new Color(.83f,.24f,1),
                    1210 or 1211 or 1212 => new Color(1,.32f,.04f),
                    101 or 113 or 116 => new Color(1,.79f,.35f),
                    112 or 103 => new Color(.28f,1,.67f),
                    _ => skVis != null ? skVis.AccentColor : Color.white
                };
                // Always spawn crisp directional hit sparks + ring (and tamed CFXR hit prefab) for unmistakable impact!
                CombatVfxFactory.SpawnHitImpact(mview.HitWorldPosition, hitColor,
                    push.IsCrit || push.TargetKilled, hitPrefab);

                var periodicFire = push.SkillId>=1210 && push.SkillId<=1212;
                var localContact = isLocalAttacker && push.Damage > 0 && !periodicFire;
                var hitClip = localContact && !push.TargetKilled
                    ? ProceduralCombatSfx.HeroContact(isHeavySkill,push.SkillId == 102 || push.SkillId == 305,
                        push.SkillId >= 301 && push.SkillId <= 307,push.IsCrit)
                    : ProceduralCombatSfx.GetHitClip(push.IsCrit, push.TargetKilled)
                              ?? skVis?.HitSfx;
                var admitted = !localContact || PlayContact(push.SkillId,push.TargetKilled ? 3 : push.IsCrit ? 2 : 1);
                if (localContact && admitted)
                {
                    var pawn = client.GetComponent<LunaWorldBinder>()?.LocalPawn;
                    if (pawn && pawn.GetComponentInChildren<Luna.Gallery.LiveHero>()?.Contact(
                        push.SkillId,push.IsCrit,push.TargetKilled)==true)
                        hitClip = null;
                }
                if (hitClip != null && admitted && (!periodicFire || push.TargetKilled))
                {
                    CombatVfxFactory.PlayPitchedClip(hitClip, mview.HitWorldPosition,
                        localContact ? (push.TargetKilled ? .78f : push.IsCrit ? .74f : .62f) :
                            push.TargetKilled ? 0.98f : (push.IsCrit ? 0.90f : 0.72f),
                        push.IsCrit ? 0.88f : 0.93f,
                        push.IsCrit ? 1.04f : 1.12f);
                }

                if (localContact && admitted)
                {
                    var hitDir = attackerPos.sqrMagnitude > 0.01f
                        ? (mview.transform.position - attackerPos)
                        : Vector3.zero;
                    hitDir.y = 0f;
                    var trauma = push.TargetKilled ? 0.58f : (push.IsCrit ? 0.44f : (isHeavySkill ? 0.28f : 0.18f));
                    var fovKick = push.TargetKilled ? -3.0f : (push.IsCrit ? -2.0f : (isHeavySkill ? -1.1f : -0.6f));
                    var hitStop = push.TargetKilled ? 0.065f : (push.IsCrit ? 0.046f : (isHeavySkill ? 0.024f : 0.016f));
                    // 剑士的命中停顿仅作用于挥刀轨道。雷链和持续火伤也不能拖慢整场游戏。
                    if (push.SkillId<200 || push.SkillId>=400) hitStop=0;
                    CombatCameraFeedback.AddImpactFeedback(hitDir, trauma, fovKick, hitStop);
                }
            }
            else if (push.TargetType == 0 && push.TargetId == client.Session.PlayerId)
            {
                PlayerHurtFlashUntil = Time.unscaledTime + 0.36f;
                var hurtDir = attackerPos.sqrMagnitude > 0.01f
                    ? (ResolveEntityWorldPos(client, 0, push.TargetId) - attackerPos)
                    : Vector3.zero;
                CombatCameraFeedback.AddImpactFeedback(hurtDir, 0.34f, 1.2f, 0f);
                var binder = client.GetComponent<LunaWorldBinder>();
                if (binder != null && binder.LocalPawn != null)
                {
                    var heroAnim = binder.LocalPawn.GetComponent<HeroCombatAnimator>();
                    if (heroAnim != null)
                        heroAnim.PlayHitReaction(push.IsCrit);
                }
                if (binder != null && binder.TryLocalPosition(out var ppos))
                {
                    popupPos = ppos + Vector3.up * 3.6f;
                    hasPos = true;
                    if (Catalog.PlayerHurtSfx != null)
                        CombatVfxFactory.PlayPitchedClip(Catalog.PlayerHurtSfx, ppos, 0.8f, 0.92f, 1.06f);
                }
            }
            else if (push.TargetType == 0 && push.TargetId != client.Session.PlayerId)
            {
                var binder = client.GetComponent<LunaWorldBinder>();
                if (binder != null && binder.TryGetRemoteTransform(push.TargetId, out var rtf))
                {
                    var heroAnim = rtf.GetComponent<HeroCombatAnimator>();
                    var archer = rtf.GetComponent<ArcherPresentation>();
                    if (heroAnim != null)
                        heroAnim.PlayHitReaction(push.IsCrit);
                    else if (archer != null)
                        archer.Hit(push.IsCrit);

                    if (push.TargetKilled || push.TargetHp <= 0)
                    {
                        if (heroAnim != null)
                            heroAnim.SyncDeadState(true);
                        if (archer != null)
                            archer.SetDead(true);
                    }
                    popupPos = rtf.position + Vector3.up * 3.6f;
                    hasPos = true;
                }
            }

            if (!hasPos)
                return;

            var jitter = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0f, 0.35f),
                Random.Range(-0.5f, 0.5f));
            var isPlayerHurt = push.TargetType == 0;
            var text = push.TargetKilled && !isPlayerHurt
                ? (push.IsCrit ? $"暴击击杀 -{push.Damage}!" : $"击杀 -{push.Damage}!")
                : (push.IsCrit ? $"暴击 -{push.Damage}!" : $"-{push.Damage}");
            var color = isPlayerHurt
                ? new Color(1f, 0.24f, 0.24f)
                : (push.TargetKilled
                    ? new Color(1f, 0.58f, 0.12f)
                    : (push.IsCrit ? new Color(1f, 0.90f, 0.16f) : Color.white));
            client.Combat.State.AddFloatingText(popupPos + jitter, text, color,
                push.IsCrit || (push.TargetKilled && !isPlayerHurt), 1.35f);

            if (push.ShieldAbsorbed > 0)
            {
                client.Combat.State.AddFloatingText(popupPos + Vector3.up * 0.35f,
                    $"护盾 {push.ShieldAbsorbed}", new Color(0.35f, 0.85f, 1f), false, 1.0f);
            }
        }

        void OnLoot(CombatLootPush push)
        {
            var client = LunaClient.Instance;
            if (client?.Combat == null || push == null || push.Items == null || push.Items.Count == 0)
                return;

            var binder = client.GetComponent<LunaWorldBinder>();
            var pos = Vector3.zero;
            if (binder != null && binder.TryLocalPosition(out var ppos))
                pos = ppos + Vector3.up * 3.8f;
            else if (TryGetMonster(push.MonsterId, out var mv))
                pos = mv.transform.position + Vector3.up * 2.4f;

            for (var i = 0; i < push.Items.Count; i++)
            {
                var it = push.Items[i];
                client.Combat.State.AddFloatingText(pos + Vector3.up * (0.4f * i),
                    $"+{it.Count} {CombatClient.FormatItemName(it.ItemId)}",
                    new Color(0.45f, 1f, 0.45f), false, 1.9f);
            }
            if (Catalog.LootSfx != null)
                AudioSource.PlayClipAtPoint(Catalog.LootSfx, pos, 0.8f);
        }

        Vector3 ResolveEntityWorldPos(LunaClient client, uint entityType, ulong entityId)
        {
            if (entityType == 1 && TryGetMonster(entityId, out var mv))
                return mv.transform.position;
            if (entityType == 0 && client != null)
            {
                if (entityId == client.Session.PlayerId)
                {
                    var binder = client.GetComponent<LunaWorldBinder>();
                    if (binder != null && binder.TryLocalPosition(out var ppos))
                        return ppos;
                }
                if (client.Aoi.Entities.TryGetValue(entityId, out var ent) && ent != null)
                    return new Vector3(ent.X, ent.Y, ent.Z);
            }
            return Vector3.zero;
        }

        // 仅在主线程同步采样时借用列表。每次重新获取地形，避免切图沿用旧地块。
        static readonly List<Terrain> terrainBuffer = new List<Terrain>(16);

        static List<Terrain> ActiveTiles()
        {
            Terrain.GetActiveTerrains(terrainBuffer);
            return terrainBuffer;
        }

        static Vector3 SeatOnGround(Vector3 pos) => SeatOnGround(pos,ActiveTiles());

        static Vector3 SeatOnGround(Vector3 pos, List<Terrain> terrains)
        {
            if (terrains != null && terrains.Count > 0)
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
                    if (pos.x < origin.x || pos.z < origin.z ||
                        pos.x > origin.x + size.x || pos.z > origin.z + size.z)
                        continue;
                    var y = terrain.SampleHeight(new Vector3(pos.x, 0f, pos.z)) + origin.y;
                    if (!found || y > best)
                    {
                        best = y;
                        found = true;
                    }
                }
                if (found)
                    return new Vector3(pos.x, best, pos.z);
            }

            var rayStart = new Vector3(pos.x, pos.y + 120f, pos.z);
            if (Physics.Raycast(rayStart, Vector3.down, out var hit, 400f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return new Vector3(pos.x, hit.point.y, pos.z);
            }
            return pos;
        }

        void ClearAllViews()
        {
            foreach (var kv in _monsters)
            {
                if (kv.Value != null)
                    Destroy(kv.Value.gameObject);
            }
            _monsters.Clear();

            foreach (var kv in _telegraphDisks)
            {
                if (kv.Value != null)
                    Destroy(kv.Value);
            }
            _telegraphDisks.Clear();
        }
    }
}
