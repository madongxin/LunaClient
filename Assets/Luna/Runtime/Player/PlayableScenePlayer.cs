using Luna.Bootstrap;
using Luna.Map;
using Luna.UI;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Luna.Player
{
    /// <summary>
    /// Spawns a playable character into imported environment scenes.
    /// Prefers store Humanoid PlayerHumanoid, then Mixamo, then Starter Assets armature.
    /// Input is driven with UnityEngine.Input so Luna.Runtime does not reference Input System.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayableScenePlayer : MonoBehaviour
    {
        const string FpsPlayerPath = "Assets/FPS/Prefabs/Player.prefab";
        const float HintSeconds = 8f;
        static readonly string[] ExploreScenes = { "TerrainDemoScene", "demoScene_free", MoonVault.SceneName };
        static readonly string[] ArmaturePaths =
        {
            "Assets/Luna/Prefabs/PlayerTinyHero.prefab",
            "Assets/Luna/Prefabs/PlayerHumanoid.prefab",
            "Assets/Mixamo/Prefabs/PlayerMixamo.prefab",
            "Assets/StarterAssets/ThirdPersonController/Prefabs/PlayerArmature.prefab",
            "Assets/StarterAssets/ThirdPersonController/Prefabs/NestedParent/PlayerArmature.prefab",
            "Assets/Starter Assets/ThirdPersonController/Prefabs/PlayerArmature.prefab"
        };
        static readonly string[] FollowCameraPaths =
        {
            "Assets/StarterAssets/ThirdPersonController/Prefabs/PlayerFollowCamera.prefab",
            "Assets/Starter Assets/ThirdPersonController/Prefabs/PlayerFollowCamera.prefab"
        };
        static readonly string[] MainCameraPaths =
        {
            "Assets/StarterAssets/ThirdPersonController/Prefabs/MainCamera.prefab",
            "Assets/StarterAssets/ThirdPersonController/Prefabs/NestedParent/MainCamera.prefab",
            "Assets/Starter Assets/ThirdPersonController/Prefabs/MainCamera.prefab"
        };

        float _hintUntil;
        bool _thirdPerson;
        bool _spawned;
        int _currentHeroId = -1;
        LunaClient _subscribedClient;
        Component _starterInput;
        Behaviour _playerInput;
        FreeOrbitCamera _freeOrbitCam;
        GameObject _activePlayer;
        GameObject _mainCamGo;
        string _modeHint = "自由视角";
        readonly System.Collections.Generic.List<GameObject> _keep = new System.Collections.Generic.List<GameObject>();

        public static bool IsExploreScene => IsExploreSceneName(SceneManager.GetActiveScene().name);

        public static bool UsesHoldToLook => IsExploreScene;

        public static bool SceneUsesFpsLook
        {
            get
            {
                if (UsesHoldToLook)
                    return false;
                return SceneManager.GetActiveScene().name == "MainScene";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach(SceneManager.GetActiveScene());
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryAttach(scene);
        }

        static void TryAttach(Scene scene)
        {
            if (!IsExploreSceneName(scene.name))
                return;
            if (FindObjectOfType<PlayableScenePlayer>() != null)
                return;
            if (FindObjectOfType<PlayerCharacterController>() != null)
                return;

            var go = new GameObject("PlayableScenePlayer");
            go.AddComponent<PlayableScenePlayer>();
        }

        public static bool IsExploreSceneName(string name)
        {
            for (var i = 0; i < ExploreScenes.Length; i++)
            {
                if (ExploreScenes[i] == name)
                    return true;
            }

            return false;
        }

        void Start()
        {
            if (FindObjectOfType<GameFlowManager>() == null)
                new GameObject("GameFlowManager").AddComponent<GameFlowManager>();

            StopCinematics();

            // If CharacterSelectLoginFlow is open, wait for the player to pick a hero & login
            if (CharacterSelectLoginFlow.IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            EnsureProfileSubscription();
            var initialHero = LunaClient.Instance != null && LunaClient.Instance.Session.HasIdentity
                ? (int)LunaClient.Instance.Session.Attributes.HeroId
                : (int)Luna.Auth.LocalIdentityStore.LoadHeroId();
            SpawnOrSwitchHero(initialHero);
        }

        void OnDestroy()
        {
            if (_subscribedClient != null)
            {
                _subscribedClient.ProfileUpdated -= OnServerProfileUpdated;
                _subscribedClient = null;
            }
        }

        void EnsureProfileSubscription()
        {
            var client = LunaClient.Instance;
            if (client == null || client == _subscribedClient)
                return;
            if (_subscribedClient != null)
                _subscribedClient.ProfileUpdated -= OnServerProfileUpdated;
            _subscribedClient = client;
            _subscribedClient.ProfileUpdated += OnServerProfileUpdated;
        }

        void OnServerProfileUpdated(PlayerAttributeSnapshot attrs)
        {
            if (!_spawned || CharacterSelectLoginFlow.IsOpen)
                return;
            var serverHero = (int)HeroCatalog.NormalizeHeroId((int)attrs.HeroId);
            if (_currentHeroId != serverHero)
                SpawnOrSwitchHero(serverHero);
        }

        // 角色切换不能沿用前一个角色的位置或输入控制器。
        public void ReleaseForCamp()
        {
            GetComponent<WorldDaybreak>()?.Leave();
            _spawned = false;
            _currentHeroId = -1;
            if (_activePlayer != null)
            {
                _activePlayer.SetActive(false);
                _keep.Remove(_activePlayer);
                Destroy(_activePlayer);
                _activePlayer = null;
            }
            _starterInput = null;
            _playerInput = null;
        }

        public void SpawnOrSwitchGender(bool isFemale) => SpawnOrSwitchHero(isFemale ? 1 : 0);

        public void SpawnOrSwitchHero(int heroId)
        {
            heroId = (int)HeroCatalog.NormalizeHeroId(heroId);
            _currentHeroId = heroId;
            var prevYaw = 0f;
            var prevPitch = 18f;
            var prevDist = 7.2f;
            var hadCam = _freeOrbitCam != null;
            if (hadCam)
            {
                prevYaw = _freeOrbitCam.Yaw;
                prevPitch = _freeOrbitCam.Pitch;
                prevDist = _freeOrbitCam.Distance;
            }

            Pose spawn;
            if (_activePlayer != null)
            {
                spawn = new Pose(_activePlayer.transform.position, _activePlayer.transform.rotation);
                _keep.Remove(_activePlayer);
                Destroy(_activePlayer);
                _activePlayer = null;
                _starterInput = null;
                _playerInput = null;
            }
            else
            {
                spawn = ResolveSpawn();
            }

            _thirdPerson = TrySpawnThirdPerson(spawn, heroId, hadCam, prevYaw, prevPitch, prevDist);
            if (!_thirdPerson)
                SpawnFpsPlayer(spawn);

            DisableSceneCameras();
            StopCinematics();

            var ui = FindObjectOfType<LunaRuntimeUi>();
            ui?.PrepareExploreGameplay();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (_activePlayer && gameObject.scene.name == "TerrainDemoScene")
            {
                if (!TryGetComponent<WorldDaybreak>(out var look))
                    look = gameObject.AddComponent<WorldDaybreak>();
                look.Enter(_activePlayer.transform);
            }
            _spawned = true;
            _hintUntil = Time.unscaledTime + HintSeconds;
        }

        void Update()
        {
            EnsureProfileSubscription();
            if (!_spawned || CharacterSelectLoginFlow.IsOpen)
                return;
            DriveStarterMove();
            SyncLookCursor();
        }

        void SyncLookCursor()
        {
            if (!_thirdPerson || _freeOrbitCam != null)
                return;
            if (CursorCapture.BlocksGameInput || Input.GetKey(KeyCode.Escape))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            var holdLook = Input.GetMouseButton(1);
            Cursor.lockState = holdLook ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !holdLook;
        }

        string _skillHint = "Q/1 剑气斩 | 2 冰霜爆裂 | 3 暴风旋风 | 4/R 陨星天火";

        void OnGUI()
        {
            if (Time.unscaledTime > _hintUntil || LunaGameHud.Instance != null)
                return;
            var freeState = _freeOrbitCam != null && _freeOrbitCam.ContinuousFreeLook ? "自由转动(开)" : "按住右键拖转";
            var text = _modeHint + "    [" + freeState + " / V切换]    滚轮缩放视距    WASD移动    空格跳跃\n" +
                       _skillHint + "  |  F2 联调面板";
            GUI.Label(new Rect(18f, Screen.height - 64f, 920f, 48f), text);
        }

        const float HeroRuntimeScaleMultiplier = 2.0f;

        bool TrySpawnThirdPerson(Pose spawn, int heroId, bool keepCamAngles = false,
            float camYaw = 0f, float camPitch = 18f, float camDist = 10.0f)
        {
            var heroDef = HeroCatalog.Get(heroId);
            var isFemale = heroDef.Gender == 1 && !heroDef.UsesArcherPresentation;
            var armaturePrefab = CharacterSelectLoginFlow.ResolveHeroPrefab(isFemale)
                                 ?? LoadFromCatalog(c => c.thirdPersonArmature)
                                 ?? LoadEditorPrefab(ArmaturePaths);
            var followPrefab = LoadFromCatalog(c => c.thirdPersonFollowCamera) ?? LoadEditorPrefab(FollowCameraPaths);
            var mainPrefab = LoadFromCatalog(c => c.thirdPersonMainCamera) ?? LoadEditorPrefab(MainCameraPaths);
            if (armaturePrefab == null)
                return false;

            var tagged = GameObject.FindGameObjectsWithTag("MainCamera");
            for (var i = 0; i < tagged.Length; i++)
            {
                if (tagged[i] != null && tagged[i] != _mainCamGo)
                    tagged[i].tag = "Untagged";
            }

            if (_mainCamGo == null)
            {
                if (mainPrefab != null)
                {
                    _mainCamGo = Instantiate(mainPrefab);
                    _mainCamGo.name = "PlayerMainCamera";
                    _keep.Add(_mainCamGo);
                    var cam = _mainCamGo.GetComponentInChildren<Camera>();
                    if (cam != null)
                    {
                        cam.farClipPlane = 8000f;
                        cam.fieldOfView = 58f;
                    }
                    // Disable CinemachineBrain so our FreeOrbitCamera drives the main camera smoothly without fighting
                    var brain = _mainCamGo.GetComponent("CinemachineBrain") as Behaviour;
                    if (brain != null)
                        brain.enabled = false;
                }
                else
                {
                    _mainCamGo = new GameObject("PlayerMainCamera");
                    var cam = _mainCamGo.AddComponent<Camera>();
                    cam.farClipPlane = 8000f;
                    cam.fieldOfView = 58f;
                    _mainCamGo.AddComponent<AudioListener>();
                    _keep.Add(_mainCamGo);
                }
            }

            _mainCamGo.tag = "MainCamera";
            var activeCam = _mainCamGo.GetComponentInChildren<Camera>(true);
            if (activeCam != null)
                activeCam.enabled = true;
            var activeListener = _mainCamGo.GetComponentInChildren<AudioListener>(true);
            if (activeListener != null)
                activeListener.enabled = true;

            GameObject follow = null;
            if (followPrefab != null && _mainCamGo == null)
            {
                follow = Instantiate(followPrefab);
                follow.name = "PlayerFollowCamera";
                _keep.Add(follow);
                SetFarClip(follow, 8000f);
            }

            var player = Instantiate(armaturePrefab, spawn.position, spawn.rotation);
            player.name = armaturePrefab.name;
            player.transform.localScale = armaturePrefab.transform.localScale * HeroRuntimeScaleMultiplier;
            _activePlayer = player;
            _keep.Add(player);
            _starterInput = player.GetComponent("StarterAssetsInputs");
            SetInputField("cursorInputForLook", false);
            SetInputField("cursorLocked", false);
            // 保留原有控制器、相机跟随骨骼和碰撞体，仅替换可见模型。
            foreach (var old in player.GetComponentsInChildren<Renderer>(true))
                old.forceRenderingOff = true;
            Luna.Gallery.LiveHero.Attach(player.transform,heroDef.HeroId,2.35f,true);
            _modeHint = "自由视角 · " + heroDef.DisplayName + " (" + heroDef.ProfessionName + ")";
            _skillHint = heroDef.KeyHintSummary;

            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
                controller.stepOffset = Mathf.Max(controller.stepOffset, 0.65f);
                player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                controller.enabled = true;
            }

            var tp = player.GetComponent("ThirdPersonController") as MonoBehaviour;
            if (tp != null)
            {
                var layers = tp.GetType().GetField("GroundLayers");
                if (layers != null)
                    layers.SetValue(tp, (LayerMask)(-1));
                // Server move_speed is 10 m/s. Faster than that is pulled back.
                SetFloat(tp, "MoveSpeed", 10f);
                SetFloat(tp, "SprintSpeed", 10f);
            }

            var playerInput = player.GetComponent("PlayerInput") as Behaviour;
            _playerInput = playerInput;
            if (playerInput != null)
            {
                playerInput.enabled = true;
                var activate = playerInput.GetType().GetMethod("ActivateInput");
                activate?.Invoke(playerInput, null);
            }

            if (_mainCamGo != null)
            {
                _freeOrbitCam = _mainCamGo.GetComponent<FreeOrbitCamera>() ?? _mainCamGo.AddComponent<FreeOrbitCamera>();
                var vault = gameObject.scene.name == MoonVault.SceneName;
                if (vault)
                {
                    _freeOrbitCam.MinPitch = 7f;
                    _freeOrbitCam.MaxPitch = 67f;
                    _freeOrbitCam.MinDistance = 6f;
                    _freeOrbitCam.MaxDistance = 20f;
                    _freeOrbitCam.TargetOffset = new Vector3(0, 1.95f, 0);
                    if (activeCam) activeCam.clearFlags = CameraClearFlags.Skybox;
                }
                _freeOrbitCam.Initialize(player.transform,
                    keepCamAngles ? camYaw : vault ? 90f : spawn.rotation.eulerAngles.y,
                    keepCamAngles ? camPitch : vault ? 20f : 18f,
                    keepCamAngles ? camDist : vault ? 13.4f : 10.0f);
            }

            if (follow != null)
            {
                var camRoot = FindNamed(player.transform, "PlayerCameraRoot");
                BindCinemachineFollow(follow, camRoot != null ? camRoot : player.transform);
            }

            Debug.Log("[PlayableScenePlayer] third-person free-orbit camera attached at " + spawn.position);
            return true;
        }

        void DriveStarterMove()
        {
            if (_starterInput == null)
                return;
            if (CursorCapture.BlocksGameInput || LunaUiRoot.IsTypingInInput())
            {
                var axisMap=Vector2.zero;
                if (FieldPath.Target!=null && _activePlayer && LunaUiRoot.Instance && LunaUiRoot.Instance.OnlyFieldMap &&
                    !LunaUiRoot.IsTypingInInput() && !LunaUiPopup.HasModalOpen)
                {
                    bool manual=Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.A)||Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.D)||
                        Input.GetKey(KeyCode.UpArrow)||Input.GetKey(KeyCode.DownArrow)||Input.GetKey(KeyCode.LeftArrow)||Input.GetKey(KeyCode.RightArrow);
                    axisMap=FieldPath.Move(_activePlayer.transform.position,manual);
                }
                CallInput("MoveInput", axisMap);
                CallInput("JumpInput", false);
                CallInput("SprintInput", false);
                CallInput("LookInput", Vector2.zero);
                return;
            }

            var x = 0f;
            var y = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow))
                x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow))
                x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow))
                y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))
                y += 1f;

#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var drive = Luna.LoginCamp.SixHeroProbe.DriveAxis();
            if (drive.sqrMagnitude > .01f && Camera.main)
            {
                var local = Quaternion.Euler(0,-Camera.main.transform.eulerAngles.y,0)*drive;
                x=local.x;
                y=local.z;
            }
#endif
            var combat = Luna.Combat.PlayerCombatController.Instance;
            var axis = Vector2.zero;
            var roll = combat && combat.RollMovement(out axis);
            if(combat && combat.Braced)
            {
                CallInput("MoveInput",Vector2.zero);
                CallInput("JumpInput",false);
                CallInput("SprintInput",false);
                return;
            }
            var auto=FieldPath.Move(_activePlayer.transform.position,roll||x!=0||y!=0);
            if(auto.sqrMagnitude>.01f){x=auto.x;y=auto.y;}
            CallInput("MoveInput", roll ? axis : new Vector2(x, y));
            CallInput("JumpInput", !roll && Input.GetKey(KeyCode.Space));
            CallInput("SprintInput", roll || Input.GetKey(KeyCode.LeftShift));
            if (_freeOrbitCam == null)
                DriveStarterLook();
            else
                CallInput("LookInput", Vector2.zero);
        }

        void DriveStarterLook()
        {
            if (!Input.GetMouseButton(1))
            {
                CallInput("LookInput", Vector2.zero);
                return;
            }

            var dx = Input.GetAxis("Mouse X");
            var dy = Input.GetAxis("Mouse Y");
            if (Mathf.Abs(dx) < 0.0005f && Mathf.Abs(dy) < 0.0005f)
            {
                CallInput("LookInput", Vector2.zero);
                return;
            }

            var look = new Vector2(dx, -dy) * 12f;
            if (!IsKeyboardMouseScheme())
                look /= Mathf.Max(Time.deltaTime, 0.0001f);
            CallInput("LookInput", look);
        }

        bool IsKeyboardMouseScheme()
        {
            if (_playerInput == null)
                return false;
            var prop = _playerInput.GetType().GetProperty("currentControlScheme");
            var scheme = prop != null ? prop.GetValue(_playerInput, null) as string : null;
            return scheme == "KeyboardMouse";
        }

        void CallInput(string method, object arg)
        {
            var type = _starterInput.GetType();
            var mi = type.GetMethod(method);
            if (mi != null)
                mi.Invoke(_starterInput, new[] { arg });
        }

        void SetInputField(string name, object value)
        {
            if (_starterInput == null)
                return;
            var field = _starterInput.GetType().GetField(name);
            if (field != null)
                field.SetValue(_starterInput, value);
        }

        static void SetFloat(MonoBehaviour behaviour, string name, float value)
        {
            var field = behaviour.GetType().GetField(name);
            if (field != null)
                field.SetValue(behaviour, value);
        }

        void SpawnFpsPlayer(Pose spawn)
        {
            var prefab = LoadFromCatalog(c => c.playerPrefab) ?? LoadEditorPrefab(new[] { FpsPlayerPath });
            if (prefab == null)
            {
                Debug.LogError("[PlayableScenePlayer] missing player prefab");
                return;
            }

            var instance = Instantiate(prefab, spawn.position, spawn.rotation);
            instance.name = "Player";
            _keep.Add(instance);
            var player = instance.GetComponent<PlayerCharacterController>();
            if (player != null)
            {
                player.KillHeight = -10000f;
                player.RecievesFallDamage = false;
                if (player.PlayerCamera != null)
                    player.PlayerCamera.farClipPlane = 8000f;
            }

            var health = instance.GetComponent<Health>();
            if (health != null)
                health.Invincible = true;

            var controller = instance.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
                instance.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                controller.enabled = true;
            }

            Debug.Log("[PlayableScenePlayer] FPS player at " + spawn.position + " (Starter Assets not imported yet)");
        }

        static PlayablePlayerCatalog Catalog => Resources.Load<PlayablePlayerCatalog>("PlayablePlayerCatalog");

        static GameObject LoadFromCatalog(System.Func<PlayablePlayerCatalog, GameObject> pick)
        {
            var catalog = Catalog;
            return catalog != null ? pick(catalog) : null;
        }

        static GameObject LoadEditorPrefab(string[] paths)
        {
#if UNITY_EDITOR
            for (var i = 0; i < paths.Length; i++)
            {
                var loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
                if (loaded != null)
                    return loaded;
            }
#endif
            return null;
        }

        static Transform FindNamed(Transform root, string name)
        {
            if (root.name == name)
                return root;
            for (var i = 0; i < root.childCount; i++)
            {
                var found = FindNamed(root.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }

        static void BindCinemachineFollow(GameObject followCamera, Transform target)
        {
            if (followCamera == null || target == null)
                return;
            var behaviours = followCamera.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < behaviours.Length; i++)
            {
                var behaviour = behaviours[i];
                if (behaviour == null)
                    continue;
                var type = behaviour.GetType();
                var typeName = type.Name;
                if (typeName != "CinemachineVirtualCamera" &&
                    typeName != "CinemachineCamera" &&
                    typeName != "CinemachineFreeLook")
                    continue;

                var follow = type.GetProperty("Follow");
                if (follow != null && follow.CanWrite)
                    follow.SetValue(behaviour, target, null);

                var lookAt = type.GetProperty("LookAt");
                if (lookAt != null && lookAt.CanWrite)
                    lookAt.SetValue(behaviour, target, null);

                var targetProp = type.GetProperty("Target");
                if (targetProp != null)
                {
                    var current = targetProp.GetValue(behaviour, null);
                    var trackingProp = targetProp.PropertyType.GetProperty("TrackingTarget");
                    var trackingField = targetProp.PropertyType.GetField("TrackingTarget");
                    if (trackingProp != null && trackingProp.CanWrite)
                    {
                        trackingProp.SetValue(current, target, null);
                        if (targetProp.CanWrite)
                            targetProp.SetValue(behaviour, current, null);
                    }
                    else if (trackingField != null)
                    {
                        trackingField.SetValue(current, target);
                        if (targetProp.CanWrite)
                            targetProp.SetValue(behaviour, current, null);
                    }
                }
            }
        }

        static void SetFarClip(GameObject root, float far)
        {
            var behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (var i = 0; i < behaviours.Length; i++)
            {
                var behaviour = behaviours[i];
                if (behaviour == null)
                    continue;
                var lensField = behaviour.GetType().GetField("m_Lens");
                if (lensField == null)
                    continue;
                var lens = lensField.GetValue(behaviour);
                if (lens == null)
                    continue;
                var farField = lens.GetType().GetField("FarClipPlane");
                if (farField == null)
                    continue;
                farField.SetValue(lens, far);
                lensField.SetValue(behaviour, lens);
            }
        }

        void DisableSceneCameras()
        {
            var cameras = FindObjectsOfType<Camera>();
            for (var i = 0; i < cameras.Length; i++)
            {
                var camera = cameras[i];
                if (camera == null || ShouldKeep(camera.transform))
                    continue;
                camera.enabled = false;
                var listener = camera.GetComponent<AudioListener>();
                if (listener != null)
                    listener.enabled = false;
            }
        }

        void StopCinematics()
        {
            var directors = FindObjectsOfType<PlayableDirector>();
            for (var i = 0; i < directors.Length; i++)
            {
                if (ShouldKeep(directors[i].transform))
                    continue;
                directors[i].Stop();
                directors[i].enabled = false;
            }

            var cameras = FindObjectsOfType<Camera>();
            for (var i = 0; i < cameras.Length; i++)
            {
                if (ShouldKeep(cameras[i].transform))
                    continue;
                var brain = cameras[i].GetComponent("CinemachineBrain") as Behaviour;
                if (brain != null)
                    brain.enabled = false;
            }

            var virtualCameras = GameObject.Find("VirtualCameras");
            if (virtualCameras != null && !ShouldKeep(virtualCameras.transform))
                virtualCameras.SetActive(false);
        }

        bool ShouldKeep(Transform t)
        {
            for (var i = 0; i < _keep.Count; i++)
            {
                if (_keep[i] != null && t.IsChildOf(_keep[i].transform))
                    return true;
            }

            return false;
        }

        static Pose ResolveSpawn()
        {
            var client = Luna.Bootstrap.LunaClient.Instance;
            if (client != null && client.HasPendingSpawn && client.PendingSpawnFromServer)
            {
                return new Pose(client.PendingSpawn, Quaternion.Euler(0f, client.PendingSpawnYaw, 0f));
            }

            var marker = FindObjectOfType<LunaSpawnPoint>();
            if (marker != null)
                return new Pose(marker.transform.position, Quaternion.Euler(0f, marker.yaw, 0f));

            var yaw = 0f;
            var xz = Vector3.zero;
            var cam = Camera.main;
            if (cam == null)
            {
                var cameras = FindObjectsOfType<Camera>();
                if (cameras.Length > 0)
                    cam = cameras[0];
            }

            if (cam != null)
            {
                xz = cam.transform.position;
                yaw = cam.transform.eulerAngles.y;
            }

            var terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                var origin = terrain.GetPosition();
                var size = terrain.terrainData != null ? terrain.terrainData.size : new Vector3(32f, 0f, 32f);
                if (cam == null)
                    xz = origin + new Vector3(size.x * 0.5f, 0f, size.z * 0.5f);

                var ground = new Vector3(
                    Mathf.Clamp(xz.x, origin.x + 1f, origin.x + size.x - 1f),
                    0f,
                    Mathf.Clamp(xz.z, origin.z + 1f, origin.z + size.z - 1f));
                var y = terrain.SampleHeight(ground) + origin.y + 0.08f;
                return new Pose(new Vector3(ground.x, y, ground.z), Quaternion.Euler(0f, yaw, 0f));
            }

            var rayOrigin = cam != null ? cam.transform.position + Vector3.up * 50f : new Vector3(0f, 80f, 0f);
            if (Physics.Raycast(rayOrigin, Vector3.down, out var hit, 400f))
                return new Pose(hit.point + Vector3.up * 0.08f, Quaternion.Euler(0f, yaw, 0f));

            return new Pose(new Vector3(xz.x, xz.y, xz.z), Quaternion.Euler(0f, yaw, 0f));
        }
    }
}
