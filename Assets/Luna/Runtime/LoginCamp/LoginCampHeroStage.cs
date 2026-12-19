using System;
using Luna.Combat;
using Luna.Player;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 点击 3D 英雄拾取代理组件。
    /// </summary>
    public sealed class CampHeroPickProxy : MonoBehaviour
    {
        public int HeroId;
    }

    /// <summary>
    /// 《月光营地》三名真实主角同场展示管理器（纯预览上下文，与战斗/网络/AOI 完全隔离）：
    /// - 三名英雄围绕前中篝火 (0.15, 0, 1.35) 呈半月形面向镜头站位，正面受暖光映照、零背对、零互挡
    /// - 全部角色精准贴地（LoginCampEnvironment.SampleLocalGroundY），严禁 RootMotion 偏移站位
    /// - 支持点击 3D 角色直选、鼠标 360° 拖拽旋转、专属动作与克制展示特效、以及进入世界的林间步行动画
    /// </summary>
    public sealed class LoginCampHeroStage : MonoBehaviour
    {
        public sealed class HeroSlot
        {
            public int HeroId;
            public Transform Root;
            public GameObject Model;
            public Animator Animator;
            public ArcherPresentation Archer;
            public Vector3 HomeLocalPos;
            public float BaseScale;
            public float HomeYaw;
            public float FocusYaw;
            public float CurrentYaw;
            public float UserDragYaw;
            public float IdlePhase;
            public float NextFidgetAt;
            public bool WalkingOut;
        }

        readonly HeroSlot[] _slots = new HeroSlot[3];
        LoginCampConfig _config;
        GameObject _selectionRing;
        GameObject _activeShowcaseFx;
        float _showcaseFxExpireAt;
        int _selectedHeroId = 0;
        bool _isFocusMode;
        bool _walkingOut;
        float _walkTimer;
        float _nextFootstepAt;

        public Action<int> OnHeroPickedIn3D;
        public Action OnFootstep;

        public int SelectedHeroId => _selectedHeroId;

        public void Build(LoginCampConfig cfg)
        {
            _config = cfg;
            ClearExisting();

            // 半月形黄金构图（镜头朝 -Z 时 +X 为屏幕左侧、-X 为屏幕右侧；三名主角身高视觉统一约 1.65m）：
            // Hero 0 男勇者：画面中左翼（+X），手持长剑与盾，3/4 正面朝向镜头与篝火
            SpawnSlot(0, new Vector3(2.45f, 0f, 0.35f), baseScale: 1.14f, homeYaw: -22f, focusYaw: -14f, idlePhase: 0.0f);
            // Hero 1 女勇者：画面右翼（-X），手持光辉剑盾，3/4 正面朝向镜头与篝火
            SpawnSlot(1, new Vector3(-2.35f, 0f, 0.25f), baseScale: 1.12f, homeYaw: 24f, focusYaw: 14f, idlePhase: 0.37f);
            // Hero 2 弓箭手：中后中心位，背靠明月城堡与营地灯笼，scale=0.80f 与双勇者身高完美协调！
            SpawnSlot(2, new Vector3(0.05f, 0f, -1.45f), baseScale: 0.80f, homeYaw: 8f, focusYaw: 8f, idlePhase: 0.69f);

            // 选中角色脚下柔和金色光环
            _selectionRing = CombatVfxFactory.CreateTargetReticle(transform, 1.05f);
            if (_selectionRing != null)
            {
                _selectionRing.name = "CampHeroSelectionRing";
                _selectionRing.SetActive(true);
            }
            UpdateSelectionRingImmediate(_selectedHeroId);
            var bridges = GetComponentsInChildren<ArcherArmBridge>(true);
            for (var i = 0; i < bridges.Length; i++)
                if (bridges[i] != null) bridges[i].SyncNow();
        }

        void ClearExisting()
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                if (_slots[i]?.Root != null)
                    DestroyImmediate(_slots[i].Root.gameObject);
                _slots[i] = null;
            }
            if (_selectionRing != null)
            {
                DestroyImmediate(_selectionRing);
                _selectionRing = null;
            }
            ClearShowcaseFx();
        }

        void OnDestroy()
        {
            ClearShowcaseFx();
        }

        void SpawnSlot(int heroId, Vector3 localXZ, float baseScale, float homeYaw, float focusYaw, float idlePhase)
        {
            var def = HeroCatalog.Get(heroId);
            var y = LoginCampEnvironment.SampleLocalGroundY(localXZ.x, localXZ.z);
            var homePos = new Vector3(localXZ.x, y, localXZ.z);

            var rootGo = new GameObject("CampHero_" + heroId + "_" + def.DisplayName);
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = homePos;
            rootGo.transform.localRotation = Quaternion.Euler(0f, homeYaw, 0f);

            // 3D 鼠标点选胶囊碰撞体（仅用于营地选角射线检测）
            var col = rootGo.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.05f, 0f);
            col.radius = 0.62f;
            col.height = 2.15f;
            var proxy = rootGo.AddComponent<CampHeroPickProxy>();
            proxy.HeroId = heroId;

            GameObject model = null;
            Animator anim = null;
            ArcherPresentation archer = null;

            if (def.UsesArcherPresentation)
            {
                model = ArcherPresentation.Preview(rootGo.transform, baseScale);
                if (model != null)
                {
                    // Archer.prefab 与勇者模型同为 +Z 朝前，保持 identity 统一坐标系
                    model.transform.localRotation = Quaternion.identity;
                    archer = model.GetComponent<ArcherPresentation>();
                    anim = model.GetComponentInChildren<Animator>(true);
                }
            }
            else
            {
                var prefab = heroId == 1
                    ? (_config != null && _config.femaleHeroPrefab != null ? _config.femaleHeroPrefab : CharacterSelectLoginFlow.ResolveHeroPrefab(true))
                    : (_config != null && _config.maleHeroPrefab != null ? _config.maleHeroPrefab : CharacterSelectLoginFlow.ResolveHeroPrefab(false));
                if (prefab != null)
                {
                    model = Instantiate(prefab, rootGo.transform, false);
                    model.name = "HeroModel_" + heroId;
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    model.transform.localScale = Vector3.one * baseScale;
                    StripGameplayComponents(model);
                    anim = model.GetComponent<Animator>() ?? model.GetComponentInChildren<Animator>(true);
                }
            }

            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                var info = anim.GetCurrentAnimatorStateInfo(0);
                anim.Play(info.shortNameHash, 0, idlePhase);
            }

            _slots[heroId] = new HeroSlot
            {
                HeroId = heroId,
                Root = rootGo.transform,
                Model = model,
                Animator = anim,
                Archer = archer,
                HomeLocalPos = homePos,
                BaseScale = baseScale,
                HomeYaw = homeYaw,
                FocusYaw = focusYaw,
                CurrentYaw = homeYaw,
                UserDragYaw = 0f,
                IdlePhase = idlePhase,
                NextFidgetAt = Time.unscaledTime + 5.5f + heroId * 2.8f
            };
        }

        static void StripGameplayComponents(GameObject root)
        {
            var monos = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < monos.Length; i++)
            {
                var m = monos[i];
                if (m == null) continue;
                var n = m.GetType().Name;
                if (n == "ThirdPersonController" || n == "StarterAssetsInputs" ||
                    n == "BasicRigidBodyPush" || n == "HeroCombatAnimator")
                {
                    DestroyImmediate(m);
                }
            }

            monos = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < monos.Length; i++)
            {
                var m = monos[i];
                if (m == null) continue;
                if (m.GetType().Name == "PlayerInput")
                    DestroyImmediate(m);
            }

            var ccs = root.GetComponentsInChildren<CharacterController>(true);
            for (var i = 0; i < ccs.Length; i++)
                if (ccs[i] != null) DestroyImmediate(ccs[i]);

            var cols = root.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < cols.Length; i++)
                if (cols[i] != null) DestroyImmediate(cols[i]);

            var cams = root.GetComponentsInChildren<Camera>(true);
            for (var i = 0; i < cams.Length; i++)
                if (cams[i] != null) cams[i].enabled = false;

            var listeners = root.GetComponentsInChildren<AudioListener>(true);
            for (var i = 0; i < listeners.Length; i++)
                if (listeners[i] != null) listeners[i].enabled = false;
        }

        public Vector3 GetHeroLocalPos(int heroId)
        {
            var id = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            return _slots[id] != null && _slots[id].Root != null ? _slots[id].Root.localPosition : Vector3.zero;
        }

        public Transform GetHeroTransform(int heroId)
        {
            var id = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            return _slots[id]?.Root;
        }

        public void SetSelectedHero(int heroId, bool focusMode, bool playShowcase)
        {
            _selectedHeroId = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            _isFocusMode = focusMode;
            _walkingOut = false;

            for (var i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == null) continue;
                _slots[i].UserDragYaw = 0f;
                _slots[i].WalkingOut = false;
                if (_slots[i].Root != null)
                    _slots[i].Root.localPosition = _slots[i].HomeLocalPos;
            }

            if (playShowcase)
                PlayHeroShowcase(_selectedHeroId);
        }

        /// <summary>立即同步所有角色朝向与脚环（用于 EditMode 精确截屏或瞬间切换）。</summary>
        public void ApplyTargetPoseImmediate()
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                var s = _slots[i];
                if (s == null || s.Root == null) continue;
                s.CurrentYaw = (_isFocusMode && i == _selectedHeroId)
                    ? (s.FocusYaw + s.UserDragYaw)
                    : s.HomeYaw;
                s.Root.localRotation = Quaternion.Euler(0f, s.CurrentYaw, 0f);
            }
            UpdateSelectionRingImmediate(_selectedHeroId);
            var bridges = GetComponentsInChildren<ArcherArmBridge>(true);
            for (var i = 0; i < bridges.Length; i++)
                if (bridges[i] != null) bridges[i].SyncNow();
        }

        public void AddDragYaw(float deltaDegrees)
        {
            var slot = _slots[_selectedHeroId];
            if (slot == null || _walkingOut)
                return;
            slot.UserDragYaw += deltaDegrees;
        }

        public void PlayHeroShowcase(int heroId)
        {
            var slot = _slots[Mathf.Clamp(heroId, 0, _slots.Length - 1)];
            if (slot == null)
                return;

            ClearShowcaseFx();

            if (slot.Archer != null)
            {
                if (Application.isPlaying)
                {
                    slot.Archer.PlayShowcase();
                }
                else if (slot.Animator != null && slot.Animator.runtimeAnimatorController != null)
                {
                    string[] archerStates = { "powershot loop", "volley", "attack1" };
                    for (var i = 0; i < archerStates.Length; i++)
                    {
                        var h = Animator.StringToHash(archerStates[i]);
                        if (slot.Animator.HasState(0, h))
                        {
                            slot.Animator.Play(h, 0, 0.35f);
                            break;
                        }
                    }
                }
            }
            else if (slot.Animator != null && slot.Animator.runtimeAnimatorController != null)
            {
                string[] preferred = heroId == 0
                    ? new[] { "HeavySlash", "QuickSlash1", "Attack1" }
                    : new[] { "Whirlwind", "HeavySlash", "Attack1" };
                for (var i = 0; i < preferred.Length; i++)
                {
                    var h = Animator.StringToHash(preferred[i]);
                    if (slot.Animator.HasState(0, h))
                    {
                        if (Application.isPlaying)
                            slot.Animator.CrossFadeInFixedTime(h, 0.08f, 0, 0f);
                        else
                            slot.Animator.Play(h, 0, 0.28f);
                        break;
                    }
                }
            }

            // 克制的角色专属展示特效（受控单实例与紧凑缩放，绝不遮挡脸部与镜头）
            GameObject fxPrefab = null;
            if (_config != null)
            {
                fxPrefab = heroId == 0 ? _config.maleWarriorFx
                    : (heroId == 1 ? _config.femaleWarriorFx : _config.archerWindFx);
            }
            if (fxPrefab != null && slot.Root != null)
            {
                _activeShowcaseFx = Instantiate(fxPrefab, slot.Root, false);
                // 按特效类型精准对齐高度：女勇者符文光环落于脚底地面，男勇者剑轨对齐腰间剑势，弓箭手风痕绕身
                if (heroId == 1)
                {
                    _activeShowcaseFx.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                    _activeShowcaseFx.transform.localScale = Vector3.one * 0.62f;
                }
                else if (heroId == 0)
                {
                    _activeShowcaseFx.transform.localPosition = new Vector3(0f, 0.56f, 0.14f);
                    _activeShowcaseFx.transform.localScale = Vector3.one * 0.36f;
                }
                else
                {
                    _activeShowcaseFx.transform.localPosition = new Vector3(0f, 0.18f, 0f);
                    _activeShowcaseFx.transform.localScale = Vector3.one * 0.46f;
                }
                var lights = _activeShowcaseFx.GetComponentsInChildren<Light>(true);
                for (var i = 0; i < lights.Length; i++)
                    if (lights[i] != null) lights[i].enabled = false;
                _showcaseFxExpireAt = Time.unscaledTime + 2.2f;
            }
        }

        /// <summary>触发进入世界过渡动作：选中的英雄转身走向月光森林小路。</summary>
        public void BeginWalkIntoForest(int heroId)
        {
            _selectedHeroId = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            _walkingOut = true;
            _walkTimer = 0f;
            _nextFootstepAt = Time.unscaledTime + 0.18f;
            var slot = _slots[_selectedHeroId];
            if (slot == null)
                return;
            slot.WalkingOut = true;
            ClearShowcaseFx();

            if (slot.Animator != null && slot.Animator.runtimeAnimatorController != null)
            {
                if (slot.Archer != null)
                {
                    var runHash = Animator.StringToHash("run");
                    if (slot.Animator.HasState(0, runHash))
                    {
                        if (Application.isPlaying)
                            slot.Animator.CrossFadeInFixedTime(runHash, 0.12f, 0, 0f);
                        else
                            slot.Animator.Play(runHash, 0, 0.25f);
                    }
                }
                else
                {
                    slot.Animator.SetFloat("Speed", 4.2f);
                    slot.Animator.SetFloat("MotionSpeed", 1f);
                }
            }
        }

        public void CancelWalkAndResetHero()
        {
            _walkingOut = false;
            for (var i = 0; i < _slots.Length; i++)
            {
                var s = _slots[i];
                if (s == null) continue;
                s.WalkingOut = false;
                if (s.Root != null)
                    s.Root.localPosition = s.HomeLocalPos;
                if (s.Animator != null && s.Archer == null)
                {
                    s.Animator.SetFloat("Speed", 0f);
                    s.Animator.SetFloat("MotionSpeed", 0f);
                }
            }
        }

        public bool TryPickHeroAtScreenPoint(Camera cam, Vector2 screenPos, out int pickedHeroId)
        {
            pickedHeroId = -1;
            if (cam == null)
                return false;
            var ray = cam.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out var hit, 45f))
            {
                var proxy = hit.collider != null ? hit.collider.GetComponentInParent<CampHeroPickProxy>() : null;
                if (proxy != null)
                {
                    pickedHeroId = proxy.HeroId;
                    return true;
                }
            }
            return false;
        }

        void Update()
        {
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var now = Time.unscaledTime;

            if (_activeShowcaseFx != null && now >= _showcaseFxExpireAt)
                ClearShowcaseFx();

            for (var i = 0; i < _slots.Length; i++)
            {
                var s = _slots[i];
                if (s == null || s.Root == null)
                    continue;

                if (s.WalkingOut && _walkingOut)
                {
                    _walkTimer += dt;
                    var dir = new Vector3(-0.18f, 0f, -0.98f).normalized;
                    var pos = s.Root.localPosition + dir * (3.1f * dt);
                    pos.y = LoginCampEnvironment.SampleLocalGroundY(pos.x, pos.z);
                    s.Root.localPosition = pos;
                    var walkYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, walkYaw, 1f - Mathf.Exp(-7f * dt));
                    s.Root.localRotation = Quaternion.Euler(0f, s.CurrentYaw, 0f);
                    if (now >= _nextFootstepAt)
                    {
                        _nextFootstepAt = now + 0.36f;
                        OnFootstep?.Invoke();
                    }
                    continue;
                }

                var targetYaw = (_isFocusMode && i == _selectedHeroId)
                    ? (s.FocusYaw + s.UserDragYaw)
                    : (s.HomeYaw + Mathf.Sin(now * 0.45f + s.IdlePhase * 6.28f) * 5.5f);
                s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, 1f - Mathf.Exp(-7.5f * dt));
                s.Root.localRotation = Quaternion.Euler(0f, s.CurrentYaw, 0f);

                if (s.Model != null)
                {
                    var breath = 1f + Mathf.Sin(now * 1.9f + s.IdlePhase * 6.28f) * 0.008f;
                    s.Model.transform.localScale = new Vector3(s.BaseScale, s.BaseScale * breath, s.BaseScale);
                }

                if (!_isFocusMode && now >= s.NextFidgetAt)
                {
                    s.NextFidgetAt = now + 11f + (i * 3.7f);
                    if (s.Archer != null && s.Animator != null)
                    {
                        var h = Animator.StringToHash("buff");
                        if (s.Animator.HasState(0, h))
                            s.Animator.CrossFadeInFixedTime(h, 0.15f, 0, 0f);
                    }
                }
            }

            if (_selectionRing != null)
            {
                var targetPos = GetHeroLocalPos(_selectedHeroId) + Vector3.up * 0.04f;
                _selectionRing.transform.localPosition = Vector3.Lerp(
                    _selectionRing.transform.localPosition, targetPos, 1f - Mathf.Exp(-10f * dt));
                _selectionRing.SetActive(!_walkingOut);
            }
        }

        void UpdateSelectionRingImmediate(int heroId)
        {
            if (_selectionRing != null)
                _selectionRing.transform.localPosition = GetHeroLocalPos(heroId) + Vector3.up * 0.04f;
        }

        void ClearShowcaseFx()
        {
            if (_activeShowcaseFx != null)
            {
                if (Application.isPlaying) Destroy(_activeShowcaseFx);
                else DestroyImmediate(_activeShowcaseFx);
                _activeShowcaseFx = null;
            }
        }
    }
}
