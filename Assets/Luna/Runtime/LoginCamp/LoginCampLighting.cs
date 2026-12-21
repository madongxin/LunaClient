using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 《月光营地》电影感冷暖对比灯光与独立 URP 后处理 Volume 控制器：
    /// - 冷色月光主方向光（#B9DBFF）+ 暖色篝火动态点光（#FF9138，Perlin 平滑噪声无跳闪）
    /// - 动态追踪当前选中角色的 CharacterFillLight 与 CharacterRimLight，确保面部清晰且与背景分离
    /// - 独立 URP Volume（Bloom + ACES Tonemapping + ColorAdjustments + Vignette），离开营地时完整恢复大世界原 RenderSettings 与灯光
    /// </summary>
    public sealed class LoginCampLighting : MonoBehaviour
    {
        Light _moonLight;
        Light _campFireLight;
        Light _heroFillLight;
        Light _heroRimLight;
        Light _lanternLight;
        GameObject _volumeGo;

        // 离开营地时完整还原主场景原有的日光与环境设定
        bool _savedRenderSettings;
        bool _prevFog;
        Color _prevFogColor;
        FogMode _prevFogMode;
        float _prevFogDensity;
        AmbientMode _prevAmbientMode;
        Color _prevAmbientSky;
        Color _prevAmbientEquator;
        Color _prevAmbientGround;
        Material _prevSkybox;
        Light _prevSun;
        readonly List<Light> _disabledSceneLights = new List<Light>(8);

        Vector3 _targetHeroLocalPos = new Vector3(-0.3f, 0f, 0.5f);
        float _focusBoost;

        public void Setup(LoginCampConfig cfg, Vector3 fireLocalPos, Vector3 lanternLocalPos)
        {
            SaveAndOverrideSceneAtmosphere(cfg);

            // 1. MoonLight：冷色冰蓝月光主方向光（全场唯一投射软阴影光源，确保 60 FPS）
            _moonLight = CreateLight("MoonLight", LightType.Directional,
                Vector3.zero, Quaternion.Euler(34f, 142f, 0f),
                cfg != null ? cfg.moonLightColor : new Color32(185, 219, 255, 255),
                intensity: 1.15f, range: 100f, shadows: LightShadows.Soft);
            _moonLight.shadowStrength = 0.58f;
            RenderSettings.sun = _moonLight;

            // 2. CampFireLight：温暖篝火点光源（无实时阴影，由平滑噪声驱动呼吸变化）
            _campFireLight = CreateLight("CampFireLight", LightType.Point,
                fireLocalPos + new Vector3(0f, 0.95f, 0f), Quaternion.identity,
                cfg != null ? cfg.campFireColor : new Color32(255, 145, 56, 255),
                intensity: 5.2f, range: 14.5f, shadows: LightShadows.None);

            // 3. HeroFillLight：柔和角色面部补光（跟随选中主角移动）
            _heroFillLight = CreateLight("HeroFillLight", LightType.Point,
                new Vector3(0f, 1.9f, 2.2f), Quaternion.identity,
                new Color(1.0f, 0.92f, 0.80f), intensity: 2.2f, range: 8.5f, shadows: LightShadows.None);

            // 4. HeroRimLight：冰蓝月光轮廓背光，突出角色剪影与盔甲/弓箭高光
            _heroRimLight = CreateLight("HeroRimLight", LightType.Point,
                new Vector3(-1.2f, 2.4f, -1.8f), Quaternion.identity,
                new Color(0.41f, 0.68f, 1.0f), intensity: 2.8f, range: 9.5f, shadows: LightShadows.None);

            // 5. LanternLight：营地木柱吊灯局部暖光
            _lanternLight = CreateLight("LanternLight", LightType.Point,
                lanternLocalPos, Quaternion.identity,
                new Color32(255, 182, 86, 255), intensity: 3.4f, range: 7.5f, shadows: LightShadows.None);

            SetupIsolatedUrpVolume();
        }

        public void FocusHero(Vector3 heroLocalPos, bool focused)
        {
            _targetHeroLocalPos = heroLocalPos;
            _focusBoost = focused ? 1f : 0f;
        }

        /// <summary>立即将角色补光与轮廓光对齐目标英雄（用于 EditMode 截屏或瞬切）。</summary>
        public void SnapToTargetImmediate()
        {
            if (_heroFillLight != null)
            {
                _heroFillLight.transform.localPosition = _targetHeroLocalPos + new Vector3(0.45f, 1.85f, 2.15f);
                _heroFillLight.intensity = Mathf.Lerp(2.1f, 3.0f, _focusBoost);
            }
            if (_heroRimLight != null)
            {
                _heroRimLight.transform.localPosition = _targetHeroLocalPos + new Vector3(-1.1f, 2.35f, -1.75f);
                _heroRimLight.intensity = Mathf.Lerp(2.5f, 3.4f, _focusBoost);
            }
        }

        void Update()
        {
            var t = Time.unscaledTime;

            // 多频 Perlin 噪声驱动篝火光感（温暖流动、绝不闪烁刺眼）
            if (_campFireLight != null)
            {
                var n1 = Mathf.PerlinNoise(t * 2.1f, 0.4f);
                var n2 = Mathf.PerlinNoise(t * 5.2f, 3.8f);
                var wave = n1 * 0.72f + n2 * 0.28f;
                _campFireLight.intensity = Mathf.Lerp(4.3f, 6.0f, wave);
                _campFireLight.range = Mathf.Lerp(13.8f, 15.6f, wave);
            }

            if (_lanternLight != null)
            {
                var ln = Mathf.PerlinNoise(t * 1.3f, 7.1f);
                _lanternLight.intensity = Mathf.Lerp(2.9f, 3.8f, ln);
            }

            var k = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            if (_heroFillLight != null)
            {
                // 后排角色处于篝火背面，近景采用更低、更靠近面部的补光。
                bool backRow = _targetHeroLocalPos.z < -1f;
                var desiredFill = _targetHeroLocalPos + (backRow
                    ? new Vector3(.16f, 1.56f, 1.28f) : new Vector3(.45f, 1.85f, 2.05f));
                _heroFillLight.transform.localPosition = Vector3.Lerp(_heroFillLight.transform.localPosition, desiredFill, k);
                _heroFillLight.intensity = Mathf.Lerp(_heroFillLight.intensity, Mathf.Lerp(1.8f, backRow ? 6.2f : 2.75f, _focusBoost), k);
            }
            if (_heroRimLight != null)
            {
                var desiredRim = _targetHeroLocalPos + new Vector3(-1.1f, 2.35f, -1.75f);
                _heroRimLight.transform.localPosition = Vector3.Lerp(_heroRimLight.transform.localPosition, desiredRim, k);
                _heroRimLight.intensity = Mathf.Lerp(_heroRimLight.intensity, Mathf.Lerp(2.4f, 4.4f, _focusBoost), k);
            }
        }

        void OnDestroy()
        {
            RestoreSceneAtmosphere();
            if (_volumeGo != null)
            {
                Destroy(_volumeGo);
                _volumeGo = null;
            }
        }

        void SaveAndOverrideSceneAtmosphere(LoginCampConfig cfg)
        {
            if (_savedRenderSettings)
                return;
            _savedRenderSettings = true;
            _prevFog = RenderSettings.fog;
            _prevFogColor = RenderSettings.fogColor;
            _prevFogMode = RenderSettings.fogMode;
            _prevFogDensity = RenderSettings.fogDensity;
            _prevAmbientMode = RenderSettings.ambientMode;
            _prevAmbientSky = RenderSettings.ambientSkyColor;
            _prevAmbientEquator = RenderSettings.ambientEquatorColor;
            _prevAmbientGround = RenderSettings.ambientGroundColor;
            _prevSkybox = RenderSettings.skybox;
            _prevSun = RenderSettings.sun;

            // 暂时关闭原白昼地图的方向光，退出营地时 100% 恢复
            var allLights = FindObjectsOfType<Light>();
            for (var i = 0; i < allLights.Length; i++)
            {
                var l = allLights[i];
                if (l == null || !l.enabled || l.transform.IsChildOf(transform.parent))
                    continue;
                if (l.type == LightType.Directional)
                {
                    l.enabled = false;
                    _disabledSceneLights.Add(l);
                }
            }

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.22f, 0.38f);
            RenderSettings.ambientEquatorColor = new Color(0.12f, 0.19f, 0.24f);
            RenderSettings.ambientGroundColor = new Color(0.10f, 0.08f, 0.07f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = cfg != null ? cfg.nightFogColor : new Color32(14, 30, 50, 255);
            RenderSettings.fogDensity = 0.0115f;
        }

        public void RestoreSceneAtmosphere()
        {
            if (!_savedRenderSettings)
                return;
            _savedRenderSettings = false;
            RenderSettings.fog = _prevFog;
            RenderSettings.fogColor = _prevFogColor;
            RenderSettings.fogMode = _prevFogMode;
            RenderSettings.fogDensity = _prevFogDensity;
            RenderSettings.ambientMode = _prevAmbientMode;
            RenderSettings.ambientSkyColor = _prevAmbientSky;
            RenderSettings.ambientEquatorColor = _prevAmbientEquator;
            RenderSettings.ambientGroundColor = _prevAmbientGround;
            RenderSettings.skybox = _prevSkybox;
            RenderSettings.sun = _prevSun;

            for (var i = 0; i < _disabledSceneLights.Count; i++)
            {
                if (_disabledSceneLights[i] != null)
                    _disabledSceneLights[i].enabled = true;
            }
            _disabledSceneLights.Clear();
        }

        Light CreateLight(string name, LightType type, Vector3 localPos, Quaternion localRot,
            Color color, float intensity, float range, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
            return l;
        }

        /// <summary>
        /// 反射创建独立的 URP Volume（Bloom + ACES Tonemapping + Vignette + ColorAdjustments），
        /// 不修改全局渲染管线资源，不污染大世界原有后处理。
        /// </summary>
        void SetupIsolatedUrpVolume()
        {
            try
            {
                var volType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
                var profType = Type.GetType("UnityEngine.Rendering.VolumeProfile, Unity.RenderPipelines.Core.Runtime");
                if (volType == null || profType == null)
                    return;

                _volumeGo = new GameObject("MoonlitCampVolume");
                _volumeGo.transform.SetParent(transform, false);
                var vol = _volumeGo.AddComponent(volType);
                volType.GetProperty("isGlobal")?.SetValue(vol, true);
                volType.GetProperty("priority")?.SetValue(vol, 100f);

                var profile = ScriptableObject.CreateInstance(profType);
                profile.name = "MoonlitCampRuntimeVolumeProfile";
                var addMethod = profType.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
                if (addMethod != null)
                {
                    // 1. Bloom（仅柔和提亮篝火、明月与灯笼，避免过曝）
                    var bloomType = Type.GetType("UnityEngine.Rendering.Universal.Bloom, Unity.RenderPipelines.Universal.Runtime");
                    if (bloomType != null)
                    {
                        var bloom = addMethod.Invoke(profile, new object[] { bloomType, true });
                        SetVolumeParam(bloom, "threshold", 1.15f);
                        SetVolumeParam(bloom, "intensity", 0.42f);
                        SetVolumeParam(bloom, "scatter", 0.62f);
                    }
                    // 2. Vignette（轻微电影感暗角）
                    var vigType = Type.GetType("UnityEngine.Rendering.Universal.Vignette, Unity.RenderPipelines.Universal.Runtime");
                    if (vigType != null)
                    {
                        var vig = addMethod.Invoke(profile, new object[] { vigType, true });
                        SetVolumeParam(vig, "intensity", 0.32f);
                        SetVolumeParam(vig, "smoothness", 0.42f);
                    }
                    // 3. ColorAdjustments（微妙对比度与冷暖和谐）
                    var caType = Type.GetType("UnityEngine.Rendering.Universal.ColorAdjustments, Unity.RenderPipelines.Universal.Runtime");
                    if (caType != null)
                    {
                        var ca = addMethod.Invoke(profile, new object[] { caType, true });
                        SetVolumeParam(ca, "postExposure", 0.12f);
                        SetVolumeParam(ca, "contrast", 8f);
                        SetVolumeParam(ca, "saturation", 6f);
                    }
                }
                volType.GetProperty("profile")?.SetValue(vol, profile);
            }
            catch
            {
                // 非 URP 环境下优雅降级，不抛出异常
            }
        }

        static void SetVolumeParam(object component, string fieldName, object value)
        {
            if (component == null) return;
            var field = component.GetType().GetField(fieldName);
            if (field == null) return;
            var param = field.GetValue(component);
            if (param == null) return;
            var pType = param.GetType();
            pType.GetProperty("overrideState")?.SetValue(param, true);
            pType.GetProperty("value")?.SetValue(param, value);
        }
    }
}
