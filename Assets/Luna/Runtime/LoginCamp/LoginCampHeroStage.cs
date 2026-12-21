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

        readonly HeroSlot[] _slots = new HeroSlot[6];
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
            // 同职业共用一个机位，焦点切换时只显示该职业当前选中的模板。
            for (int i = 0; i < 6; ++i)
            {
                var spot = i < 2 ? new Vector3(2.45f,0,.35f) :
                    i < 4 ? new Vector3(.05f,0,-1.45f) : new Vector3(-2.35f,0,.25f);
                float yaw = i < 2 ? -22 : i < 4 ? 8 : 24;
                SpawnSlot(i,spot,1,yaw,yaw*.62f,i*.12f);
            }
            RefreshPairs();

            // 选中角色脚下柔和金色光环
            var environment = transform.parent ? transform.parent.GetComponentInChildren<LoginCampEnvironment>() : null;
            foreach (var slot in _slots)
            {
                if (slot == null) continue;
                if (environment && slot.Root) environment.AddFootShadow(slot.Root);
            }
            _selectionRing = environment ? environment.CreateHeroSeal(transform)
                : CombatVfxFactory.CreateTargetReticle(transform, 1.05f);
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

        void RefreshPairs()
        {
            for (int i = 0; i < _slots.Length; ++i)
                if (_slots[i]?.Root)
                    _slots[i].Root.gameObject.SetActive(i / 2 == _selectedHeroId / 2 ?
                        i == _selectedHeroId : (i & 1) == 0);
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

            model = Luna.Gallery.LiveHero.Attach(rootGo.transform, (uint)heroId, 2.15f).gameObject;
            model.transform.localRotation = Quaternion.identity;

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

        // 登录试演只使用现有营地模型。角色列表恢复时 SetSelectedHero 还原原位。
        public void Exhibit(int id, int index, bool play)
        {
            if (_selectedHeroId != id || !_isFocusMode || !_slots[id].Root.gameObject.activeSelf)
                SetSelectedHero(id, true, false);
            for (int i = 0; i < _slots.Length; ++i)
                _slots[i].Root.gameObject.SetActive(i == id);
            var s = _slots[id];
            s.Root.localPosition = _slots[0].HomeLocalPos;
            UpdateSelectionRingImmediate(id);
            if (!play) return;
            // 镜头前保留右侧落点空间，弓和法杖朝向与弹道一致；结束后仍可拖动。
            s.CurrentYaw = -36f;
            s.UserDragYaw = s.CurrentYaw - s.FocusYaw;
            s.Root.localRotation = Quaternion.Euler(0, s.CurrentYaw, 0);
            var actor = s.Model.GetComponent<Luna.Gallery.LiveHero>();
            var skill = Luna.Player.HeroCatalog.Get(id).SkillSlots[index];
            actor.Cast(skill.SkillId, s.Root.position + s.Root.forward * 1.86f);
        }

        public void SetSelectedHero(int heroId, bool focusMode, bool playShowcase)
        {
            _selectedHeroId = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            RefreshPairs();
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
                if (s == null || s.Root == null || !s.Root.gameObject.activeSelf) continue;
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

            if (Application.isPlaying && slot.Model)
                slot.Model.GetComponent<Luna.Gallery.LiveHero>()?.Preview();
        }

        /// <summary>触发进入世界过渡动作：选中的英雄转身走向月光森林小路。</summary>
        public void BeginWalkIntoForest(int heroId)
        {
            _selectedHeroId = Mathf.Clamp(heroId, 0, _slots.Length - 1);
            RefreshPairs();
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
                if (s == null || s.Root == null || !s.Root.gameObject.activeSelf)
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
                _selectionRing.transform.localRotation = Quaternion.Euler(0, now * 8, 0);
                float radius = _isFocusMode ? .94f : 1f;
                _selectionRing.transform.localScale = Vector3.one * (radius + .014f * Mathf.Sin(now * 2.4f));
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
