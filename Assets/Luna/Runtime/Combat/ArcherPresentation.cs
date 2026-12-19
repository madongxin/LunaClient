using System.Collections;
using Luna.Player;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// 弓箭手完整表现与动作状态机组件（同时服务于本地主角、远端 AOI 玩家与选角预览）：
    /// - 复用原 CharacterController/相机/移动同步，不引入第二套移动逻辑，严禁 RootMotion 改写权威坐标
    /// - 接入 Archer.controller 全部 16+ 实战动作状态，按 死亡 > 复活 > 眩晕 > 技能 > 受击 > 移动 优先级裁决
    /// - 从武器骨骼 Archer_weapon_Girl 计算真实出箭口，所有箭矢/特效/音效统一走 ArcherVfxPool 对象池
    /// </summary>
    public sealed class ArcherPresentation : MonoBehaviour
    {
        public const int HeroId = (int)HeroCatalog.HeroArcher;
        public const string PrefabPath = "LunaArcher/Archer";
        const float LocalBodyScale = 0.75f;  // 本地玩家根节点已缩放 2.0x -> 实际世界高度 1.5x

        // Archer.controller 已核实的真实状态名
        const string StateIdle = "idle";
        const string StateWalk = "walk";
        const string StateRun = "run";
        const string StateAttack1 = "attack1";
        const string StateAttack2 = "attack2";
        const string StatePowerStart = "powershot start";
        const string StatePowerLoop = "powershot loop";
        const string StatePowerEnd = "powershot end";
        const string StateSlowingShot = "slowing shot";
        const string StateVolley = "volley";
        const string StateBuff = "buff";
        const string StateHitMinor = "hitreact minor";
        const string StateHitCritical = "hitreact critical";
        const string StateStunned = "stunned";
        const string StateFall = "fall";
        const string StateRevive = "revive";

        static GameObject _prefab;
        Animator _anim;
        Transform _body;
        Transform _muzzleBone;
        Vector3 _lastPos;
        float _smoothSpeed;
        float _busyUntil;
        float _uninterruptibleUntil;
        bool _dead;
        bool _stunned;
        bool _isRemote;
        bool _isPreview;
        int _attackStep;
        string _currentState = "";
        Coroutine _sequenceRoutine;

        public Animator ArcherAnimator => _anim;
        public Transform BodyTransform => _body;
        public bool IsDead => _dead;
        public bool IsStunned => _stunned;

        public static GameObject LoadPrefab()
        {
            return _prefab != null ? _prefab : (_prefab = Resources.Load<GameObject>(PrefabPath));
        }

        /// <summary>
        /// 为本地主角挂接弓箭手外观与状态机：隐藏原载体 Renderer、关闭原载体多余 Animator/灯光/剑轨。
        /// </summary>
        public static ArcherPresentation Attach(GameObject playerRoot)
        {
            if (playerRoot == null)
                return null;
            var existing = playerRoot.GetComponent<ArcherPresentation>();
            if (existing != null && existing._body != null)
                return existing;

            var prefab = LoadPrefab();
            if (prefab == null)
                return null;

            // 隐藏载体原有的剑士模型与灯光/剑轨，彻底杜绝残留重叠与重复 Animator
            var oldRenderers = playerRoot.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < oldRenderers.Length; i++)
            {
                if (oldRenderers[i] != null && oldRenderers[i].GetComponent<TextMesh>() == null)
                    oldRenderers[i].forceRenderingOff = true;
            }
            var oldTrails = playerRoot.GetComponentsInChildren<TrailRenderer>(true);
            for (var i = 0; i < oldTrails.Length; i++)
            {
                if (oldTrails[i] != null)
                {
                    oldTrails[i].emitting = false;
                    oldTrails[i].enabled = false;
                }
            }
            var oldAnims = playerRoot.GetComponentsInChildren<Animator>(true);
            for (var i = 0; i < oldAnims.Length; i++)
            {
                if (oldAnims[i] != null)
                    oldAnims[i].enabled = false;
            }
            var oldLights = playerRoot.GetComponentsInChildren<Light>(true);
            for (var i = 0; i < oldLights.Length; i++)
            {
                if (oldLights[i] != null)
                    oldLights[i].enabled = false;
            }

            var comp = existing != null ? existing : playerRoot.AddComponent<ArcherPresentation>();
            comp.InitBody(prefab, LocalBodyScale, isRemote: false, isPreview: false);
            ArcherVfxPool.Instance.Prewarm();
            return comp;
        }

        /// <summary>
        /// 为远端 AOI 玩家直接挂接纯净弓箭手模型（不包男剑士载体，不乱染原材质）。
        /// </summary>
        public static ArcherPresentation AttachRemote(GameObject remoteRoot, float worldScale = 1.5f)
        {
            if (remoteRoot == null)
                return null;
            var prefab = LoadPrefab();
            if (prefab == null)
                return null;
            var comp = remoteRoot.GetComponent<ArcherPresentation>() ?? remoteRoot.AddComponent<ArcherPresentation>();
            if (comp._body != null)
                Destroy(comp._body.gameObject);
            comp.InitBody(prefab, worldScale, isRemote: true, isPreview: false);
            return comp;
        }

        /// <summary>
        /// 选角界面 3D 预览：贴地对齐、零额外 Camera/AudioListener，并支持切角展示动画。
        /// </summary>
        public static GameObject Preview(Transform root, float scale)
        {
            var prefab = LoadPrefab();
            if (prefab == null || root == null)
                return null;

            var body = Instantiate(prefab, root, false);
            body.name = "ArcherPreview";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one * scale;
            StripPreviewExtras(body);

            var comp = body.AddComponent<ArcherPresentation>();
            comp._body = body.transform;
            comp._isPreview = true;
            comp.BindAnimator(body);
            comp.EnsureArmBridge(body);
            comp.PlayState(StateIdle, 0f, force: true);
            return body;
        }

        public void PlayShowcase()
        {
            if (_anim == null)
                return;
            CancelSequence();
            _sequenceRoutine = StartCoroutine(ShowcaseRoutine());
        }

        IEnumerator ShowcaseRoutine()
        {
            PlayState(StateVolley, 0.08f, force: true);
            yield return new WaitForSecondsRealtime(1.15f);
            PlayState(StateIdle, 0.15f, force: true);
            _sequenceRoutine = null;
        }

        void InitBody(GameObject prefab, float scale, bool isRemote, bool isPreview)
        {
            _isRemote = isRemote;
            _isPreview = isPreview;
            var body = Instantiate(prefab, transform, false);
            body.name = "ArcherVisual";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one * scale;
            StripPreviewExtras(body);

            _body = body.transform;
            BindAnimator(body);
            EnsureArmBridge(body);
            _muzzleBone = FindChildRecursive(_body, "Archer_weapon_Girl")
                       ?? FindChildRecursive(_body, "Bone_RightHand")
                       ?? FindChildRecursive(_body, "Bone_LeftHand");

            var skins = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (var i = 0; i < skins.Length; i++)
            {
                if (skins[i] != null)
                {
                    skins[i].updateWhenOffscreen = true;
                    skins[i].enabled = true;
                }
            }

            _lastPos = transform.position;
            _smoothSpeed = 0f;
            _dead = false;
            _stunned = false;
            _busyUntil = 0f;
            _uninterruptibleUntil = 0f;
            PlayState(StateIdle, 0f, force: true);
        }

        void BindAnimator(GameObject body)
        {
            _anim = body.GetComponentInChildren<Animator>(true);
            if (_anim == null)
                return;
            _anim.enabled = true;
            _anim.applyRootMotion = false;  // 严禁 RootMotion 偏移服务端权威坐标
            _anim.fireEvents = false;
            _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        static void StripPreviewExtras(GameObject go)
        {
            var cams = go.GetComponentsInChildren<Camera>(true);
            for (var i = 0; i < cams.Length; i++)
                if (cams[i] != null) cams[i].enabled = false;
            var listeners = go.GetComponentsInChildren<AudioListener>(true);
            for (var i = 0; i < listeners.Length; i++)
                if (listeners[i] != null) listeners[i].enabled = false;
            var colliders = go.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) Destroy(colliders[i]);
        }

        void OnDisable()
        {
            CancelSequence();
        }

        void LateUpdate()
        {
            if (_isPreview || _anim == null)
                return;

            var pos = transform.position;
            var dt = Time.deltaTime;
            var rawSpeed = dt > 0.0005f
                ? new Vector2(pos.x - _lastPos.x, pos.z - _lastPos.z).magnitude / dt
                : 0f;
            _lastPos = pos;

            // 防止瞬移/权威纠偏拉爆速度平滑值
            if (rawSpeed > 25f)
                rawSpeed = 0f;

            var k = 1f - Mathf.Exp(-14f * Mathf.Min(dt, 0.05f));
            _smoothSpeed = Mathf.Lerp(_smoothSpeed, rawSpeed, k);

            // 优先级 1：死亡锁定倒地
            if (_dead)
            {
                if (_currentState != StateFall)
                    PlayState(StateFall, 0.05f, force: true);
                return;
            }

            // 优先级 2：眩晕控制态
            if (_stunned)
            {
                if (_currentState != StateStunned)
                    PlayState(StateStunned, 0.08f, force: true);
                return;
            }

            // 优先级 3：动作/技能播放窗口期不被移动覆盖
            if (Time.unscaledTime < _busyUntil)
                return;

            // 优先级 4：带滞回的平滑移动切换（idle <-> walk <-> run）
            string targetMoveState;
            if (_currentState == StateRun)
                targetMoveState = _smoothSpeed > 3.4f ? StateRun : (_smoothSpeed > 0.25f ? StateWalk : StateIdle);
            else if (_currentState == StateWalk)
                targetMoveState = _smoothSpeed > 4.4f ? StateRun : (_smoothSpeed > 0.18f ? StateWalk : StateIdle);
            else
                targetMoveState = _smoothSpeed > 4.2f ? StateRun : (_smoothSpeed > 0.35f ? StateWalk : StateIdle);

            if (_currentState != targetMoveState)
                PlayState(targetMoveState, 0.10f, force: false);
        }

        /// <summary>
        /// 驱动弓箭手专属技能（301~307）的动作、发射口弹道、对象池特效与官方音效。
        /// </summary>
        public void Cast(uint skillId, float range, Vector3 targetWorldPos, bool isQuickCombo = false)
        {
            if (_anim == null || _dead || _stunned)
                return;

            CancelSequence();
            var pool = ArcherVfxPool.Instance;
            var muzzle = ComputeMuzzleWorldPosition();
            var aimEnd = ComputeAimPoint(muzzle, targetWorldPos, range);
            var aimDir = (aimEnd - muzzle);
            aimDir.y = 0f;
            var forward = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : transform.forward;
            var aimRot = Quaternion.LookRotation(forward);

            switch (skillId)
            {
                case 301:
                case 101:
                {
                    // 普通射击：attack1 / attack2 交替，单支高速箭矢
                    var useFirst = (_attackStep++ & 1) == 0;
                    PlayState(useFirst ? StateAttack1 : StateAttack2, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + (isQuickCombo ? 0.34f : 0.42f);
                    pool.SpawnOneShot(ArcherVfxPool.KeyCast1, muzzle, aimRot, 1.0f, 0.9f, _isRemote);
                    pool.PlaySfx(useFirst ? ArcherVfxPool.SfxAttackA : ArcherVfxPool.SfxAttackB, muzzle, _isRemote ? 0.45f : 0.85f);
                    _sequenceRoutine = StartCoroutine(DelayedAction(0.11f, () =>
                    {
                        var curMuzzle = ComputeMuzzleWorldPosition();
                        var curEnd = ComputeAimPoint(curMuzzle, targetWorldPos, range);
                        pool.LaunchArrow(curMuzzle, curEnd, 44f, 1.35f, 0.18f,
                            ArcherVfxPool.KeyHit1, 1.15f, true, _isRemote);
                    }));
                    break;
                }

                case 302:
                {
                    // 穿透箭：直线贯穿强弓箭矢 + 高亮拖尾/爆裂
                    PlayState(StatePowerEnd, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + 0.52f;
                    _uninterruptibleUntil = Time.unscaledTime + 0.36f;
                    pool.SpawnOneShot(ArcherVfxPool.KeyCast2, muzzle, aimRot, 1.35f, 1.2f, _isRemote);
                    pool.PlaySfx(ArcherVfxPool.SfxPowerShot, muzzle, _isRemote ? 0.5f : 0.9f);
                    _sequenceRoutine = StartCoroutine(DelayedAction(0.12f, () =>
                    {
                        var curMuzzle = ComputeMuzzleWorldPosition();
                        var pierceEnd = curMuzzle + forward * Mathf.Clamp(range > 0f ? range : 26f, 10f, 28f);
                        pierceEnd.y = curMuzzle.y;
                        pool.LaunchArrow(curMuzzle, pierceEnd, 48f, 1.85f, 0.05f,
                            ArcherVfxPool.KeyHit2, 1.45f, true, _isRemote);
                    }));
                    break;
                }

                case 303:
                {
                    // 多重箭：扇形齐射 5 支箭矢
                    PlayState(StateAttack2, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + 0.48f;
                    _uninterruptibleUntil = Time.unscaledTime + 0.32f;
                    pool.SpawnOneShot(ArcherVfxPool.KeyCast1, muzzle, aimRot, 1.25f, 1.1f, _isRemote);
                    pool.PlaySfx(ArcherVfxPool.SfxAttackB, muzzle, _isRemote ? 0.5f : 0.9f);
                    _sequenceRoutine = StartCoroutine(DelayedAction(0.12f, () =>
                    {
                        var curMuzzle = ComputeMuzzleWorldPosition();
                        pool.LaunchMultiShot(curMuzzle, forward, range > 0f ? range : 20f, _isRemote);
                    }));
                    break;
                }

                case 304:
                case 104:
                {
                    // 箭雨：Volley 动作 + 指定圆圈空中箭雨倾泻
                    PlayState(StateVolley, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + 0.72f;
                    _uninterruptibleUntil = Time.unscaledTime + 0.55f;
                    pool.SpawnOneShot(ArcherVfxPool.KeyCast2, muzzle, aimRot, 1.2f, 1.1f, _isRemote);
                    pool.PlaySfx(ArcherVfxPool.SfxVolley, muzzle, _isRemote ? 0.55f : 0.92f);
                    _sequenceRoutine = StartCoroutine(DelayedAction(0.20f, () =>
                    {
                        var dropCenter = targetWorldPos != Vector3.zero
                            ? targetWorldPos
                            : (transform.position + forward * Mathf.Min(range > 0f ? range : 16f, 16f));
                        pool.LaunchArrowVolley(dropCenter, 6.0f, _isRemote);
                    }));
                    break;
                }

                case 305:
                case 102:
                {
                    // 冰霜箭：SlowingShot 动作 + 冰霜附魔箭矢与减速命中特效
                    PlayState(StateSlowingShot, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + 0.55f;
                    _uninterruptibleUntil = Time.unscaledTime + 0.40f;
                    pool.SpawnOneShot(ArcherVfxPool.KeySlowCast, muzzle, aimRot, 1.25f, 1.3f, _isRemote);
                    pool.PlaySfx(ArcherVfxPool.SfxSlowShot, muzzle, _isRemote ? 0.5f : 0.9f);
                    _sequenceRoutine = StartCoroutine(DelayedAction(0.14f, () =>
                    {
                        var curMuzzle = ComputeMuzzleWorldPosition();
                        var curEnd = ComputeAimPoint(curMuzzle, targetWorldPos, range);
                        pool.LaunchArrow(curMuzzle, curEnd, 42f, 1.55f, 0.16f,
                            ArcherVfxPool.KeySlowCast, 1.35f, true, _isRemote);
                    }));
                    break;
                }

                case 306:
                {
                    // 蓄力重箭：固定前摇三段连播 powershot start -> loop -> end + 聚能特效 + 重箭穿透
                    _busyUntil = Time.unscaledTime + 0.88f;
                    _uninterruptibleUntil = Time.unscaledTime + 0.82f;
                    _sequenceRoutine = StartCoroutine(PowerShotRoutine(targetWorldPos, forward, range));
                    break;
                }

                case 307:
                case 107:
                default:
                {
                    // 鹰眼增益：Buff 动作 + 持续金色专注环效
                    PlayState(StateBuff, 0.06f, force: true);
                    _busyUntil = Time.unscaledTime + 0.62f;
                    pool.SpawnFollower(ArcherVfxPool.KeyCast3, transform, new Vector3(0f, 0.95f, 0f), 1.35f, 1.6f, _isRemote);
                    pool.PlaySfx(ArcherVfxPool.SfxPowerStart, muzzle, _isRemote ? 0.45f : 0.85f);
                    break;
                }
            }
        }

        IEnumerator PowerShotRoutine(Vector3 targetWorldPos, Vector3 forward, float range)
        {
            var pool = ArcherVfxPool.Instance;
            PlayState(StatePowerStart, 0.05f, force: true);
            pool.SpawnFollower(ArcherVfxPool.KeyChargeUp, _muzzleBone != null ? _muzzleBone : transform,
                _muzzleBone != null ? Vector3.zero : new Vector3(0f, 1.25f, 0.5f), 1.15f, 0.48f, _isRemote);
            pool.PlaySfx(ArcherVfxPool.SfxPowerStart, ComputeMuzzleWorldPosition(), _isRemote ? 0.45f : 0.85f);
            yield return new WaitForSeconds(0.18f);
            if (_dead || _stunned)
                yield break;

            PlayState(StatePowerLoop, 0.05f, force: true);
            yield return new WaitForSeconds(0.24f);
            if (_dead || _stunned)
                yield break;

            PlayState(StatePowerEnd, 0.05f, force: true);
            var curMuzzle = ComputeMuzzleWorldPosition();
            var aimRot = Quaternion.LookRotation(forward);
            pool.SpawnOneShot(ArcherVfxPool.KeyCast3, curMuzzle, aimRot, 1.45f, 1.3f, _isRemote);
            pool.PlaySfx(ArcherVfxPool.SfxPowerEnd, curMuzzle, _isRemote ? 0.55f : 0.95f);

            var heavyEnd = curMuzzle + forward * Mathf.Clamp(range > 0f ? range : 28f, 12f, 30f);
            if (targetWorldPos != Vector3.zero)
                heavyEnd.y = Mathf.Lerp(curMuzzle.y, targetWorldPos.y + 1.0f, 0.5f);
            pool.LaunchArrow(curMuzzle, heavyEnd, 54f, 2.2f, 0.03f,
                ArcherVfxPool.KeyHit3, 1.75f, true, _isRemote);
            _sequenceRoutine = null;
        }

        IEnumerator DelayedAction(float delaySec, System.Action action)
        {
            yield return new WaitForSeconds(delaySec);
            if (!_dead && !_stunned)
                action?.Invoke();
            _sequenceRoutine = null;
        }

        public void Hit(bool critical = false)
        {
            if (_anim == null || _dead || _stunned)
                return;
            // 不打断高优先级施法/蓄力/箭雨动作
            if (Time.unscaledTime < _uninterruptibleUntil)
                return;
            PlayState(critical ? StateHitCritical : StateHitMinor, 0.05f, force: true);
            _busyUntil = Mathf.Max(_busyUntil, Time.unscaledTime + (critical ? 0.42f : 0.28f));
        }

        public void SetStunned(bool stunned)
        {
            if (_stunned == stunned)
                return;
            _stunned = stunned;
            if (_stunned && !_dead)
            {
                CancelSequence();
                PlayState(StateStunned, 0.06f, force: true);
            }
        }

        public void SetDead(bool dead)
        {
            if (_dead == dead)
                return;
            _dead = dead;
            CancelSequence();
            if (_anim == null)
                return;

            if (_dead)
            {
                _busyUntil = float.PositiveInfinity;
                _uninterruptibleUntil = 0f;
                PlayState(StateFall, 0.06f, force: true);
            }
            else
            {
                _busyUntil = Time.unscaledTime + 0.72f;
                PlayState(StateRevive, 0.06f, force: true);
            }
        }

        void CancelSequence()
        {
            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
                _sequenceRoutine = null;
            }
        }

        void PlayState(string stateName, float fadeSec, bool force)
        {
            if (_anim == null || string.IsNullOrEmpty(stateName))
                return;
            if (!force && _currentState == stateName)
                return;
            _currentState = stateName;
            _anim.CrossFadeInFixedTime(stateName, fadeSec, 0, 0f);
        }

        /// <summary>
        /// 优先从弓箭骨骼 Archer_weapon_Girl 取真实发射口，绝不从脚底或世界原点出箭。
        /// </summary>
        public Vector3 ComputeMuzzleWorldPosition()
        {
            if (_muzzleBone != null)
                return _muzzleBone.position + transform.forward * 0.35f + Vector3.up * 0.10f;
            return transform.position + Vector3.up * 1.45f + transform.forward * 0.65f;
        }

        Vector3 ComputeAimPoint(Vector3 muzzle, Vector3 targetWorldPos, float range)
        {
            if (targetWorldPos != Vector3.zero && (targetWorldPos - transform.position).sqrMagnitude > 0.25f)
            {
                var y = Mathf.Max(targetWorldPos.y + 1.15f, muzzle.y - 0.8f);
                return new Vector3(targetWorldPos.x, y, targetWorldPos.z);
            }
            var dist = Mathf.Clamp(range > 0f ? range : 20f, 6f, 28f);
            return muzzle + transform.forward * dist;
        }

        static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent == null)
                return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase))
                    return c;
                var sub = FindChildRecursive(c, name);
                if (sub != null)
                    return sub;
            }
            return null;
        }

        void EnsureArmBridge(GameObject body)
        {
            if (body == null) return;
            var bridge = body.GetComponent<ArcherArmBridge>() ?? body.AddComponent<ArcherArmBridge>();
            bridge.Bind(body.transform);
            bridge.SyncNow();
        }
    }

    /// <summary>
    /// 补全 Boss Room 弓箭手原版悬空手部与躯干之间的风格化双臂（绿衣上臂袖管 + 棕褐前臂 + 关节圆帽）：
    /// 实时追踪真实骨骼 Bone_LeftArm/ForeArm/Hand 与 Bone_RightArm/ForeArm/Hand，
    /// 兼容待机、移动、拉弓与箭雨全套动画，同时覆盖选角营地与局内实机/远端玩家。
    /// </summary>
    public sealed class ArcherArmBridge : MonoBehaviour
    {
        struct ArmRig
        {
            public Transform Shoulder;
            public Transform Elbow;
            public Transform Hand;
            public Transform ShoulderCap;
            public Transform UpperSleeve;
            public Transform ElbowCap;
            public Transform ForeArm;
        }

        Transform _spine;
        ArmRig _left;
        ArmRig _right;
        Material _sleeveMat;
        Material _forearmMat;
        bool _bound;

        public void Bind(Transform bodyRoot)
        {
            if (_bound || bodyRoot == null)
                return;
            _bound = true;

            _spine = FindDeep(bodyRoot, "Bone_Spine");
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            // 与 Archer_Torso_Girl 游侠绿衣与暖褐肤色高度协调的材质配色
            _sleeveMat = MakeMat(shader, new Color(0.18f, 0.44f, 0.16f, 1f), 0.15f);
            _forearmMat = MakeMat(shader, new Color(0.42f, 0.25f, 0.19f, 1f), 0.18f);

            var root = new GameObject("ArcherStylizedArms").transform;
            root.SetParent(bodyRoot, false);

            _left = BuildArm(root, "L",
                FindDeep(bodyRoot, "Bone_LeftArm"),
                FindDeep(bodyRoot, "Bone_LeftForeArm"),
                FindDeep(bodyRoot, "Bone_LeftHand"));
            _right = BuildArm(root, "R",
                FindDeep(bodyRoot, "Bone_RightArm"),
                FindDeep(bodyRoot, "Bone_RightForeArm"),
                FindDeep(bodyRoot, "Bone_RightHand"));
        }

        void OnDestroy()
        {
            if (_sleeveMat != null)
            {
                if (Application.isPlaying) Destroy(_sleeveMat);
                else DestroyImmediate(_sleeveMat);
            }
            if (_forearmMat != null)
            {
                if (Application.isPlaying) Destroy(_forearmMat);
                else DestroyImmediate(_forearmMat);
            }
        }

        void LateUpdate()
        {
            SyncNow();
        }

        public void SyncNow()
        {
            UpdateArm(_left);
            UpdateArm(_right);
        }

        ArmRig BuildArm(Transform parent, string tag, Transform shoulder, Transform elbow, Transform hand)
        {
            var rig = new ArmRig { Shoulder = shoulder, Elbow = elbow, Hand = hand };
            if (shoulder == null || hand == null)
                return rig;

            rig.ShoulderCap = MakePart($"ArmShoulder_{tag}", PrimitiveType.Sphere, parent, _sleeveMat);
            rig.UpperSleeve = MakePart($"ArmUpper_{tag}", PrimitiveType.Cylinder, parent, _sleeveMat);
            rig.ElbowCap = MakePart($"ArmElbow_{tag}", PrimitiveType.Sphere, parent, _sleeveMat);
            rig.ForeArm = MakePart($"ArmFore_{tag}", PrimitiveType.Cylinder, parent, _forearmMat);
            return rig;
        }

        void UpdateArm(ArmRig rig)
        {
            if (rig.Shoulder == null || rig.Hand == null || rig.UpperSleeve == null)
                return;

            var sPos = rig.Shoulder.position;
            var hPos = rig.Hand.position;
            var scale = Mathf.Max(0.25f, transform.lossyScale.x);

            // 将肩部锚点微向躯干内侧收拢 18%，确保袖管无缝衔接入绿衣肩线
            if (_spine != null)
            {
                var spineAtShoulderY = new Vector3(_spine.position.x, sPos.y, _spine.position.z);
                sPos = Vector3.Lerp(sPos, spineAtShoulderY, 0.22f);
            }

            var ePos = rig.Elbow != null ? rig.Elbow.position : Vector3.Lerp(sPos, hPos, 0.52f);
            // 手腕端微向肘部收进 0.05*scale，自然插入棕色皮手套袖口内部不穿出
            var wristTarget = Vector3.Lerp(hPos, ePos, 0.14f);

            var upperRadius = 0.135f * scale;
            var foreRadius = 0.105f * scale;

            if (rig.ShoulderCap != null)
            {
                rig.ShoulderCap.position = sPos;
                rig.ShoulderCap.localScale = Vector3.one * (upperRadius * 1.15f / scale);
            }
            PlaceSegment(rig.UpperSleeve, sPos, ePos, upperRadius, scale);

            if (rig.ElbowCap != null)
            {
                rig.ElbowCap.position = ePos;
                rig.ElbowCap.localScale = Vector3.one * (upperRadius * 0.96f / scale);
            }
            PlaceSegment(rig.ForeArm, ePos, wristTarget, foreRadius, scale);
        }

        static void PlaceSegment(Transform seg, Vector3 a, Vector3 b, float radiusWorld, float bodyScale)
        {
            if (seg == null) return;
            var delta = b - a;
            var len = delta.magnitude;
            if (len < 0.001f)
            {
                seg.gameObject.SetActive(false);
                return;
            }
            seg.gameObject.SetActive(true);
            seg.position = (a + b) * 0.5f;
            seg.rotation = Quaternion.FromToRotation(Vector3.up, delta / len);
            var invScale = 1f / Mathf.Max(0.01f, bodyScale);
            // Unity 默认 Cylinder 高 2 半径 0.5
            seg.localScale = new Vector3(radiusWorld * invScale, (len * 0.52f) * invScale, radiusWorld * invScale);
        }

        static Transform MakePart(string name, PrimitiveType type, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go.transform;
        }

        static Material MakeMat(Shader shader, Color color, float smoothness)
        {
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            for (var i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase))
                    return c;
                var sub = FindDeep(c, name);
                if (sub != null) return sub;
            }
            return null;
        }
    }
}
