using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Luna.Editor
{
    // 只处理构建过程中的场景副本。保留编辑器中的教学时间轴和游戏内的所有演出。
    internal sealed class LunaPlayerSceneBuild : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || scene.path != "Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity")
                return;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Terrain") StripDormantProxy(root.transform);
                if (root.name != "Timelines") continue;
                foreach (var director in root.GetComponentsInChildren<PlayableDirector>(true))
                {
                    if (AssetDatabase.GetAssetPath(director.playableAsset) !=
                        "Assets/TerrainDemoScene_URP/Animation/TerrainDemo_Main.playable") continue;
                    Object.DestroyImmediate(director);
                    Debug.Log("[LunaBuild] Excluded TerrainDemo_Main tutorial director");
                }
            }
        }

        // 示例场景同时引用两套地形。只移除已确认停用、无碰撞器和脚本的代理地形副本。
        // 场景结构或正式地块发生变化时原样保留，避免影响实际渲染和角色脚下的高度。
        static void StripDormantProxy(Transform root)
        {
            var live = root.Find("TerrainHigh");
            var proxy = root.Find("TerrainProxy");
            if (!live || !live.gameObject.activeInHierarchy || !proxy || proxy.gameObject.activeSelf)
                return;
            var active = live.GetComponentsInChildren<Terrain>();
            var spare = proxy.GetComponentsInChildren<Terrain>(true);
            if (active.Length != 16 || spare.Length != active.Length) return;
            foreach (var tile in active)
                if (!tile.enabled || !tile.terrainData) return;
            foreach (var component in proxy.GetComponentsInChildren<Component>(true))
                if (!(component is Transform) && !(component is Terrain)) return;
            Object.DestroyImmediate(proxy.gameObject);
            Debug.Log("[LunaBuild] Excluded inactive TerrainProxy, kept 16 live tiles");
        }
    }
}
