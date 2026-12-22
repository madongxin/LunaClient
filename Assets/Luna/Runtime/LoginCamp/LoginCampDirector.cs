using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Luna.Auth;
using Luna.Bootstrap;
using Luna.Network;
using Luna.Player;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 《LUNA WORLD · 月光营地》总导演与状态机协调器：
    /// - 视觉状态（Opening / LoginIdle / CharacterFocus / EnteringWorld / Loading / InGame）与服务端会话状态解耦
    /// - 通过 LunaClient.EnterWithCharacterAsync 进入存档，绝不重复发送登录请求、绝不伪造数据
    /// - 登录/进图失败时完整恢复可交互选角界面与原账号输入，杜绝黑屏卡死
    /// - 退出登录后支持无缝重返《月光营地》（不强制重复播放完整开场）
    /// </summary>
    public sealed partial class LoginCampDirector : MonoBehaviour
    {
        public static LoginCampDirector Instance { get; private set; }
        public bool IsCampOpen => _state != CampVisualState.InGame && _state != CampVisualState.Boot;
        public CampVisualState State => _state;
        public int SelectedHeroId => _selectedHeroId;

        LoginCampConfig _config;
        GameObject _campRoot;
        LoginCampEnvironment _env;
        LoginCampLighting _lighting;
        LoginCampHeroStage _heroes;
        LoginCampCamera _camera;
        LoginCampAudio _audio;
        LoginCampUi _ui;

        readonly List<Camera> _disabledSceneCameras = new List<Camera>(4);

        CampVisualState _state = CampVisualState.Boot;
        int _selectedHeroId;
        int _selectedPort = 8081;
        string _nickname = "Luna";
        string _statusText = "选择英雄或直接进入冒险世界";
        string _errorText = "";
        bool _hasPlayedOpeningOnce;
        bool _submitting;
        int _lifecycleEpoch;

        bool _draggingHero;
        float _lastMouseX;
        float _mouseDownX;
        float _mouseDownY;

        internal void ResumeWorld()
        {
            Instance = this;
            _state = CampVisualState.InGame;
        }

        public void BootAndOpen(bool playOpening = true)
        {
            Instance = this;
            _roster = null;
            _selected = null;
            LunaClient.Instance?.ForgetRoster();
            LoadSavedIdentity();
            BuildCampStageIfNeeded();

            _submitting = false;
            _errorText = "";
            _statusText = "欢迎来到 LUNA WORLD · 月光营地";
            _lifecycleEpoch++;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (playOpening && !_hasPlayedOpeningOnce)
            {
                _hasPlayedOpeningOnce = true;
                EnterState(CampVisualState.Opening);
                _ui.SetCurtainImmediate(1f, new Color(0.02f, 0.04f, 0.09f, 1f));
                _camera.StartOpening();
            }
            else
            {
                // 先设置回营时的初始遮罩，再由 LoginIdle 将目标透明度设为零，淡出后放行点击。
                _ui.SetCurtainImmediate(0.65f, new Color(0.02f, 0.04f, 0.09f, 1f));
                EnterState(CampVisualState.LoginIdle);
                _camera.SnapToShot(CampCameraShot.ProvingGround);
            }

            if (_state == CampVisualState.Opening)
            {
                _heroes.SetSelectedHero(_selectedHeroId, focusMode: false, playShowcase: false);
                _lighting.FocusHero(_heroes.GetHeroLocalPos(_selectedHeroId), focused: false);
            }
            _audio.ResetVolume();
            SyncUi();
        }

        void LoadSavedIdentity()
        {
            _selectedHeroId = (int)LocalIdentityStore.LoadHeroId();
            var stored = LocalIdentityStore.Load();
            var launchArgs = LunaClient.Instance != null ? LunaClient.Instance.LaunchArgs : null;
            if (!string.IsNullOrEmpty(stored.DisplayName))
                _nickname = stored.DisplayName;
            else if (launchArgs != null && !string.IsNullOrEmpty(launchArgs.DisplayName))
                _nickname = launchArgs.DisplayName;

            if (stored.Port == 8081 || stored.Port == 8083)
                _selectedPort = stored.Port;
        }

        void BuildCampStageIfNeeded()
        {
            if (_campRoot != null)
                return;

            _config = LoginCampConfig.Load();
            var origin = _config != null ? _config.stageWorldOrigin : new Vector3(0f, 520f, 0f);

            // 暂时关闭原白昼场景相机，离开营地时还原
            _disabledSceneCameras.Clear();
            var cams = FindObjectsOfType<Camera>();
            for (var i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].enabled)
                {
                    cams[i].enabled = false;
                    _disabledSceneCameras.Add(cams[i]);
                }
            }

            _campRoot = new GameObject("__MoonlitCampRoot");
            _campRoot.transform.position = origin;

            var envGo = new GameObject("Environment");
            envGo.transform.SetParent(_campRoot.transform, false);
            _env = envGo.AddComponent<LoginCampEnvironment>();
            _env.Build(_config);

            var lightGo = new GameObject("Lighting");
            lightGo.transform.SetParent(_campRoot.transform, false);
            _lighting = lightGo.AddComponent<LoginCampLighting>();
            _lighting.Setup(_config, _env.CampFireLocalPos, _env.LanternLightLocalPos);

            var heroGo = new GameObject("Heroes");
            heroGo.transform.SetParent(_campRoot.transform, false);
            _heroes = heroGo.AddComponent<LoginCampHeroStage>();
            _heroes.Build(_config);
            _heroes.OnFootstep = () => _audio?.PlayFootstep();

            var camGo = new GameObject("Cameras");
            camGo.transform.SetParent(_campRoot.transform, false);
            _camera = camGo.AddComponent<LoginCampCamera>();
            _camera.Initialize(_config);

            var audGo = new GameObject("Audio");
            audGo.transform.SetParent(_campRoot.transform, false);
            _audio = audGo.AddComponent<LoginCampAudio>();
            _audio.Initialize(_config);

            var uiGo = new GameObject("CampUiBridge");
            uiGo.transform.SetParent(_campRoot.transform, false);
            _ui = uiGo.AddComponent<LoginCampUi>();
            _ui.Build();
            _ui.OnExhibit = (hero, index, play) =>
            {
                if (_state != CampVisualState.LoginIdle || _submitting) return;
                _heroes.Exhibit(hero, index, play);
                _lighting.FocusHero(_heroes.GetHeroLocalPos(hero), true);
                if (play) _audio?.PlayHeroShowcase(hero);
            };
            _ui.OnSkipOpening = HandleSkipOpening;
            _ui.OnAuthenticate = Authenticate;
            _ui.OnChoose = Choose;
            _ui.OnDelete = DeleteSelected;
            _ui.OnRefresh = () => _ = RunRoster(c => c.ListCharactersAsync(), _selected?.PlayerId ?? 0);
            _ui.OnSignOut = HandleBackToLogin;
            _ui.OnBackToLogin = () => { if (!_submitting && _roster != null) PresentRoster(); };
            _ui.OnSelectHero = hid => FocusHero(hid, playShowcase: true);
            _ui.OnSelectServerPort = port =>
            {
                if (_submitting) return;
                _selectedPort = port;
                _audio?.PlayUiClick();
                SyncUi();
            };
            _ui.OnNicknameChanged = name => _nickname = name;
            _ui.OnStartAdventure = SubmitCharacter;
        }

        void TeardownCampStage()
        {
            if (_lighting != null)
                _lighting.RestoreSceneAtmosphere();

            for (var i = 0; i < _disabledSceneCameras.Count; i++)
            {
                if (_disabledSceneCameras[i] != null)
                    _disabledSceneCameras[i].enabled = true;
            }
            _disabledSceneCameras.Clear();

            if (_campRoot != null)
            {
                Destroy(_campRoot);
                _campRoot = null;
            }
            _env = null;
            _lighting = null;
            _heroes = null;
            _camera = null;
            _audio = null;
            _ui = null;
        }

        void OnDestroy()
        {
            _lifecycleEpoch++;
            TeardownCampStage();
            if (Instance == this)
                Instance = null;
        }

        void EnterState(CampVisualState next)
        {
            _state = next;
            _ui?.SetState(next);
            if (next == CampVisualState.LoginIdle)
            {
                _camera?.BlendToShot(CampCameraShot.ProvingGround, .75f);
                _ui?.Exhibit(_selectedHeroId, 0, false);
            }
        }

        void HandleSkipOpening()
        {
            if (_state != CampVisualState.Opening)
                return;
            _camera?.SkipOpening();
            EnterState(CampVisualState.LoginIdle);
            _audio?.PlayUiClick();
            SyncUi();
        }

        void HandleBackToLogin()
        {
            if (_submitting)
                return;
            LunaClient.Instance?.ForgetRoster();
            _selected = null;
            _roster = null;
            _statusText = "请选择登录方式";
            _errorText = "";
            EnterState(CampVisualState.LoginIdle);
            _audio?.PlayUiClick();
            SyncUi();
        }

        public void FocusHero(int heroId, bool playShowcase)
        {
            if (_submitting)
                return;
            if (_roster == null) return;
            _selectedHeroId = (int)HeroCatalog.NormalizeHeroId(heroId);
            _errorText = "";
            var def = HeroCatalog.Get(_selectedHeroId);
            _statusText = $"已聚焦：{def.DisplayName}（{def.ProfessionName}），起名后点击“创建角色”";

            EnterState(CampVisualState.CharacterFocus);
            _heroes?.SetSelectedHero(_selectedHeroId, focusMode: true, playShowcase: playShowcase);
            _camera?.FocusHeroShot(_selectedHeroId);
            _lighting?.FocusHero(_heroes != null ? _heroes.GetHeroLocalPos(_selectedHeroId) : Vector3.zero, true);
            if (playShowcase)
                _audio?.PlayHeroShowcase(_selectedHeroId);
            else
                _audio?.PlayUiClick();
            SyncUi();
        }

        void Update()
        {
            if (_state == CampVisualState.InGame || _state == CampVisualState.Boot)
                return;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // 开场动画自动结束检测 + 任意键/点击跳过
            if (_state == CampVisualState.Opening)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                    Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Escape) ||
                    (Input.GetMouseButtonDown(0) && !LunaUiRoot.IsPointerOverUi()))
                {
                    HandleSkipOpening();
                    return;
                }
                if (_camera != null && !_camera.IsOpeningPlaying)
                {
                    EnterState(CampVisualState.LoginIdle);
                    SyncUi();
                }
                return;
            }

            if (_submitting)
                return;

            // 3D 营地交互：点击英雄直选 & 按住左键拖拽 360° 旋转
            if ((_state == CampVisualState.LoginIdle || _state == CampVisualState.CharacterFocus ||
                 _state == CampVisualState.CharacterOverview))
            {
                if (Input.GetMouseButtonDown(0) && !LunaUiRoot.IsPointerOverUi())
                {
                    _draggingHero = true;
                    _lastMouseX = Input.mousePosition.x;
                    _mouseDownX = Input.mousePosition.x;
                    _mouseDownY = Input.mousePosition.y;
                }
                else if (Input.GetMouseButtonUp(0) && _draggingHero)
                {
                    _draggingHero = false;
                    var moved = Mathf.Abs(Input.mousePosition.x - _mouseDownX) +
                                Mathf.Abs(Input.mousePosition.y - _mouseDownY);
                    // 轻量点击 -> 3D 射线拾取英雄
                    if (_state == CampVisualState.CharacterFocus && moved < 8f && _camera != null && _heroes != null &&
                        _heroes.TryPickHeroAtScreenPoint(_camera.MainCamera, Input.mousePosition, out var picked))
                    {
                        FocusHero(picked, playShowcase: true);
                    }
                }

                if (_draggingHero && (_state == CampVisualState.CharacterFocus || _state == CampVisualState.LoginIdle))
                {
                    var dx = Input.mousePosition.x - _lastMouseX;
                    _lastMouseX = Input.mousePosition.x;
                    _heroes?.AddDragYaw(-dx * 0.55f);
                }
            }

            // Enter 快捷键确认（输入法未占用时）
            if (_state == CampVisualState.LoginIdle && _ui.HandlesKeyboard) return;
            if (!LunaUiRoot.IsTypingInInput() &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                if (_state == CampVisualState.LoginIdle)
                    _ui.SubmitLogin();
                else if (_state == CampVisualState.CharacterFocus)
                    SubmitCharacter();
            }
        }

        async Task BeginEnterWorldAsync()
        {
            if (_submitting)
                return;
            _submitting = true;
            var epoch = _lifecycleEpoch;
            _errorText = "";

            var cleanName = _selected.Name;
            var client = LunaClient.Instance;
            if (client != null && client.LaunchArgs != null)
                client.LaunchArgs.DisplayName = cleanName;

            _audio?.PlayUiConfirm();
            SyncUi();

            try
            {
                // 1. 电影感离营转场：UI 淡出 -> 英雄转身走入月光林间小路 -> 镜头缓慢跟进身后
                EnterState(CampVisualState.EnteringWorld);
                _heroes?.BeginWalkIntoForest(_selectedHeroId);
                _camera?.BeginEnterWorldFollow(_heroes?.GetHeroTransform(_selectedHeroId));
                _audio?.FadeOut();

                await DelayUnscaledAsync(0.90f, epoch).ConfigureAwait(true);
                if (epoch != _lifecycleEpoch) return;

                // 2. 月光迷雾平滑淡入并调用真实登录与进图链路（绝不重复发包、绝不伪造数据）
                EnterState(CampVisualState.Loading);
                _ui?.FadeCurtainTo(0.96f, new Color(0.05f, 0.10f, 0.19f, 1f),
                    "正在穿越月光迷雾，验证身份并进入世界...");

                if (client == null || client.IsOnMap)
                    throw new InvalidOperationException("当前会话无法进入角色");
                await client.EnterWithCharacterAsync(_selected);
                if (epoch != _lifecycleEpoch) return;
                PlayerPrefs.SetString("Luna.LastCharacter." + _roster.AccountId, _selected.PlayerId.ToString());
                PlayerPrefs.Save();

                // 3. 登录成功：以服务端权威 HeroId 为准，清理营地释放内存，平滑淡出进入大世界
                var confirmedHero = (client != null && client.Session.Attributes.FromServer)
                    ? (int)HeroCatalog.NormalizeHeroId((int)client.Session.Attributes.HeroId)
                    : _selectedHeroId;
                _selectedHeroId = confirmedHero;
                LocalIdentityStore.SaveHeroId((uint)confirmedHero);

                // 先在迷雾遮挡下恢复白昼大世界并生成主角
                _state = CampVisualState.InGame;
                TeardownCampStage();

                var scenePlayer = FindObjectOfType<PlayableScenePlayer>();
                if (scenePlayer != null)
                    scenePlayer.SpawnOrSwitchHero(confirmedHero);

                var runtimeUi = FindObjectOfType<LunaRuntimeUi>();
                runtimeUi?.PrepareExploreGameplay();

                LunaUiPopup.ShowToast($"欢迎踏入 LUNA WORLD，{cleanName}！", LunaTheme.Gold);
            }
            catch (Exception ex)
            {
                if (epoch == _lifecycleEpoch)
                    RecoverFromEnterFailure("进入世界失败：" + ex.Message);
            }
            finally
            {
                _submitting = false;
            }
        }

        void RecoverFromEnterFailure(string reason)
        {
            _submitting = false;
            _errorText = reason;
            _statusText = "请检查网络或切换区服后重试";
            _heroes?.CancelWalkAndResetHero();
            _audio?.ResetVolume();
            _ui?.FadeCurtainTo(0f, Color.black, null);
            _selected = null;
            _roster = null;
            LunaClient.Instance?.ForgetRoster();
            EnterState(CampVisualState.LoginIdle);
            SyncUi();
            LunaUiPopup.ShowToast(reason, LunaTheme.Crimson);
        }

        void SyncUi()
        {
            _ui?.SyncData(_selectedHeroId, _selectedPort, _nickname, _submitting, _statusText, _errorText);
        }

        async Task DelayUnscaledAsync(float seconds, int expectedEpoch)
        {
            var end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end && expectedEpoch == _lifecycleEpoch)
                await Task.Yield();
        }
    }
}
