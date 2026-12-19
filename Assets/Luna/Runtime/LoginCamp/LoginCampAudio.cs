using Luna.Combat;
using UnityEngine;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 《月光营地》环境与交互音效管理器：
    /// - 夜间森林微风（复用已授权 Wind Ambience.mp3）
    /// - 程序化合成温暖低噪篝火木柴噼啪声（零外部版权风险）
    /// - UI 点击/悬停/确认、角色展示（弓箭手拉弓/剑士挥刃）与离营脚步声
    /// - 离开营地平滑淡出，不额外创建 AudioListener
    /// </summary>
    public sealed class LoginCampAudio : MonoBehaviour
    {
        LoginCampConfig _cfg;
        AudioSource _windSource;
        AudioSource _fireSource;
        AudioSource _sfxSource;
        AudioClip _proceduralFireClip;
        bool _fadingOut;
        float _fadeMul = 1f;
        int _stepToggle;

        public void Initialize(LoginCampConfig cfg)
        {
            _cfg = cfg;
            _windSource = gameObject.AddComponent<AudioSource>();
            _windSource.loop = true;
            _windSource.spatialBlend = 0f;
            _windSource.volume = 0.22f;
            if (cfg != null && cfg.windAmbience != null)
            {
                _windSource.clip = cfg.windAmbience;
                _windSource.Play();
            }

            _fireSource = gameObject.AddComponent<AudioSource>();
            _fireSource.loop = true;
            _fireSource.spatialBlend = 0f;
            _fireSource.volume = 0.16f;
            _proceduralFireClip = CreateWarmCampfireClip();
            _fireSource.clip = _proceduralFireClip;
            _fireSource.Play();

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.volume = 0.55f;
        }

        void OnDestroy()
        {
            if (_proceduralFireClip != null)
            {
                Destroy(_proceduralFireClip);
                _proceduralFireClip = null;
            }
        }

        public void PlayUiClick()
        {
            if (_cfg != null && _cfg.uiClickSfx != null && _sfxSource != null)
                _sfxSource.PlayOneShot(_cfg.uiClickSfx, 0.45f * _fadeMul);
        }

        public void PlayUiConfirm()
        {
            if (_cfg != null && _cfg.uiConfirmSfx != null && _sfxSource != null)
                _sfxSource.PlayOneShot(_cfg.uiConfirmSfx, 0.58f * _fadeMul);
        }

        public void PlayHeroShowcase(int heroId)
        {
            if (_sfxSource == null)
                return;
            if (heroId == 2 && _cfg != null && _cfg.archerPowerShotSfx != null)
            {
                _sfxSource.PlayOneShot(_cfg.archerPowerShotSfx, 0.52f * _fadeMul);
                return;
            }
            var castClip = ProceduralCombatSfx.GetCastClip(heroId == 0 ? 101u : 107u, false);
            if (castClip != null)
                _sfxSource.PlayOneShot(castClip, 0.48f * _fadeMul);
            else
                PlayUiClick();
        }

        public void PlayFootstep()
        {
            if (_sfxSource == null || _cfg == null)
                return;
            var clip = (_stepToggle++ % 2 == 0) ? _cfg.footstepA : _cfg.footstepB;
            if (clip != null)
                _sfxSource.PlayOneShot(clip, 0.40f * _fadeMul);
        }

        public void FadeOut()
        {
            _fadingOut = true;
        }

        public void ResetVolume()
        {
            _fadingOut = false;
            _fadeMul = 1f;
            if (_windSource != null) _windSource.volume = 0.22f;
            if (_fireSource != null) _fireSource.volume = 0.16f;
        }

        void Update()
        {
            if (!_fadingOut)
                return;
            _fadeMul = Mathf.MoveTowards(_fadeMul, 0f, Time.unscaledDeltaTime * 1.4f);
            if (_windSource != null) _windSource.volume = 0.22f * _fadeMul;
            if (_fireSource != null) _fireSource.volume = 0.16f * _fadeMul;
        }

        static AudioClip CreateWarmCampfireClip()
        {
            const int sampleRate = 22050;
            const int length = sampleRate * 4;
            var data = new float[length];
            var rng = new System.Random(20261219);
            float lp = 0f;
            for (var i = 0; i < length; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // 低频温暖火焰轰鸣
                lp = lp * 0.94f + white * 0.06f;
                var sample = lp * 0.55f;
                // 偶发细微木柴爆裂火星声
                if (rng.NextDouble() < 0.00055)
                    sample += white * 0.42f;
                // 首尾 0.1s 淡入淡出无缝循环
                var fade = 1f;
                if (i < 2200) fade = i / 2200f;
                else if (i > length - 2200) fade = (length - i) / 2200f;
                data[i] = Mathf.Clamp(sample * fade, -0.8f, 0.8f);
            }
            var clip = AudioClip.Create("CampFireCrackleLoop", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
