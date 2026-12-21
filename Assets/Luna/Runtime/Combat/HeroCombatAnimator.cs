using System;
using System.Collections;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// Synchronizes player character animations (RPG Tiny Hero Duo Sword & Shield Animator),
    /// dynamic blade TrailRenderer, facing turn, and exact-frame skill VFX triggering
    /// for both local and remote players.
    /// </summary>
    public sealed class HeroCombatAnimator : MonoBehaviour
    {
        static readonly int QuickSlash1Id = Animator.StringToHash("QuickSlash1");
        static readonly int QuickSlash2Id = Animator.StringToHash("QuickSlash2");
        static readonly int HeavySlashId = Animator.StringToHash("HeavySlash");
        static readonly int FrostCastId = Animator.StringToHash("FrostCast");
        static readonly int WhirlwindId = Animator.StringToHash("Whirlwind");
        static readonly int HitId = Animator.StringToHash("Hit");
        static readonly int DeadId = Animator.StringToHash("Dead");
        static readonly int Attack1FallbackId = Animator.StringToHash("Attack1");
        static readonly int Attack2FallbackId = Animator.StringToHash("Attack2");
        static readonly int Attack3FallbackId = Animator.StringToHash("Attack3");

        HeroStrikeAccent _accent;
        Animator _animator;
        Transform _weaponSocket;
        Transform _bladeTip;
        TrailRenderer _swordTrail;
        Light _bladeLight;

        int _comboIndex;
        bool _lastDead;
        float _trailOffAt;
        float _lastPlayedSkillAt = -10f;
        uint _lastPlayedSkillId;

        float HeroScaleFactor => Mathf.Max(1f, transform.localScale.y / 1.25f);

        public Vector3 CastOriginWorld
        {
            get
            {
                if (_bladeTip != null)
                    return _bladeTip.position;
                if (_weaponSocket != null)
                    return _weaponSocket.position + Vector3.up * (0.2f * HeroScaleFactor);
                return transform.position + Vector3.up * (1.15f * HeroScaleFactor) + transform.forward * (0.45f * HeroScaleFactor);
            }
        }

        void Awake()
        {
            EnsureBindings();
        }

        void EnsureBindings()
        {
            if (TryGetComponent<ArcherPresentation>(out _))
                return;
            if (_animator == null)
                _animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);

            if (_weaponSocket == null)
            {
                _weaponSocket = FindChildByNames(transform, "weapon_r", "OHS03PBR", "OHS06PBR", "OHS03Polyart", "OHS06Polyart", "hand_r", "B_R_Hand");
            }

            if (_swordTrail == null && _weaponSocket != null)
            {
                var tip = _weaponSocket.Find("LunaSwordBladeTip");
                if (tip == null)
                {
                    var go = new GameObject("LunaSwordBladeTip");
                    go.transform.SetParent(_weaponSocket, false);
                    // Offset along blade so the trail arcs cleanly from the sword tip
                    go.transform.localPosition = new Vector3(0f, 0.05f, 0.72f);
                    tip = go.transform;
                }
                _bladeTip = tip;

                _swordTrail = tip.GetComponent<TrailRenderer>();
                if (_swordTrail == null)
                    _swordTrail = tip.gameObject.AddComponent<TrailRenderer>();

                _swordTrail.time = .16f;
                _swordTrail.widthCurve = new AnimationCurve(
                    new Keyframe(0,.92f),new Keyframe(.24f,1),new Keyframe(1,0));
                _swordTrail.widthMultiplier = .28f * HeroScaleFactor;
                _swordTrail.minVertexDistance = 0.05f;
                _swordTrail.emitting = false;
                _swordTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _swordTrail.receiveShadows = false;
                _swordTrail.material = CreateTrailMaterial(new Color(0.6f, 0.92f, 1f, 0.85f));

                _bladeLight = tip.GetComponent<Light>();
                if (_bladeLight == null)
                    _bladeLight = tip.gameObject.AddComponent<Light>();
                _bladeLight.type = LightType.Point;
                _bladeLight.range = 4.5f;
                _bladeLight.intensity = 0f;
            }
        }

        void Update()
        {
            if (_swordTrail != null && _swordTrail.emitting && Time.unscaledTime >= _trailOffAt)
            {
                _swordTrail.emitting = false;
            }
            if (_bladeLight != null && _bladeLight.intensity > 0.01f && Time.unscaledTime >= _trailOffAt)
            {
                _bladeLight.intensity = Mathf.MoveTowards(_bladeLight.intensity, 0f, Time.deltaTime * 18f);
            }
        }

        /// <summary>
        /// Triggers the matching sword/cast animation immediately so local input feels instant,
        /// and schedules the blade trail & 3D skill VFX on the exact swing/release frame.
        /// </summary>
        public void PlaySkillChoreography(uint skillId, bool isQuickCombo, Vector3 targetWorldPos,
            float castYawDeg, bool isLocal, CombatVisualCatalog catalog, bool fromServerPush)
        {
            EnsureBindings();

            // Deduplicate: if local input already started this exact skill's choreography < 550ms ago,
            // don't double-play the animation or double-spawn VFX when the server echo returns.
            if (fromServerPush && isLocal &&
                skillId == _lastPlayedSkillId && (Time.unscaledTime - _lastPlayedSkillAt) < 0.55f)
            {
                return;
            }

            _lastPlayedSkillId = skillId;
            _lastPlayedSkillAt = Time.unscaledTime;

            // Face cast direction immediately so slash/cast aligns with the target
            if (!float.IsNaN(castYawDeg))
                transform.rotation = Quaternion.Euler(0f, castYawDeg, 0f);

            var live = GetComponentInChildren<Luna.Gallery.LiveHero>();
            if (live)
            {
                live.Cast(skillId,targetWorldPos);
                return;
            }

            // 弓箭手表现完全由 ArcherPresentation + ArcherVfxPool 接管，
            // 对所有技能立即返回，彻底根除 102~107 剑士特效叠加泄漏的问题。
            if (TryGetComponent<ArcherPresentation>(out var archer))
            {
                var slot = Luna.Player.HeroCatalog.FindSkillSlot(skillId);
                var range = slot != null && slot.Range > 0f
                    ? slot.Range
                    : (catalog != null ? catalog.FindSkill(skillId)?.Range ?? 22f : 22f);
                archer.Cast(skillId, range, targetWorldPos, isQuickCombo);
                if (isLocal) Accent(skillId,isQuickCombo,true,castYawDeg);
                return;
            }
            else
                TriggerSkillAnimation(skillId, isQuickCombo);

            if (isLocal) Accent(skillId,isQuickCombo,false,castYawDeg);
            // Never cancel a previous skill's VFX coroutine when casting another skill!
            StartCoroutine(RunFrameSyncedVfx(skillId, isQuickCombo,
                targetWorldPos, castYawDeg, isLocal, catalog));
        }

        void Accent(uint skill, bool quick, bool archer, float yaw)
        {
            if (!_accent) _accent = GetComponent<HeroStrikeAccent>() ?? gameObject.AddComponent<HeroStrikeAccent>();
            _accent.Play(skill,quick,archer,_comboIndex,yaw);
        }

        public void PlayHitReaction(bool critical = false)
        {
            GetComponentInChildren<Luna.Gallery.LiveHero>()?.Hit();
            EnsureBindings();
            if (TryGetComponent<ArcherPresentation>(out var archer))
                archer.Hit(critical);
            else
                TrySetTrigger(HitId);
        }

        public void SyncStunnedState(bool isStunned)
        {
            if (isStunned && _accent) _accent.Cancel();
            if (TryGetComponent<ArcherPresentation>(out var archer))
                archer.SetStunned(isStunned);
        }

        public void SyncDeadState(bool isDead)
        {
            if (isDead == _lastDead)
                return;
            _lastDead = isDead;
            GetComponentInChildren<Luna.Gallery.LiveHero>()?.Dead(isDead);
            if (isDead && _accent) _accent.Cancel();
            if (TryGetComponent<ArcherPresentation>(out var archer))
            {
                archer.SetDead(isDead);
                return;
            }
            EnsureBindings();
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                if (HasParam(DeadId, AnimatorControllerParameterType.Bool))
                    _animator.SetBool(DeadId, isDead);
            }
            if (isDead && _swordTrail != null)
                _swordTrail.emitting = false;
        }

        void TriggerSkillAnimation(uint skillId, bool isQuickCombo)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null)
                return;

            string stateName;
            int trigHash;
            switch (skillId)
            {
                case 101:
                    if (isQuickCombo)
                    {
                        var odd = (_comboIndex++ % 2 == 0);
                        stateName = odd ? "QuickSlash1" : "QuickSlash2";
                        trigHash = odd ? QuickSlash1Id : QuickSlash2Id;
                    }
                    else
                    {
                        stateName = "HeavySlash";
                        trigHash = HeavySlashId;
                    }
                    break;
                case 102:
                case 104:
                case 106:
                case 107:
                    stateName = "FrostCast";
                    trigHash = FrostCastId;
                    break;
                case 103:
                case 105:
                    stateName = "Whirlwind";
                    trigHash = WhirlwindId;
                    break;
                default:
                    stateName = "HeavySlash";
                    trigHash = HeavySlashId;
                    break;
            }

            // CrossFadeInFixedTime guarantees immediate, unmistakable animation playback even on rapid casts
            var stateHash = Animator.StringToHash(stateName);
            if (_animator.HasState(0, stateHash))
            {
                var blend = trigHash == FrostCastId ? .085f : trigHash == HeavySlashId ? .055f : .035f;
                _animator.CrossFadeInFixedTime(stateHash, blend, 0, 0f);
                return;
            }

            if (!TrySetTrigger(trigHash))
            {
                var fb = skillId == 102 ? Attack2FallbackId : (skillId == 103 ? Attack3FallbackId : Attack1FallbackId);
                TrySetTrigger(fb);
            }
        }

        IEnumerator RunFrameSyncedVfx(uint skillId, bool isQuickCombo, Vector3 targetWorldPos,
            float castYawDeg, bool isLocal, CombatVisualCatalog catalog)
        {
            var skillVis = catalog != null ? catalog.FindSkill(skillId) : null;
            var accent = skillVis != null ? skillVis.AccentColor : new Color(1f, 0.8f, 0.25f, 1f);

            if (skillId == 101 && isQuickCombo)
            {
                // Q Quick Combo: fast windup -> crisp silver CFXR sword trail at 0.08s
                ActivateSwordTrail(new Color(0.65f, 0.95f, 1f, 0.9f), new Color(0.2f, 0.7f, 1f, 0f), 0.30f, 1.8f);
                yield return new WaitForSeconds(0.08f);
                var origin = transform.position + Vector3.up * (1.15f * HeroScaleFactor);
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(101, true), origin,
                    isLocal ? 0.85f : 0.48f, 0.94f, 1.10f);

                if (skillVis != null && skillVis.QuickCastVfxPrefab != null)
                {
                    var tilt = (_comboIndex % 2 == 0) ? 18f : -18f;
                    CombatVfxFactory.InstantiateTamedVfx(skillVis.QuickCastVfxPrefab, origin,
                        Quaternion.Euler(0f, castYawDeg, tilt), 1.45f * HeroScaleFactor, 1.8f);
                }
                else
                {
                    CombatVfxFactory.SpawnSlashEffect(origin, castYawDeg, true, accent, skillVis?.CastVfxPrefab);
                }

                if (isLocal)
                    CombatCameraFeedback.AddImpactFeedback(Quaternion.Euler(0f, castYawDeg, 0f) * Vector3.forward, 0.16f, -0.5f, 0f);
            }
            else if (skillId == 101)
            {
                // [1] Forward Sword-Wave AOE: weighty forward cleave -> unleashes a huge blazing 12m crescent wave rushing forward!
                ActivateSwordTrail(new Color(1f, 0.82f, 0.22f, 0.92f), new Color(1f, 0.18f, 0.04f, 0f), 0.48f, 2.2f);
                yield return new WaitForSeconds(0.14f);
                var origin = transform.position + Vector3.up * (1.15f * HeroScaleFactor);
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(101, false), origin,
                    isLocal ? .69f : 0.52f, 0.94f, 1.06f);

                var waveRange = skillVis != null && skillVis.Range > 4f ? skillVis.Range : 12.0f;
                CombatVfxFactory.SpawnForwardSwordWave(
                    transform.position,
                    castYawDeg,
                    waveRange,
                    skillVis?.CastVfxPrefab,
                    skillVis?.ImpactVfxPrefab,
                    isLocal);
            }
            else if (skillId == 102)
            {
                // [2] Frost Nova Lance: glowing CFXR Runic Magic Aura -> giant 3D sapphire crystal lance + 6m Glacial Spike Nova!
                ActivateSwordTrail(new Color(0.7f, 0.96f, 1f, 0.92f), new Color(0.08f, 0.42f, 1f, 0f), 0.45f, 2.2f);
                if (skillVis != null && skillVis.CastVfxPrefab != null &&
                    skillVis.CastVfxPrefab.name.Contains("CFXR"))
                {
                    CombatVfxFactory.InstantiateTamedVfx(skillVis.CastVfxPrefab,
                        transform.position + Vector3.up * 0.12f, Quaternion.identity, 1.85f, 1.5f);
                }
                yield return new WaitForSeconds(0.10f);
                var origin = CastOriginWorld;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(102, false), origin,
                    isLocal ? .69f : 0.52f, 0.95f, 1.08f);
                var speed = skillVis != null && skillVis.ProjectileSpeed > 1f ? skillVis.ProjectileSpeed : 30f;
                var radius = skillVis != null && skillVis.Radius > 2.5f ? skillVis.Radius : 6.0f;
                CombatVfxFactory.SpawnFrostbolt(origin, targetWorldPos, speed, radius,
                    skillVis?.ProjectilePrefab, skillVis?.ImpactVfxPrefab);
                if (isLocal)
                    CombatCameraFeedback.AddImpactFeedback(Quaternion.Euler(0f, castYawDeg, 0f) * Vector3.forward, 0.24f, -0.9f, 0f);
            }
            else if (skillId == 103)
            {
                // [3] Tempest Whirlwind: hero spins 2 full turns -> COLOSSAL 6.5m 3D volumetric blade-cyclone tornado!
                ActivateSwordTrail(new Color(0.42f, 0.92f, 1f, 0.92f), new Color(0.06f, 0.35f, 1f, 0f), 1.05f, 2.4f);
                var origin = transform.position;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(103, false),
                    origin + Vector3.up * (1.1f * HeroScaleFactor), isLocal ? .69f : 0.52f, 0.95f, 1.05f);

                var radius = skillVis != null && skillVis.Radius > 1.0f ? skillVis.Radius : 6.5f;
                CombatVfxFactory.SpawnWhirlwind(transform, origin, radius,
                    skillVis?.CastVfxPrefab, skillVis?.ImpactVfxPrefab);

                if (isLocal)
                    CombatCameraFeedback.AddImpactFeedback(Vector3.zero, 0.45f, 1.2f, 0f);

                // Second CFXR spiral surge mid-spin (compact 2.1x scale so it never obscures the screen)
                if (skillVis != null && skillVis.CastVfxPrefab != null)
                {
                    yield return new WaitForSeconds(0.36f);
                    var fx2 = CombatVfxFactory.InstantiateTamedVfx(skillVis.CastVfxPrefab,
                        transform.position + Vector3.up * (1.0f * HeroScaleFactor), Quaternion.Euler(0f, 180f, 8f), 2.0f, 1.8f, transform);
                    if (fx2 != null)
                        fx2.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                    if (isLocal)
                        CombatCameraFeedback.AddTrauma(0.22f);
                }
            }
            else if (skillId == 104)
            {
                // [4] / [R] Starfall Meteor: spawn IMMEDIATELY on cast frame (zero cancellable delay!)
                ActivateSwordTrail(new Color(1.0f, 0.86f, 0.25f, 1f), new Color(1.0f, 0.22f, 0.05f, 0f), 0.72f, 2.4f);
                var origin = transform.position;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(104, false),
                    origin + Vector3.up * (1.2f * HeroScaleFactor), isLocal ? .69f : 0.48f, 0.95f, 1.05f);

                var targetGround = targetWorldPos;
                targetGround.y = CombatVfxFactory.SampleGroundHeight(targetWorldPos, origin.y);

                if (isLocal)
                    CombatCameraFeedback.AddTrauma(0.24f);

                var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 6.5f;
                CombatVfxFactory.SpawnStarfallCataclysm(
                    transform.position,
                    targetGround,
                    radius,
                    isLocal,
                    skillVis?.CastVfxPrefab,
                    skillVis?.ProjectilePrefab,
                    skillVis?.ImpactVfxPrefab,
                    skillVis?.HitVfxPrefab,
                    skillVis?.QuickCastVfxPrefab,
                    skillVis?.QuickHitVfxPrefab,
                    ProceduralCombatSfx.GetImpactClip(104));
                yield break;
            }
            else if (skillId == 105)
            {
                // [5/E] Thunder Nova: 8.5m 360-degree high-voltage cobalt lightning ring & jagged bolts!
                ActivateSwordTrail(new Color(0.45f, 0.88f, 1.0f, 1f), new Color(0.08f, 0.32f, 1.0f, 0f), 0.65f, 2.4f);
                var origin = transform.position;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(105, false),
                    origin + Vector3.up * (1.1f * HeroScaleFactor), isLocal ? .69f : 0.55f, 0.94f, 1.06f);

                var ground = origin;
                ground.y = CombatVfxFactory.SampleGroundHeight(origin, origin.y);
                var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 8.5f;
                CombatVfxFactory.SpawnThunderNova(
                    ground,
                    radius,
                    isLocal,
                    skillVis?.CastVfxPrefab,
                    skillVis?.ImpactVfxPrefab,
                    skillVis?.ProjectilePrefab);
                yield break;
            }
            else if (skillId == 106)
            {
                // [6/F] Soul Eruption: eerie spirits erupt from a dark rift with crimson blood bursts!
                ActivateSwordTrail(new Color(0.88f, 0.32f, 1.0f, 1f), new Color(0.85f, 0.08f, 0.16f, 0f), 0.68f, 2.4f);
                var origin = transform.position;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(106, false),
                    origin + Vector3.up * (1.1f * HeroScaleFactor), isLocal ? .69f : 0.52f, 0.94f, 1.06f);

                var targetGround = targetWorldPos;
                targetGround.y = CombatVfxFactory.SampleGroundHeight(targetWorldPos, origin.y);
                var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 6.5f;
                CombatVfxFactory.SpawnSoulEruption(
                    origin,
                    targetGround,
                    radius,
                    isLocal,
                    skillVis?.CastVfxPrefab,
                    skillVis?.ImpactVfxPrefab,
                    skillVis?.ProjectilePrefab,
                    skillVis?.HitVfxPrefab,
                    skillVis?.QuickCastVfxPrefab);
                yield break;
            }
            else if (skillId == 107)
            {
                // [7/G] Radiant Judgment: golden 8-point starburst nova + falling stars + Holy Shield aura!
                ActivateSwordTrail(new Color(1.0f, 0.94f, 0.42f, 1f), new Color(1.0f, 0.65f, 0.08f, 0f), 0.72f, 2.4f);
                var origin = transform.position;
                CombatVfxFactory.PlayPitchedClip(ProceduralCombatSfx.GetCastClip(107, false),
                    origin + Vector3.up * (1.2f * HeroScaleFactor), isLocal ? .69f : 0.52f, 0.96f, 1.04f);

                var targetGround = targetWorldPos;
                targetGround.y = CombatVfxFactory.SampleGroundHeight(targetWorldPos, origin.y);
                var radius = skillVis != null && skillVis.Radius > 1f ? skillVis.Radius : 7.5f;
                CombatVfxFactory.SpawnRadiantJudgment(
                    transform,
                    targetGround,
                    radius,
                    isLocal,
                    skillVis?.CastVfxPrefab,
                    skillVis?.ImpactVfxPrefab,
                    skillVis?.ProjectilePrefab,
                    skillVis?.QuickCastVfxPrefab);
                yield break;
            }
            else
            {
                var origin = transform.position + Vector3.up * 1.05f;
                CombatVfxFactory.SpawnSlashEffect(origin, castYawDeg, false, accent, skillVis?.CastVfxPrefab);
            }
        }

        void ActivateSwordTrail(Color startCol, Color endCol, float duration, float lightIntensity)
        {
            if (TryGetComponent<ArcherPresentation>(out _))
                return;
            _trailOffAt = Time.unscaledTime + duration;
            if (_swordTrail != null)
            {
                _swordTrail.Clear();
                _swordTrail.startColor = startCol;
                _swordTrail.endColor = endCol;
                if (_swordTrail.material != null)
                    CombatVfxFactory.SetMaterialColor(_swordTrail.material, startCol);
                _swordTrail.emitting = true;
            }
            if (_bladeLight != null)
            {
                _bladeLight.color = startCol;
                _bladeLight.intensity = Mathf.Min(lightIntensity, 2.4f);
            }
        }

        bool TrySetTrigger(int hash)
        {
            if (!HasParam(hash, AnimatorControllerParameterType.Trigger))
                return false;
            _animator.ResetTrigger(QuickSlash1Id);
            _animator.ResetTrigger(QuickSlash2Id);
            _animator.ResetTrigger(HeavySlashId);
            _animator.ResetTrigger(FrostCastId);
            _animator.ResetTrigger(WhirlwindId);
            _animator.SetTrigger(hash);
            return true;
        }

        bool HasParam(int hash, AnimatorControllerParameterType type)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null)
                return false;
            for (var i = 0; i < _animator.parameterCount; i++)
            {
                var p = _animator.GetParameter(i);
                if (p.nameHash == hash && p.type == type)
                    return true;
            }
            return false;
        }

        static Transform FindChildByNames(Transform root, params string[] names)
        {
            if (root == null || names == null)
                return null;
            for (var n = 0; n < names.Length; n++)
            {
                var found = FindChildRecursive(root, names[n]);
                if (found != null)
                    return found;
            }
            return null;
        }

        static Transform FindChildRecursive(Transform parent, string targetName)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (string.Equals(c.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return c;
                var sub = FindChildRecursive(c, targetName);
                if (sub != null)
                    return sub;
            }
            return null;
        }

        static Material CreateTrailMaterial(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Particles/Standard Unlit")
                         ?? Shader.Find("Sprites/Default")
                         ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 2f); // Additive
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 3060;
            CombatVfxFactory.SetMaterialColor(mat, color);
            return mat;
        }
    }
}
