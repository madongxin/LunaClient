using System.IO;
using Luna.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Luna.Editor
{
    /// <summary>
    /// Automatically converts imported Dungeon Mason monster PBR materials (Slime, Lich, Footman)
    /// to URP Lit (zero pink materials), generates dedicated combat AnimatorControllers with
    /// Speed / Attack / Cast / Hit / Dead states, creates ready-to-spawn monster prefabs under
    /// Assets/Luna/Content/Combat/Monsters/, rebuilds TinyHeroCombat.controller with updated
    /// timing, and refreshes CombatVisualCatalog.asset with all Fantasy Monsters + CFXR VFX.
    /// </summary>
    [InitializeOnLoad]
    public static class FantasyCombatAssetSetupEditor
    {
        const string MonsterOutDir = "Assets/Luna/Content/Combat/Monsters";
        const string SlimeSrcPrefab = "Assets/RPG Monster DUO PBR Polyart/Prefabs/PBRDefault/SlimePBR.prefab";
        const string LichSrcPrefab = "Assets/Mini Legion Lich PBR HP Polyart/Prefabs/FreeLichPBR.prefab";
        const string FootmanSrcPrefab = "Assets/Mini Legion Footman PBR HP Polyart/Prefabs/FootmanPBR.prefab";

        const string OutSlimePrefab = MonsterOutDir + "/LunaSlime.prefab";
        const string OutLichPrefab = MonsterOutDir + "/LunaLich.prefab";
        const string OutBossPrefab = MonsterOutDir + "/LunaBossFootman.prefab";

        static FantasyCombatAssetSetupEditor()
        {
            EditorApplication.delayCall += AutoSetupIfNeeded;
        }

        static void AutoSetupIfNeeded()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (!File.Exists(SlimeSrcPrefab) && !File.Exists(LichSrcPrefab) && !File.Exists(FootmanSrcPrefab))
                return;
            if (File.Exists(OutSlimePrefab) && File.Exists(OutLichPrefab) && File.Exists(OutBossPrefab))
                return;
            RebuildAllFantasyCombatAssets();
        }

        [MenuItem("Tools/Luna/Combat/Rebuild All Fantasy Monsters, Hero & CFXR VFX", priority = 9)]
        public static void RebuildAllFantasyCombatAssets()
        {
            EnsureFolder("Assets/Luna/Content");
            EnsureFolder("Assets/Luna/Content/Combat");
            EnsureFolder(MonsterOutDir);

            // 1. Upgrade all 3 monster packs' Built-in Standard materials to URP/Lit cleanly
            UpgradeStandardMaterialToUrp(
                "Assets/RPG Monster DUO PBR Polyart/Materials/PBRDefault.mat",
                "Assets/RPG Monster DUO PBR Polyart/Textures/Albedo.png",
                "Assets/RPG Monster DUO PBR Polyart/Textures/Metallic-Smoothness.png",
                null, null,
                "Assets/RPG Monster DUO PBR Polyart/Textures/Emission.png");

            UpgradeStandardMaterialToUrp(
                "Assets/Mini Legion Lich PBR HP Polyart/Materials/PBR.mat",
                "Assets/Mini Legion Lich PBR HP Polyart/Textures/PBR/Albedo.png",
                "Assets/Mini Legion Lich PBR HP Polyart/Textures/PBR/MS.png",
                "Assets/Mini Legion Lich PBR HP Polyart/Textures/PBR/Normal.png",
                "Assets/Mini Legion Lich PBR HP Polyart/Textures/PBR/AO.png",
                "Assets/Mini Legion Lich PBR HP Polyart/Textures/PBR/Emission.png");

            UpgradeStandardMaterialToUrp(
                "Assets/Mini Legion Footman PBR HP Polyart/Materials/PBR.mat",
                "Assets/Mini Legion Footman PBR HP Polyart/Textures/PBR/Albedo.png",
                "Assets/Mini Legion Footman PBR HP Polyart/Textures/PBR/MatallicSmoothness.png",
                "Assets/Mini Legion Footman PBR HP Polyart/Textures/PBR/Normal.png",
                "Assets/Mini Legion Footman PBR HP Polyart/Textures/PBR/AO.png",
                null);

            // 2. Build dedicated AnimatorControllers + Prefabs for all 3 monsters
            BuildMonsterAsset(
                "Slime", SlimeSrcPrefab,
                MonsterOutDir + "/SlimeCombat.controller", OutSlimePrefab,
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/IdleBattle_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/Walk_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/Run_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/Attack01_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/Attack02_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/GetHit_Slime_Anim.fbx",
                "Assets/RPG Monster DUO PBR Polyart/Animations/Slime/Die_Slime_Anim.fbx");

            BuildMonsterAsset(
                "Lich", LichSrcPrefab,
                MonsterOutDir + "/LichCombat.controller", OutLichPrefab,
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Idle.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Walk.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Run.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Attack01.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Attack02.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/GetHit.fbx",
                "Assets/Mini Legion Lich PBR HP Polyart/Animations/Lich/Die.fbx");

            BuildMonsterAsset(
                "BossFootman", FootmanSrcPrefab,
                MonsterOutDir + "/BossFootmanCombat.controller", OutBossPrefab,
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Idle.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Walk.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Run.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Attack01.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Attack02.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_GetHit.fbx",
                "Assets/Mini Legion Footman PBR HP Polyart/Animations/Footman_Death.fbx");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 3. Rebuild TinyHeroCombat.controller with updated 2-turn Whirlwind + rebind Catalog to all new monsters & CFXR VFX
            HeroCombatSetupEditor.SetupTinyHeroBatch();
            CombatVisualCatalogEditor.BuildCatalogBatch();
            PlayableScenePlayerInstaller.RefreshCatalog();

            Debug.Log("[LunaCombat] Fantasy Monsters (Slime/Lich/BossFootman), TinyHero, URP Materials, and Cartoon FX Remaster VFX are ALL ready!");
        }

        static void UpgradeStandardMaterialToUrp(string matPath, string albedoPath, string metallicPath,
            string normalPath, string aoPath, string emissionPath)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null || urpLit == null)
                return;

            mat.shader = urpLit;
            var albedo = LoadTex(albedoPath);
            if (albedo != null)
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetColor("_BaseColor", Color.white);
            }
            var metallic = LoadTex(metallicPath);
            if (metallic != null)
            {
                mat.SetTexture("_MetallicGlossMap", metallic);
                mat.SetFloat("_Metallic", 0.25f);
                mat.SetFloat("_Smoothness", 0.52f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            var normal = LoadTex(normalPath);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            var ao = LoadTex(aoPath);
            if (ao != null)
            {
                mat.SetTexture("_OcclusionMap", ao);
                mat.SetFloat("_OcclusionStrength", 0.85f);
            }
            var emission = LoadTex(emissionPath);
            if (emission != null)
            {
                mat.SetTexture("_EmissionMap", emission);
                mat.SetColor("_EmissionColor", Color.white);
                mat.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(mat);
        }

        static void BuildMonsterAsset(string label, string srcPrefabPath, string outCtrlPath, string outPrefabPath,
            string idlePath, string walkPath, string runPath, string atkPath, string castPath,
            string hitPath, string diePath)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(srcPrefabPath);
            if (src == null)
            {
                Debug.LogWarning($"[LunaCombat] Missing monster source prefab: {srcPrefabPath}");
                return;
            }

            if (File.Exists(outCtrlPath))
                AssetDatabase.DeleteAsset(outCtrlPath);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(outCtrlPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Cast", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            var sm = ctrl.layers[0].stateMachine;
            var idleClip = LoadClip(idlePath);
            var walkClip = LoadClip(walkPath) ?? idleClip;
            var runClip = LoadClip(runPath) ?? walkClip;
            var atkClip = LoadClip(atkPath) ?? idleClip;
            var castClip = LoadClip(castPath) ?? atkClip;
            var hitClip = LoadClip(hitPath) ?? idleClip;
            var dieClip = LoadClip(diePath) ?? idleClip;

            var loco = ctrl.CreateBlendTreeInController("Locomotion", out var bt, 0);
            bt.blendType = BlendTreeType.Simple1D;
            bt.blendParameter = "Speed";
            bt.useAutomaticThresholds = false;
            if (idleClip != null) bt.AddChild(idleClip, 0f);
            if (walkClip != null) bt.AddChild(walkClip, 1.5f);
            if (runClip != null) bt.AddChild(runClip, 4.2f);
            sm.defaultState = loco;

            AddTriggerState(sm, loco, "Attack", atkClip, "Attack", 1.1f, new Vector3(280, 60, 0));
            AddTriggerState(sm, loco, "Cast", castClip, "Cast", 1.0f, new Vector3(280, 140, 0));
            AddTriggerState(sm, loco, "Hit", hitClip, "Hit", 1.2f, new Vector3(280, 220, 0));

            var dieState = sm.AddState("Die", new Vector3(-200, 180, 0));
            dieState.motion = dieClip;
            var tDie = sm.AddAnyStateTransition(dieState);
            tDie.hasExitTime = false;
            tDie.duration = 0.08f;
            tDie.canTransitionToSelf = false;
            tDie.AddCondition(AnimatorConditionMode.If, 0, "Dead");

            var tRevive = dieState.AddTransition(loco);
            tRevive.hasExitTime = false;
            tRevive.duration = 0.15f;
            tRevive.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            EditorUtility.SetDirty(ctrl);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Luna" + label;
            var anim = inst.GetComponent<Animator>() ?? inst.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.runtimeAnimatorController = ctrl;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            PrefabUtility.SaveAsPrefabAsset(inst, outPrefabPath);
            Object.DestroyImmediate(inst);
        }

        static void AddTriggerState(AnimatorStateMachine sm, AnimatorState returnState,
            string stateName, AnimationClip clip, string triggerParam, float speed, Vector3 pos)
        {
            var st = sm.AddState(stateName, pos);
            st.motion = clip;
            st.speed = speed;

            var tIn = sm.AddAnyStateTransition(st);
            tIn.hasExitTime = false;
            tIn.duration = 0.06f;
            tIn.canTransitionToSelf = true;
            tIn.AddCondition(AnimatorConditionMode.If, 0, triggerParam);
            tIn.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            var tOut = st.AddTransition(returnState);
            tOut.hasExitTime = true;
            tOut.exitTime = 0.88f;
            tOut.duration = 0.12f;
        }

        static Texture2D LoadTex(string path)
        {
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static AnimationClip LoadClip(string fbxPath)
        {
            if (string.IsNullOrEmpty(fbxPath))
                return null;
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (assets == null)
                return null;
            for (var i = 0; i < assets.Length; i++)
            {
                var clip = assets[i] as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__"))
                    return clip;
            }
            return null;
        }

        static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder))
                return;
            var parent = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
            var name = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
