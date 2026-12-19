using UnityEngine;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 《LUNA WORLD · 月光营地》纯数据资产配置（挂载于 Assets/Luna/Resources/LoginCampConfig.asset）。
    /// 集中绑定已核实的真实 URP 树木/岩石/植被、Cartoon FX 火焰粒子、角色预制体与音频资源，
    /// 保证运行时零 AssetDatabase 依赖且在 Editor 与打包构建中完全一致。
    /// </summary>
    [CreateAssetMenu(menuName = "Luna/Login Camp Config", fileName = "LoginCampConfig")]
    public sealed class LoginCampConfig : ScriptableObject
    {
        [Header("Trees & Midground Forest (URP)")]
        public GameObject pineA;
        public GameObject pineB;
        public GameObject pineC;
        public GameObject conifer;
        public GameObject fantasyTree;

        [Header("Rocks & Ground Details (URP)")]
        public GameObject rockA;
        public GameObject rockB;
        public GameObject rockOvergrownA;
        public GameObject rockOvergrownB;
        public GameObject bushA;
        public GameObject bushB;
        public GameObject fernA;
        public GameObject fernB;
        public GameObject grassA;
        public GameObject grassB;
        public GameObject shrub;

        [Header("Campfire & Ambient VFX (Cartoon FX Remaster)")]
        public GameObject cfxrFire;
        public GameObject cfxrSparks;
        public GameObject cfxrSmoke;
        public GameObject cfxrAmbientGlows;
        public GameObject cfxrLightGlow;

        [Header("Hero Showcase VFX")]
        public GameObject maleWarriorFx;
        public GameObject femaleWarriorFx;
        public GameObject archerWindFx;

        [Header("Real Playable Heroes")]
        public GameObject maleHeroPrefab;
        public GameObject femaleHeroPrefab;
        public GameObject archerHeroPrefab;

        [Header("Audio Clips")]
        public AudioClip windAmbience;
        public AudioClip uiClickSfx;
        public AudioClip uiHoverSfx;
        public AudioClip uiConfirmSfx;
        public AudioClip footstepA;
        public AudioClip footstepB;
        public AudioClip archerPowerShotSfx;
        public AudioClip archerVolleySfx;

        [Header("Mood & Timing")]
        public Vector3 stageWorldOrigin = new Vector3(0f, 520f, 0f);
        public float openingDuration = 4.6f;
        public float cameraBlendSeconds = 0.85f;
        public Color nightSkyZenith = new Color32(10, 17, 40, 255);
        public Color nightSkyHorizon = new Color32(22, 48, 72, 255);
        public Color nightFogColor = new Color32(14, 30, 50, 255);
        public Color moonLightColor = new Color32(185, 219, 255, 255);
        public Color campFireColor = new Color32(255, 145, 56, 255);

        public static LoginCampConfig Load()
        {
            return Resources.Load<LoginCampConfig>("LoginCampConfig");
        }
    }
}
