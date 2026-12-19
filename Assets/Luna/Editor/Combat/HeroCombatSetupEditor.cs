using System.IO;
using Luna.Combat;
using Luna.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Luna.Editor
{
    /// <summary>
    /// Automatically upgrades RPG Tiny Hero Duo materials to URP Lit, builds TinyHeroCombat.controller
    /// with full Sword & Shield combat animations (Q combo, 1 Heavy Slash, 2 Frost Cast, 3 Whirlwind,
    /// Hit, Death, Respawn), generates Assets/Luna/Prefabs/PlayerTinyHero.prefab preserving
    /// ThirdPersonController + Cinemachine camera root, and binds it into PlayablePlayerCatalog.asset.
    /// </summary>
    [InitializeOnLoad]
    public static class HeroCombatSetupEditor
    {
        const string TinyHeroRoot = "Assets/RPG Tiny Hero Duo";
        const string MalePrefabPath = TinyHeroRoot + "/Prefab/MaleCharacterPBR.prefab";
        const string FemalePrefabPath = TinyHeroRoot + "/Prefab/FemaleCharacterPBR.prefab";
        const string AnimDir = TinyHeroRoot + "/Animation/SwordAndShield";
        const string InPlaceDir = AnimDir + "/InPlace";
        const string BaseHumanoidPrefabPath = "Assets/Luna/Prefabs/PlayerHumanoid.prefab";
        const string OutputControllerPath = "Assets/Luna/Content/Combat/TinyHeroCombat.controller";
        const string OutputHeroPrefabPath = "Assets/Luna/Prefabs/PlayerTinyHero.prefab";
        const string OutputFemaleHeroPrefabPath = "Assets/Luna/Prefabs/PlayerTinyHeroFemale.prefab";
        const string PlayerCatalogPath = "Assets/Luna/Resources/PlayablePlayerCatalog.asset";

        static HeroCombatSetupEditor()
        {
            EditorApplication.delayCall += AutoSetupIfNeeded;
        }

        static void AutoSetupIfNeeded()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (!File.Exists(MalePrefabPath))
                return;
            var hasMale = File.Exists(OutputHeroPrefabPath);
            var hasFemale = !File.Exists(FemalePrefabPath) || File.Exists(OutputFemaleHeroPrefabPath);
            var hasCtrl = File.Exists(OutputControllerPath);
            if (hasMale && hasFemale && hasCtrl)
            {
                // Ensure PlayablePlayerCatalog has female prefab bound too
                var cat = AssetDatabase.LoadAssetAtPath<PlayablePlayerCatalog>(PlayerCatalogPath);
                var femaleObj = AssetDatabase.LoadAssetAtPath<GameObject>(OutputFemaleHeroPrefabPath);
                if (cat != null && femaleObj != null && cat.thirdPersonFemaleArmature != femaleObj)
                {
                    cat.thirdPersonFemaleArmature = femaleObj;
                    EditorUtility.SetDirty(cat);
                    AssetDatabase.SaveAssets();
                }
                return;
            }
            SetupTinyHeroInternal(false);
        }

        [MenuItem("Tools/Luna/Combat/Rebuild Tiny Hero Combat Rig & URP Materials", priority = 12)]
        public static void RebuildTinyHeroMenu()
        {
            SetupTinyHeroInternal(true);
        }

        public static void SetupTinyHeroBatch()
        {
            SetupTinyHeroInternal(true);
        }

        static void SetupTinyHeroInternal(bool verbose)
        {
            if (!File.Exists(MalePrefabPath))
            {
                Debug.LogWarning("[LunaCombat] RPG Tiny Hero Duo not found at " + MalePrefabPath);
                return;
            }

            EnsureFolder("Assets/Luna/Content");
            EnsureFolder("Assets/Luna/Content/Combat");
            EnsureFolder("Assets/Luna/Prefabs");

            UpgradeMaterialsToUrp();
            BuildCombatAnimatorController();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(OutputControllerPath);
            var malePrefab = BuildPlayerTinyHeroPrefab(controller, MalePrefabPath, OutputHeroPrefabPath, "PlayerTinyHero");
            var femalePrefab = File.Exists(FemalePrefabPath)
                ? BuildPlayerTinyHeroPrefab(controller, FemalePrefabPath, OutputFemaleHeroPrefabPath, "PlayerTinyHeroFemale")
                : null;
            BindToPlayerCatalog(malePrefab, femalePrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (malePrefab != null)
            {
                Debug.Log($"[LunaCombat] Tiny Hero Male & Female combat rigs ready! Male={OutputHeroPrefabPath}, Female={OutputFemaleHeroPrefabPath}");
                if (verbose)
                {
                    Selection.activeObject = malePrefab;
                    EditorGUIUtility.PingObject(malePrefab);
                }
            }
        }

        static void UpgradeMaterialsToUrp()
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                return;

            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(TinyHeroRoot + "/Texture/Albedo.png");
            var metallic = AssetDatabase.LoadAssetAtPath<Texture2D>(TinyHeroRoot + "/Texture/MetallicSmoothness.png");
            var emission = AssetDatabase.LoadAssetAtPath<Texture2D>(TinyHeroRoot + "/Texture/Emission.png");

            string[] matPaths =
            {
                TinyHeroRoot + "/Material/PBR_Default.mat",
                TinyHeroRoot + "/Material/Polyart_Default.mat"
            };

            for (var i = 0; i < matPaths.Length; i++)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPaths[i]);
                if (mat == null)
                    continue;
                if (mat.shader == urpLit)
                    continue;

                mat.shader = urpLit;
                if (albedo != null)
                {
                    mat.SetTexture("_BaseMap", albedo);
                    mat.SetColor("_BaseColor", Color.white);
                }
                if (metallic != null && matPaths[i].Contains("PBR"))
                {
                    mat.SetTexture("_MetallicGlossMap", metallic);
                    mat.SetFloat("_Metallic", 0.25f);
                    mat.SetFloat("_Smoothness", 0.55f);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                if (emission != null)
                {
                    mat.SetTexture("_EmissionMap", emission);
                    mat.SetColor("_EmissionColor", Color.white);
                    mat.EnableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(mat);
            }
        }

        static AnimatorController BuildCombatAnimatorController()
        {
            if (File.Exists(OutputControllerPath))
                AssetDatabase.DeleteAsset(OutputControllerPath);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(OutputControllerPath);

            // StarterAssets ThirdPersonController + LunaWorldBinder locomotion params
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("FreeFall", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("MotionSpeed", AnimatorControllerParameterType.Float);

            // Combat action params driven by HeroCombatAnimator
            ctrl.AddParameter("QuickSlash1", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("QuickSlash2", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("HeavySlash", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("FrostCast", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Whirlwind", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            var sm = ctrl.layers[0].stateMachine;

            var idleClip = LoadClip(AnimDir + "/Idle_Battle_SwordAndShiled.fbx");
            var runClip = LoadClip(InPlaceDir + "/MoveFWD_Battle_InPlace_SwordAndShield.fbx");
            var sprintClip = LoadClip(InPlaceDir + "/SprintFWD_Battle_InPlace_SwordAndShield.fbx") ?? runClip;
            var jumpStartClip = LoadClip(InPlaceDir + "/JumpStart_Normal_InPlace_SwordAndShield.fbx");
            var jumpAirClip = LoadClip(InPlaceDir + "/JumpAir_Normal_InPlace_SwordAndShield.fbx");
            var jumpLandClip = LoadClip(InPlaceDir + "/JumpEnd_Normal_InPlace_SwordAndShield.fbx");

            var atk1Clip = LoadClip(AnimDir + "/Attack01_SwordAndShiled.fbx");
            var atk2Clip = LoadClip(AnimDir + "/Attack02_SwordAndShiled.fbx");
            var atk3Clip = LoadClip(AnimDir + "/Attack03_SwordAndShiled.fbx");
            var castClip = LoadClip(AnimDir + "/LevelUp_Battle_SwordAndShield.fbx") ?? atk2Clip;
            var spinClip = LoadClip(AnimDir + "/Attack04_Spinning_SwordAndShield.fbx") ?? atk3Clip;
            var hitClip = LoadClip(AnimDir + "/GetHit01_SwordAndShield.fbx");
            var dieClip = LoadClip(AnimDir + "/Die01_SwordAndShield.fbx");
            var dieStayClip = LoadClip(AnimDir + "/Die01_Stay_SwordAndShield.fbx") ?? dieClip;
            var getUpClip = LoadClip(AnimDir + "/GetUp_SwordAndShield.fbx") ?? idleClip;

            // Locomotion BlendTree
            var locoState = ctrl.CreateBlendTreeInController("Idle Walk Run Blend", out var blendTree, 0);
            blendTree.blendType = BlendTreeType.Simple1D;
            blendTree.blendParameter = "Speed";
            blendTree.useAutomaticThresholds = false;
            if (idleClip != null) blendTree.AddChild(idleClip, 0f);
            if (runClip != null) blendTree.AddChild(runClip, 2.5f);
            if (sprintClip != null) blendTree.AddChild(sprintClip, 7.0f);
            sm.defaultState = locoState;

            // Jump states (keeps ThirdPersonController Jump/FreeFall smooth)
            var jumpStart = sm.AddState("JumpStart", new Vector3(260, -140, 0));
            jumpStart.motion = jumpStartClip;
            var inAir = sm.AddState("InAir", new Vector3(500, -140, 0));
            inAir.motion = jumpAirClip;
            var jumpLand = sm.AddState("JumpLand", new Vector3(500, -30, 0));
            jumpLand.motion = jumpLandClip;

            var tJump = locoState.AddTransition(jumpStart);
            tJump.hasExitTime = false;
            tJump.duration = 0.08f;
            tJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");

            var tFall = locoState.AddTransition(inAir);
            tFall.hasExitTime = false;
            tFall.duration = 0.12f;
            tFall.AddCondition(AnimatorConditionMode.If, 0, "FreeFall");

            var tStartToAir = jumpStart.AddTransition(inAir);
            tStartToAir.hasExitTime = true;
            tStartToAir.exitTime = 0.85f;
            tStartToAir.duration = 0.1f;

            var tLand = inAir.AddTransition(jumpLand);
            tLand.hasExitTime = false;
            tLand.duration = 0.08f;
            tLand.AddCondition(AnimatorConditionMode.If, 0, "Grounded");

            var tLandBack = jumpLand.AddTransition(locoState);
            tLandBack.hasExitTime = true;
            tLandBack.exitTime = 0.75f;
            tLandBack.duration = 0.12f;

            // Combat action states from AnyState -> snap back to Locomotion on finish
            AddCombatActionState(sm, locoState, "QuickSlash1", atk1Clip, "QuickSlash1", 1.15f, 0.88f, new Vector3(280, 100, 0));
            AddCombatActionState(sm, locoState, "QuickSlash2", atk2Clip, "QuickSlash2", 1.15f, 0.88f, new Vector3(280, 170, 0));
            AddCombatActionState(sm, locoState, "HeavySlash", atk3Clip, "HeavySlash", 0.95f, 0.92f, new Vector3(280, 240, 0));
            AddCombatActionState(sm, locoState, "FrostCast", castClip, "FrostCast", 1.25f, 0.85f, new Vector3(280, 310, 0));
            AddCombatActionState(sm, locoState, "Whirlwind", spinClip, "Whirlwind", 1.1f, 2.2f, new Vector3(280, 380, 0));
            AddCombatActionState(sm, locoState, "Hit", hitClip, "Hit", 1.15f, 0.82f, new Vector3(280, 450, 0));

            // Death & Respawn flow
            var dieState = sm.AddState("Die", new Vector3(-220, 260, 0));
            dieState.motion = dieClip;
            var dieStay = sm.AddState("DieStay", new Vector3(-220, 340, 0));
            dieStay.motion = dieStayClip;
            var getUp = sm.AddState("GetUp", new Vector3(40, 340, 0));
            getUp.motion = getUpClip;

            var tAnyDie = sm.AddAnyStateTransition(dieState);
            tAnyDie.hasExitTime = false;
            tAnyDie.duration = 0.08f;
            tAnyDie.canTransitionToSelf = false;
            tAnyDie.AddCondition(AnimatorConditionMode.If, 0, "Dead");

            var tDieToStay = dieState.AddTransition(dieStay);
            tDieToStay.hasExitTime = true;
            tDieToStay.exitTime = 0.92f;
            tDieToStay.duration = 0.08f;

            var tRevive = dieStay.AddTransition(getUp);
            tRevive.hasExitTime = false;
            tRevive.duration = 0.1f;
            tRevive.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            var tReviveEarly = dieState.AddTransition(getUp);
            tReviveEarly.hasExitTime = false;
            tReviveEarly.duration = 0.1f;
            tReviveEarly.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            var tGetUpDone = getUp.AddTransition(locoState);
            tGetUpDone.hasExitTime = true;
            tGetUpDone.exitTime = 0.85f;
            tGetUpDone.duration = 0.15f;

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static void AddCombatActionState(AnimatorStateMachine sm, AnimatorState returnState,
            string stateName, AnimationClip clip, string triggerParam, float speed, float exitTime, Vector3 pos)
        {
            var st = sm.AddState(stateName, pos);
            st.motion = clip;
            st.speed = speed;

            var tIn = sm.AddAnyStateTransition(st);
            tIn.hasExitTime = false;
            tIn.duration = 0.05f;
            tIn.canTransitionToSelf = true;
            tIn.AddCondition(AnimatorConditionMode.If, 0, triggerParam);
            tIn.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            var tOut = st.AddTransition(returnState);
            tOut.hasExitTime = true;
            tOut.exitTime = exitTime;
            tOut.duration = 0.12f;
        }

        static GameObject BuildPlayerTinyHeroPrefab(AnimatorController controller, string srcPrefabPath,
            string outputPath, string rootName)
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BaseHumanoidPrefabPath);
            var tinyHeroSrc = AssetDatabase.LoadAssetAtPath<GameObject>(srcPrefabPath);
            if (basePrefab == null || tinyHeroSrc == null)
            {
                Debug.LogWarning("[LunaCombat] Missing base PlayerHumanoid or TinyHero prefab: " + srcPrefabPath);
                return null;
            }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = rootName;

            // Remove old visual mesh & skeleton children, preserving PlayerCameraRoot
            for (var i = root.transform.childCount - 1; i >= 0; i--)
            {
                var child = root.transform.GetChild(i);
                if (child.name == "PlayerCameraRoot")
                    continue;
                Object.DestroyImmediate(child.gameObject);
            }

            // Instantiate Tiny Hero, steal its Avatar and reparent all its skeleton & mesh children directly onto root
            var heroInst = (GameObject)PrefabUtility.InstantiatePrefab(tinyHeroSrc);
            PrefabUtility.UnpackPrefabInstance(heroInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var heroAnim = heroInst.GetComponent<Animator>();
            var heroAvatar = heroAnim != null ? heroAnim.avatar : null;

            while (heroInst.transform.childCount > 0)
            {
                var c = heroInst.transform.GetChild(0);
                c.SetParent(root.transform, false);
            }
            Object.DestroyImmediate(heroInst);

            // Heroic scale so Tiny Hero reads clearly against terrain & 2.2x monsters
            root.transform.localScale = new Vector3(1.25f, 1.25f, 1.25f);

            var camRoot = root.transform.Find("PlayerCameraRoot");
            if (camRoot != null)
                camRoot.localPosition = new Vector3(0f, 1.2f, 0f);

            var cc = root.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.height = 1.55f;
                cc.radius = 0.28f;
                cc.center = new Vector3(0f, 0.8f, 0f);
            }

            var rootAnim = root.GetComponent<Animator>();
            if (rootAnim == null)
                rootAnim = root.AddComponent<Animator>();
            rootAnim.avatar = heroAvatar;
            rootAnim.runtimeAnimatorController = controller;
            rootAnim.applyRootMotion = false;
            rootAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (root.GetComponent<HeroCombatAnimator>() == null)
                root.AddComponent<HeroCombatAnimator>();

            var saved = PrefabUtility.SaveAsPrefabAsset(root, outputPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        static void BindToPlayerCatalog(GameObject malePrefab, GameObject femalePrefab)
        {
            if (malePrefab == null)
                return;
            var catalog = AssetDatabase.LoadAssetAtPath<PlayablePlayerCatalog>(PlayerCatalogPath);
            if (catalog == null)
                return;
            catalog.thirdPersonArmature = malePrefab;
            if (femalePrefab != null)
                catalog.thirdPersonFemaleArmature = femalePrefab;
            EditorUtility.SetDirty(catalog);
        }

        static AnimationClip LoadClip(string fbxPath)
        {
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
