using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Luna.Auth;
using Luna.Bootstrap;
using Luna.LoginCamp;
using Luna.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.UI
{
    /// <summary>
    /// 角色选择与登录入口，由月光营地 LoginCampDirector 驱动。
    /// - 机器人压测模式（LaunchArgs.AutoScenario 非空）完全跳过 3D 营地渲染，零额外性能消耗。
    /// - 保留 ResolveHeroPrefab 与 LoadHeroPortrait 静态工具。
    /// </summary>
    [DefaultExecutionOrder(-120)]
    public sealed class CharacterSelectLoginFlow : MonoBehaviour
    {
        public static CharacterSelectLoginFlow Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._director != null && Instance._director.IsCampOpen;
        public static int SelectedGender
        {
            get => Instance != null && Instance._director != null
                ? Instance._director.SelectedHeroId
                : (int)LocalIdentityStore.LoadHeroId();
            private set { }
        }


        LoginCampDirector _director;

        static readonly Dictionary<string, Texture2D> PortraitCache = new Dictionary<string, Texture2D>();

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
            if (scene.name == MoonVault.SceneName || !PlayableScenePlayer.IsExploreSceneName(scene.name))
                return;
            var launchArgs = (LunaClient.Instance != null ? LunaClient.Instance.LaunchArgs : null)
                ?? LunaLaunchArgs.Parse(Environment.GetCommandLineArgs());
            // 压测/自动化场景彻底绕过 3D 月光营地渲染
            if (launchArgs != null && !string.IsNullOrEmpty(launchArgs.AutoScenario))
                return;
            if (FindObjectOfType<CharacterSelectLoginFlow>() != null)
                return;

            var go = new GameObject("LunaCharacterSelectLogin");
            go.AddComponent<CharacterSelectLoginFlow>();
        }

        void Awake()
        {
            Instance = this;
            _director = gameObject.AddComponent<LoginCampDirector>();
        }

        void Start()
        {
            // 副本返回野外时会重新加载场景。沿用已登录的角色，不再打开登录营地。
            var session = LunaClient.Instance?.Session;
            if (session != null && session.HasIdentity && !session.SessionReplaced && !session.LogoutUnconfirmed)
            {
                _director.ResumeWorld();
                return;
            }
            OpenSelectionScreen();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void OpenSelectionScreen()
        {
            _director?.BootAndOpen(playOpening: true);
        }

        bool _returning;

        public async void RequestReturnToCamp()
        {
            var client = LunaClient.Instance;
            if (_returning || IsOpen || client == null || client.IsBusy || !client.IsOnMap)
                return;
            _returning = true;
            try
            {
                var result = await client.LogoutAsync();
                if (this == null) return;
                if (result.AuthorityOk)
                    ReturnToCampFromLogout();
                else
                    LunaUiPopup.ShowError("退出未确认", "服务器尚未确认登出，请检查连接后重新登录。");
            }
            catch (Exception ex)
            {
                if (this != null) LunaUiPopup.ShowError("退出失败", ex.Message);
            }
            finally { _returning = false; }
        }

        void Update()
        {
            // 被顶号时旧端不能再发 Logout。普通掉线交给原重连流程处理。
            var client = LunaClient.Instance;
            if (!_returning && _director != null && _director.State == CampVisualState.InGame &&
                client != null && client.Session.SessionReplaced)
            {
                ReturnToCampFromLogout();
                LunaUiPopup.ShowToast("当前角色已在另一台设备登录");
            }
        }

        public void ReturnToCampFromLogout()
        {
            if (_director == null || IsOpen) return;
            FindObjectOfType<PlayableScenePlayer>()?.ReleaseForCamp();
            _director.BootAndOpen(playOpening: false);
        }

        public static GameObject ResolveHeroPrefab(bool isFemale)
        {
            var catalog = Resources.Load<PlayablePlayerCatalog>("PlayablePlayerCatalog");
            if (isFemale)
            {
                if (catalog != null && catalog.thirdPersonFemaleArmature != null)
                    return catalog.thirdPersonFemaleArmature;
#if UNITY_EDITOR
                var f1 = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Luna/Prefabs/PlayerTinyHeroFemale.prefab");
                if (f1 != null) return f1;
                var f2 = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RPG Tiny Hero Duo/Prefab/FemaleCharacterPBR.prefab");
                if (f2 != null) return f2;
#endif
            }

            if (catalog != null && catalog.thirdPersonArmature != null)
                return catalog.thirdPersonArmature;
#if UNITY_EDITOR
            var m1 = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Luna/Prefabs/PlayerTinyHero.prefab");
            if (m1 != null) return m1;
            var m2 = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RPG Tiny Hero Duo/Prefab/MaleCharacterPBR.prefab");
            if (m2 != null) return m2;
#endif
            return null;
        }

        public static Texture2D LoadHeroPortrait(HeroDefinition def)
        {
            if (def == null || string.IsNullOrEmpty(def.PortraitResourcePath))
                return null;
            if (PortraitCache.TryGetValue(def.PortraitResourcePath, out var tex))
                return tex;
            tex = Resources.Load<Texture2D>(def.PortraitResourcePath);
            PortraitCache[def.PortraitResourcePath] = tex;
            return tex;
        }
    }
}
