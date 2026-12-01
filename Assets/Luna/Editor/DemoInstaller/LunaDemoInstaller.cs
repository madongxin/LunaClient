using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.Editor
{
    public static class LunaDemoInstaller
    {
        [MenuItem("Luna/Demo/Install Into Built Scenes")]
        public static void InstallMenu()
        {
            Install();
            Debug.Log("[Luna] demo components installed. Runtime also auto-boots via RuntimeInitializeOnLoadMethod.");
        }

        public static void Install()
        {
            EnsureConfig();
            EnsureSceneHook("Assets/FPS/Scenes/IntroMenu.unity");
            EnsureSceneHook("Assets/FPS/Scenes/MainScene.unity");
            AssetDatabase.SaveAssets();
        }

        static void EnsureConfig()
        {
            const string dir = "Assets/Luna/Resources";
            const string path = dir + "/LunaClientConfig.asset";
            Directory.CreateDirectory(dir);
            var cfg = AssetDatabase.LoadAssetAtPath<Bootstrap.LunaClientConfig>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<Bootstrap.LunaClientConfig>();
                AssetDatabase.CreateAsset(cfg, path);
            }
        }

        static void EnsureSceneHook(string scenePath)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var found = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<Bootstrap.LunaClient>() != null)
                    found = true;
            }

            if (!found)
            {
                var go = new GameObject("LunaClient");
                go.AddComponent<Bootstrap.LunaClient>();
                EditorSceneManager.MarkSceneDirty(scene);
            }

            EditorSceneManager.SaveScene(scene);
        }
    }
}
