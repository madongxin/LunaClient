using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.Editor
{
    // 独立副本的批处理入口。只检查场景副本，不保存编辑器中的场景改动。
    public static class Unity6ProjectCheck
    {
        static readonly string[] Scenes =
        {
            "Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity",
            "Assets/Luna/Scenes/MoonVault.unity"
        };

        public static void Check()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required");
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (!pipeline || pipeline.GetType().Name != "UniversalRenderPipelineAsset")
                throw new InvalidOperationException("URP pipeline missing");
            Debug.Log($"[Upgrade] {Application.unityVersion} {SystemInfo.graphicsDeviceType} {pipeline.name}");
            int errors = 0;
            foreach (string path in Scenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (!scene.isLoaded) throw new InvalidOperationException(path);
                var objects = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
                int missing = 0;
                foreach (var t in objects)
                {
                    int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    if (n == 0) continue;
                    missing += n;
                    Debug.LogWarning($"[Upgrade] Missing component {path} {t.name} {n}");
                }
                int terrain = objects.Count(t => t.gameObject.activeInHierarchy && t.GetComponent<Terrain>() != null);
                Debug.Log($"[Upgrade] {scene.name} objects={objects.Length} terrain={terrain} missing={missing}");
                if (path == Scenes[0] && terrain != 16) ++errors;
                errors += missing;
            }
            int count = 0;
            foreach (string path in AssetDatabase.GetAllAssetPaths().Where(p =>
                p.StartsWith("Assets/Luna/", StringComparison.Ordinal) && (p.EndsWith(".shader") || p.EndsWith(".shadergraph"))))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                ++count;
                if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                {
                    Debug.LogError("[Upgrade] Shader failed: " + path);
                    ++errors;
                }
            }
            var sounds = Resources.LoadAll<AudioClip>("LunaArcher/Audio");
            if (sounds.Length != 9 || sounds.Any(c => !c || c.samples <= 0)) ++errors;
            Debug.Log($"[Upgrade] shaders={count} archerAudio={sounds.Length} errors={errors}");
            if (errors > 0 || count < 10) throw new InvalidOperationException("Upgrade checks failed");
            AssetDatabase.SaveAssets();
        }

        // 使用与旧版独立客户端相同的起始场景、目标和协议清单。
        public static void BuildCartResources()
        {
            // Keep references to the project's original meshes, rig, animator and URP materials.
            var paths = new[] {
                "Assets/Luna/Content/Combat/Monsters/LunaBossFootman.prefab",
                "Assets/FreeDragons/Prefab/DragonBoarPBR/RedBoarPBR.prefab",
                "Assets/StylizedWorldsSampler/Structures/Temperate/Prefabs/Cart_A.prefab",
                "Assets/StylizedWorldsSampler/Structures/Temperate/Prefabs/Cottage_A.prefab",
                "Assets/StylizedWorldsSampler/Structures/Temperate/Prefabs/Barrels_A.prefab",
                "Assets/StylizedWorldsSampler/Structures/Temperate/Prefabs/WoodFence_A.prefab",
                "Assets/StylizedWorldsSampler/Structures/Temperate/Prefabs/LanternPost_A.prefab"
            };
            foreach (var path in paths)
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!asset) throw new FileNotFoundException(path);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
                try
                {
                    var name=path.Contains("Footman") ? "TrialSern" : path.Contains("Boar") ? "RescueBoar" : "Rescue"+Path.GetFileNameWithoutExtension(path).Replace("_A","");
                    model.name=name;
                    PrefabUtility.SaveAsPrefabAsset(model,"Assets/Luna/Resources/Campaign/"+name+".prefab",out bool ok);
                    if (!ok) throw new IOException(path);
                }
                finally { UnityEngine.Object.DestroyImmediate(model); }
            }
        }

        public static void Build()
        {
            Check();
            bool w25 = Environment.GetCommandLineArgs().Contains("-lunaW25Build");
            bool w04 = Environment.GetCommandLineArgs().Contains("-lunaW04Build");
            bool w29 = Environment.GetCommandLineArgs().Contains("-lunaW29Build");
            bool rescue = Environment.GetCommandLineArgs().Contains("-lunaV2Build");
            bool ember = Environment.GetCommandLineArgs().Contains("-lunaEmberBuild");
            bool forge = Environment.GetCommandLineArgs().Contains("-lunaForgeBuild");
            bool hoof=Environment.GetCommandLineArgs().Contains("-lunaHoofBuild");
            bool spring=Environment.GetCommandLineArgs().Contains("-lunaSpringBuild");
            if (spring) SpringMonsters.Validate();
            if (rescue || ember || forge || hoof) BuildCartResources();
            if (w29 || w04 || w25) P01BirdBuilder.Build();
            bool fields=Environment.GetCommandLineArgs().Contains("-lunaFieldBuild");
            if(fields)FieldCheck.Validate();
            var dest = Path.GetFullPath(Environment.GetCommandLineArgs().Contains("-lunaWorld360Build") ? "Builds/World360-Win64" : Environment.GetCommandLineArgs().Contains("-lunaWorld23Build") ? "Builds/World23-Win64" : Environment.GetCommandLineArgs().Contains("-lunaAtlasBuild") ? "Builds/World22-Win64" : fields ? "Builds/Fields-Win64" : spring ? "Builds/Spring-Win64" : hoof ? "Builds/V3-Hoof-Win64" : forge ? "Builds/V2-Forge-Win64" : ember ? "Builds/V2-Ember-Win64" : rescue ? "Builds/V2-Win64" : w29 ? "Builds/W29-Win64" : w04 ? "Builds/W04-Win64" : w25 ? "Builds/W25-Win64" : Environment.GetCommandLineArgs().Contains("-lunaW02Build")
                ? "Builds/W02-Win64" : Environment.GetCommandLineArgs().Contains("-lunaV0Build")
                ? "Builds/V0-Win64" : "Builds/P0-Win64");
            Directory.CreateDirectory(dest);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = Path.Combine(dest, "FirstFPS.exe"),
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { "LUNA_UPGRADE_PROBE" },
                options = BuildOptions.Development | BuildOptions.CompressWithLz4
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed " + report.summary.result);
            foreach (string sub in new[] { "Luna/Protocol", "StreamingAssets/Luna" })
            {
                var dir = Path.Combine(dest, "FirstFPS_Data", sub);
                Directory.CreateDirectory(dir);
                File.Copy("Assets/Luna/Protocol/protocol_manifest.json", Path.Combine(dir, "protocol_manifest.json"), true);
            }
            Debug.Log($"[Upgrade] Win64 OK bytes={report.summary.totalSize}");
        }
    }
}
