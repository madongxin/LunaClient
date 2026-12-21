using UnityEngine;

namespace Luna.LoginCamp
{
    public enum CampCameraShot
    {
        OpeningSky,
        CampWide,
        LoginIdle,
        CharacterOverview,
        MaleWarriorFocus,
        FemaleWarriorFocus,
        ArcherFocus,
        EnterWorld,
        ProvingGround
    }

    /// <summary>
    /// 《月光营地》电影化多机位摄像机导演（Round 2 精修版）：
    /// - 单台主渲染相机 + 单 AudioListener，8 组精准无遮挡机位（unscaledDeltaTime 驱动）
    /// - 三分构图：主景英雄与篝火落于画面左中，明月与远处城堡立于谷口夜空，右侧暗林承接登录/详情面板
    /// </summary>
    public sealed class LoginCampCamera : MonoBehaviour
    {
        public Camera MainCamera { get; private set; }

        struct ShotPose
        {
            public Vector3 LocalPos;
            public Vector3 LookAtLocal;
            public float Fov;
        }

        ShotPose _currentPose;
        ShotPose _fromPose;
        ShotPose _targetPose;
        float _blendElapsed;
        float _blendDuration = 0.85f;
        bool _blending;

        bool _openingActive;
        float _openingElapsed;
        float _openingDuration = 4.6f;
        Transform _enterFollowTarget;
        CampCameraShot _activeShot = CampCameraShot.LoginIdle;

        public bool IsOpeningPlaying => _openingActive;
        public CampCameraShot ActiveShot => _activeShot;

        public void Initialize(LoginCampConfig cfg)
        {
            _openingDuration = cfg != null ? Mathf.Max(1.5f, cfg.openingDuration) : 4.6f;
            _blendDuration = cfg != null ? Mathf.Clamp(cfg.cameraBlendSeconds, 0.35f, 1.5f) : 0.85f;

            var camGo = new GameObject("MoonlitCampCamera");
            camGo.transform.SetParent(transform, false);
            camGo.tag = "MainCamera";
            MainCamera = camGo.AddComponent<Camera>();
            MainCamera.fieldOfView = 43f;
            MainCamera.nearClipPlane = 0.12f;
            MainCamera.farClipPlane = 360f;
            MainCamera.depth = 60f;
            MainCamera.allowHDR = true;
            MainCamera.allowMSAA = true;
            MainCamera.clearFlags = CameraClearFlags.SolidColor;
            MainCamera.backgroundColor = cfg != null ? cfg.nightSkyZenith : new Color32(10, 17, 40, 255);

            var listeners = FindObjectsOfType<AudioListener>(true);
            var hasActiveListener = false;
            for (var i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i].enabled && listeners[i].gameObject.activeInHierarchy)
                {
                    hasActiveListener = true;
                    break;
                }
            }
            if (!hasActiveListener)
                camGo.AddComponent<AudioListener>();

            _currentPose = GetShotPose(CampCameraShot.LoginIdle);
            _targetPose = _currentPose;
            ApplyPose(_currentPose, 0f);
        }

        public void StartOpening()
        {
            _openingActive = true;
            _openingElapsed = 0f;
            _activeShot = CampCameraShot.OpeningSky;
            _currentPose = GetShotPose(CampCameraShot.OpeningSky);
            ApplyPose(_currentPose, 0f);
        }

        public void SkipOpening()
        {
            if (!_openingActive)
                return;
            _openingActive = false;
            SnapToShot(CampCameraShot.LoginIdle);
        }

        public void BlendToShot(CampCameraShot shot, float customDuration = -1f)
        {
            _openingActive = false;
            _activeShot = shot;
            _fromPose = _currentPose;
            _targetPose = GetShotPose(shot);
            _blendElapsed = 0f;
            _blendDuration = customDuration > 0f ? customDuration : 0.85f;
            _blending = true;
        }

        public void SnapToShot(CampCameraShot shot)
        {
            _openingActive = false;
            _blending = false;
            _activeShot = shot;
            _currentPose = GetShotPose(shot);
            _targetPose = _currentPose;
            ApplyPose(_currentPose, 0f);
        }

        public void FocusHeroShot(int heroId, bool instant = false)
        {
            var shot = heroId < 2 ? CampCameraShot.MaleWarriorFocus
                : (heroId >= 4 ? CampCameraShot.FemaleWarriorFocus : CampCameraShot.ArcherFocus);
            if (instant)
                SnapToShot(shot);
            else
                BlendToShot(shot, 0.85f);
        }

        public void BeginEnterWorldFollow(Transform heroTransform)
        {
            _openingActive = false;
            _blending = false;
            _activeShot = CampCameraShot.EnterWorld;
            _enterFollowTarget = heroTransform;
        }

        ShotPose GetShotPose(CampCameraShot shot)
        {
            switch (shot)
            {
                case CampCameraShot.OpeningSky:
                    // 开场高机位：完整饱览明月、星空、流云、连绵群山、稳固灯火城堡与松林山谷
                    return new ShotPose
                    {
                        LocalPos = new Vector3(0.4f, 8.8f, 11.8f),
                        LookAtLocal = new Vector3(-2.2f, 10.6f, -48f),
                        Fov = 46f
                    };
                case CampCameraShot.CampWide:
                    // 营地全景：帐篷、灯笼、三名英雄、暖色篝火与远处城堡明月完美居中同框
                    return new ShotPose
                    {
                        LocalPos = new Vector3(0.15f, 3.15f, 9.85f),
                        LookAtLocal = new Vector3(0.25f, 2.00f, -4.5f),
                        Fov = 44f
                    };
                case CampCameraShot.ProvingGround:
                    return new ShotPose
                    {
                        LocalPos = new Vector3(1.91f, 1.79f, 6.70f),
                        LookAtLocal = new Vector3(1.96f, .85f, .35f),
                        Fov = 39f
                    };
                case CampCameraShot.LoginIdle:
                    // 三分法登录构图（相机朝 -Z 时，LookAt 向 -X 偏移即把营地整体推向画面左 60%！右 40% 留给登录框，零遮挡任何英雄！）
                    return new ShotPose
                    {
                        LocalPos = new Vector3(-1.65f, 2.65f, 9.85f),
                        LookAtLocal = new Vector3(-1.55f, 1.85f, -2.5f),
                        Fov = 44f
                    };
                case CampCameraShot.CharacterOverview:
                    // 选角全景：三名英雄与篝火 100% 落于画面左侧 62%，右侧详情卡完全不遮挡任何主角
                    return new ShotPose
                    {
                        LocalPos = new Vector3(-1.45f, 2.50f, 8.85f),
                        LookAtLocal = new Vector3(-1.35f, 1.50f, -1.5f),
                        Fov = 43f
                    };
                case CampCameraShot.MaleWarriorFocus:
                    // 男勇者 (2.45, 0, 0.35)：LookAt 向 -X 偏移 0.65m 将主角置于画面左中，距离 4.6m 头顶脚底完整留白
                    return new ShotPose
                    {
                        LocalPos = new Vector3(1.85f, 1.55f, 4.95f),
                        LookAtLocal = new Vector3(1.78f, 0.96f, 0.35f),
                        Fov = 33f
                    };
                case CampCameraShot.FemaleWarriorFocus:
                    // 女勇者 (-2.35, 0, 0.25)：LookAt 向 -X 偏移 0.65m 将主角置于画面左中，距离 4.6m 完整无遮挡
                    return new ShotPose
                    {
                        LocalPos = new Vector3(-2.95f, 1.55f, 4.85f),
                        LookAtLocal = new Vector3(-3.02f, 0.96f, 0.25f),
                        Fov = 33f
                    };
                case CampCameraShot.ArcherFocus:
                    // 弓箭手 (0.05, 0, -1.45)：身高已调至 0.80f，相机置于左前偏角避开篝火与两翼勇者，全身持弓清晰落于左中！
                    return new ShotPose
                    {
                        LocalPos = new Vector3(-0.78f, 1.52f, 3.10f),
                        LookAtLocal = new Vector3(-0.58f, 0.92f, -1.45f),
                        Fov = 33f
                    };
                default:
                    return new ShotPose
                    {
                        LocalPos = new Vector3(-1.65f, 2.65f, 9.85f),
                        LookAtLocal = new Vector3(-1.55f, 1.85f, -2.5f),
                        Fov = 44f
                    };
            }
        }

        void LateUpdate()
        {
            if (MainCamera == null)
                return;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (_openingActive)
            {
                _openingElapsed += dt;
                var u = Mathf.Clamp01(_openingElapsed / _openingDuration);
                var pSky = GetShotPose(CampCameraShot.OpeningSky);
                var pWide = GetShotPose(CampCameraShot.CampWide);
                var pLogin = GetShotPose(CampCameraShot.LoginIdle);

                if (u < 0.45f)
                {
                    var t = SmoothStep(u / 0.45f);
                    _currentPose = LerpPose(pSky, pWide, t);
                }
                else
                {
                    var t = SmoothStep((u - 0.45f) / 0.55f);
                    _currentPose = LerpPose(pWide, pLogin, t);
                }
                ApplyPose(_currentPose, 0f);

                if (u >= 1f)
                {
                    _openingActive = false;
                    _activeShot = CampCameraShot.LoginIdle;
                }
                return;
            }

            if (_activeShot == CampCameraShot.EnterWorld && _enterFollowTarget != null)
            {
                var h = _enterFollowTarget.localPosition;
                var desiredPos = h + new Vector3(0.95f, 2.05f, 3.85f);
                var desiredLook = h + new Vector3(-0.35f, 1.45f, -6.5f);
                var k = 1f - Mathf.Exp(-3.5f * dt);
                _currentPose.LocalPos = Vector3.Lerp(_currentPose.LocalPos, desiredPos, k);
                _currentPose.LookAtLocal = Vector3.Lerp(_currentPose.LookAtLocal, desiredLook, k);
                _currentPose.Fov = Mathf.Lerp(_currentPose.Fov, 45f, k);
                ApplyPose(_currentPose, 0f);
                return;
            }

            if (_blending)
            {
                _blendElapsed += dt;
                var u = Mathf.Clamp01(_blendElapsed / Mathf.Max(0.05f, _blendDuration));
                _currentPose = LerpPose(_fromPose, _targetPose, SmoothStep(u));
                // 职业展示沿小弧线推近，首尾速度归零，切换途中可从当前机位继续。
                if (_activeShot == CampCameraShot.MaleWarriorFocus ||
                    _activeShot == CampCameraShot.FemaleWarriorFocus || _activeShot == CampCameraShot.ArcherFocus)
                {
                    float arc = Mathf.Sin(Mathf.PI * u);
                    _currentPose.LocalPos += new Vector3(.22f, .10f, .24f) * (arc * arc);
                }
                if (u >= 1f)
                    _blending = false;
            }

            ApplyPose(_currentPose, parallaxStrength: _blending ? 0.35f : 1.0f);
        }

        void ApplyPose(ShotPose pose, float parallaxStrength)
        {
            if (MainCamera == null)
                return;
            var t = Time.unscaledTime;
            var breath = new Vector3(Mathf.Sin(t * 0.55f) * 0.03f, Mathf.Cos(t * 0.42f) * 0.02f, 0f);
            var parallax = Vector3.zero;
            if (parallaxStrength > 0.01f && Screen.width > 10 && Screen.height > 10)
            {
                var nx = Mathf.Clamp((Input.mousePosition.x / Screen.width) * 2f - 1f, -1f, 1f);
                var ny = Mathf.Clamp((Input.mousePosition.y / Screen.height) * 2f - 1f, -1f, 1f);
                parallax = new Vector3(nx * 0.14f, ny * 0.08f, 0f) * parallaxStrength;
            }

            var finalPos = pose.LocalPos + breath + parallax;
            var minGround = LoginCampEnvironment.SampleLocalGroundY(finalPos.x, finalPos.z) + 0.65f;
            if (finalPos.y < minGround)
                finalPos.y = minGround;

            MainCamera.transform.localPosition = finalPos;
            var worldLook = transform.TransformPoint(pose.LookAtLocal);
            MainCamera.transform.LookAt(worldLook, Vector3.up);
            MainCamera.fieldOfView = pose.Fov;
        }

        static float SmoothStep(float x) => x * x * (3f - 2f * x);

        static ShotPose LerpPose(ShotPose a, ShotPose b, float t)
        {
            return new ShotPose
            {
                LocalPos = Vector3.Lerp(a.LocalPos, b.LocalPos, t),
                LookAtLocal = Vector3.Lerp(a.LookAtLocal, b.LookAtLocal, t),
                Fov = Mathf.Lerp(a.Fov, b.Fov, t)
            };
        }
    }
}
