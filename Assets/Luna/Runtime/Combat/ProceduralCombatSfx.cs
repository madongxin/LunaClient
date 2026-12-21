using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// Synthesizes rich, distinct procedural fantasy combat SFX (44.1kHz AudioClips, cached once)
    /// so every single player skill (Q/101..107), projectile/meteor detonation, hit, crit, kill,
    /// and monster skill has unmistakable audio without relying on sparse FPS gun wavs.
    /// </summary>
    public static class ProceduralCombatSfx
    {
        const int SampleRate = 44100;
        static readonly Dictionary<int, AudioClip> Cache = new Dictionary<int, AudioClip>();

        public static AudioClip GetCastClip(uint skillId, bool isQuickCombo = false)
        {
            var key = isQuickCombo && skillId == 101 ? 1010 : (int)skillId;
            if (Cache.TryGetValue(key, out var clip) && clip != null)
                return clip;

            switch (key)
            {
                case 1010: clip = BuildQuickSlash(); break;
                case 101:  clip = BuildSwordWave(); break;
                case 102:  clip = BuildFrostLanceCast(); break;
                case 103:  clip = BuildWhirlwind(); break;
                case 104:  clip = BuildMeteorCast(); break;
                case 105:  clip = BuildThunderNova(); break;
                case 106:  clip = BuildSoulEruption(); break;
                case 107:  clip = BuildRadiantJudgment(); break;
                case 2001: clip = BuildBossFlameShock(); break;
                case 2101: clip = BuildMonsterClaw(); break;
                case 2102: clip = BuildShadowBolt(); break;
                default:   clip = BuildQuickSlash(); break;
            }
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetImpactClip(uint skillId)
        {
            var key = 50000 + (int)skillId;
            if (Cache.TryGetValue(key, out var clip) && clip != null)
                return clip;

            switch (skillId)
            {
                case 102:  clip = BuildFrostNovaImpact(); break;
                case 104:  clip = BuildMeteorExplosion(); break;
                case 2001: clip = BuildBossFlameShock(); break;
                default:   clip = BuildHitNormal(); break;
            }
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetHitClip(bool isCrit, bool isKill)
        {
            var key = isKill ? 90003 : (isCrit ? 90002 : 90001);
            if (Cache.TryGetValue(key, out var clip) && clip != null)
                return clip;

            clip = isKill ? BuildKillImpact() : (isCrit ? BuildCritImpact() : BuildHitNormal());
            Cache[key] = clip;
            return clip;
        }

        // ------------------------------------------------------------------
        // Procedural Fantasy Combat Synthesizers
        // ------------------------------------------------------------------

        static AudioClip BuildQuickSlash()
        {
            var n = (int)(SampleRate * 0.24f);
            var data = new float[n];
            var rng = new System.Random(1010);
            float lp = 0f, hp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Sin(Mathf.Pow(u, 0.55f) * Mathf.PI);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Sweeping blade air slice (high -> mid)
                var cutoff = Mathf.Lerp(0.32f, 0.06f, u);
                lp += (noise - lp) * cutoff;
                hp = lp - hp * 0.65f;
                var steel = Mathf.Sin(2f * Mathf.PI * (2400f - 900f * u) * t) * 0.16f * Mathf.Exp(-t * 16f);
                var body = Mathf.Sin(2f * Mathf.PI * (220f - 110f * u) * t) * 0.25f * Mathf.Exp(-t * 18f);
                data[i] = Mathf.Clamp((hp * 1.15f + steel + body) * env * 0.85f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_QuickSlash", data);
        }

        static AudioClip BuildSwordWave()
        {
            var n = (int)(SampleRate * 0.48f);
            var data = new float[n];
            var rng = new System.Random(101);
            float lp = 0f, lp2 = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.025f) * Mathf.Exp(-t * 4.8f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * Mathf.Lerp(0.28f, 0.05f, u);
                lp2 += (noise - lp2) * 0.04f;
                // Fiery blade cleave punch + flame surge
                var thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(145f, 48f, u) * t) * 0.55f * Mathf.Exp(-t * 9f);
                var roar = lp * 0.9f + lp2 * 1.2f;
                var edge = Mathf.Sin(2f * Mathf.PI * (820f - 480f * u) * t) * 0.14f * Mathf.Exp(-t * 12f);
                data[i] = Mathf.Clamp((thump + roar * 0.72f + edge) * env * 0.92f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_SwordWave", data);
        }

        static AudioClip BuildFrostLanceCast()
        {
            var n = (int)(SampleRate * 0.38f);
            var data = new float[n];
            var rng = new System.Random(102);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t * 6.5f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * Mathf.Lerp(0.45f, 0.10f, u);
                // Crystalline ice bell launch + frosty whoosh
                var chime =
                    Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * 0.28f +
                    Mathf.Sin(2f * Mathf.PI * 1975.5f * t) * 0.22f * Mathf.Exp(-t * 4f) +
                    Mathf.Sin(2f * Mathf.PI * 3136f * t) * 0.14f * Mathf.Exp(-t * 8f);
                var air = (noise - lp) * 0.35f * Mathf.Sin(u * Mathf.PI);
                var sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(900f, 380f, u) * t) * 0.18f;
                data[i] = Mathf.Clamp((chime + air + sweep) * env * 0.88f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_FrostLanceCast", data);
        }

        static AudioClip BuildFrostNovaImpact()
        {
            var n = (int)(SampleRate * 0.56f);
            var data = new float[n];
            var rng = new System.Random(50102);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.08f;
                // Sub impact + multiple glassy ice shard shatters
                var thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 38f, u) * t) * 0.65f * Mathf.Exp(-t * 8f);
                var shard1 = Mathf.Sin(2f * Mathf.PI * 2637f * t) * Mathf.Exp(-t * 11f) * 0.22f;
                var shard2 = t > 0.04f ? Mathf.Sin(2f * Mathf.PI * 3520f * t) * Mathf.Exp(-(t - 0.04f) * 14f) * 0.18f : 0f;
                var shard3 = t > 0.09f ? Mathf.Sin(2f * Mathf.PI * 2093f * t) * Mathf.Exp(-(t - 0.09f) * 10f) * 0.20f : 0f;
                var crackle = (noise - lp) * 0.65f * Mathf.Exp(-t * 6.5f) * (0.6f + 0.4f * Mathf.Abs(Mathf.Sin(t * 75f)));
                data[i] = Mathf.Clamp((thud + shard1 + shard2 + shard3 + crackle) * 0.9f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_FrostNovaImpact", data);
        }

        static AudioClip BuildWhirlwind()
        {
            var n = (int)(SampleRate * 0.90f);
            var data = new float[n];
            var rng = new System.Random(103);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Sin(u * Mathf.PI);
                var spinMod = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 4.2f), 2f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                var cut = 0.08f + 0.22f * spinMod;
                lp += (noise - lp) * cut;
                var bladeTone = Mathf.Sin(2f * Mathf.PI * (340f + 260f * spinMod) * t) * 0.20f * spinMod;
                var steel = Mathf.Sin(2f * Mathf.PI * (1480f + 420f * spinMod) * t) * 0.09f * spinMod;
                data[i] = Mathf.Clamp((lp * 1.15f + bladeTone + steel) * env * 0.88f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_Whirlwind", data);
        }

        static AudioClip BuildMeteorCast()
        {
            var n = (int)(SampleRate * 0.72f);
            var data = new float[n];
            var rng = new System.Random(104);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.06f) * (1f - 0.35f * u);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * Mathf.Lerp(0.18f, 0.04f, u);
                // Descending fiery whistle + ominous sub rumble
                var whistle = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1150f, 180f, u * u) * t) * 0.24f;
                var rumble = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 46f, u) * t) * 0.35f;
                data[i] = Mathf.Clamp((lp * 0.85f + whistle + rumble) * env * 0.85f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_MeteorCast", data);
        }

        static AudioClip BuildMeteorExplosion()
        {
            var n = (int)(SampleRate * 0.92f);
            var data = new float[n];
            var rng = new System.Random(50104);
            float lp = 0f, lpSub = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * Mathf.Lerp(0.30f, 0.03f, u);
                lpSub += (noise - lpSub) * 0.015f;
                // Earth-shattering volcanic bass boom + shockwave crack + debris rumble
                var boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 28f, Mathf.Pow(u, 0.45f)) * t) * 0.85f * Mathf.Exp(-t * 3.8f);
                var crack = noise * 0.60f * Mathf.Exp(-t * 28f);
                var roar = (lp * 0.75f + lpSub * 1.4f) * Mathf.Exp(-t * 3.0f);
                data[i] = Mathf.Clamp((boom + crack + roar) * 0.92f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_MeteorExplosion", data);
        }

        static AudioClip BuildThunderNova()
        {
            var n = (int)(SampleRate * 0.68f);
            var data = new float[n];
            var rng = new System.Random(105);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.05f;
                // Instant lightning crack + jagged electric arcs + rolling thunder tail
                var snap = noise * 0.95f * Mathf.Exp(-t * 34f);
                var zzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * (185f + 95f * Mathf.Sin(t * 58f)) * t)) *
                          0.26f * Mathf.Exp(-t * 8.5f) * (0.5f + 0.5f * Mathf.Sin(t * 140f));
                var thunder = (lp * 1.35f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(82f, 34f, u) * t) * 0.55f) *
                              Mathf.Exp(-t * 3.6f);
                data[i] = Mathf.Clamp((snap + zzz + thunder) * 0.92f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_ThunderNova", data);
        }

        static AudioClip BuildSoulEruption()
        {
            var n = (int)(SampleRate * 0.74f);
            var data = new float[n];
            var rng = new System.Random(106);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.02f) * Mathf.Exp(-t * 3.4f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.08f;
                // Spectral minor FM wail + deep crimson burst
                var vibrato = Mathf.Sin(2f * Mathf.PI * 7.5f * t) * 18f;
                var wail =
                    Mathf.Sin(2f * Mathf.PI * (311.1f + vibrato - 65f * u) * t) * 0.26f +
                    Mathf.Sin(2f * Mathf.PI * (370.0f + vibrato * 1.3f - 80f * u) * t) * 0.22f +
                    Mathf.Sin(2f * Mathf.PI * (466.2f - 120f * u) * t) * 0.14f;
                var burst = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(130f, 36f, u) * t) * 0.58f * Mathf.Exp(-t * 6.5f);
                data[i] = Mathf.Clamp((wail * env + burst + lp * 0.65f * env) * 0.90f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_SoulEruption", data);
        }

        static AudioClip BuildRadiantJudgment()
        {
            var n = (int)(SampleRate * 0.84f);
            var data = new float[n];
            var rng = new System.Random(107);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.015f) * Mathf.Exp(-t * 3.0f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.06f;
                // Celestial golden bell chord (C5, E5, G5, B5, C6) + holy beam impact
                var chord =
                    Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.24f +
                    Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.20f +
                    Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.18f +
                    Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.16f * Mathf.Exp(-t * 2.2f) +
                    Mathf.Sin(2f * Mathf.PI * 1567.98f * t) * 0.10f * Mathf.Exp(-t * 4.5f);
                var beam = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 52f, u) * t) * 0.45f * Mathf.Exp(-t * 6f);
                data[i] = Mathf.Clamp((chord * env + beam + lp * 0.42f * env) * 0.90f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_RadiantJudgment", data);
        }

        static AudioClip BuildBossFlameShock()
        {
            var n = (int)(SampleRate * 0.72f);
            var data = new float[n];
            var rng = new System.Random(2001);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.06f;
                var sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(90f, 30f, u) * t) * 0.72f * Mathf.Exp(-t * 4.2f);
                data[i] = Mathf.Clamp((sub + lp * 0.95f * Mathf.Exp(-t * 3.8f)) * 0.90f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_BossFlameShock", data);
        }

        static AudioClip BuildMonsterClaw()
        {
            var n = (int)(SampleRate * 0.20f);
            var data = new float[n];
            var rng = new System.Random(2101);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Sin(u * Mathf.PI);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.16f;
                var growl = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 85f, u) * t) * 0.35f;
                data[i] = Mathf.Clamp((lp * 0.85f + growl) * env * 0.78f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_MonsterClaw", data);
        }

        static AudioClip BuildShadowBolt()
        {
            var n = (int)(SampleRate * 0.28f);
            var data = new float[n];
            var rng = new System.Random(2102);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var env = Mathf.Min(1f, t / 0.02f) * Mathf.Exp(-t * 7f);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.12f;
                var tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(620f, 210f, u) * t) * 0.36f;
                data[i] = Mathf.Clamp((tone + lp * 0.55f) * env * 0.82f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_ShadowBolt", data);
        }

        static AudioClip BuildHitNormal()
        {
            var n = (int)(SampleRate * 0.16f);
            var data = new float[n];
            var rng = new System.Random(90001);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.24f;
                var punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(195f, 52f, u) * t) * 0.68f * Mathf.Exp(-t * 22f);
                var slap = lp * 0.72f * Mathf.Exp(-t * 26f);
                data[i] = Mathf.Clamp((punch + slap) * 0.90f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_HitNormal", data);
        }

        static AudioClip BuildCritImpact()
        {
            var n = (int)(SampleRate * 0.26f);
            var data = new float[n];
            var rng = new System.Random(90002);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.30f;
                var punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(240f, 46f, u) * t) * 0.78f * Mathf.Exp(-t * 15f);
                var ring = (Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.24f +
                            Mathf.Sin(2f * Mathf.PI * 2640f * t) * 0.16f) * Mathf.Exp(-t * 13f);
                var crunch = lp * 0.85f * Mathf.Exp(-t * 20f);
                data[i] = Mathf.Clamp((punch + ring + crunch) * 0.94f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_HitCrit", data);
        }

        static AudioClip BuildKillImpact()
        {
            var n = (int)(SampleRate * 0.42f);
            var data = new float[n];
            var rng = new System.Random(90003);
            float lp = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)SampleRate;
                var u = i / (float)n;
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.14f;
                var boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 34f, u) * t) * 0.85f * Mathf.Exp(-t * 7.5f);
                var chime = (Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.20f +
                             Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.16f) * Mathf.Exp(-t * 6.5f);
                var burst = lp * 0.80f * Mathf.Exp(-t * 11f);
                data[i] = Mathf.Clamp((boom + chime + burst) * 0.95f, -0.95f, 0.95f);
            }
            return CreateClip("Sfx_HitKill", data);
        }

        // 将打击拆为短促的金属瞬态、下滑的低频和材质尾音。离线合成一次，播放复用缓存。
        public static AudioClip HeroContact(bool heavy, bool frost, bool bow, bool critical)
        {
            int tone = frost ? 2 : bow ? 3 : heavy ? 1 : 0;
            int key = -1200 - tone - (critical ? 4 : 0);
            if (Cache.TryGetValue(key,out var clip) && clip) return clip;
            var samples = new float[(int)(SampleRate*(critical ? .40f : .31f))];
            var rng = new System.Random(783+tone);
            float last=0;
            const float tau=2*Mathf.PI;
            float note=frost ? 1550 : bow ? 610 : heavy ? 842 : 1180;
            for (int i=0;i<samples.Length;i++)
            {
                float t=(float)i/SampleRate;
                float noise=(float)rng.NextDouble()*2-1;
                float click=(noise-last)*.21f*Mathf.Exp(-t*112);
                last=noise;
                float thump=Mathf.Sin(tau*((heavy ? 69 : 105)*t+2.6f*(1-Mathf.Exp(-t*68))));
                float body=thump*Mathf.Exp(-t*(heavy ? 20 : 34))*(heavy ? .52f : .36f);
                float ring=(Mathf.Sin(tau*note*t)+.52f*Mathf.Sin(tau*note*1.61f*t))*
                    Mathf.Exp(-t*(frost ? 12 : bow ? 47 : 25))*.18f;
                float tail=critical ? .13f*Mathf.Sin(tau*2020*t)*Mathf.Exp(-t*11) : 0;
                float fade=Mathf.Clamp01((samples.Length-1-i)/440f)*Mathf.Clamp01(t*1450);
                samples[i]=Mathf.Clamp((click+body+ring+tail)*fade,-.88f,.88f);
            }
            return Cache[key]=CreateClip("HeroContact"+key,samples);
        }

        static AudioClip CreateClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
