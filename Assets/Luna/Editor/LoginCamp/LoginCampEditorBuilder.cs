using System;
using System.IO;
using System.Text;
using Luna.Editor.UI;
using Luna.LoginCamp;
using Luna.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.Editor.LoginCamp
{
    /// <summary>
    /// 《LUNA WORLD · 月光营地》Unity Editor 自动化构建、校验与 1920×1080 真实相机渲染截屏工具（幂等可重复执行）。
    /// </summary>
    [InitializeOnLoad]
    public static class LoginCampEditorBuilder
    {
        const string ConfigAssetPath = "Assets/Luna/Resources/LoginCampConfig.asset";
        const string SceneAssetPath = "Assets/Luna/Scenes/MoonlitCamp.unity";
        const string PrefabDir = "Assets/Luna/Prefabs/LoginCamp";
        const string ScreenshotDir = "docs/login-camp/screenshots";
        const string AutoFlagPath = "Temp/luna_camp_auto_v2.flag";
        const string AutoDonePath = "Temp/luna_camp_auto_v2.done";
        const string RefreshFlagPath = "Temp/luna_camp_refresh.flag";
        const string AutoToken = "V5";

        static bool _runningAuto;

        static LoginCampEditorBuilder()
        {
            EditorApplication.update -= PollAutoTrigger;
            EditorApplication.update += PollAutoTrigger;
        }

        static void PollAutoTrigger()
        {
            if (_runningAuto || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (File.Exists(RefreshFlagPath))
            {
                try { File.Delete(RefreshFlagPath); } catch { }
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
                return;
            }
            if (!File.Exists(AutoFlagPath))
                return;
            if (File.ReadAllText(AutoFlagPath).Trim() != AutoToken)
                return;
            _runningAuto = true;
            var sb = new StringBuilder();
            try
            {
                File.Delete(AutoFlagPath);
                sb.AppendLine("=== LUNA AUTO RUN START ===");

                LunaFantasticUiEditor.BuildTheme();
                var skinOk = LunaFantasticUiEditor.ValidateReferences();
                sb.AppendLine("SKIN_VALIDATE=" + (skinOk ? "PASS" : "FAIL"));

                BuildConfig();
                var campOk = Validate();
                sb.AppendLine("CAMP_VALIDATE=" + (campOk ? "PASS" : "FAIL"));

                var capSummary = CaptureScreenshotsInternal();
                sb.AppendLine(capSummary);
                sb.AppendLine("=== LUNA AUTO RUN DONE ===");
            }
            catch (Exception ex)
            {
                sb.AppendLine("EXCEPTION: " + ex);
            }
            finally
            {
                File.WriteAllText(AutoDonePath, sb.ToString(), Encoding.UTF8);
                _runningAuto = false;
            }
        }

        [MenuItem("Luna/Login Camp/Scan Assets", false, 10)]
        public static void ScanAssets()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<LoginCampConfig>(ConfigAssetPath);
            if (cfg == null)
            {
                Debug.LogWarning("[MoonlitCamp] 未找到 LoginCampConfig.asset，请执行 Build Config。");
                return;
            }
            var fields = typeof(LoginCampConfig).GetFields();
            int total = 0, valid = 0;
            foreach (var f in fields)
            {
                if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType))
                {
                    total++;
                    if (f.GetValue(cfg) as UnityEngine.Object != null) valid++;
                }
            }
            Debug.Log($"[MoonlitCamp] 资源扫描完成：{valid}/{total} 个美术与音频引用已就绪。");
        }

        [MenuItem("Luna/Login Camp/Build Config", false, 20)]
        public static LoginCampConfig BuildConfig()
        {
            EnsureFolder("Assets/Luna/Resources");
            var cfg = AssetDatabase.LoadAssetAtPath<LoginCampConfig>(ConfigAssetPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<LoginCampConfig>();
                AssetDatabase.CreateAsset(cfg, ConfigAssetPath);
            }

            T Load<T>(string path) where T : UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>(path);

            cfg.pineA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Trees/Pines/Pine_A/Pine_A.prefab");
            cfg.pineB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Trees/Pines/Pine_B/Pine_B.prefab");
            cfg.pineC = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Trees/Pines/Pine_C/Pine_C.prefab");
            cfg.conifer = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Trees/Conifer/Conifer.prefab");
            cfg.fantasyTree = Load<GameObject>("Assets/Fantasy Forest Environment Free Sample/Meshes/Prefabs/tree_1.prefab");

            cfg.rockA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Rocks/Rock_A_01.prefab");
            cfg.rockB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Rocks/Rock_B_01.prefab");
            cfg.rockOvergrownA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Rocks/Rock_Overgrown_A.prefab");
            cfg.rockOvergrownB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Rocks/Rock_Overgrown_B.prefab");
            cfg.bushA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Bush_A.prefab");
            cfg.bushB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Bush_B.prefab");
            cfg.fernA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Fern_A.prefab");
            cfg.fernB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Fern_B.prefab");
            cfg.grassA = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Grass_A.prefab");
            cfg.grassB = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Grass_B.prefab");
            cfg.shrub = Load<GameObject>("Assets/TerrainDemoScene_URP/Prefabs/Details/Shrub.prefab");

            cfg.cfxrFire = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Fire/CFXR Fire.prefab");
            cfg.cfxrSparks = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Electric/CFXR2 Sparks Rain.prefab");
            cfg.cfxrSmoke = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Misc/CFXR Smoke Source 3D.prefab");
            cfg.cfxrAmbientGlows = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Misc/CFXR3 Ambient Glows.prefab");
            cfg.cfxrLightGlow = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Light/CFXR3 LightGlow A (Loop).prefab");

            cfg.maleWarriorFx = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Sword Trails/Fire/CFXR4 Sword Trail FIRE (360 Thin Spiral).prefab");
            cfg.femaleWarriorFx = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Magic Misc/CFXR3 Magic Aura A (Runic).prefab");
            cfg.archerWindFx = Load<GameObject>("Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Nature/CFXR4 Wind Trails.prefab");

            cfg.maleHeroPrefab = Load<GameObject>("Assets/Luna/Prefabs/PlayerTinyHero.prefab");
            cfg.femaleHeroPrefab = Load<GameObject>("Assets/Luna/Prefabs/PlayerTinyHeroFemale.prefab");
            cfg.archerHeroPrefab = Load<GameObject>("Assets/Luna/Content/BossRoomArcher/Resources/LunaArcher/Archer.prefab");

            cfg.windAmbience = Load<AudioClip>("Assets/FPS/Audio/Music/Wind Ambience.mp3");
            cfg.uiClickSfx = Load<AudioClip>("Assets/FPS/Audio/SFX/UI/Notification_Snap.wav");
            cfg.uiHoverSfx = Load<AudioClip>("Assets/FPS/Audio/SFX/UI/Notification_End.wav");
            cfg.uiConfirmSfx = Load<AudioClip>("Assets/FPS/Audio/SFX/UI/Notification_Chime.wav");
            cfg.footstepA = Load<AudioClip>("Assets/StarterAssets/ThirdPersonController/Character/Sfx/Player_Footstep_01.wav");
            cfg.footstepB = Load<AudioClip>("Assets/StarterAssets/ThirdPersonController/Character/Sfx/Player_Footstep_02.wav");
            cfg.archerPowerShotSfx = Load<AudioClip>("Assets/Luna/Content/BossRoomArcher/Resources/LunaArcher/Audio/archer_powershot.wav")
                                     ?? Load<AudioClip>("Assets/FPS/Audio/SFX/Weapons/Launcher_Release.wav");
            cfg.archerVolleySfx = Load<AudioClip>("Assets/Luna/Content/BossRoomArcher/Resources/LunaArcher/Audio/archer_volley.wav")
                                  ?? Load<AudioClip>("Assets/FPS/Audio/SFX/Weapons/Launcher_Charge_BuildUp.wav");

            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            Debug.Log("[MoonlitCamp] LoginCampConfig.asset 构建完成。");
            return cfg;
        }

        [MenuItem("Luna/Login Camp/Build Complete Scene", false, 30)]
        public static void BuildCompleteScene()
        {
            BuildConfig();
            EnsureFolder("Assets/Luna/Scenes");
            EnsureFolder(PrefabDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("MoonlitCamp");
            var director = root.AddComponent<LoginCampDirector>();
            director.BootAndOpen(playOpening: false);

            EditorSceneManager.SaveScene(scene, SceneAssetPath);
            AssetDatabase.Refresh();
            Debug.Log("[MoonlitCamp] 独立场景已幂等保存至: " + SceneAssetPath);
        }

        [MenuItem("Luna/Login Camp/Capture Screenshots", false, 40)]
        public static void CaptureScreenshots()
        {
            var summary = CaptureScreenshotsInternal();
            Debug.Log(summary);
        }

        static string CaptureScreenshotsInternal()
        {
            var cfg = BuildConfig();
            var skin = AssetDatabase.LoadAssetAtPath<LunaUiSkin>("Assets/Luna/Resources/LunaUiSkin.asset");
            if (skin != null) LunaTheme.SetSkinForTest(skin);
            Directory.CreateDirectory(ScreenshotDir);

            var holder = new GameObject("__CampShotCaptureRoot");
            GameObject tempUiRoot = null;
            var sb = new StringBuilder();
            try
            {
                holder.transform.position = new Vector3(0f, 520f, 0f);
                var env = new GameObject("Env").AddComponent<LoginCampEnvironment>();
                env.transform.SetParent(holder.transform, false);
                env.Build(cfg);

                var lighting = new GameObject("Lighting").AddComponent<LoginCampLighting>();
                lighting.transform.SetParent(holder.transform, false);
                lighting.Setup(cfg, env.CampFireLocalPos, env.LanternLightLocalPos);

                var heroes = new GameObject("Heroes").AddComponent<LoginCampHeroStage>();
                heroes.transform.SetParent(holder.transform, false);
                heroes.Build(cfg);

                var camRig = new GameObject("Camera").AddComponent<LoginCampCamera>();
                camRig.transform.SetParent(holder.transform, false);
                camRig.Initialize(cfg);

                // 审计渲染器、材质与粉红 Shader
                var renderers = holder.GetComponentsInChildren<Renderer>(true);
                int pinkCount = 0, missingMatCount = 0;
                var missingNames = new StringBuilder();
                for (var i = 0; i < renderers.Length; i++)
                {
                    var mats = renderers[i].sharedMaterials;
                    for (var m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null)
                        {
                            // ParticleSystemRenderer slot 1 为未启用的 Trail 材质槽，属 Unity 正常行为
                            if (renderers[i] is ParticleSystemRenderer && m > 0)
                                continue;
                            missingMatCount++;
                            if (missingMatCount <= 8)
                                missingNames.Append(renderers[i].name).Append(",");
                            continue;
                        }
                        if (mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader")
                            pinkCount++;
                    }
                }
                sb.AppendLine($"CAMP_AUDIT renderers={renderers.Length} missingMats={missingMatCount} pinkShaders={pinkCount} missing=[{missingNames}]");

                // 步进粒子系统与角色动画，使火焰、火星、萤火虫与待机姿势在截图中处于生动运行状态
                SimulateParticles(holder, 2.2f);
                StepAnimators(heroes.gameObject, 0.25f);

                // 搭建临时 ScreenSpaceCamera UI（近平面距离 0.35/0.25，杜绝任何 3D 物体穿插到 UI 前方）
                var uiRoot = LunaUiRoot.Ensure();
                tempUiRoot = uiRoot.gameObject;
                SetCanvasCameraMode(uiRoot.WindowCanvas, camRig.MainCamera, 0.35f);
                SetCanvasCameraMode(uiRoot.PopupCanvas, camRig.MainCamera, 0.25f);

                var campUi = new GameObject("CaptureUi").AddComponent<LoginCampUi>();
                campUi.transform.SetParent(holder.transform, false);
                campUi.Build();
                campUi.SetCurtainImmediate(0f, Color.black);
                campUi.SyncData(2, 8081, "Luna", false, "欢迎来到 LUNA WORLD · 月光营地", "");

                // 01 Opening (pure 3D sky, moon, castle, mountains)
                heroes.SetSelectedHero(2, false, false);
                heroes.ApplyTargetPoseImmediate();
                lighting.FocusHero(heroes.GetHeroLocalPos(2), false);
                lighting.SnapToTargetImmediate();
                campUi.SetState(CampVisualState.Opening);
                campUi.SetCurtainImmediate(0f, Color.black);
                RenderShot(camRig, CampCameraShot.OpeningSky, Path.Combine(ScreenshotDir, "01_Opening.png"));

                // 02 MoonlitCamp Wide (pure 3D clearing + 3 heroes + campfire)
                campUi.SetState(CampVisualState.InGame);
                campUi.SetCurtainImmediate(0f, Color.black);
                RenderShot(camRig, CampCameraShot.CampWide, Path.Combine(ScreenshotDir, "02_MoonlitCamp.png"));

                // 03 Login (3D camp + real FANTASTIC UI Login panel & LUNA WORLD Logo)
                campUi.SetState(CampVisualState.LoginIdle);
                campUi.SetCurtainImmediate(0f, Color.black);
                RenderShot(camRig, CampCameraShot.LoginIdle, Path.Combine(ScreenshotDir, "03_Login.png"));

                // 04 Character Overview (all 3 heroes framed with bottom cards)
                campUi.SetState(CampVisualState.CharacterOverview);
                campUi.SyncData(0, 8081, "Luna", false, "选择你的英雄踏上冒险征途", "");
                campUi.SetCurtainImmediate(0f, Color.black);
                RenderShot(camRig, CampCameraShot.CharacterOverview, Path.Combine(ScreenshotDir, "04_CharacterOverview.png"));

                // 05 Male Warrior Focus
                heroes.SetSelectedHero(0, true, true);
                heroes.ApplyTargetPoseImmediate();
                lighting.FocusHero(heroes.GetHeroLocalPos(0), true);
                lighting.SnapToTargetImmediate();
                StepAnimators(heroes.gameObject, 0.12f);
                SimulateParticles(holder, 0.30f);
                campUi.SetState(CampVisualState.CharacterFocus);
                campUi.SyncData(0, 8081, "Luna", false, "已聚焦：男勇者（圣剑勇者）", "");
                RenderShot(camRig, CampCameraShot.MaleWarriorFocus, Path.Combine(ScreenshotDir, "05_MaleWarrior.png"));

                // 06 Female Warrior Focus
                heroes.SetSelectedHero(1, true, true);
                heroes.ApplyTargetPoseImmediate();
                lighting.FocusHero(heroes.GetHeroLocalPos(1), true);
                lighting.SnapToTargetImmediate();
                StepAnimators(heroes.gameObject, 0.12f);
                SimulateParticles(holder, 0.30f);
                campUi.SyncData(1, 8081, "Luna", false, "已聚焦：女勇者（圣剑勇者）", "");
                RenderShot(camRig, CampCameraShot.FemaleWarriorFocus, Path.Combine(ScreenshotDir, "06_FemaleWarrior.png"));

                // 07 Archer Focus (idle)
                heroes.SetSelectedHero(2, true, false);
                heroes.ApplyTargetPoseImmediate();
                lighting.FocusHero(heroes.GetHeroLocalPos(2), true);
                lighting.SnapToTargetImmediate();
                StepAnimators(heroes.gameObject, 0.15f);
                campUi.SyncData(2, 8081, "Luna", false, "已聚焦：森林游侠（弓箭手）", "");
                RenderShot(camRig, CampCameraShot.ArcherFocus, Path.Combine(ScreenshotDir, "07_Archer.png"));

                // 08 Archer Attack / Showcase (bow draw / volley pose + wind FX)
                heroes.PlayHeroShowcase(2);
                heroes.ApplyTargetPoseImmediate();
                StepAnimators(heroes.gameObject, 0.25f);
                SimulateParticles(holder, 0.35f);
                RenderShot(camRig, CampCameraShot.ArcherFocus, Path.Combine(ScreenshotDir, "08_ArcherAttack.png"));

                // 09 Enter World walk-away shot (full-body hero walking along moonlit forest trail toward Distant Castle!)
                campUi.SetState(CampVisualState.EnteringWorld);
                campUi.SetCurtainImmediate(0f, Color.black);
                heroes.BeginWalkIntoForest(2);
                var archTr = heroes.GetHeroTransform(2);
                if (archTr != null)
                {
                    var wp = new Vector3(-0.35f, 0f, -4.25f);
                    wp.y = LoginCampEnvironment.SampleLocalGroundY(wp.x, wp.z);
                    archTr.localPosition = wp;
                    archTr.localRotation = Quaternion.Euler(0f, 184f, 0f);
                }
                StepAnimators(heroes.gameObject, 0.22f);
                camRig.BeginEnterWorldFollow(archTr);
                if (archTr != null)
                {
                    var h = archTr.localPosition;
                    camRig.MainCamera.transform.localPosition = h + new Vector3(-0.65f, 1.95f, 4.95f);
                    camRig.MainCamera.transform.LookAt(camRig.transform.TransformPoint(h + new Vector3(0.15f, 1.75f, -8.5f)), Vector3.up);
                }
                RenderCurrentCamera(camRig.MainCamera, Path.Combine(ScreenshotDir, "09_EnterWorld.png"));

                // 10 Loading mist card
                campUi.SetState(CampVisualState.Loading);
                campUi.SetCurtainImmediate(0.92f, new Color(0.05f, 0.10f, 0.19f, 1f));
                campUi.FadeCurtainTo(0.92f, new Color(0.05f, 0.10f, 0.19f, 1f), "正在穿越月光迷雾，验证身份并进入世界...");
                RenderCurrentCamera(camRig.MainCamera, Path.Combine(ScreenshotDir, "10_Loading.png"));

                lighting.RestoreSceneAtmosphere();
                sb.AppendLine("SCREENSHOTS_CAPTURED=10 dir=" + Path.GetFullPath(ScreenshotDir));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
                if (tempUiRoot != null)
                    UnityEngine.Object.DestroyImmediate(tempUiRoot);
            }
            return sb.ToString();
        }

        [MenuItem("Luna/Login Camp/Validate", false, 50)]
        public static bool Validate()
        {
            var ok = true;
            var cfg = AssetDatabase.LoadAssetAtPath<LoginCampConfig>(ConfigAssetPath);
            if (cfg == null)
            {
                Debug.LogError("[MoonlitCamp] 缺少 LoginCampConfig.asset");
                return false;
            }
            foreach (var f in typeof(LoginCampConfig).GetFields())
            {
                if (!typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType))
                    continue;
                if (f.GetValue(cfg) as UnityEngine.Object == null)
                {
                    Debug.LogError("[MoonlitCamp] LoginCampConfig 缺失引用: " + f.Name);
                    ok = false;
                }
            }

            var listeners = UnityEngine.Object.FindObjectsOfType<AudioListener>(true);
            var activeListeners = 0;
            for (var i = 0; i < listeners.Length; i++)
                if (listeners[i] != null && listeners[i].enabled && listeners[i].gameObject.activeInHierarchy)
                    activeListeners++;
            if (activeListeners > 1)
                Debug.LogWarning($"[MoonlitCamp] 场景存在 {activeListeners} 个活跃 AudioListener。");

            var es = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
            if (es.Length > 1)
                Debug.LogWarning($"[MoonlitCamp] 场景存在 {es.Length} 个 EventSystem。");

            if (ok)
                Debug.Log("[MoonlitCamp] 校验通过：全部 35 项美术/特效/角色/音频引用完整。");
            return ok;
        }

        static void SetCanvasCameraMode(Canvas canvas, Camera cam, float planeDist)
        {
            if (canvas == null || cam == null) return;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = planeDist;
        }

        static void SimulateParticles(GameObject root, float seconds)
        {
            var systems = root.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < systems.Length; i++)
            {
                if (systems[i] != null)
                    systems[i].Simulate(seconds, true, false);
            }
        }

        static void StepAnimators(GameObject root, float seconds)
        {
            var anims = root.GetComponentsInChildren<Animator>(true);
            for (var i = 0; i < anims.Length; i++)
            {
                if (anims[i] != null && anims[i].runtimeAnimatorController != null)
                    anims[i].Update(seconds);
            }
            var bridges = root.GetComponentsInChildren<Luna.Combat.ArcherArmBridge>(true);
            for (var i = 0; i < bridges.Length; i++)
            {
                if (bridges[i] != null)
                    bridges[i].SyncNow();
            }
        }

        static void RenderShot(LoginCampCamera camRig, CampCameraShot shot, string outputPath)
        {
            camRig.SnapToShot(shot);
            RenderCurrentCamera(camRig.MainCamera, outputPath);
        }

        static void RenderCurrentCamera(Camera cam, string outputPath)
        {
            const int w = 1920;
            const int h = 1080;
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;
            var parts = assetFolderPath.Split('/');
            var cur = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
