using UnityEngine;

namespace Luna.UI
{
    // 由现有 UI 根节点持有，跟随场景销毁，共用游戏的 AudioListener。
    [DisallowMultipleComponent]
    public sealed class LunaUiChimes : MonoBehaviour
    {
        public enum Cue { Hover, Tap, Open, Confirm, Hero }
        AudioSource source;
        readonly AudioClip[] clips = new AudioClip[5];
        readonly float[] next = new float[5];

        public static void Play(Cue cue)
        {
            var root = LunaUiRoot.Instance;
            if (!Application.isPlaying || !root || !root.isActiveAndEnabled) return;
            if (!root.TryGetComponent<LunaUiChimes>(out var player))
                player = root.gameObject.AddComponent<LunaUiChimes>();
            player.Emit(cue);
        }

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
        }

        void Emit(Cue cue)
        {
            int i = (int)cue;
            if (Time.unscaledTime < next[i] || !source.isActiveAndEnabled) return;
            next[i] = Time.unscaledTime + (cue == Cue.Hover ? .12f : .065f);
            if (!clips[i]) clips[i] = Synthesize(cue);
            source.PlayOneShot(clips[i], cue == Cue.Hover ? .065f : .155f);
        }

        // 轻触是短促的木琴音，展开和确认用错开的五度与八度音。
        static AudioClip Synthesize(Cue cue)
        {
            const int rate = 44100;
            float root = cue switch
            {
                Cue.Hover => 987.77f, Cue.Tap => 659.25f, Cue.Open => 392f,
                Cue.Hero => 493.88f, _ => 523.25f
            };
            float duration = cue == Cue.Hover ? .075f : cue == Cue.Tap ? .11f : .38f;
            var samples = new float[(int)(rate * duration)];
            for (int i = 0; i < samples.Length; ++i)
            {
                float t = i / (float)rate;
                float v = Bell(t, root, duration);
                if (duration > .2f)
                    v += .54f * Bell(t - .046f, root * 1.5f, duration - .046f)
                        + .4f * Bell(t - .093f, root * 2, duration - .093f);
                samples[i] = .46f * v;
            }
            var clip = AudioClip.Create("Moonlit " + cue, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static float Bell(float t, float hz, float length)
        {
            if (t <= 0) return 0;
            float a = Mathf.Clamp01(t / .004f) * Mathf.Exp(-6 * t / length)
                      * Mathf.Clamp01((length - t) / .01f);
            float phase = 2 * Mathf.PI * hz * t;
            return a * (Mathf.Sin(phase) + .12f * Mathf.Sin(phase * 2.01f));
        }

        void OnDestroy()
        {
            foreach (var clip in clips)
                if (clip) Destroy(clip);
        }
    }
}
