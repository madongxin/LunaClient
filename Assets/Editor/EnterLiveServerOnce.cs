using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Luna.Editor
{
    public static class EnterLiveServerOnce
    {
        static string Flag => System.IO.Path.GetFullPath(System.IO.Path.Combine("Logs", "enter-live-server.flag"));
        static string PlayFlag => System.IO.Path.GetFullPath(System.IO.Path.Combine("Logs", "enter-live-server-play.flag"));
        static string Status => System.IO.Path.GetFullPath(System.IO.Path.Combine("Logs", "enter-live-server-status.txt"));
        const string Intro = "Assets/FPS/Scenes/IntroMenu.unity";
        const string Terrain = "Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity";

        [InitializeOnLoadMethod]
        static void AutoRun()
        {
            // 命令行 PlayMode 测试必须启动 Test Runner 创建的场景，不能被地形场景覆盖。
            if (Array.Exists(Environment.GetCommandLineArgs(),
                    arg => string.Equals(arg, "-runTests", StringComparison.OrdinalIgnoreCase)))
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged -= RestoreTerrainAfterPlay;
            EditorApplication.playModeStateChanged += RestoreTerrainAfterPlay;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChange;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChange;
            EditorSceneManager.sceneOpened -= OnOpened;
            EditorSceneManager.sceneOpened += OnOpened;
            EditorApplication.delayCall += PinTerrainPlayScene;
        }

        static void RestoreTerrainAfterPlay(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
                PinTerrainPlayScene();
        }

        const string Gallery = "Assets/LunaGallery/MoonGallery.unity";

        static void OnActiveSceneChange(UnityEngine.SceneManagement.Scene previous, UnityEngine.SceneManagement.Scene current)
        {
            UpdateGalleryPin(current.path);
        }

        static void OnOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
        {
            // 单场景切换时，旧场景的 path 可能已被清空，按新场景和现有播放入口判断。
            if (mode == OpenSceneMode.Single)
                UpdateGalleryPin(scene.path);
        }

        static void UpdateGalleryPin(string path)
        {
            if (path == Gallery || AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == Gallery)
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path == Gallery ? Gallery : Terrain);
        }

        static void PinTerrainPlayScene()
        {
            // 独立图鉴使用当前场景播放，其余场景仍以地形作为游戏入口。
            var current = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(current.path == Gallery ? Gallery : Terrain);
            if (scene != null)
                EditorSceneManager.playModeStartScene = scene;
        }

        static void Tick()
        {
            if (!File.Exists(Flag) || EditorApplication.isCompiling)
                return;
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                return;
            }

            EditorApplication.update -= Tick;
            Run();
        }

        [MenuItem("Luna/Connect Live Server Now")]
        public static void RunMenu()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Flag));
            File.WriteAllText(Flag, "1");
            Run();
        }

        static void PinLiveGateway()
        {
            const string path = "Assets/Luna/Resources/LunaClientConfig.asset";
            var cfg = AssetDatabase.LoadAssetAtPath<Luna.Bootstrap.LunaClientConfig>(path);
            if (cfg == null)
                return;
            cfg.host = "124.222.244.169";
            cfg.port = 8081;
            cfg.portB = 8083;
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            Write("PIN host=" + cfg.host + ":" + cfg.port + "/" + cfg.portB);
        }

        static void Run()
        {
            try
            {
                if (File.Exists(Flag))
                    File.Delete(Flag);

                PinLiveGateway();
                Directory.CreateDirectory(Path.GetDirectoryName(PlayFlag));
                File.WriteAllText(PlayFlag, "1");
                Write("EDITOR play IntroMenu auto-login 1002");

                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Intro);
                if (scene == null)
                    throw new InvalidOperationException("missing " + Intro);
                EditorSceneManager.playModeStartScene = scene;

                EditorApplication.playModeStateChanged -= OnPlayMode;
                EditorApplication.playModeStateChanged += OnPlayMode;

                if (EditorApplication.isPlaying)
                {
                    EditorApplication.isPlaying = false;
                    EditorApplication.delayCall += () => { EditorApplication.isPlaying = true; };
                }
                else
                {
                    EditorApplication.isPlaying = true;
                }
            }
            catch (Exception ex)
            {
                Write("FAIL " + ex.GetType().Name + ": " + ex.Message);
                Debug.LogError("[EnterLive] " + ex);
            }
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode)
                return;
            PinTerrainPlayScene();
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }

        static void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Status));
                File.AppendAllText(Status,
                    DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
            }
            catch
            {
                // ignored
            }
        }
    }
}
