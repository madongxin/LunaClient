using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Kind = Luna.Combat.CombatEffectPool.Kind;

namespace Luna.Combat
{
    /// <summary>
    /// Procedural URP 3D combat VFX factory replacing primitive placeholders with:
    /// - Sweeping 3D crescent blade arcs (Heavy Slash / Quick Slash / Monster Claw)
    /// - Crystalline spinning Frostbolt spear + trail + Frost Nova shard burst
    /// - 360-degree dual-ribbon Whirlwind cyclone + tornado particles + shockwave rings
    /// - Boss FlameShock double-ring glowing telegraph + magma pillar eruption
    /// - Monster ground halos, Boss embers, target lock reticle, and FrostSlow/Burn buff VFX
    /// </summary>
    public static class CombatVfxFactory
    {
        static Mesh _crescentMesh;
        static Mesh _volumetricWaveMesh;
        static Mesh _ringMesh;
        static Mesh _lanceMesh;
        static Mesh _meteorRockMesh;
        static Material _softParticleMat;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>
        /// Samples the exact ground height across ALL Terrain.activeTerrains tiles (with strict tile-bounds check)
        /// so multi-tile scenes like TerrainDemoScene NEVER sample the wrong tile's height!
        /// </summary>
        public static float SampleGroundHeight(Vector3 pos, float fallbackY)
        {
            return SampleGroundHeight(pos, fallbackY, Terrain.activeTerrains);
        }

        static float SampleGroundHeight(Vector3 pos, float fallbackY, Terrain[] terrains)
        {
            if (terrains != null && terrains.Length > 0)
            {
                var found = false;
                var best = float.NegativeInfinity;
                for (var i = 0; i < terrains.Length; i++)
                {
                    var t = terrains[i];
                    if (t == null || t.terrainData == null)
                        continue;
                    var origin = t.GetPosition();
                    var size = t.terrainData.size;
                    if (pos.x < origin.x || pos.z < origin.z ||
                        pos.x > origin.x + size.x || pos.z > origin.z + size.z)
                    {
                        continue;
                    }
                    var y = t.SampleHeight(pos) + origin.y;
                    if (!found || y > best)
                    {
                        best = y;
                        found = true;
                    }
                }
                if (found)
                    return best;
            }
            return fallbackY;
        }

        // ------------------------------------------------------------------
        // Anti-Overexposure (防爆光) & Combat Audio Helpers
        // ------------------------------------------------------------------

        static Color ToneClampEmission(Color hdr, float maxPeak = 1.35f)
        {
            var peak = Mathf.Max(hdr.r, Mathf.Max(hdr.g, hdr.b));
            if (peak > maxPeak && peak > 0.001f)
            {
                var scale = maxPeak / peak;
                return new Color(hdr.r * scale, hdr.g * scale, hdr.b * scale, hdr.a);
            }
            return hdr;
        }

        static float TamePointLightIntensity(float rawIntensity, float maxIntensity = 3.0f)
        {
            if (rawIntensity <= 0f)
                return 0f;
            return Mathf.Min(rawIntensity * 0.30f, maxIntensity);
        }

        // 仅在主线程、激活完实例后同步遍历，不为每次命中分配三组组件数组。
        static readonly List<Light> lights = new List<Light>(4);
        static readonly List<AudioSource> sources = new List<AudioSource>(4);
        static readonly List<ParticleSystem> systems = new List<ParticleSystem>(16);

        /// <summary>
        /// Instantiates a VFX prefab (including Cartoon FX Remaster prefabs) while taming
        /// embedded blinding Point Lights, CFXR animated lights, and extreme HDR particle colors
        /// so skills stay vivid and high-contrast without blowing out URP Bloom.
        /// </summary>
        public static GameObject InstantiateTamedVfx(GameObject prefab, Vector3 pos, Quaternion rot,
            float scale, float destroyAfter, Transform parent = null)
        {
            if (prefab == null)
                return null;

            var inst = CombatEffectPool.TakePrepared(prefab, pos, rot, parent);
            if (!inst)
                inst = parent ? Object.Instantiate(prefab, parent) : Object.Instantiate(prefab, pos, rot);
            if (parent != null)
            {
                inst.transform.position = pos;
                inst.transform.rotation = rot;
            }
            if (scale > 0.01f)
                inst.transform.localScale = Vector3.one * scale;

            // Disable embedded point lights inside stacked CFXR prefabs (we drive controlled lights ourselves)
            inst.GetComponentsInChildren(true, lights);
            for (var i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].intensity = 0f;
                    lights[i].enabled = false;
                }
            }

            // 预制体自带声音只作点缀，给独立的施法音和命中音留出余量。
            lights.Clear();
            inst.GetComponentsInChildren(true, sources);
            foreach (var source in sources) source.volume *= .45f;
            sources.Clear();

            // Clamp HDR particle start colors so additive stacking never flashes the whole viewport white
            inst.GetComponentsInChildren(true, systems);
            for (var i = 0; i < systems.Count; i++)
            {
                var ps = systems[i];
                if (ps == null)
                    continue;
                var main = ps.main;
                var sc = main.startColor;
                if (sc.mode == ParticleSystemGradientMode.Color)
                {
                    var c = ToneClampEmission(sc.color, 1.15f);
                    c.a = Mathf.Min(c.a, 0.85f);
                    main.startColor = c;
                }
                else if (sc.mode == ParticleSystemGradientMode.TwoColors)
                {
                    var cMin = ToneClampEmission(sc.colorMin, 1.15f);
                    var cMax = ToneClampEmission(sc.colorMax, 1.15f);
                    cMin.a = Mathf.Min(cMin.a, 0.85f);
                    cMax.a = Mathf.Min(cMax.a, 0.85f);
                    main.startColor = new ParticleSystem.MinMaxGradient(cMin, cMax);
                }
            }

            systems.Clear();
            if (destroyAfter > 0f)
                Object.Destroy(inst, destroyAfter);
            return inst;
        }

        /// <summary>
        /// Plays a one-shot combat SFX with slight pitch variation so rapid combos & AoE hits sound visceral.
        /// </summary>
        public static void PlayPitchedClip(AudioClip clip, Vector3 pos, float volume,
            float minPitch = 0.92f, float maxPitch = 1.08f)
        {
            if (clip == null || !Application.isPlaying)
                return;
            CombatEffectPool.Current.Play(clip,pos,volume,Random.Range(minPitch,maxPitch));
        }

        // ------------------------------------------------------------------
        // Public Skill VFX Builders
        // ------------------------------------------------------------------

        /// <summary>
        /// Heavy Slash (101) or crisp Quick Combo Slash (Q).
        /// Sweeps a layered glowing 3D crescent blade arc with sparks and dynamic light.
        /// </summary>
        public static void SpawnSlashEffect(Vector3 origin, float yawDeg, bool isQuickCombo,
            Color accentColor, GameObject extraVfxPrefab)
        {
            var root = new GameObject(isQuickCombo ? "Vfx_QuickSlash" : "Vfx_HeavySlash");
            root.transform.position = origin + Vector3.up * 0.25f;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            // 冷月刃与暖金重斩共用明亮刃芯，外缘保留职业技能色。
            var primary = isQuickCombo
                ? new Color(.21f, .68f, 1f, .82f)
                : new Color(1f, .48f, .09f, .88f);
            if (accentColor.a > 0) primary = Color.Lerp(primary, accentColor, .18f);
            var secondary = isQuickCombo
                ? new Color(.85f, .99f, 1f, .95f)
                : new Color(1f, .91f, .60f, .94f);

            var reach = isQuickCombo ? 2.8f : 3.7f;
            var dur = isQuickCombo ? 0.22f : 0.32f;
            var tilt = isQuickCombo ? (Time.frameCount % 2 == 0 ? 22f : -22f) : -10f;

            // Main outer fiery/energy crescent arc
            var arc1 = CreateOwnedMesh("CrescentOuter", GetCrescentMesh(),
                CreateGlowMaterial(primary, true), root.transform);
            arc1.transform.localRotation = Quaternion.Euler(0f, -68f, tilt);
            arc1.transform.localScale = Vector3.one * reach;
            var sweep1 = arc1.AddComponent<ArcSweepBehaviour>();
            sweep1.Init(-72f, 76f, tilt, reach * 0.75f, reach * 1.08f, dur, primary);

            // Inner white-hot core blade arc
            var arc2 = CreateOwnedMesh("CrescentCore", GetCrescentMesh(),
                CreateGlowMaterial(secondary, true), root.transform);
            arc2.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            arc2.transform.localRotation = Quaternion.Euler(0f, -62f, tilt * 0.5f);
            arc2.transform.localScale = Vector3.one * (reach * 0.82f);
            var sweep2 = arc2.AddComponent<ArcSweepBehaviour>();
            sweep2.Init(-66f, 70f, tilt * 0.5f, reach * 0.62f, reach * 0.92f, dur * 0.9f, secondary);

            // Heavy slash adds a ground shockwave crescent + dust ring
            if (!isQuickCombo)
            {
                SpawnShockwaveRing(origin - Vector3.up * 0.85f, 0.6f, 3.6f, 0.34f,
                    new Color(1.0f, 0.62f, 0.16f, 0.75f));
            }

            // Directional spark fan particles
            var forward = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
            SpawnBurstParticles(origin + forward * 1.4f, primary, secondary,
                isQuickCombo ? 18 : 34, isQuickCombo ? 5.5f : 8.5f, 0.35f, 0.16f, forward);

            SpawnTransientLight(origin + forward * 1.5f, primary, isQuickCombo ? 2.6f : 4.2f, 6.5f, dur);

            if (extraVfxPrefab != null)
            {
                InstantiateTamedVfx(extraVfxPrefab, origin + forward * 1.5f,
                    Quaternion.Euler(0f, yawDeg, 0f), 1.0f, 1.8f);
            }

            Object.Destroy(root, dur + 0.25f);
        }

        /// <summary>
        /// Frost Nova Lance (102): Colossal solid 3D sapphire crystal lance (28m ranged) that erupts
        /// on impact into a 6.0m-radius Glacial Spike AOE (12 giant rising 3D ice pillars + frozen floor + ice nova)!
        /// </summary>
        public static void SpawnFrostbolt(Vector3 start, Vector3 end, float speed, float burstRadius,
            GameObject customProjectilePrefab, GameObject extraImpactPrefab)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            var deepBlue = new Color(0.06f, 0.32f, 0.90f, 0.96f);
            var iceCyan = new Color(0.24f, 0.86f, 1.0f, 0.96f);
            var iceWhite = new Color(0.84f, 0.98f, 1.0f, 1.0f);

            var dir = (end - start);
            var castRot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized) : Quaternion.identity;
            SpawnCastSigil(start, castRot, iceCyan, 1.6f, 0.30f);

            // 只复用我们自己构造的长矛。配置的外部预制件保留原脚本的启停与销毁生命周期。
            bool pooled = !customProjectilePrefab;
            var root = pooled ? CombatEffectPool.Current.Rent(Kind.Lance, "Vfx_FrostNovaLance", start)
                              : new GameObject("Vfx_FrostNovaLance");
            root.transform.SetPositionAndRotation(start, castRot);
            bool reused = root.TryGetComponent<ProjectileFlightBehaviour>(out var beh);
            if (!reused) beh = BuildLance(root, customProjectilePrefab);
            if (pooled) beh.ResetTrail();

            var dist = Vector3.Distance(start, end);
            var dur = Mathf.Clamp(dist / Mathf.Max(8f, speed), 0.14f, 0.58f);
            beh.Init(start, end, dur, burstRadius > 1.0f ? burstRadius : 6.0f, iceWhite, deepBlue,
                true, extraImpactPrefab);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            MeasureFrost(false, reused, started);
#endif
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal static event System.Action<bool, bool, double> FrostMeasured;
        static void MeasureFrost(bool impact, bool reused, long started)
        {
            FrostMeasured?.Invoke(impact, reused, (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }
#endif

        static ProjectileFlightBehaviour BuildLance(GameObject root, GameObject customProjectilePrefab)
        {
            var deepBlue = new Color(0.06f, 0.32f, 0.90f, 0.96f);
            var iceCyan = new Color(0.24f, 0.86f, 1.0f, 0.96f);
            var iceWhite = new Color(0.84f, 0.98f, 1.0f, 1.0f);

            if (customProjectilePrefab != null)
            {
                var inst = InstantiateTamedVfx(customProjectilePrefab, root.transform.position,
                    root.transform.rotation, 1.0f, 0f, root.transform);
                if (inst != null)
                    inst.transform.localPosition = Vector3.zero;
            }
            else
            {
                // Solid 3D sapphire-crystal main lance (high-contrast daylight URP/Lit HDR!)
                var lance = CreateMeshObject("IceCrystalLance", GetLanceMesh(),
                    CreateOpaqueEmissiveMaterial(new Color(0.06f, 0.36f, 0.92f), new Color(0.35f, 2.6f, 5.2f)),
                    root.transform);
                lance.transform.localScale = new Vector3(1.15f, 1.15f, 3.8f);
                var spin = lance.AddComponent<SpinBehaviour>();
                spin.Axis = Vector3.forward;
                spin.SpeedDeg = 540f;

                var pair = root.AddComponent<EffectMaterialPair>();
                // Bright white-cyan crystalline core
                var core = CreateMeshObject("IceCrystalCore", GetLanceMesh(),
                    CreateOpaqueEmissiveMaterial(new Color(0.75f, 0.96f, 1.0f), new Color(1.4f, 3.8f, 5.5f)),
                    root.transform);
                core.transform.localScale = new Vector3(0.72f, 0.72f, 4.1f);
                var spinCore = core.AddComponent<SpinBehaviour>();
                spinCore.Axis = Vector3.forward;
                spinCore.SpeedDeg = -420f;

                // 3 orbiting crystal shards spinning around the flying lance
                var orbitRoot = new GameObject("ShardOrbit");
                orbitRoot.transform.SetParent(root.transform, false);
                var orbitSpin = orbitRoot.AddComponent<SpinBehaviour>();
                orbitSpin.Axis = Vector3.forward;
                orbitSpin.SpeedDeg = 640f;
                var shardMat = CreateOpaqueEmissiveMaterial(new Color(0.10f, 0.55f, 1.0f), new Color(0.3f, 2.2f, 4.5f));
                pair.Init(lance.GetComponent<Renderer>().sharedMaterial, core.GetComponent<Renderer>().sharedMaterial);
                root.AddComponent<EffectMaterialPair>().Init(shardMat, null);
                for (var i = 0; i < 3; i++)
                {
                    var ang = i * 120f * Mathf.Deg2Rad;
                    var shard = CreateMeshObject($"OrbitIceShard_{i}", GetLanceMesh(), shardMat, orbitRoot.transform);
                    shard.transform.localPosition = new Vector3(Mathf.Cos(ang) * 0.95f, Mathf.Sin(ang) * 0.95f, -0.35f);
                    shard.transform.localScale = new Vector3(0.36f, 0.36f, 1.5f);
                }
            }

            // Thick alpha-blended deep-blue + cyan freezing ribbon trail (vivid against daylight sky!)
            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.34f;
            trail.startWidth = 1.65f;
            trail.endWidth = 0.14f;
            trail.minVertexDistance = 0.08f;
            trail.material = CreateGlowMaterial(deepBlue, false);
            root.AddComponent<EffectMaterialPair>().Init(trail.sharedMaterial, null);
            trail.startColor = iceCyan;
            trail.endColor = new Color(deepBlue.r, deepBlue.g, deepBlue.b, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;

            AttachTrailParticles(root.transform, iceWhite, iceCyan, 48f, 0.32f);

            var lt = root.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = iceCyan;
            lt.intensity = TamePointLightIntensity(7.0f, 2.2f);
            lt.range = 12.0f;

            var flight = root.AddComponent<ProjectileFlightBehaviour>();
            if (!customProjectilePrefab)
                flight.BindTrail(trail, root.GetComponentInChildren<ParticleSystem>(), root.GetComponentsInChildren<SpinBehaviour>());
            return flight;
        }

        /// <summary>
        /// Spawns a dramatic 6.0m-radius Glacial Spike Nova AOE: 12 solid 3D crystal ice spikes bursting
        /// up out of the terrain, frozen sapphire ground patch, double deep-blue shockwaves, and CFXR ice burst!
        /// </summary>
        static void SpawnGlacialNovaExplosion(Vector3 impactPos, float radius, GameObject extraImpactPrefab)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            var tiles = Terrain.activeTerrains;
            var r = radius > 1.5f ? radius : 6.0f;
            var ground = new Vector3(impactPos.x, InMoonVault ? Luna.Player.MoonVault.Floor : SampleGroundHeight(impactPos, impactPos.y - 1.0f, tiles), impactPos.z);
            var deepBlue = new Color(0.05f, 0.32f, 0.92f, 0.92f);
            var iceCyan = new Color(0.24f, 0.88f, 1.0f, 0.95f);
            var iceWhite = new Color(0.86f, 0.98f, 1.0f, 1.0f);

            // 每次命中独占一组地面、冰晶和材质，两个同时发生的爆发不会互相重置。
            var floorRoot = CombatEffectPool.Current.Rent(Kind.Nova, "Vfx_GlacialFrostFloor", ground + Vector3.up * .10f);
            bool reused = floorRoot.TryGetComponent<FrostFloorFadeBehaviour>(out var floor);
            if (!reused) floor = BuildNova(floorRoot);
            floor.Restart(r);
            // Center crystal spire
            floor.Spikes[0].Rise(ground, .56f, 1.9f, Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f)),
                0.0f, .69f);

            // Inner ring (4 tall spikes) + Outer ring (8 outward-tilted glacier spikes)
            for (var i = 0; i < 12; i++)
            {
                var isInner = i < 4;
                var idx = isInner ? i : (i - 4);
                var count = isInner ? 4 : 8;
                var ang = (idx / (float)count) * Mathf.PI * 2f + (isInner ? 0.4f : 0.0f);
                var dist = isInner ? (r * 0.36f) : (r * 0.78f);
                var pos = ground + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                pos.y = SampleGroundHeight(pos, ground.y, tiles);

                var outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var tiltAxis = Vector3.Cross(Vector3.up, outDir);
                var tiltDeg = isInner ? Random.Range(14f, 24f) : Random.Range(24f, 38f);
                var rot = Quaternion.AngleAxis(tiltDeg, tiltAxis) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                var width = isInner ? Random.Range(0.95f, 1.25f) : Random.Range(0.75f, 1.1f);
                var height = isInner ? Random.Range(3.8f, 4.8f) : Random.Range(2.8f, 3.9f);
                var delay = isInner ? 0.02f : (0.04f + (idx % 3) * 0.03f);

                floor.Spikes[i + 1].Rise(pos, width*.47f, height*.46f, rot, delay, .73f);
            }

            // 3) High-contrast deep-blue & cyan double expanding shockwaves + CFXR Ice Burst
            SpawnAlphaShockwaveRing(ground + Vector3.up * 0.16f, 0.8f, r * 1.18f, 0.38f, iceCyan);
            SpawnAlphaShockwaveRing(ground + Vector3.up * 0.28f, 1.2f, r * 1.45f, 0.54f, deepBlue);
            SpawnBurstParticles(ground + Vector3.up * 1.4f, iceWhite, iceCyan, 36, 10f, .48f, .19f);
            SpawnTransientLight(ground + Vector3.up * 2.2f, iceCyan, 12.0f, 20.0f, 0.50f);

            if (extraImpactPrefab != null)
            {
                InstantiateTamedVfx(extraImpactPrefab, ground + Vector3.up * 0.6f, Quaternion.identity, 1.55f, 1.65f);
            }

            PlayPitchedClip(ProceduralCombatSfx.GetImpactClip(102), ground + Vector3.up * 0.8f, .65f, 0.94f, 1.08f);
            CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.42f, -1.6f, 0.025f);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            MeasureFrost(true, reused, started);
#endif
        }

        static FrostFloorFadeBehaviour BuildNova(GameObject floorRoot)
        {
            // 1) Frozen glacial ground circle so the entire 6m AOE radius is unmistakable on grass
            var iceCyan = new Color(.24f, .88f, 1f, .95f);
            var disk = CreateMeshObject("FrostDisk", GetRingMesh(0.01f, 0.96f),
                CreateGlowMaterial(new Color(0.06f, 0.42f, 0.95f, 0.18f), false), floorRoot.transform);
            var rim = CreateMeshObject("FrostRim", GetRingMesh(0.956f, 1.0f),
                CreateGlowMaterial(iceCyan, false), floorRoot.transform);
            rim.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            var floorFade = floorRoot.AddComponent<FrostFloorFadeBehaviour>();
            floorFade.Init(disk, rim, 1.06f);

            // 2) 冰晶沿落点向外展开，内圈留出角色和地面预警的视野。
            var spikeMatOuter = CreateOpaqueEmissiveMaterial(new Color(0.05f, 0.35f, 0.92f), new Color(.035f,.24f,.58f));
            var spikeMatInner = CreateOpaqueEmissiveMaterial(new Color(0.45f, 0.90f, 1.0f), new Color(.12f,.45f,.68f));

            var crystals = floorRoot.AddComponent<EffectMaterialPair>();
            crystals.Init(spikeMatOuter,spikeMatInner);
            for (int i = 0; i < floorFade.Spikes.Length; ++i)
            {
                var pivot = new GameObject("Vfx_IceSpike");
                pivot.transform.SetParent(floorRoot.transform, false);
                var crystal = CreateMeshObject("SpikeCrystal", GetLanceMesh(),
                    i < 5 ? spikeMatInner : spikeMatOuter, pivot.transform);
                crystal.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                var spike = pivot.AddComponent<IceSpikeEruptionBehaviour>();
                spike.Crystal = crystal.transform;
                floorFade.Spikes[i] = spike;
            }
            return floorFade;
        }


        /// <summary>
        /// Tempest Whirlwind (103): Sleek, camera-friendly waist-height 360° blade cyclone around the hero
        /// with ground storm rings showing the full AOE zone — clearly visible without ever blocking the camera!
        /// </summary>
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal static event System.Action<bool, double> WhirlwindMeasured;
#endif
        public static void SpawnWhirlwind(Transform followTarget, Vector3 fallbackOrigin, float radius,
            GameObject extraVfxPrefab, GameObject impactWavePrefab = null)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            var r = radius > 1.0f ? radius : 6.5f;
            // Keep waist-level 3D blades sleek & compact (~3.0m) so they never sweep into the 7.2m camera lens!
            var bladeR = Mathf.Clamp(r * 0.46f, 2.4f, 3.2f);
            var dur = 0.92f;
            var deepBlue = new Color(0.06f, 0.38f, 0.96f, 0.78f);
            var electricCyan = new Color(0.22f, 0.90f, 1.0f, 0.82f);
            var iceWhite = new Color(0.88f, 0.98f, 1.0f, 0.95f);

            var pool = CombatEffectPool.Current;
            var root = pool.Rent(Kind.Whirlwind, "Vfx_TempestWhirlwind", fallbackOrigin);
            bool reused = root.TryGetComponent<WhirlwindBody>(out var body);
            if (!reused)
                body = BuildWhirlwind(root, deepBlue, electricCyan);
            body.Restart(r, bladeR, followTarget, dur, deepBlue, electricCyan, iceWhite);
            SpawnTransientLight(fallbackOrigin + Vector3.up * 1.4f, electricCyan, 6.0f, r * 2.0f, dur);

            if (extraVfxPrefab != null)
            {
                var extra = InstantiateTamedVfx(extraVfxPrefab, root.transform.position + new Vector3(0f, 0.95f, 0f),
                    Quaternion.identity, 1.9f, 1.9f, root.transform);
                body.Extra = extra;
                if (extra != null)
                    extra.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            }
            if (impactWavePrefab != null)
            {
                InstantiateTamedVfx(impactWavePrefab, fallbackOrigin + Vector3.up * 0.16f, Quaternion.identity, 1.85f, 1.9f);
            }

            pool.Schedule(root, Kind.Whirlwind, dur + 0.30f);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            WhirlwindMeasured?.Invoke(reused, (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
#endif
        }

        // 只池化由工厂构建的部分。第三方预制体仍按原来的生命周期播放并独立销毁。
        sealed class WhirlwindBody : MonoBehaviour
        {
            public readonly Transform[] Tiers = new Transform[2];
            public readonly Transform[] Orbs = new Transform[3];
            public readonly TrailRenderer[] Trails = new TrailRenderer[3];
            public Transform Outer, Inner, Orbit;
            public ParticleSystem Vortex;
            public GameObject Extra;
            public FollowPositionBehaviour Follow;
            public WhirlwindPulseBehaviour Pulse;
            public Material[] Materials;

            public void Restart(float radius, float blade, Transform target, float duration,
                Color blue, Color cyan, Color white)
            {
                Follow.Init(target, Vector3.zero, duration + .30f);
                Pulse.Init(Mathf.Min(radius * .85f, 5.4f), duration, blue, cyan, white);
                Outer.localRotation = Inner.localRotation = Orbit.localRotation = Quaternion.identity;
                Outer.localScale = Vector3.one * Mathf.Min(radius * .82f, 5.2f);
                Inner.localScale = Vector3.one * blade;
                for (int i = 0; i < Tiers.Length; ++i)
                {
                    Tiers[i].localRotation = Quaternion.identity;
                    float size = i == 0 ? blade : blade * .82f;
                    Tiers[i].localScale = new Vector3(size, 1f, size);
                }
                for (int i = 0; i < Orbs.Length; ++i)
                {
                    float angle = i * 120f * Mathf.Deg2Rad;
                    Orbs[i].localPosition = new Vector3(Mathf.Cos(angle) * blade, (i % 2) * .25f,
                        Mathf.Sin(angle) * blade);
                    Trails[i].Clear();
                }
                var shape = Vortex.shape;
                shape.radius = blade * .9f;
                Vortex.Play();
            }

            void OnDisable()
            {
                if (Vortex) Vortex.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (Extra) Destroy(Extra);
                Extra = null;
                if (Follow) Follow.Init(null, Vector3.zero, 0);
            }

            void OnDestroy()
            {
                if (Materials == null) return;
                foreach (var mat in Materials) if (mat) Destroy(mat);
            }
        }

        static WhirlwindBody BuildWhirlwind(GameObject root, Color deepBlue, Color electricCyan)
        {
            var body = root.AddComponent<WhirlwindBody>();
            body.Follow = root.AddComponent<FollowPositionBehaviour>();
            body.Pulse = root.AddComponent<WhirlwindPulseBehaviour>();
            // 1) 2 sleek waist-height counter-rotating curved blade rings (low profile: 0.45m tall, never blocks hero or camera!)
            var matSapphire = CreateGlowMaterial(deepBlue, false);
            var matCyan = CreateGlowMaterial(electricCyan, false);

            for (var i = 0; i < 2; i++)
            {
                var ringPivot = new GameObject($"CycloneBladeTier_{i}");
                ringPivot.transform.SetParent(root.transform, false);
                ringPivot.transform.localPosition = new Vector3(0f, 0.65f + i * 0.55f, 0f);
                var sp = ringPivot.AddComponent<SpinBehaviour>();
                sp.Axis = Vector3.up;
                sp.SpeedDeg = (i == 0 ? 840f : -720f);

                body.Tiers[i] = ringPivot.transform;
                var mat = i == 0 ? matSapphire : matCyan;

                for (var j = 0; j < 2; j++)
                {
                    var wall = CreateMeshObject($"BladeArc_{i}_{j}", GetVolumetricWaveMesh(), mat, ringPivot.transform);
                    wall.transform.localRotation = Quaternion.Euler(0f, j * 180f + i * 60f, 0f);
                    wall.transform.localScale = new Vector3(1f, 0.46f, 1f);
                }
            }

            // 2) Crisp flat ground storm rings showing the wide AOE radius without blocking the viewport
            var groundRingOuter = CreateMeshObject("GroundStormOuter", GetRingMesh(0.86f, 1.0f),
                CreateGlowMaterial(deepBlue, false), root.transform);
            groundRingOuter.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            body.Outer = groundRingOuter.transform;
            var gs1 = groundRingOuter.AddComponent<SpinBehaviour>();
            gs1.Axis = Vector3.up;
            gs1.SpeedDeg = 420f;

            var groundRingInner = CreateMeshObject("GroundStormInner", GetRingMesh(0.76f, 0.90f),
                CreateGlowMaterial(electricCyan, false), root.transform);
            groundRingInner.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            body.Inner = groundRingInner.transform;
            var gs2 = groundRingInner.AddComponent<SpinBehaviour>();
            gs2.Axis = Vector3.up;
            gs2.SpeedDeg = -540f;

            // 3) 3 sleek orbiting sword-energy blades at waist height with crisp thin ribbons
            var orbitPivot = new GameObject("CycloneOrbitBlades");
            orbitPivot.transform.SetParent(root.transform, false);
            orbitPivot.transform.localPosition = Vector3.up * 0.95f;
            body.Orbit = orbitPivot.transform;
            var orbitSpin = orbitPivot.AddComponent<SpinBehaviour>();
            orbitSpin.Axis = Vector3.up;
            orbitSpin.SpeedDeg = 780f;
            var orbMat = CreateOpaqueEmissiveMaterial(new Color(0.25f, 0.88f, 1.0f), new Color(0.6f, 2.8f, 4.8f));
            for (var i = 0; i < 3; i++)
            {
                var orb = CreateMeshObject($"CycloneOrb_{i}", GetLanceMesh(), orbMat, orbitPivot.transform);
                body.Orbs[i] = orb.transform;
                orb.transform.localRotation = Quaternion.Euler(0f, i * 120f + 90f, 0f);
                orb.transform.localScale = new Vector3(0.24f, 0.24f, 1.15f);

                var tr = orb.AddComponent<TrailRenderer>();
                tr.time = 0.20f;
                tr.startWidth = 0.42f;
                tr.endWidth = 0.05f;
                tr.sharedMaterial = matSapphire;
                body.Trails[i] = tr;
                tr.startColor = electricCyan;
                tr.endColor = new Color(deepBlue.r, deepBlue.g, deepBlue.b, 0f);
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
            }

            body.Materials = new[] { matSapphire, matCyan, orbMat,
                groundRingOuter.GetComponent<MeshRenderer>().sharedMaterial,
                groundRingInner.GetComponent<MeshRenderer>().sharedMaterial };
            body.Vortex = SpawnVortexParticles(root.transform, 1f, deepBlue, electricCyan, 42, .92f, true);
            return body;
        }

        /// <summary>
        /// Skill 101 Forward Sword-Wave AOE: Hero swings forward and unleashes a massive 3D VOLUMETRIC
        /// 5.5m-wide × 2.4m-tall blazing crescent energy wall surging 12m straight ahead along the terrain,
        /// tearing through all monsters in front with fiery ground eruptions & solid HDR glow!
        /// </summary>
        public static void SpawnForwardSwordWave(
            Vector3 casterGround,
            float yawDeg,
            float range,
            GameObject swordTrailPrefab,
            GameObject groundHitPrefab,
            bool isLocal)
        {
            var dist = range > 2f ? range : 12.0f;
            var fwd = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
            var start = casterGround + fwd * 1.2f + Vector3.up * 0.15f;
            var end = casterGround + fwd * dist + Vector3.up * 0.15f;

            var deepCrimson = new Color(0.92f, 0.12f, 0.04f, 0.96f);
            var fieryOrange = new Color(1.0f, 0.48f, 0.06f, 0.96f);
            var brightGold = new Color(1.0f, 0.92f, 0.35f, 0.98f);

            var root = new GameObject("Vfx_ForwardSwordWave");
            root.transform.position = start;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            // 1) SOLID 3D VOLUMETRIC CURVED CRESCENT ENERGY WALL (2.4m tall × 5.4m wide — impossible to miss from behind hero!)
            var wallOuter = CreateOwnedMesh("WaveWallCrimson", GetVolumetricWaveMesh(),
                CreateOpaqueEmissiveMaterial(new Color(0.85f, 0.08f, 0.02f), new Color(3.6f, 0.45f, 0.05f)), root.transform);
            wallOuter.transform.localScale = new Vector3(3.4f, 2.3f, 2.5f);

            var wallInner = CreateOwnedMesh("WaveWallGoldEdge", GetVolumetricWaveMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.72f, 0.12f), new Color(4.8f, 2.2f, 0.25f)), root.transform);
            wallInner.transform.localPosition = new Vector3(0f, 0.12f, 0.28f);
            wallInner.transform.localScale = new Vector3(2.9f, 1.65f, 2.15f);

            // 2) Sweeping horizontal glowing energy wings
            var hWing = CreateOwnedMesh("WaveHorizWing", GetCrescentMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.35f, 0.05f), new Color(4.0f, 1.1f, 0.12f)), root.transform);
            hWing.transform.localPosition = new Vector3(0f, 1.15f, 0.1f);
            hWing.transform.localScale = new Vector3(3.9f, 1.0f, 3.0f);

            if (swordTrailPrefab != null)
            {
                var fx = InstantiateTamedVfx(swordTrailPrefab, root.transform.position + new Vector3(0f, 1.1f, 0f),
                    root.transform.rotation, 2.2f, 0f, root.transform);
                if (fx != null)
                    fx.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            }

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.28f;
            trail.startWidth = 4.2f;
            trail.endWidth = 0.5f;
            trail.sharedMaterial = CreateGlowMaterial(fieryOrange, false);
            root.AddComponent<EffectMaterialPair>().Init(trail.sharedMaterial, null);
            trail.startColor = fieryOrange;
            trail.endColor = new Color(deepCrimson.r, deepCrimson.g, deepCrimson.b, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;

            var lt = root.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = fieryOrange;
            lt.intensity = TamePointLightIntensity(8.0f, 2.4f);
            lt.range = 12.0f;

            var beh = root.AddComponent<ForwardSwordWaveBehaviour>();
            beh.Init(start, end, 0.48f, deepCrimson, fieryOrange, brightGold, groundHitPrefab);

            if (isLocal)
                CombatCameraFeedback.AddImpactFeedback(fwd, 0.34f, -1.2f, 0f);
        }

        /// <summary>
        /// Starfall Meteor (104): High-contrast daytime falling volcanic meteorites crashing from sky onto monsters!
        /// - Massive 4.0m jagged opaque volcanic boulder (dark obsidian basalt + glowing molten lava emission)
        ///   visibly plummeting from above inside the camera view over 0.68s with dark smoke + fire trail!
        /// - 3 companion jagged meteorites raining around the 6.5m blast zone.
        /// - High-contrast crimson ground target ring + shrinking gold impact countdown ring.
        /// - Volcanic crater + 14 flying burning rock chunks + stacked Fire/WW/Smoke/Firewall explosions!
        /// </summary>
        public static void SpawnStarfallCataclysm(
            Vector3 casterGround,
            Vector3 targetGround,
            float radius,
            bool isLocal,
            GameObject castAuraPrefab,
            GameObject meteorCorePrefab,
            GameObject primaryExplosionPrefab,
            GameObject secondaryExplosionPrefab,
            GameObject smokeOrStarsPrefab,
            GameObject firewallPrefab,
            AudioClip impactSfx)
        {
            var r = radius > 1f ? radius : 6.5f;
            // 圣殿内己方陨星改用琥珀色，避免与首领危险圈混淆。
            var vault = InMoonVault;
            var deepCrimson = MeteorRed();
            var moltenOrange = CometOrange;
            var brightGold = CometGold;
            var darkSmoke = CometSmoke;

            // 1) Hero cast invocation: runic aura + fiery crimson-gold rising ring at hero feet
            if (castAuraPrefab != null)
            {
                InstantiateTamedVfx(castAuraPrefab, casterGround + Vector3.up * 0.14f, Quaternion.identity, 2.0f, 1.8f);
            }
            SpawnAlphaShockwaveRing(casterGround + Vector3.up * 0.18f, 0.8f, 3.8f, 0.45f, moltenOrange);

            // 2) High-contrast Alpha-Blended Target Ground Circle + Shrinking Impact Countdown Ring (0.68s)
            var sigilRoot = new GameObject("Vfx_MeteorTargetZone");
            sigilRoot.transform.position = targetGround + Vector3.up * 0.14f;

            var outerRing = CreateOwnedMesh("TargetOuterRing", GetRingMesh(0.82f, 1.0f),
                CreateGlowMaterial(deepCrimson, false), sigilRoot.transform);
            outerRing.transform.localScale = Vector3.one * r;
            var spin1 = outerRing.AddComponent<SpinBehaviour>();
            spin1.Axis = Vector3.up;
            spin1.SpeedDeg = 70f;

            // Danger fill disk so ground target zone is unmistakably visible on bright grass
            var dangerDisk = CreateOwnedMesh("TargetDangerDisk", GetRingMesh(0.01f, 0.82f),
                CreateGlowMaterial(vault ? new Color(1f,.52f,.1f,.13f) : new Color(0.75f, 0.06f, 0.03f, 0.34f), false), sigilRoot.transform);
            dangerDisk.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            dangerDisk.transform.localScale = Vector3.one * r;

            // Shrinking bright-gold countdown ring: tightens from r -> 0.45m right as the giant boulder hits!
            var shrinkRing = CreateOwnedMesh("TargetCountdownRing", GetRingMesh(0.72f, 0.92f),
                CreateGlowMaterial(brightGold, false), sigilRoot.transform);
            shrinkRing.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            var shrinkBeh = shrinkRing.AddComponent<ShrinkingRingBehaviour>();
            shrinkBeh.Init(r, 0.45f, 0.68f, brightGold);

            Object.Destroy(sigilRoot, 1.15f);

            if (castAuraPrefab != null)
            {
                InstantiateTamedVfx(castAuraPrefab, targetGround + Vector3.up * 0.16f, Quaternion.identity, r * 0.58f, 2.2f);
            }

            // Compute visible overhead descent IN FRONT of the camera (upper-right sky -> target)
            // NEVER behind the player's head, so every cast is 100% visible across the sky!
            var castDir = targetGround - casterGround;
            castDir.y = 0f;
            if (castDir.sqrMagnitude < 0.1f)
                castDir = Vector3.forward;
            castDir.Normalize();
            var castRight = new Vector3(castDir.z, 0f, -castDir.x);

            // 3) COLOSSAL PRIMARY VOLCANIC METEORITE (5.4m jagged boulder + 11m solid comet tail, 0.78s visible drop!)
            var mainStart = targetGround + castDir * 3.0f + castRight * 4.5f + Vector3.up * 16.5f;
            SpawnSingleMeteor(
                mainStart, targetGround, 0.0f, 0.78f, r, true, isLocal,
                meteorCorePrefab, primaryExplosionPrefab, secondaryExplosionPrefab, smokeOrStarsPrefab, firewallPrefab,
                brightGold, moltenOrange, deepCrimson, darkSmoke, impactSfx);

            // 4) 3 companion volcanic meteorites slamming down around the 6.5m blast ring!
            for (var i = 0; i < 3; i++)
            {
                var angle = (i * 120f + 30f) * Mathf.Deg2Rad;
                var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (r * 0.56f);
                var subEnd = targetGround + offset;
                subEnd.y = SampleGroundHeight(subEnd, targetGround.y);
                var subStart = subEnd + castDir * 2.5f + castRight * (3.5f - i * 2.0f) + Vector3.up * (15.0f + i * 1.5f);
                SpawnSingleMeteor(
                    subStart, subEnd, 0.14f + i * 0.14f, 0.58f, r * 0.52f, false, isLocal,
                    null, primaryExplosionPrefab, null, null, null,
                    brightGold, moltenOrange, deepCrimson, darkSmoke, null);
            }
        }

        static void SpawnSingleMeteor(
            Vector3 start,
            Vector3 end,
            float delaySec,
            float fallDuration,
            float blastRadius,
            bool isPrimary,
            bool isLocal,
            GameObject corePrefab,
            GameObject primaryExplosionPrefab,
            GameObject secondaryExplosionPrefab,
            GameObject smokeExplosionPrefab,
            GameObject firewallPrefab,
            Color coreColor,
            Color midColor,
            Color outerColor,
            Color smokeColor,
            AudioClip impactSfx)
        {
            var root = isPrimary ? new GameObject("Vfx_PrimaryMeteorBoulder")
                : CombatEffectPool.Current.Rent(Kind.Satellite, "Vfx_CompanionMeteorBoulder", start);
            root.transform.position = start;
            if (!root.TryGetComponent<MeteorDescentBehaviour>(out var beh))
                beh = BuildMeteor(root, isPrimary, corePrefab, coreColor, midColor, outerColor, smokeColor);
            beh.Init(start, end, delaySec, fallDuration, blastRadius, isPrimary, isLocal,
                primaryExplosionPrefab, secondaryExplosionPrefab, smokeExplosionPrefab, firewallPrefab,
                coreColor, midColor, outerColor, smokeColor, impactSfx);
        }

        static readonly Color CometOrange = new Color(1.0f, .42f, .06f, .96f);
        static readonly Color CometGold = new Color(1f, .86f, .22f, .98f);
        static readonly Color CometSmoke = new Color(.14f, .09f, .08f, .86f);
        static Color MeteorRed() => InMoonVault ? new Color(1f,.61f,.12f,.54f) : new Color(.86f,.08f,.04f,.92f);

        static MeteorDescentBehaviour BuildMeteor(GameObject root, bool isPrimary, GameObject corePrefab,
            Color coreColor, Color midColor, Color outerColor, Color smokeColor)
        {
            var visualHolder = new GameObject("MeteorVisual");
            visualHolder.transform.SetParent(root.transform, false);

            var boulderDiameter = isPrimary ? 5.4f : 2.4f;

            // Opaque jagged volcanic meteorite rock (dark obsidian basalt + blazing molten lava emission!)
            var rockObj = CreateMeshObject("MeteorRock", GetMeteorRockMesh(),
                MeteorRock(false), visualHolder.transform);
            rockObj.transform.localScale = Vector3.one * boulderDiameter;
            var rockSpin = rockObj.AddComponent<SpinBehaviour>();
            rockSpin.Axis = new Vector3(0.7f, 1.0f, 0.45f).normalized;
            rockSpin.SpeedDeg = isPrimary ? 210f : 310f;

            // Slightly larger molten lava-crack ridges peeking around the dark volcanic crust
            var magmaObj = CreateMeshObject("MeteorMagmaCrust", GetMeteorRockMesh(),
                MeteorRock(true), visualHolder.transform);
            magmaObj.transform.localRotation = Quaternion.Euler(42f, 68f, 25f);
            magmaObj.transform.localScale = Vector3.one * (boulderDiameter * 0.96f);
            var magmaSpin = magmaObj.AddComponent<SpinBehaviour>();
            magmaSpin.Axis = new Vector3(-0.5f, 0.8f, 0.6f).normalized;
            magmaSpin.SpeedDeg = -180f;

            // Solid 3D fiery comet tail streaming directly behind the falling boulder across the sky!
            var cometTail = CreateOwnedMesh("MeteorCometTail", GetLanceMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.32f, 0.04f), new Color(4.2f, 1.2f, 0.12f)),
                visualHolder.transform);
            cometTail.transform.localScale = new Vector3(
                boulderDiameter * 0.48f,
                boulderDiameter * 0.48f,
                isPrimary ? 10.5f : 5.2f);

            // Alpha-blended blazing crimson-orange fire envelope around the rock
            var fireShell = CreateOwnedMesh("MeteorFireEnvelope", GetMeteorRockMesh(),
                CreateGlowMaterial(new Color(1.0f, 0.34f, 0.05f, 0.55f), false), visualHolder.transform);
            fireShell.transform.localScale = Vector3.one * (boulderDiameter * 1.24f);

            if (corePrefab != null)
            {
                var sunFx = InstantiateTamedVfx(corePrefab, visualHolder.transform.position,
                    Quaternion.identity, isPrimary ? 2.6f : 1.3f, 0f, visualHolder.transform);
                if (sunFx != null)
                    sunFx.transform.localPosition = Vector3.zero;
            }

            // Thick dark-volcanic-smoke & crimson-fire ribbon trail (alpha-blended so it stands out against white sky!)
            var smokeTrail = visualHolder.AddComponent<TrailRenderer>();
            smokeTrail.time = isPrimary ? 0.55f : 0.36f;
            smokeTrail.startWidth = isPrimary ? 3.5f : 1.5f;
            smokeTrail.endWidth = isPrimary ? 0.6f : 0.25f;
            smokeTrail.material = CreateGlowMaterial(outerColor, false);
            smokeTrail.startColor = midColor;
            smokeTrail.endColor = new Color(smokeColor.r, smokeColor.g, smokeColor.b, 0f);
            smokeTrail.shadowCastingMode = ShadowCastingMode.Off;
            smokeTrail.receiveShadows = false;

            // Inner bright flame core trail
            var coreTrailGo = new GameObject("InnerFlameTrail");
            coreTrailGo.transform.SetParent(visualHolder.transform, false);
            var coreTrail = coreTrailGo.AddComponent<TrailRenderer>();
            coreTrail.time = isPrimary ? 0.32f : 0.22f;
            coreTrail.startWidth = isPrimary ? 1.8f : 0.75f;
            coreTrail.endWidth = 0.1f;
            coreTrail.sharedMaterial = CreateGlowMaterial(coreColor, false);
            visualHolder.AddComponent<EffectMaterialPair>().Init(smokeTrail.sharedMaterial, coreTrail.sharedMaterial);
            coreTrail.startColor = coreColor;
            coreTrail.endColor = new Color(outerColor.r, outerColor.g, outerColor.b, 0f);
            coreTrail.shadowCastingMode = ShadowCastingMode.Off;
            coreTrail.receiveShadows = false;

            if (isPrimary)
            {
                var lt = visualHolder.AddComponent<Light>();
                lt.type = LightType.Point;
                lt.color = midColor;
                lt.intensity = TamePointLightIntensity(10.0f, 2.6f);
                lt.range = 18.0f;
            }

            var meteor = root.AddComponent<MeteorDescentBehaviour>();
            meteor.Bind(visualHolder, rockObj.transform, magmaObj.transform, cometTail.transform,
                smokeTrail, coreTrail);
            return meteor;
        }

        // 独立材质随环形特效复用，避免重播时串色或沿用上一轮的朝向。
        // 每个场景仅填充一次。预热对象当帧归还，不产生伤害、声音或可见的粒子。
        internal static System.Collections.IEnumerator WarmEffects(CombatEffectPool pool, Luna.Player.ProfessionKind profession)
        {
            GetSoftParticleMaterial();
            // 弓箭手仍使用自己的 ArcherVfxPool，只共享基础粒子和冲击环。其他职业的技能按需创建。
            if (profession == Luna.Player.ProfessionKind.Warrior)
                yield return WarmWarrior(pool);
            foreach (var kind in new[] { Kind.Ring, Kind.Billboard, Kind.Alpha, Kind.Sigil })
            {
                yield return null;
                if (pool != CombatEffectPool.Current) yield break;
                float inner = kind == Kind.Ring ? .84f : kind == Kind.Billboard ? .91f :
                    kind == Kind.Alpha ? .65f : .72f;
                var ring = RentRing(kind, "Vfx_WarmRing", inner, Vector3.zero, Color.white);
                ring.Init(0, 0, 1, Color.white, false);
                pool.Return(kind, ring.gameObject);
            }
        }

        static System.Collections.IEnumerator WarmWarrior(CombatEffectPool pool)
        {
            GetCrescentMesh();
            yield return null;
            GetLanceMesh();
            yield return null;
            GetVolumetricWaveMesh();
            yield return null;
            GetMeteorRockMesh();
            yield return null;
            if (pool != CombatEffectPool.Current) yield break;
            var whirl = pool.Rent(Kind.Whirlwind, "Vfx_TempestWhirlwind", Vector3.zero);
            if (!whirl.TryGetComponent<WhirlwindBody>(out _))
                BuildWhirlwind(whirl, new Color(.06f, .38f, .96f, .78f), new Color(.22f, .90f, 1f, .82f));
            pool.Return(Kind.Whirlwind, whirl);
            // 预建几何体，不演出命中、不消耗战斗随机数、不播放音效。
            yield return null;
            if (pool != CombatEffectPool.Current) yield break;
            var lance = pool.Rent(Kind.Lance, "Vfx_FrostNovaLance", Vector3.zero);
            if (!lance.TryGetComponent<ProjectileFlightBehaviour>(out _)) BuildLance(lance, null);
            pool.Return(Kind.Lance, lance);
            yield return null;
            if (pool != CombatEffectPool.Current) yield break;
            var nova = pool.Rent(Kind.Nova, "Vfx_GlacialFrostFloor", Vector3.zero);
            if (!nova.TryGetComponent<FrostFloorFadeBehaviour>(out _)) BuildNova(nova);
            pool.Return(Kind.Nova, nova);
            var catalog = CombatVisualCatalog.LoadOrDefault();
            foreach (uint id in new uint[] { 101, 102, 103, 104, 105 })
            {
                var skill = catalog.FindSkill(id);
                if (skill == null) continue;
                // 只预备起手和紧随回包出现的特效，延迟爆炸与远景附加层不常驻。
                foreach (var prefab in new[] { skill.CastVfxPrefab, skill.HitVfxPrefab,
                    id == 102 || id == 103 ? skill.ImpactVfxPrefab : null,
                    id == 104 ? skill.ProjectilePrefab : null })
                {
                    if (!prefab) continue;
                    yield return null;
                    if (pool != CombatEffectPool.Current) yield break;
                    pool.Prepare(prefab, prefab == skill.HitVfxPrefab && (id == 102 || id == 103) ? 3 : 1);
                }
            }
            // 三枚伴随陨石只用程序化模型。分帧建立后一起归还，避免反复取到同一个实例。
            var satellites = new GameObject[3];
            for (int i = 0; i < satellites.Length; i++)
            {
                yield return null;
                if (pool != CombatEffectPool.Current) yield break;
                var rock = pool.Rent(Kind.Satellite, "Vfx_CompanionMeteorBoulder", Vector3.zero);
                if (!rock.TryGetComponent<MeteorDescentBehaviour>(out _))
                    BuildMeteor(rock, false, null, CometGold, CometOrange, MeteorRed(), CometSmoke);
                rock.SetActive(false);
                satellites[i] = rock;
            }
            foreach (var rock in satellites) pool.Return(Kind.Satellite, rock);
            // 群攻三次暴击最多同时需要六个朝向镜头的冲击环。
            var rings = new GameObject[6];
            for (int i = 0; i < rings.Length; ++i)
            {
                yield return null;
                if (pool != CombatEffectPool.Current) yield break;
                var ring = RentRing(Kind.Billboard, "Vfx_ShockwaveRing", .91f, Vector3.zero, Color.white);
                ring.Init(0, 0, 1, Color.white, false);
                ring.gameObject.SetActive(false);
                rings[i] = ring.gameObject;
            }
            foreach (var ring in rings) pool.Return(Kind.Billboard, ring);

            var bolts = new GameObject[8];
            for (int i = 0; i < bolts.Length; ++i)
            {
                yield return null;
                if (pool != CombatEffectPool.Current) yield break;
                var bolt = pool.Rent(Kind.Bolt, "Vfx_LightningBolt", Vector3.zero);
                BoltRenderer(bolt, Color.white);
                bolt.SetActive(false);
                bolts[i] = bolt;
            }
            foreach (var bolt in bolts) pool.Return(Kind.Bolt, bolt);

            // 一次流星雨有 18 块主陨石碎片和 3 组各 5 块伴星碎片。逐帧建好组件，不推进随机数。
            var shards = new GameObject[33];
            for (int i = 0; i < shards.Length; ++i)
            {
                yield return null;
                if (pool != CombatEffectPool.Current) yield break;
                var shard = RentShard(pool, Vector3.zero);
                shard.gameObject.SetActive(false);
                shards[i] = shard.gameObject;
            }
            foreach (var shard in shards) pool.Return(Kind.MeteorShard, shard);
        }

        static ShockwaveRingBehaviour RentRing(Kind kind,string label,float inner,Vector3 pos,Color color)
        {
            var go = CombatEffectPool.Current.Rent(kind,label,pos);
            if (!go.TryGetComponent<ShockwaveRingBehaviour>(out var ring))
            {
                go.AddComponent<MeshFilter>().sharedMesh = GetRingMesh(inner,1f);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = CreateGlowMaterial(color,kind != Kind.Alpha);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                ring = go.AddComponent<ShockwaveRingBehaviour>();
                ring.KindId = kind;
            }
            return ring;
        }

        static void SpawnAlphaShockwaveRing(Vector3 pos, float startRadius, float endRadius,
            float duration, Color color)
        {
            var beh = RentRing(Kind.Alpha,"Vfx_AlphaShockwaveRing",.65f,pos,color);
            beh.Init(startRadius, endRadius, duration, color, false);
        }

        static void SpawnVolcanicCrater(Vector3 groundPos, float radius)
        {
            var crater = new GameObject("Vfx_VolcanicCrater");
            crater.transform.position = groundPos + Vector3.up * 0.08f;

            // Dark charred scorch rim
            var scorch = CreateOwnedMesh("CraterScorch", GetRingMesh(0.01f, 1.0f),
                CreateGlowMaterial(new Color(0.09f, 0.05f, 0.04f, 0.82f), false), crater.transform);
            scorch.transform.localScale = Vector3.one * (radius * 0.92f);

            // Glowing molten lava core cracks in the center
            var magma = CreateOwnedMesh("CraterMagma", GetRingMesh(0.01f, 0.55f),
                CreateGlowMaterial(new Color(1.0f, 0.32f, 0.04f, 0.85f), false), crater.transform);
            magma.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            magma.transform.localScale = Vector3.one * (radius * 0.65f);

            var fade = crater.AddComponent<CraterFadeBehaviour>();
            fade.Init(scorch, magma, 3.2f);
        }

        static void SpawnBlastDome(Vector3 groundPos, float maxRadius, float duration)
        {
            var dome = CreateOwnedMesh("Vfx_FieryBlastDome", GetMeteorRockMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.36f, 0.04f), new Color(4.6f, 1.35f, 0.12f)), null);
            dome.transform.position = groundPos + Vector3.up * 0.6f;
            var beh = dome.AddComponent<BlastDomeBehaviour>();
            beh.Init(1.6f, maxRadius, duration);
        }

        static void SpawnFlyingMeteorDebris(Vector3 origin, int count, float power)
        {
            var rockMat = MeteorRock(false);
            var moltenMat = MeteorRock(true);

            for (var i = 0; i < count; i++)
            {
                var angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                var horiz = Random.Range(power * 0.45f, power * 1.05f);
                var up = Random.Range(power * 0.65f, power * 1.25f);
                var vel = new Vector3(Mathf.Cos(angle) * horiz, up, Mathf.Sin(angle) * horiz);

                var pos = origin + new Vector3(Mathf.Cos(angle), 0.35f, Mathf.Sin(angle));
                var shard = RentShard(CombatEffectPool.Current, pos);
                shard.transform.localScale = Vector3.one * Random.Range(0.45f, 1.15f);
                shard.Init(vel, Random.Range(0.75f, 1.35f), i % 3 == 0 ? moltenMat : rockMat);
            }
        }

        static MeteorDebrisBehaviour RentShard(CombatEffectPool pool, Vector3 position)
        {
            var chunk = pool.Rent(Kind.MeteorShard, "MeteorShard", position);
            if (chunk.TryGetComponent<MeteorDebrisBehaviour>(out var shard)) return shard;
            chunk.AddComponent<MeshFilter>().sharedMesh = GetMeteorRockMesh();
            var mesh = chunk.AddComponent<MeshRenderer>();
            mesh.shadowCastingMode = ShadowCastingMode.Off;
            mesh.receiveShadows = false;
            var tr = chunk.AddComponent<TrailRenderer>();
            tr.emitting = false;
            tr.time = 0.25f;
            tr.startWidth = 0.45f;
            tr.endWidth = 0.05f;
            tr.sharedMaterial = CreateGlowMaterial(new Color(1.0f, 0.35f, 0.05f, 0.85f), false);
            chunk.AddComponent<EffectMaterialPair>().Init(tr.sharedMaterial, null);
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            shard = chunk.AddComponent<MeteorDebrisBehaviour>();
            shard.Bind(pool, mesh, tr);
            return shard;
        }

        static Mesh GetMeteorRockMesh()
        {
            if (_meteorRockMesh != null)
                return _meteorRockMesh;

            // Build a subdivided craggy icosphere boulder with flat-shaded volcanic facets
            var t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var baseVerts = new List<Vector3>
            {
                new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
                new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
                new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
                new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
                new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
                new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
            };

            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            // One subdivision pass (80 triangles -> crisp rocky meteorite facets!)
            var subTris = new List<int>(tris.Count * 4);
            var midCache = new Dictionary<long, int>();
            int GetMid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
                if (midCache.TryGetValue(key, out var idx))
                    return idx;
                var m = ((baseVerts[a] + baseVerts[b]) * 0.5f).normalized;
                idx = baseVerts.Count;
                baseVerts.Add(m);
                midCache[key] = idx;
                return idx;
            }

            for (var i = 0; i < tris.Count; i += 3)
            {
                var a = tris[i];
                var b = tris[i + 1];
                var c = tris[i + 2];
                var ab = GetMid(a, b);
                var bc = GetMid(b, c);
                var ca = GetMid(c, a);
                subTris.Add(a); subTris.Add(ab); subTris.Add(ca);
                subTris.Add(b); subTris.Add(bc); subTris.Add(ab);
                subTris.Add(c); subTris.Add(ca); subTris.Add(bc);
                subTris.Add(ab); subTris.Add(bc); subTris.Add(ca);
            }

            // Deterministic craggy rock displacement
            for (var i = 0; i < baseVerts.Count; i++)
            {
                var v = baseVerts[i];
                var n = Mathf.Sin(v.x * 5.7f + v.y * 3.9f) * Mathf.Cos(v.z * 6.3f - v.x * 2.4f);
                var ridge = Mathf.Abs(Mathf.Sin(v.y * 8.1f + v.z * 4.5f));
                var r = 0.50f * (0.82f + 0.24f * n + 0.14f * ridge);
                baseVerts[i] = v * r;
            }

            // Duplicate per-triangle vertices for crisp flat-shaded rocky facets
            var flatVerts = new Vector3[subTris.Count];
            var flatTris = new int[subTris.Count];
            for (var i = 0; i < subTris.Count; i++)
            {
                flatVerts[i] = baseVerts[subTris[i]];
                flatTris[i] = i;
            }

            _meteorRockMesh = new Mesh { name = "ProceduralMeteorRock" };
            _meteorRockMesh.vertices = flatVerts;
            _meteorRockMesh.triangles = flatTris;
            _meteorRockMesh.RecalculateNormals();
            _meteorRockMesh.RecalculateBounds();
            return _meteorRockMesh;
        }

        static Material CreateOpaqueEmissiveMaterial(Color baseColor, Color hdrEmission)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard")
                         ?? Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader);
            SetMaterialColor(mat, baseColor);
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", ToneClampEmission(hdrEmission, 1.35f));
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", 0f); // Double-sided so crescent walls are visible from both sides
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.35f);
            return mat;
        }

        static Mesh GetVolumetricWaveMesh()
        {
            if (_volumetricWaveMesh != null)
                return _volumetricWaveMesh;

            // 3D curved vertical energy wall (115 deg arc, thick rounded leading edge, tapered tips)
            const int segs = 18;
            const float arcDeg = 115f;
            var verts = new List<Vector3>();
            var tris = new List<int>();

            // For each arc slice: 0=bottom-back, 1=bottom-front, 2=top-front, 3=top-back
            for (var i = 0; i <= segs; i++)
            {
                var t = i / (float)segs;
                var ang = Mathf.Lerp(-arcDeg * 0.5f, arcDeg * 0.5f, t) * Mathf.Deg2Rad;
                var taper = Mathf.Sin(t * Mathf.PI); // 0 at tips, 1 in center
                var h = Mathf.Max(0.08f, taper);
                var rFront = 1.0f;
                var rBack = Mathf.Lerp(0.95f, 0.52f, taper);

                var dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                verts.Add(new Vector3(dir.x * rBack, 0f, dir.z * rBack));
                verts.Add(new Vector3(dir.x * rFront, 0f, dir.z * rFront));
                verts.Add(new Vector3(dir.x * rFront, h, dir.z * rFront));
                verts.Add(new Vector3(dir.x * rBack, h * 0.72f, dir.z * rBack));
            }

            for (var i = 0; i < segs; i++)
            {
                var a = i * 4;
                var b = (i + 1) * 4;
                // Front face (1-2)
                tris.Add(a + 1); tris.Add(a + 2); tris.Add(b + 2);
                tris.Add(a + 1); tris.Add(b + 2); tris.Add(b + 1);
                // Top ridge (2-3)
                tris.Add(a + 2); tris.Add(a + 3); tris.Add(b + 3);
                tris.Add(a + 2); tris.Add(b + 3); tris.Add(b + 2);
                // Back face (3-0)
                tris.Add(a + 3); tris.Add(a + 0); tris.Add(b + 0);
                tris.Add(a + 3); tris.Add(b + 0); tris.Add(b + 3);
            }

            _volumetricWaveMesh = new Mesh { name = "ProceduralVolumetricSwordWave" };
            _volumetricWaveMesh.SetVertices(verts);
            _volumetricWaveMesh.SetTriangles(tris, 0);
            _volumetricWaveMesh.RecalculateNormals();
            _volumetricWaveMesh.RecalculateBounds();
            return _volumetricWaveMesh;
        }

        // 碎石和陨石只读同一对材质。跟随场景释放，无须猜测最后一块碎石的寿命。
        sealed class MeteorPalette : MonoBehaviour
        {
            public Material Rock, Molten;
            void OnDestroy() { Destroy(Rock); Destroy(Molten); }
        }

        static Material MeteorRock(bool molten)
        {
            var pool = CombatEffectPool.Current;
            if (!pool.TryGetComponent<MeteorPalette>(out var palette))
            {
                palette = pool.gameObject.AddComponent<MeteorPalette>();
                palette.Rock = CreateMeteorRockMaterial(false);
                palette.Molten = CreateMeteorRockMaterial(true);
            }
            return molten ? palette.Molten : palette.Rock;
        }

        static Material CreateMeteorRockMaterial(bool isMolten)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard")
                         ?? Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader);
            if (isMolten)
            {
                SetMaterialColor(mat, new Color(1.0f, 0.34f, 0.05f, 1f));
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", ToneClampEmission(new Color(3.6f, 0.92f, 0.12f, 1f), 1.35f));
            }
            else
            {
                // High-contrast charred dark volcanic basalt with fiery molten glow!
                SetMaterialColor(mat, new Color(0.14f, 0.06f, 0.04f, 1f));
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", ToneClampEmission(new Color(1.4f, 0.22f, 0.02f, 1f), 1.15f));
                if (mat.HasProperty("_Smoothness"))
                    mat.SetFloat("_Smoothness", 0.2f);
            }
            return mat;
        }

        static void SpawnSkyBeam(Vector3 groundPos, float startRadius, float endRadius, float height,
            float duration, Color color)
        {
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "Vfx_SkyBeam";
            var col = beam.GetComponent<Collider>();
            if (col != null)
                Object.Destroy(col);
            var r = beam.GetComponent<Renderer>();
            if (r != null)
                r.sharedMaterial = CreateGlowMaterial(color, false);
            if (r) beam.AddComponent<EffectMaterialPair>().Init(r.sharedMaterial, null);
            beam.transform.position = groundPos + Vector3.up * (height * 0.5f);
            beam.transform.localScale = new Vector3(startRadius, height * 0.5f, startRadius);
            var beh = beam.AddComponent<SkyBeamBehaviour>();
            beh.Init(startRadius, endRadius, height * 0.5f, duration, color);
        }

        /// <summary>
        /// Thunder Nova (105): 8.5m 360-degree high-voltage blue-white electric ring explosion
        /// matching Cartoon FX Electric Ring + 8 jagged radial lightning bolts + sky strike!
        /// </summary>
        public static void SpawnThunderNova(
            Vector3 centerGround,
            float radius,
            bool isLocal,
            GameObject electricHitPrefab,
            GameObject electrifiedPrefab,
            GameObject sparksRainPrefab)
        {
            var r = radius > 1f ? radius : 8.5f;
            var deepCobalt = new Color(0.06f, 0.24f, 0.92f, 0.94f);
            var electricCyan = new Color(0.28f, 0.84f, 1.0f, 0.98f);
            var arcWhite = new Color(0.88f, 0.98f, 1.0f, 1.0f);

            // 1) Central sky thunderbolt pillar (crisp non-overexposed cobalt-cyan beam)
            SpawnSkyBeam(centerGround, 1.8f, 0.22f, 16f, 0.34f, new Color(0.28f, 0.80f, 1.0f, 0.65f));

            // 近景保留中心闪光、八道闪电和外沿，缩减重叠的全屏粒子层。
            var cam = Camera.main;
            var near = cam && (cam.transform.position-centerGround).sqrMagnitude < 18f*18f;
            if (electricHitPrefab != null)
                InstantiateTamedVfx(electricHitPrefab, centerGround + Vector3.up * 1.15f, Quaternion.identity, near ? 1.55f : 2.8f, 2.4f);
            if (!near && electrifiedPrefab != null)
                InstantiateTamedVfx(electrifiedPrefab, centerGround + Vector3.up * 0.9f, Quaternion.identity, 2.2f, 2.2f);
            if (!near && sparksRainPrefab != null)
                InstantiateTamedVfx(sparksRainPrefab, centerGround + Vector3.up * 2.2f, Quaternion.identity, 2.0f, 2.5f);

            // 3) 8 radiating jagged 3D lightning bolts splitting outward across the 8.5m AOE zone
            var tiles = Terrain.activeTerrains;
            const int boltCount = 8;
            for (var i = 0; i < boltCount; i++)
            {
                var ang = (i / (float)boltCount) * Mathf.PI * 2f + Random.Range(-0.14f, 0.14f);
                var endPos = centerGround + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                endPos.y = SampleGroundHeight(endPos, centerGround.y, tiles) + 0.35f;
                SpawnJaggedLightningBolt(centerGround + Vector3.up * 1.1f, endPos, electricCyan, arcWhite, 0.42f);

                if (!near && i % 2 == 0 && electricHitPrefab != null)
                    InstantiateTamedVfx(electricHitPrefab, endPos + Vector3.up * 0.4f, Quaternion.identity, 1.55f, 1.8f);
            }

            // 4) Daylight high-contrast cobalt + cyan-white expanding shockwave rings & spark burst
            SpawnAlphaShockwaveRing(centerGround + Vector3.up * 0.16f, 0.9f, r * 1.18f, 0.38f, arcWhite);
            SpawnAlphaShockwaveRing(centerGround + Vector3.up * 0.28f, 1.2f, r * 1.32f, 0.52f, electricCyan);
            SpawnAlphaShockwaveRing(centerGround + Vector3.up * 0.12f, 1.5f, r * 1.45f, 0.66f, deepCobalt);

            SpawnBurstParticles(centerGround + Vector3.up * 1.2f, arcWhite, electricCyan, 56, 17f, 0.62f, 0.30f);
            SpawnBurstParticles(centerGround + Vector3.up * 1.5f, electricCyan, deepCobalt, 42, 12f, 0.80f, 0.34f);
            SpawnTransientLight(centerGround + Vector3.up * 2.2f, electricCyan, 10.0f, r * 2.4f, 0.48f);

            if (isLocal)
                CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.60f, 2.0f, 0.032f);
        }

        /// <summary>
        /// Soul Eruption (106): Ranged eerie spirit surge + crimson blood detonation!
        /// Combines CFXR2 Souls Escape, Skull Head, Poison Cloud, and Blood Shape Splash with
        /// a daylight-visible dark-violet abyssal rift and crimson shockwaves.
        /// </summary>
        public static void SpawnSoulEruption(
            Vector3 casterOrigin,
            Vector3 targetGround,
            float radius,
            bool isLocal,
            GameObject soulsPrefab,
            GameObject skullPrefab,
            GameObject poisonCloudPrefab,
            GameObject bloodSplashPrefab,
            GameObject bloodDirPrefab)
        {
            var r = radius > 1f ? radius : 6.5f;
            var darkViolet = new Color(0.28f, 0.04f, 0.44f, 0.92f);
            var ghostlyCyan = new Color(0.66f, 0.88f, 1.0f, 0.95f);
            var bloodCrimson = new Color(0.88f, 0.05f, 0.12f, 0.96f);

            // 1) Cast sigil at caster feet + dark abyssal rift ring on target ground
            SpawnAlphaShockwaveRing(casterOrigin + Vector3.up * 0.18f, 0.6f, 3.2f, 0.36f, darkViolet);

            var riftRoot = new GameObject("Vfx_SoulRiftZone");
            riftRoot.transform.position = targetGround + Vector3.up * 0.14f;
            var riftOuter = CreateOwnedMesh("RiftOuter", GetRingMesh(0.78f, 1.0f),
                CreateGlowMaterial(darkViolet, false), riftRoot.transform);
            riftOuter.transform.localScale = Vector3.one * r;
            var spin1 = riftOuter.AddComponent<SpinBehaviour>();
            spin1.Axis = Vector3.up;
            spin1.SpeedDeg = -85f;

            var riftFill = CreateOwnedMesh("RiftFill", GetRingMesh(0.01f, 0.78f),
                CreateGlowMaterial(new Color(0.14f, 0.02f, 0.24f, 0.48f), false), riftRoot.transform);
            riftFill.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            riftFill.transform.localScale = Vector3.one * r;
            Object.Destroy(riftRoot, 2.2f);

            // 2) Eerie rising soul pillar & CFXR2 Souls Escape (center + 3 surrounding eruptions!)
            SpawnSkyBeam(targetGround, 2.1f, 0.35f, 14f, 0.50f, new Color(0.28f, 0.04f, 0.44f, 0.68f));
            if (soulsPrefab != null)
            {
                InstantiateTamedVfx(soulsPrefab, targetGround + Vector3.up * 0.2f, Quaternion.identity, 2.8f, 3.4f);

                for (var i = 0; i < 3; i++)
                {
                    var ang = (i / 3f) * Mathf.PI * 2f + 0.4f;
                    var sp = targetGround + new Vector3(Mathf.Cos(ang) * (r * 0.52f), 0f, Mathf.Sin(ang) * (r * 0.52f));
                    sp.y = SampleGroundHeight(sp, targetGround.y) + 0.15f;
                    InstantiateTamedVfx(soulsPrefab, sp, Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f), 1.8f, 3.0f);
                }
            }

            if (skullPrefab != null)
                InstantiateTamedVfx(skullPrefab, targetGround + Vector3.up * 1.4f, Quaternion.identity, 2.6f, 2.8f);
            if (poisonCloudPrefab != null)
                InstantiateTamedVfx(poisonCloudPrefab, targetGround + Vector3.up * 0.35f, Quaternion.identity, 2.4f, 3.2f);

            // 3) Crimson blood bursts erupting across the cursed zone
            if (bloodSplashPrefab != null)
                InstantiateTamedVfx(bloodSplashPrefab, targetGround + Vector3.up * 1.1f, Quaternion.identity, 2.6f, 2.5f);
            if (bloodDirPrefab != null)
            {
                for (var i = 0; i < 2; i++)
                {
                    InstantiateTamedVfx(bloodDirPrefab, targetGround + Vector3.up * 0.8f,
                        Quaternion.Euler(0f, i * 180f + 45f, 0f), 2.1f, 2.3f);
                }
            }

            // 4) Crimson + violet expanding shockwave rings & ghostly particle bursts
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.18f, 0.8f, r * 1.25f, 0.44f, bloodCrimson);
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.28f, 1.2f, r * 1.42f, 0.62f, darkViolet);
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.36f, 0.5f, r * 0.95f, 0.38f, ghostlyCyan);

            SpawnBurstParticles(targetGround + Vector3.up * 1.2f, bloodCrimson, darkViolet, 48, 14f, 0.72f, 0.34f);
            SpawnBurstParticles(targetGround + Vector3.up * 1.8f, ghostlyCyan, darkViolet, 34, 10f, 0.92f, 0.32f);
            SpawnTransientLight(targetGround + Vector3.up * 2.4f, bloodCrimson, 9.0f, r * 2.4f, 0.55f);

            if (isLocal)
                CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.55f, -1.8f, 0.030f);
        }

        /// <summary>
        /// Radiant Judgment (107): Golden 8-point starburst nova + falling stars + Holy Shield aura on hero!
        /// Matches the golden starlight ring & sparkling starbursts from Cartoon FX Remaster.
        /// </summary>
        public static void SpawnRadiantJudgment(
            Transform casterTransform,
            Vector3 targetGround,
            float radius,
            bool isLocal,
            GameObject hitLightPrefab,
            GameObject lightGlowPrefab,
            GameObject fallingStarsPrefab,
            GameObject flashPrefab)
        {
            var r = radius > 1f ? radius : 7.5f;
            var deepAmber = new Color(0.86f, 0.46f, 0.04f, 0.94f);
            var radiantGold = new Color(1.0f, 0.84f, 0.18f, 0.98f);

            // 1) Golden celestial sky pillar descending onto the target area (crisp non-overexposed)
            SpawnSkyBeam(targetGround, 2.4f, 0.32f, 20f, 0.52f, new Color(1.0f, 0.78f, 0.16f, 0.62f));

            // 2) Daylight-visible 3D Golden Starburst Ring (rotating 8-point opaque gold star + outer ring)
            var starRoot = new GameObject("Vfx_RadiantStarRing");
            starRoot.transform.position = targetGround + Vector3.up * 0.22f;
            var ringMat = CreateOpaqueEmissiveMaterial(deepAmber, new Color(1.25f, 0.85f, 0.14f, 1f));
            var outer = CreateMeshObject("GoldOuterRing", GetRingMesh(0.82f, 1.0f), ringMat, starRoot.transform);
            outer.transform.localScale = Vector3.one * r;

            var rayMat = CreateOpaqueEmissiveMaterial(radiantGold, new Color(1.35f, 0.96f, 0.20f, 1f));
            starRoot.AddComponent<EffectMaterialPair>().Init(ringMat, rayMat);
            for (var i = 0; i < 8; i++)
            {
                var ray = CreateMeshObject("StarRay_" + i, GetLanceMesh(), rayMat, starRoot.transform);
                ray.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                ray.transform.localRotation = Quaternion.Euler(0f, i * 45f, 0f);
                ray.transform.localScale = new Vector3(0.55f, 0.22f, r * 0.92f);
            }
            var spin = starRoot.AddComponent<SpinBehaviour>();
            spin.Axis = Vector3.up;
            spin.SpeedDeg = 135f;
            Object.Destroy(starRoot, 1.35f);

            // 3) Tamed Cartoon FX Remaster Light + Falling Stars (no blinding stacked white flash!)
            if (hitLightPrefab != null)
                InstantiateTamedVfx(hitLightPrefab, targetGround + Vector3.up * 1.25f, Quaternion.identity, 2.8f, 2.6f);
            if (lightGlowPrefab != null)
                InstantiateTamedVfx(lightGlowPrefab, targetGround + Vector3.up * 0.45f, Quaternion.identity, 2.4f, 2.2f);
            if (fallingStarsPrefab != null)
                InstantiateTamedVfx(fallingStarsPrefab, targetGround + Vector3.up * 3.8f, Quaternion.identity, 2.5f, 2.8f);
            if (flashPrefab != null)
                InstantiateTamedVfx(flashPrefab, targetGround + Vector3.up * 1.3f, Quaternion.identity, 1.8f, 1.6f);

            // 4) Expanding golden-amber shockwaves & starburst particles
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.18f, 1.0f, r * 1.22f, 0.42f, new Color(1.0f, 0.94f, 0.65f, 0.80f));
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.30f, 1.4f, r * 1.42f, 0.58f, radiantGold);
            SpawnAlphaShockwaveRing(targetGround + Vector3.up * 0.14f, 1.8f, r * 1.58f, 0.72f, deepAmber);

            SpawnBurstParticles(targetGround + Vector3.up * 1.4f, radiantGold, deepAmber, 56, 15f, 0.75f, 0.32f);
            SpawnBurstParticles(targetGround + Vector3.up * 1.9f, new Color(1.0f, 0.92f, 0.55f, 0.85f), radiantGold, 36, 10f, 0.90f, 0.32f);
            SpawnTransientLight(targetGround + Vector3.up * 2.8f, radiantGold, 9.5f, r * 2.5f, 0.55f);

            // 5) Golden Holy Shield rotating aura around caster (matches 6s HolyShield buff 1003 & hero scale!)
            if (casterTransform != null)
            {
                var heroScale = Mathf.Max(1f, casterTransform.localScale.y / 1.25f);
                var shieldRoot = new GameObject("Vfx_HolyShieldAura");
                shieldRoot.transform.position = casterTransform.position + Vector3.up * 0.25f;
                var follow = shieldRoot.AddComponent<FollowPositionBehaviour>();
                follow.Init(casterTransform, Vector3.up * 0.25f, 6.0f);

                var sRing = CreateOwnedMesh("ShieldRing", GetRingMesh(0.84f, 1.0f),
                    CreateGlowMaterial(new Color(1.0f, 0.82f, 0.18f, 0.82f), false), shieldRoot.transform);
                sRing.transform.localScale = Vector3.one * (1.55f * heroScale);
                var sSpin = sRing.AddComponent<SpinBehaviour>();
                sSpin.Axis = Vector3.up;
                sSpin.SpeedDeg = 95f;

                var sRing2 = CreateOwnedMesh("ShieldRingMid", GetRingMesh(0.88f, 1.0f),
                    CreateGlowMaterial(new Color(1.0f, 0.90f, 0.45f, 0.70f), false), shieldRoot.transform);
                sRing2.transform.localPosition = new Vector3(0f, 0.85f * heroScale, 0f);
                sRing2.transform.localScale = Vector3.one * (1.28f * heroScale);
                var sSpin2 = sRing2.AddComponent<SpinBehaviour>();
                sSpin2.Axis = Vector3.up;
                sSpin2.SpeedDeg = -120f;

                SpawnVortexParticles(shieldRoot.transform, 1.28f * heroScale, radiantGold, deepAmber, 18, 5.8f);
                Object.Destroy(shieldRoot, 6.0f);
            }

            if (isLocal)
                CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.65f, -2.0f, 0.036f);
        }

        static LineRenderer BoltRenderer(GameObject go, Color outerColor)
        {
            if (!go.TryGetComponent<LineRenderer>(out var lr))
            {
                lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = CreateGlowMaterial(outerColor,false);
                go.AddComponent<EffectMaterialPair>().Init(lr.sharedMaterial,null);
            }
            return lr;
        }

        static void SpawnJaggedLightningBolt(Vector3 start, Vector3 end, Color outerColor, Color coreColor, float duration)
        {
            var pool = CombatEffectPool.Current;
            var go = pool.Rent(Kind.Bolt,"Vfx_LightningBolt",start);
            var lr = BoltRenderer(go, outerColor);
            const int segs = 9;
            lr.positionCount = segs;
            lr.useWorldSpace = true;
            lr.startWidth = 0.34f;
            lr.endWidth = 0.14f;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            SetMaterialColor(lr.sharedMaterial,outerColor);
            lr.startColor = coreColor;
            lr.endColor = outerColor;

            var dir = end - start;
            var perp = Vector3.Cross(dir.normalized, Vector3.up);
            if (perp.sqrMagnitude < 0.01f)
                perp = Vector3.right;
            perp.Normalize();

            for (var i = 0; i < segs; i++)
            {
                var t = i / (float)(segs - 1);
                var p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segs - 1)
                {
                    var amp = Mathf.Sin(t * Mathf.PI) * 0.95f;
                    p += perp * Random.Range(-amp, amp);
                    p.y += Random.Range(-0.25f, 0.65f);
                }
                lr.SetPosition(i, p);
            }
            pool.Schedule(go,Kind.Bolt,duration);
        }

        /// <summary>
        /// Monster melee claw slash (2101).
        /// </summary>
        public static void SpawnMonsterMeleeSlash(Vector3 origin, float yawDeg)
        {
            var crimson = new Color(1.0f, 0.22f, 0.15f, 0.92f);
            var root = new GameObject("Vfx_MonsterClaw");
            root.transform.position = origin + Vector3.up * 0.35f;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            var arc = CreateOwnedMesh("ClawArc", GetCrescentMesh(),
                CreateGlowMaterial(crimson, true), root.transform);
            var sweep = arc.AddComponent<ArcSweepBehaviour>();
            sweep.Init(-55f, 65f, 18f, 1.8f, 2.7f, 0.24f, crimson);

            SpawnBurstParticles(origin + Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward * 1.2f,
                crimson, new Color(1f, 0.65f, 0.2f), 16, 5f, 0.28f, 0.14f);
            Object.Destroy(root, 0.45f);
        }

        /// <summary>
        /// Shadow Mage bolt (2102): dark-violet glowing arcane orb with trail & shadow burst.
        /// </summary>
        public static void SpawnShadowBolt(Vector3 start, Vector3 end, float speed)
        {
            var core = new Color(0.95f, 0.52f, 1.0f, 1.0f);
            var glow = new Color(0.58f, 0.16f, 0.95f, 0.92f);

            var root = new GameObject("Vfx_ShadowBolt");
            root.transform.position = start;
            var dir = end - start;
            if (dir.sqrMagnitude > 0.01f)
                root.transform.rotation = Quaternion.LookRotation(dir.normalized);

            var orb = CreateMeshObject("ShadowCore", GetLanceMesh(),
                CreateGlowMaterial(core, true), root.transform);
            orb.transform.localScale = new Vector3(0.45f, 0.45f, 0.95f);
            var sp = orb.AddComponent<SpinBehaviour>();
            sp.Axis = Vector3.forward;
            sp.SpeedDeg = 420f;

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.42f;
            trail.endWidth = 0.04f;
            trail.material = CreateGlowMaterial(glow, true);
            trail.startColor = core;
            trail.endColor = new Color(0.35f, 0.05f, 0.65f, 0f);

            root.AddComponent<EffectMaterialPair>().Init(orb.GetComponent<Renderer>().sharedMaterial, trail.sharedMaterial);
            AttachTrailParticles(root.transform, core, glow, 26f, 0.2f);
            var dist = Vector3.Distance(start, end);
            var dur = Mathf.Clamp(dist / Mathf.Max(6f, speed), 0.16f, 0.85f);
            var beh = root.AddComponent<ProjectileFlightBehaviour>();
            beh.Init(start, end, dur, 1.4f, core, glow, false, null);
        }

        /// <summary>
        /// Boss FlameShock (2001) detonation: blazing fire pillar, shockwave rings, embers & explosion.
        /// </summary>
        public static void SpawnBossFlameShock(Vector3 center, float radius, GameObject explosionPrefab)
        {
            var r = radius > 0.5f ? radius : 4.5f;
            var fireCore = new Color(1.0f, 0.72f, 0.18f, 0.95f);
            var magma = new Color(1.0f, 0.22f, 0.06f, 0.9f);

            SpawnShockwaveRing(center + Vector3.up * 0.12f, 0.6f, r * 1.15f, 0.52f, magma);
            SpawnShockwaveRing(center + Vector3.up * 0.24f, 0.4f, r * 0.85f, 0.42f, fireCore);
            SpawnBurstParticles(center + Vector3.up * 0.6f, fireCore, magma, 65, 11f, 0.75f, 0.32f);
            SpawnTransientLight(center + Vector3.up * 2.0f, fireCore, 7.0f, r * 3.0f, 0.55f);

            if (explosionPrefab != null)
            {
                InstantiateTamedVfx(explosionPrefab, center + Vector3.up * 0.4f, Quaternion.identity, r * 0.48f, 2.8f);
            }
        }

        /// <summary>
        /// Directional impact burst on hit (enhanced starburst & sparks for Crits).
        /// </summary>
        public static void SpawnHitImpact(Vector3 hitPos, Color color, bool isCrit, GameObject extraHitPrefab)
        {
            var ringColor = isCrit ? new Color(1f, 0.82f, 0.16f, 0.90f) : new Color(color.r, color.g, color.b, 0.88f);
            SpawnShockwaveRing(hitPos, 0.22f, isCrit ? 1.72f : .92f, isCrit ? .26f : .19f, ringColor, true);
            if (isCrit)
            {
                SpawnShockwaveRing(hitPos, 0.15f, 1.45f, 0.18f, new Color(1f, 0.45f, 0.10f, 0.85f), true);
            }
            SpawnBurstParticles(hitPos, ringColor, isCrit ? new Color(1f, 0.96f, 0.72f, 0.9f) : Color.white,
                isCrit ? 28 : 16, isCrit ? 8.8f : 6.2f, isCrit ? 0.31f : 0.22f, isCrit ? 0.14f : 0.105f);
            SpawnTransientLight(hitPos, ringColor, isCrit ? 3.8f : 1.8f, isCrit ? 4.2f : 3.1f, 0.15f);

            if (extraHitPrefab != null)
            {
                InstantiateTamedVfx(extraHitPrefab, hitPos, Quaternion.identity, isCrit ? 1.55f : 1.15f, 1.6f);
            }
        }

        static bool InMoonVault =>
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Luna.Player.MoonVault.SceneName;

        sealed class EffectMaterialPair : MonoBehaviour
        {
            Material _disc, _sweep;
            public void Init(Material disc, Material sweep) { _disc=disc; _sweep=sweep; }
            void OnDestroy() { Object.Destroy(_disc); Object.Destroy(_sweep); }
        }

        // 共享的水平圆环保持只读。每个预警只在生成时采样一次，不改变判定半径。
        sealed class TerrainOutline : MonoBehaviour
        {
            Mesh outline;

            public void Fit(float radius)
            {
                var tiles = Terrain.activeTerrains;
                if (tiles.Length == 0 || radius <= 0f) return;
                var center = transform.position;
                float ground = SampleGroundHeight(center, center.y, tiles);
                if (Mathf.Abs(ground - center.y) > .5f) return;
                outline = GetComponent<MeshFilter>().mesh;
                var points = outline.vertices;
                for (int i = 0; i < points.Length; ++i)
                {
                    var pos = center + points[i] * radius;
                    points[i].y = SampleGroundHeight(pos, ground, tiles) - center.y + .24f;
                }
                outline.vertices = points;
                outline.RecalculateBounds();
            }

            void OnDestroy()
            {
                if (outline) Object.Destroy(outline);
            }
        }

        /// <summary>
        /// Glowing double-ring red boss telegraph circle with radial progress fill and rising embers.
        /// </summary>
        public static GameObject CreateTelegraphDisk(Vector3 center, float radius)
        {
            var root = new GameObject("CombatTelegraph");
            root.transform.position = center + Vector3.up * 0.08f;

            if (InMoonVault)
            {
                // 危险区后绘制并保留深度测试，避免被普通法术冲淡或覆盖角色。
                // 平面场地直接使用地面标高，避免射线命中角色胶囊导致预警悬在头顶。
                root.transform.position = new Vector3(center.x, Luna.Player.MoonVault.Floor+.055f, center.z);
                var warning = new Material(Resources.Load<Shader>("VaultWarning"));
                var disc = CreateMeshObject("DangerZone", GetRingMesh(0f,1f), warning, root.transform);
                disc.transform.localScale = new Vector3(radius,1,radius);
                var timer = CreateGlowMaterial(new Color(1,.23f,.04f,.84f), false);
                timer.renderQueue = 3141;
                var sweep = CreateMeshObject("FillDisk",GetRingMesh(.945f,1f),timer,root.transform);
                sweep.transform.localPosition = Vector3.up * .02f;
                root.AddComponent<EffectMaterialPair>().Init(warning,timer);
                return root;
            }

            // Crisp outer danger perimeter ring
            var outerRing = CreateOwnedMesh("OuterRing", GetRingMesh(0.86f, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.16f, 0.08f, 0.95f), true), root.transform);
            outerRing.transform.localScale = new Vector3(radius, 1f, radius);
            outerRing.AddComponent<TerrainOutline>().Fit(radius);

            // Subtle translucent warning floor
            var floor = CreateOwnedMesh("FloorTint", GetRingMesh(0.01f, 0.98f),
                CreateGlowMaterial(new Color(0.85f, 0.08f, 0.05f, 0.24f), false), root.transform);
            floor.transform.localScale = Vector3.one * radius;

            // Inner expanding fill ring (animated by CombatWorldPresenter from 0.15 -> 1.0)
            var fill = CreateOwnedMesh("FillDisk", GetRingMesh(0.01f, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.32f, 0.08f, 0.42f), true), root.transform);
            fill.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            fill.transform.localScale = new Vector3(0.15f * radius, 1f, 0.15f * radius);

            // Rising warning embers
            SpawnVortexParticles(root.transform, radius * 0.85f,
                new Color(1f, 0.35f, 0.08f), new Color(1f, 0.78f, 0.2f), 28, 3.0f);

            return root;
        }

        /// <summary>
        /// Hollow ring telegraph for Boss shockwaves (safe green inner circle, red outer danger band).
        /// </summary>
        public static GameObject CreateTelegraphRing(Vector3 center, float innerRadius, float outerRadius)
        {
            var root = new GameObject("CombatTelegraphRing");
            root.transform.position = center + Vector3.up * 0.08f;
            float outer = Mathf.Max(1.0f, outerRadius);
            float innerRatio = Mathf.Clamp(innerRadius / outer, 0.12f, 0.88f);

            var dangerBand = CreateOwnedMesh("DangerRing", GetRingMesh(innerRatio, 1.0f),
                CreateGlowMaterial(new Color(0.95f, 0.14f, 0.06f, 0.36f), false), root.transform);
            dangerBand.transform.localScale = new Vector3(outer, 1f, outer);

            var outerEdge = CreateOwnedMesh("OuterRing", GetRingMesh(0.94f, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.2f, 0.08f, 0.95f), true), root.transform);
            outerEdge.transform.localScale = new Vector3(outer, 1f, outer);
            outerEdge.AddComponent<TerrainOutline>().Fit(outer);

            var safeInner = CreateOwnedMesh("SafeInner", GetRingMesh(0.01f, innerRatio),
                CreateGlowMaterial(new Color(0.18f, 0.85f, 0.42f, 0.20f), false), root.transform);
            safeInner.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            safeInner.transform.localScale = new Vector3(outer, 1f, outer);

            var fill = CreateOwnedMesh("FillDisk", GetRingMesh(innerRatio, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.38f, 0.08f, 0.45f), true), root.transform);
            fill.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            fill.transform.localScale = new Vector3(outer * 0.15f, 1f, outer * 0.15f);
            return root;
        }

        /// <summary>
        /// Creates a thematic ground halo + subtle point light + Boss embers attached to a monster.
        /// </summary>
        public static GameObject CreateMonsterAura(Transform parent, uint templateId, float scale, Color tint)
        {
            var aura = new GameObject("MonsterAura");
            aura.transform.SetParent(parent, false);
            aura.transform.localPosition = new Vector3(0f, 0.06f, 0f);

            var isBoss = templateId == 2001 || templateId == 2002 || templateId == 1545;
            var isElite = templateId == 1101 || templateId == 1102 || templateId == 1103;
            var ringRadius = isBoss ? 2.4f : (isElite ? 2.05f : Mathf.Clamp(0.85f * scale * 0.55f, 0.9f, 1.7f));
            var ringColor = new Color(tint.r, tint.g, tint.b, isBoss ? 0.72f : (isElite ? 0.68f : 0.42f));

            var halo = CreateOwnedMesh("GroundHalo", GetRingMesh(0.76f, 1.0f),
                CreateGlowMaterial(ringColor, true), aura.transform);
            halo.transform.localScale = Vector3.one * ringRadius;
            var spin = halo.AddComponent<SpinBehaviour>();
            spin.Axis = Vector3.up;
            spin.SpeedDeg = isBoss ? 36f : (isElite ? 28f : 18f);

            if (isElite)
            {
                var innerHalo = CreateOwnedMesh("EliteInnerHalo", GetRingMesh(0.56f, 0.68f),
                    CreateGlowMaterial(new Color(1.0f, 0.92f, 0.35f, 0.75f), true), aura.transform);
                innerHalo.transform.localScale = Vector3.one * ringRadius;
                var spin2 = innerHalo.AddComponent<SpinBehaviour>();
                spin2.Axis = Vector3.up;
                spin2.SpeedDeg = -42f;
            }

            // Subtle colored light so monsters stand out clearly against grass & shadows
            var lightGo = new GameObject("AuraLight");
            lightGo.transform.SetParent(aura.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, isBoss ? 2.2f : (isElite ? 1.85f : 1.3f), 0f);
            var lt = lightGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = isElite ? new Color(1.0f, 0.80f, 0.22f) : tint;
            lt.intensity = isBoss ? 3.2f : (isElite ? 2.5f : 1.35f);
            lt.range = isBoss ? 9.0f : (isElite ? 7.2f : 4.2f);

            // Boss gets fiery embers; Elites get golden motes; Shadow Mage gets arcane motes
            if (isBoss || isElite || templateId == 1002)
            {
                var psGo = new GameObject("AmbientMotes");
                psGo.transform.SetParent(aura.transform, false);
                psGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                var ps = psGo.AddComponent<ParticleSystem>();
                var moteColor = isBoss
                    ? new Color(1f, 0.45f, 0.08f)
                    : (isElite ? new Color(1f, 0.84f, 0.2f) : new Color(0.68f, 0.35f, 1f));
                ConfigureLoopingAuraParticles(ps, ringRadius * 0.78f,
                    moteColor,
                    isBoss ? 18f : (isElite ? 14f : 8f),
                    isBoss ? 0.24f : (isElite ? 0.20f : 0.14f));
            }

            return aura;
        }

        /// <summary>
        /// Creates an animated rotating golden target-lock reticle for the selected monster.
        /// </summary>
        public static GameObject CreateTargetReticle(Transform parent, float radius)
        {
            var root = new GameObject("SelectionRing");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, 0.09f, 0f);

            var gold = new Color(1.0f, 0.86f, 0.18f, 0.96f);
            var outer = CreateOwnedMesh("ReticleOuter", GetRingMesh(0.84f, 1.0f),
                CreateGlowMaterial(gold, true), root.transform);
            outer.transform.localScale = Vector3.one * radius;

            var inner = CreateOwnedMesh("ReticleInner", GetRingMesh(0.62f, 0.72f),
                CreateGlowMaterial(new Color(1f, 0.45f, 0.12f, 0.85f), true), root.transform);
            inner.transform.localScale = Vector3.one * radius;

            var spin = root.AddComponent<SpinBehaviour>();
            spin.Axis = Vector3.up;
            spin.SpeedDeg = 75f;

            root.SetActive(false);
            return root;
        }

        /// <summary>
        /// Creates a looping visual buff effect (1001 = FrostSlow icy crystal swirl, 1002 = Burn embers).
        /// </summary>
        public static GameObject CreateBuffVfx(Transform parent, uint buffId, float radius)
        {
            var isFrost = buffId == 1001;
            var go = new GameObject(isFrost ? "BuffVfx_FrostSlow" : "BuffVfx_Burn");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.25f, 0f);

            var color = isFrost ? new Color(0.32f, 0.88f, 1.0f, 0.9f) : new Color(1.0f, 0.42f, 0.08f, 0.9f);
            var ring = CreateOwnedMesh("BuffRing", GetRingMesh(0.75f, 0.95f),
                CreateGlowMaterial(color, true), go.transform);
            ring.transform.localScale = Vector3.one * Mathf.Max(1.0f, radius);
            var spin = ring.AddComponent<SpinBehaviour>();
            spin.Axis = Vector3.up;
            spin.SpeedDeg = isFrost ? -55f : 85f;

            var ps = go.AddComponent<ParticleSystem>();
            ConfigureLoopingAuraParticles(ps, Mathf.Max(0.8f, radius * 0.75f), color, 16f, 0.18f);
            return go;
        }

        // ------------------------------------------------------------------
        // Shared Procedural Primitives & Helpers
        // ------------------------------------------------------------------

        static void SpawnCastSigil(Vector3 pos, Quaternion rot, Color color, float radius, float dur)
        {
            var beh = RentRing(Kind.Sigil,"CastSigil",.72f,pos,color);
            beh.transform.rotation = rot * Quaternion.Euler(90f, 0f, 0f);
            beh.Init(radius * 0.25f, radius, dur, color, false);
        }

        public static void SpawnShockwaveRing(Vector3 pos, float startRadius, float endRadius,
            float duration, Color color, bool faceCamera = false)
        {
            var beh = RentRing(faceCamera ? Kind.Billboard : Kind.Ring,"Vfx_ShockwaveRing",faceCamera ? .91f : .84f,pos,color);
            if (faceCamera && Camera.main != null)
            {
                beh.transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward) *
                                        Quaternion.Euler(90f, 0f, 0f);
            }
            beh.Init(startRadius, endRadius, duration, color, faceCamera);
        }

        static readonly Gradient SparkGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.92f, .35f),
                new GradientAlphaKey(0, 1) }
        };

        static readonly AnimationCurve SparkSize = AnimationCurve.Linear(0,1,1,0);

        static void SpawnBurstParticles(Vector3 pos, Color c1, Color c2, int count, float speed,
            float lifetime, float size, Vector3 direction = default)
        {
            var pool = CombatEffectPool.Current;
            var go = pool.Rent(Kind.Sparks,"Vfx_Sparks",pos);
            if (!go.TryGetComponent<ParticleSystem>(out var ps)) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = lifetime;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.55f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            main.gravityModifier = 0.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.burstCount = 1;
            emission.SetBurst(0,new ParticleSystem.Burst(0f,(short)count));

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .18f;
            if (direction.sqrMagnitude > .01f)
            {
                go.transform.rotation = Quaternion.LookRotation(direction);
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 42;
            }
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            fade.color = SparkGradient;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, SparkSize);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = GetSoftParticleMaterial();
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.08f;
                psr.lengthScale = 1.4f;
            }

            ps.Play();
            pool.Schedule(go,Kind.Sparks,lifetime+.35f);
        }

        static ParticleSystem SpawnVortexParticles(Transform parent, float radius, Color c1, Color c2,
            int rate, float duration, bool pooled = false)
        {
            var go = new GameObject("Vfx_VortexParticles");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = 0.45f;
            main.startSpeed = 1.8f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
            main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.orbitalY = 5.5f;
            vol.y = 2.6f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
                psr.sharedMaterial = GetSoftParticleMaterial();

            if (!pooled)
            {
                ps.Play();
                Object.Destroy(go, duration + 0.6f);
            }
            return ps;
        }

        static void AttachTrailParticles(Transform parent, Color c1, Color c2, float rate, float size)
        {
            var go = new GameObject("TrailParticles");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.startLifetime = 0.28f;
            main.startSpeed = 0.8f;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.16f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
                psr.sharedMaterial = GetSoftParticleMaterial();

            ps.Play();
        }

        static void ConfigureLoopingAuraParticles(ParticleSystem ps, float radius, Color color,
            float rate, float size)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 1.15f;
            main.startSpeed = 0.35f;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.55f, size);
            main.startColor = color;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.y = 1.25f;
            vol.orbitalY = 1.4f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.9f, 1f, 0f));

            var psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
                psr.sharedMaterial = GetSoftParticleMaterial();

            ps.Play();
        }

        static void SpawnTransientLight(Vector3 pos, Color color, float intensity, float range, float dur)
        {
            var tamedIntensity = TamePointLightIntensity(intensity, 3.0f);
            if (tamedIntensity <= 0.05f)
                return;
            var pool = CombatEffectPool.Current;
            if (!pool.TryLight()) return;
            var go = pool.Rent(Kind.Light,"Vfx_Light",pos);
            if (!go.TryGetComponent<Light>(out var lt)) lt = go.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = color;
            lt.intensity = tamedIntensity;
            lt.range = Mathf.Min(range, 20f);
            if (!go.TryGetComponent<LightFadeBehaviour>(out var fade)) fade = go.AddComponent<LightFadeBehaviour>();
            fade.Init(tamedIntensity, dur);
        }

        // 只接收调用方刚创建的独占材质。共享网格、粒子材质和预制件资源不归节点所有。
        static GameObject CreateOwnedMesh(string name, Mesh mesh, Material material, Transform parent)
        {
            var instance = CreateMeshObject(name, mesh, material, parent);
            instance.AddComponent<EffectMaterialPair>().Init(material, null);
            return instance;
        }

        static GameObject CreateMeshObject(string name, Mesh mesh, Material mat, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        static Material CreateGlowMaterial(Color color, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Particles/Standard Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");

            var mat = new Material(shader);
            // Configure URP Particles/Unlit transparent/additive blend + required URP keywords cleanly
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive)
                mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            else
                mat.EnableKeyword("_ALPHABLEND_ON");
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", additive ? 2f : 0f); // 2=Additive, 0=Alpha
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)(additive
                    ? UnityEngine.Rendering.BlendMode.One
                    : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", 0f); // Double-sided
            mat.renderQueue = 3050;
            SetMaterialColor(mat, color);
            return mat;
        }

        static Material GetSoftParticleMaterial()
        {
            if (_softParticleMat != null)
                return _softParticleMat;
            _softParticleMat = CreateGlowMaterial(Color.white, true);
            // Generate a tiny soft radial glow texture so particles look like luminous orbs instead of hard squares
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var center = (sz - 1) * 0.5f;
            for (var y = 0; y < sz; y++)
            {
                for (var x = 0; x < sz; x++)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            if (_softParticleMat.HasProperty("_BaseMap"))
                _softParticleMat.SetTexture("_BaseMap", tex);
            if (_softParticleMat.HasProperty("_MainTex"))
                _softParticleMat.SetTexture("_MainTex", tex);
            return _softParticleMat;
        }

        internal static void SetMaterialColor(Material mat, Color c)
        {
            if (mat == null)
                return;
            if (mat.HasProperty(BaseColorId))
                mat.SetColor(BaseColorId, c);
            if (mat.HasProperty(ColorId))
                mat.SetColor(ColorId, c);
        }

        // ------------------------------------------------------------------
        // Procedural Meshes (Cached)
        // ------------------------------------------------------------------

        /// <summary>
        /// Curved 110-degree crescent sword slash mesh in XZ plane, tapered at both ends.
        /// </summary>
        static Mesh GetCrescentMesh()
        {
            if (_crescentMesh != null)
                return _crescentMesh;
            const int segs = 20;
            const float arcDeg = 105f;
            var verts = new Vector3[(segs + 1) * 2];
            var colors = new Color[(segs + 1) * 2];
            var tris = new int[segs * 6];

            for (var i = 0; i <= segs; i++)
            {
                var t = i / (float)segs;
                var ang = Mathf.Lerp(-arcDeg * 0.5f, arcDeg * 0.5f, t) * Mathf.Deg2Rad;
                var taper = Mathf.Sin(t * Mathf.PI); // 0 at tips, 1 in middle
                var outerR = 1.0f;
                var innerR = Mathf.Lerp(0.98f, 0.44f, taper);

                var dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                verts[i * 2] = dir * innerR;
                verts[i * 2 + 1] = dir * outerR;
                // Bright outer leading edge, faded trailing inner edge
                colors[i * 2] = new Color(1f, 1f, 1f, 0.08f * taper);
                colors[i * 2 + 1] = new Color(1f, 1f, 1f, 0.95f * Mathf.Pow(taper, 0.5f));
            }

            for (var i = 0; i < segs; i++)
            {
                var v = i * 2;
                var idx = i * 6;
                tris[idx] = v;
                tris[idx + 1] = v + 1;
                tris[idx + 2] = v + 2;
                tris[idx + 3] = v + 2;
                tris[idx + 4] = v + 1;
                tris[idx + 5] = v + 3;
            }

            _crescentMesh = new Mesh { name = "ProceduralCrescentSlash" };
            _crescentMesh.vertices = verts;
            _crescentMesh.colors = colors;
            _crescentMesh.triangles = tris;
            _crescentMesh.RecalculateNormals();
            _crescentMesh.RecalculateBounds();
            return _crescentMesh;
        }

        static readonly Dictionary<int, Mesh> RingMeshCache = new Dictionary<int, Mesh>();

        static Mesh GetRingMesh(float innerRatio, float outerRatio)
        {
            var key = Mathf.RoundToInt(innerRatio * 100f) * 1000 + Mathf.RoundToInt(outerRatio * 100f);
            if (RingMeshCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            const int segs = 36;
            var verts = new Vector3[(segs + 1) * 2];
            var tris = new int[segs * 6];
            for (var i = 0; i <= segs; i++)
            {
                var ang = (i / (float)segs) * Mathf.PI * 2f;
                var c = Mathf.Cos(ang);
                var s = Mathf.Sin(ang);
                verts[i * 2] = new Vector3(c * innerRatio, 0f, s * innerRatio);
                verts[i * 2 + 1] = new Vector3(c * outerRatio, 0f, s * outerRatio);
            }
            for (var i = 0; i < segs; i++)
            {
                var v = i * 2;
                var idx = i * 6;
                tris[idx] = v;
                tris[idx + 1] = v + 2;
                tris[idx + 2] = v + 1;
                tris[idx + 3] = v + 2;
                tris[idx + 4] = v + 3;
                tris[idx + 5] = v + 1;
            }

            var mesh = new Mesh { name = $"ProceduralRing_{key}" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            RingMeshCache[key] = mesh;
            return mesh;
        }

        /// <summary>
        /// Faceted 3D octahedral ice crystal lance pointing along +Z.
        /// </summary>
        static Mesh GetLanceMesh()
        {
            if (_lanceMesh != null)
                return _lanceMesh;
            var verts = new[]
            {
                new Vector3(0f, 0f, 0.7f),   // 0 tip
                new Vector3(0f, 0f, -0.55f), // 1 tail
                new Vector3(0f, 0.35f, 0f),  // 2 top
                new Vector3(0.35f, 0f, 0f),  // 3 right
                new Vector3(0f, -0.35f, 0f), // 4 bottom
                new Vector3(-0.35f, 0f, 0f), // 5 left
            };
            var tris = new[]
            {
                0, 3, 2,  0, 4, 3,  0, 5, 4,  0, 2, 5,
                1, 2, 3,  1, 3, 4,  1, 4, 5,  1, 5, 2
            };
            _lanceMesh = new Mesh { name = "ProceduralIceLance" };
            _lanceMesh.vertices = verts;
            _lanceMesh.triangles = tris;
            _lanceMesh.RecalculateNormals();
            _lanceMesh.RecalculateBounds();
            return _lanceMesh;
        }

        // ------------------------------------------------------------------
        // Lightweight Animation Behaviours
        // ------------------------------------------------------------------

        sealed class ArcSweepBehaviour : MonoBehaviour
        {
            float _fromYaw;
            float _toYaw;
            float _tilt;
            float _fromScale;
            float _toScale;
            float _dur;
            float _elapsed;
            Color _baseColor;
            Material _mat;

            public void Init(float fromYaw, float toYaw, float tilt, float fromScale, float toScale,
                float duration, Color color)
            {
                _fromYaw = fromYaw;
                _toYaw = toYaw;
                _tilt = tilt;
                _fromScale = fromScale;
                _toScale = toScale;
                _dur = Mathf.Max(0.06f, duration);
                _baseColor = color;
                var mr = GetComponent<MeshRenderer>();
                if (mr != null)
                    _mat = mr.sharedMaterial;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                var eased = 1f - Mathf.Pow(1f - t, 3f); // snappy ease-out sweep
                var yaw = Mathf.Lerp(_fromYaw, _toYaw, eased);
                var sc = Mathf.Lerp(_fromScale, _toScale, eased);
                transform.localRotation = Quaternion.Euler(0f, yaw, _tilt);
                transform.localScale = Vector3.one * sc;

                var fade = t < 0.25f ? Mathf.Clamp01(t / 0.25f) : Mathf.Clamp01(1f - (t - 0.25f) / 0.75f);
                if (_mat != null)
                    SetMaterialColor(_mat, new Color(_baseColor.r, _baseColor.g, _baseColor.b, _baseColor.a * fade));
            }
        }

        sealed class ShockwaveRingBehaviour : MonoBehaviour
        {
            public Kind KindId;
            float _fromR;
            void OnDestroy() { if (_mat) Destroy(_mat); }
            float _toR;
            float _dur;
            float _elapsed;
            Color _baseColor;
            Material _mat;
            bool _billboard;

            public void Init(float fromR, float toR, float duration, Color color, bool billboard)
            {
                _elapsed = 0;
                _fromR = fromR;
                _toR = toR;
                _dur = Mathf.Max(0.06f, duration);
                _baseColor = color;
                _billboard = billboard;
                var mr = GetComponent<MeshRenderer>();
                if (mr != null)
                    _mat = mr.sharedMaterial;
                SetMaterialColor(_mat,color);
                transform.localScale = Vector3.one * _fromR;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                var eased = 1f - Mathf.Pow(1f - t, 2.5f);
                transform.localScale = Vector3.one * Mathf.Lerp(_fromR, _toR, eased);
                if (_billboard && Camera.main != null)
                {
                    transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward) *
                                         Quaternion.Euler(90f, 0f, 0f);
                }
                if (_mat != null)
                    SetMaterialColor(_mat, new Color(_baseColor.r, _baseColor.g, _baseColor.b, _baseColor.a * (1f - t)));
                if (t >= 1f)
                    GetComponentInParent<CombatEffectPool>().Return(KindId,gameObject);
            }
        }

        sealed class ProjectileFlightBehaviour : MonoBehaviour
        {
            Vector3 _start;
            Vector3 _end;
            float _dur;
            float _elapsed;
            float _burstRadius;
            Color _c1;
            Color _c2;
            bool _isFrost;
            GameObject _extraImpact;
            TrailRenderer _trail;
            ParticleSystem _mist;
            SpinBehaviour[] _spins;

            public void BindTrail(TrailRenderer trail, ParticleSystem mist, SpinBehaviour[] spins)
            {
                _trail = trail;
                _mist = mist;
                _spins = spins;
            }

            public void ResetTrail()
            {
                foreach (var spin in _spins) spin.transform.localRotation = Quaternion.identity;
                _trail.Clear();
                _mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _mist.Play();
            }

            public void Init(Vector3 start, Vector3 end, float dur, float burstRadius, Color c1, Color c2,
                bool isFrost, GameObject extraImpact)
            {
                _start = start;
                _end = end;
                _dur = Mathf.Max(0.06f, dur);
                _burstRadius = burstRadius;
                _c1 = c1;
                _c2 = c2;
                _elapsed = 0;
                _isFrost = isFrost;
                _extraImpact = extraImpact;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                // Slight graceful arc
                var arcY = Mathf.Sin(t * Mathf.PI) * 0.35f;
                var nextPos = Vector3.Lerp(_start, _end, t) + Vector3.up * arcY;
                var delta = nextPos - transform.position;
                if (delta.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(delta.normalized);
                transform.position = nextPos;

                if (t >= 1f)
                {
                    if (_isFrost)
                    {
                        SpawnGlacialNovaExplosion(_end, _burstRadius, _extraImpact);
                        if (_trail)
                        {
                            _extraImpact = null;
                            _mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            _trail.Clear();
                            GetComponentInParent<CombatEffectPool>().Return(Kind.Lance, gameObject);
                            return;
                        }
                    }
                    else
                    {
                        SpawnAlphaShockwaveRing(_end - Vector3.up * 0.7f, 0.3f, _burstRadius, 0.36f, _c2);
                        SpawnBurstParticles(_end, _c1, _c2, 24, 6.5f, 0.45f, 0.22f);
                        SpawnTransientLight(_end, _c2, 3.2f, 7.5f, 0.25f);
                        if (_extraImpact != null)
                            InstantiateTamedVfx(_extraImpact, _end, Quaternion.identity, 1.0f, 2.0f);
                    }
                    Destroy(gameObject);
                }
            }
        }

        sealed class IceSpikeEruptionBehaviour : MonoBehaviour
        {
            float _delay;
            float _life;
            float _elapsed;
            bool _started;

            public Transform Crystal;
            public void Rise(Vector3 pos, float width, float height, Quaternion rot, float delay, float life)
            {
                transform.SetPositionAndRotation(pos, rot);
                Crystal.localPosition = new Vector3(0, height * .45f, 0);
                Crystal.localScale = new Vector3(width, width, height);
                gameObject.SetActive(true);
                _started = false;
                _elapsed = 0;
                _delay = Mathf.Max(0f, delay);
                _life = Mathf.Max(0.4f, life);
                transform.localScale = new Vector3(1f, 0.01f, 1f);
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                if (!_started)
                {
                    if (_elapsed < _delay)
                        return;
                    _started = true;
                    _elapsed = 0f;
                }

                // Rapid 0.14s glacier eruption -> hold crystal spires -> shrink/shatter cleanly
                float scaleY;
                if (_elapsed < 0.14f)
                {
                    var p = _elapsed / 0.14f;
                    scaleY = 1f - Mathf.Pow(1f - p, 2.8f);
                }
                else if (_elapsed < _life - 0.32f)
                {
                    scaleY = 1f;
                }
                else
                {
                    var p = Mathf.Clamp01((_elapsed - (_life - 0.32f)) / 0.32f);
                    scaleY = Mathf.Lerp(1f, 0.01f, p);
                }
                transform.localScale = new Vector3(1f, scaleY, 1f);

                if (_elapsed >= _life)
                    gameObject.SetActive(false);
            }
        }

        sealed class FrostFloorFadeBehaviour : MonoBehaviour
        {
            Material _diskMat;
            Material _rimMat;
            float _dur;
            float _elapsed;

            public readonly IceSpikeEruptionBehaviour[] Spikes = new IceSpikeEruptionBehaviour[13];
            Transform _disk, _rim;

            public void Restart(float radius)
            {
                _elapsed = 0;
                _disk.localScale = _rim.localScale = Vector3.one * radius;
                SetMaterialColor(_diskMat, new Color(.06f, .42f, .95f, .18f));
                SetMaterialColor(_rimMat, new Color(.24f, .88f, 1f, .95f));
            }

            public void Init(GameObject disk, GameObject rim, float dur)
            {
                _dur = Mathf.Max(0.5f, dur);
                _disk = disk.transform;
                _rim = rim.transform;
                var dr = disk != null ? disk.GetComponent<Renderer>() : null;
                var rr = rim != null ? rim.GetComponent<Renderer>() : null;
                if (dr != null) _diskMat = dr.sharedMaterial;
                if (rr != null) _rimMat = rr.sharedMaterial;
            }

            void OnDestroy()
            {
                if (_diskMat) Destroy(_diskMat);
                if (_rimMat) Destroy(_rimMat);
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                if (t > 0.55f)
                {
                    var a = 1f - ((t - 0.55f) / 0.45f);
                    if (_diskMat != null)
                        SetMaterialColor(_diskMat, new Color(0.06f, 0.42f, 0.95f, 0.18f * a));
                    if (_rimMat != null)
                        SetMaterialColor(_rimMat, new Color(0.24f, 0.88f, 1.0f, 0.95f * a));
                }
                if (t >= 1f)
                    GetComponentInParent<CombatEffectPool>().Return(Kind.Nova, gameObject);
            }
        }

        sealed class WhirlwindPulseBehaviour : MonoBehaviour
        {
            float _radius;
            float _dur;
            float _elapsed;
            float _nextPulse;
            Color _c1;
            Color _c2;
            Color _c3;

            public void Init(float radius, float dur, Color c1, Color c2, Color c3)
            {
                _elapsed = _nextPulse = 0f;
                _radius = radius;
                _dur = dur;
                _c1 = c1;
                _c2 = c2;
                _c3 = c3;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                if (_elapsed >= _nextPulse && _elapsed < _dur)
                {
                    _nextPulse = _elapsed + 0.28f;
                    var pos = transform.position;
                    pos.y = SampleGroundHeight(pos, pos.y);
                    SpawnAlphaShockwaveRing(pos + Vector3.up * 0.16f, 1.0f, _radius * 1.15f, 0.42f, _c2);
                    SpawnAlphaShockwaveRing(pos + Vector3.up * 0.28f, 0.6f, _radius * 0.92f, 0.36f, _c1);
                    SpawnBurstParticles(pos + Vector3.up * 1.4f, _c3, _c2, 28, 12f, 0.48f, 0.28f);
                }
            }
        }

        sealed class SpinBehaviour : MonoBehaviour
        {
            public Vector3 Axis = Vector3.up;
            public float SpeedDeg = 120f;

            void Update()
            {
                transform.Rotate(Axis, SpeedDeg * Time.deltaTime, Space.Self);
            }
        }

        sealed class FollowPositionBehaviour : MonoBehaviour
        {
            Transform _target;
            Vector3 _offset;
            float _endAt;

            public void Init(Transform target, Vector3 offset, float duration)
            {
                _target = target;
                _offset = offset;
                _endAt = Time.unscaledTime + duration;
            }

            void LateUpdate()
            {
                if (_target != null && Time.unscaledTime < _endAt)
                    transform.position = _target.position + _offset;
            }
        }

        sealed class ForwardSwordWaveBehaviour : MonoBehaviour
        {
            Vector3 _start;
            Vector3 _end;
            float _dur;
            float _elapsed;
            float _nextTrailPulse;
            Color _c1;
            Color _c2;
            Color _c3;
            GameObject _groundHitPrefab;

            public void Init(Vector3 start, Vector3 end, float dur, Color c1, Color c2, Color c3,
                GameObject groundHitPrefab)
            {
                _start = start;
                _end = end;
                _dur = Mathf.Max(0.15f, dur);
                _c1 = c1;
                _c2 = c2;
                _c3 = c3;
                _groundHitPrefab = groundHitPrefab;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                // Fast initial launch with slight easing so the blazing wave sweeps smoothly ahead
                var ease = 1f - Mathf.Pow(1f - t, 1.55f);
                var pos = Vector3.Lerp(_start, _end, ease);

                pos.y = SampleGroundHeight(pos, _start.y) + 0.12f;
                transform.position = pos;

                // Widens dramatically as the volumetric sword wall surges forward!
                var grow = Mathf.Lerp(0.90f, 1.48f, t);
                transform.localScale = Vector3.one * grow;

                if (_elapsed >= _nextTrailPulse)
                {
                    _nextTrailPulse = _elapsed + 0.095f;
                    var ground = pos;
                    SpawnAlphaShockwaveRing(ground + Vector3.up * 0.15f, 0.6f, 3.6f, 0.34f, _c2);
                    SpawnBurstParticles(pos + Vector3.up * 1.1f, _c3, _c1, 22, 9.5f, 0.42f, 0.28f);
                    if (_groundHitPrefab != null)
                        InstantiateTamedVfx(_groundHitPrefab, ground + Vector3.up * 0.05f, Quaternion.identity, 1.45f, 1.8f);
                }

                if (t >= 1f)
                {
                    var endGround = pos;
                    if (_groundHitPrefab != null)
                        InstantiateTamedVfx(_groundHitPrefab, endGround + Vector3.up * 0.05f, Quaternion.identity, 2.2f, 2.4f);
                    SpawnAlphaShockwaveRing(endGround + Vector3.up * 0.18f, 1.0f, 5.6f, 0.42f, _c1);
                    SpawnBurstParticles(pos + Vector3.up * 1.2f, _c3, _c2, 42, 13f, 0.52f, 0.34f);
                    SpawnTransientLight(pos + Vector3.up * 1.5f, _c2, 9.0f, 16.0f, 0.32f);
                    Destroy(gameObject);
                }
            }
        }

        sealed class ShrinkingRingBehaviour : MonoBehaviour
        {
            float _r0;
            float _r1;
            float _dur;
            float _elapsed;
            Color _color;

            public void Init(float r0, float r1, float dur, Color color)
            {
                _r0 = r0;
                _r1 = r1;
                _dur = Mathf.Max(0.1f, dur);
                _color = color;
                transform.localScale = Vector3.one * r0;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                var r = Mathf.Lerp(_r0, _r1, t);
                transform.localScale = Vector3.one * r;
                transform.Rotate(Vector3.up, -180f * Time.deltaTime, Space.Self);
                if (t >= 1f)
                    Destroy(gameObject);
            }
        }

        sealed class BlastDomeBehaviour : MonoBehaviour
        {
            float _r0;
            float _r1;
            float _dur;
            float _elapsed;

            public void Init(float r0, float r1, float dur)
            {
                _r0 = r0;
                _r1 = r1;
                _dur = Mathf.Max(0.15f, dur);
                transform.localScale = Vector3.one * r0;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                // Rapid explosive expansion then sharp collapse into smoke/fire
                float s;
                if (t < 0.65f)
                    s = Mathf.Lerp(_r0, _r1, 1f - Mathf.Pow(1f - (t / 0.65f), 2.2f));
                else
                    s = Mathf.Lerp(_r1, 0.1f, (t - 0.65f) / 0.35f);
                transform.localScale = new Vector3(s, s * 0.72f, s);
                transform.Rotate(Vector3.up, 240f * Time.deltaTime, Space.Self);
                if (t >= 1f)
                    Destroy(gameObject);
            }
        }

        sealed class CraterFadeBehaviour : MonoBehaviour
        {
            Material _scorchMat;
            Material _magmaMat;
            float _dur;
            float _elapsed;

            public void Init(GameObject scorch, GameObject magma, float dur)
            {
                _dur = Mathf.Max(0.5f, dur);
                var sr = scorch != null ? scorch.GetComponent<Renderer>() : null;
                var mr = magma != null ? magma.GetComponent<Renderer>() : null;
                if (sr != null) _scorchMat = sr.sharedMaterial;
                if (mr != null) _magmaMat = mr.sharedMaterial;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                if (t > 0.55f)
                {
                    var a = 1f - ((t - 0.55f) / 0.45f);
                    if (_scorchMat != null)
                        SetMaterialColor(_scorchMat, new Color(0.09f, 0.05f, 0.04f, 0.82f * a));
                    if (_magmaMat != null)
                        SetMaterialColor(_magmaMat, new Color(1.0f, 0.32f, 0.04f, 0.85f * a));
                }
                if (t >= 1f)
                    Destroy(gameObject);
            }
        }

        sealed class MeteorDebrisBehaviour : MonoBehaviour
        {
            Vector3 _vel;
            float _dur;
            float _elapsed;

            CombatEffectPool _pool;
            MeshRenderer _mesh;
            TrailRenderer _trail;

            public void Bind(CombatEffectPool pool, MeshRenderer mesh, TrailRenderer trail)
            {
                _pool = pool;
                _mesh = mesh;
                _trail = trail;
            }

            public void Init(Vector3 vel, float dur, Material material)
            {
                _elapsed = 0;
                _mesh.sharedMaterial = material;
                _trail.Clear();
                _trail.emitting = true;
                _vel = vel;
                _dur = Mathf.Max(0.3f, dur);
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                _vel.y -= 26.0f * Time.deltaTime;
                transform.position += _vel * Time.deltaTime;
                transform.Rotate(new Vector3(1.1f, 0.7f, 0.9f), 420f * Time.deltaTime, Space.Self);

                var t = Mathf.Clamp01(_elapsed / _dur);
                if (t > 0.65f)
                {
                    var s = Mathf.Lerp(1f, 0.05f, (t - 0.65f) / 0.35f);
                    transform.localScale *= Mathf.Clamp(s, 0.92f, 1f);
                }
                if (t >= 1f)
                {
                    _trail.emitting = false;
                    _trail.Clear();
                    _pool.Return(Kind.MeteorShard, gameObject);
                }
            }
        }

        sealed class MeteorDescentBehaviour : MonoBehaviour
        {
            GameObject _visual;
            Vector3 _start;
            Vector3 _end;
            float _delay;
            float _dur;
            float _elapsed;
            float _nextDropSpark;
            float _blastRadius;
            bool _isPrimary;
            bool _isLocal;
            bool _launched;
            GameObject _primaryExpl;
            GameObject _secondaryExpl;
            GameObject _smokeExpl;
            GameObject _firewall;
            Color _cCore;
            Color _cMid;
            Color _cOuter;
            Color _cSmoke;
            AudioClip _impactSfx;

            Transform _rock, _magma, _tail;
            TrailRenderer _smoke, _core;

            public void Bind(GameObject visual, Transform rock, Transform magma, Transform tail,
                TrailRenderer smoke, TrailRenderer core)
            {
                _visual = visual;
                _rock = rock;
                _magma = magma;
                _tail = tail;
                _smoke = smoke;
                _core = core;
            }

            public void Init(
                Vector3 start,
                Vector3 end,
                float delay,
                float dur,
                float blastRadius,
                bool isPrimary,
                bool isLocal,
                GameObject primaryExpl,
                GameObject secondaryExpl,
                GameObject smokeExpl,
                GameObject firewall,
                Color cCore,
                Color cMid,
                Color cOuter,
                Color cSmoke,
                AudioClip impactSfx)
            {
                _launched = false;
                _elapsed = _nextDropSpark = 0f;
                _rock.localRotation = Quaternion.identity;
                _magma.localRotation = Quaternion.Euler(42f, 68f, 25f);
                var dir = (start - end).normalized;
                _tail.localRotation = Quaternion.LookRotation(dir);
                _tail.localPosition = dir * ((isPrimary ? 5.4f : 2.4f) * .65f);
                _smoke.Clear();
                _core.Clear();
                _start = start;
                _end = end;
                _delay = Mathf.Max(0f, delay);
                _dur = Mathf.Max(0.20f, dur);
                _blastRadius = blastRadius;
                _isPrimary = isPrimary;
                _isLocal = isLocal;
                _primaryExpl = primaryExpl;
                _secondaryExpl = secondaryExpl;
                _smokeExpl = smokeExpl;
                _firewall = firewall;
                _cCore = cCore;
                _cMid = cMid;
                _cOuter = cOuter;
                _cSmoke = cSmoke;
                _impactSfx = impactSfx;

                if (_delay > 0.001f && _visual != null)
                    _visual.SetActive(false);
                else
                    _launched = true;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                if (!_launched)
                {
                    if (_elapsed < _delay)
                        return;
                    _launched = true;
                    _elapsed = 0f;
                    if (_visual != null)
                        _visual.SetActive(true);
                }

                var t = Mathf.Clamp01(_elapsed / _dur);
                // Smooth overhead drop visible throughout the whole fall (1.45 power -> clearly seen from sky to ground!)
                var accel = Mathf.Pow(t, 1.45f);
                var pos = Vector3.Lerp(_start, _end, accel);
                transform.position = pos;

                // Shed blazing embers & fiery sparks as the meteorite streaks downward through the sky
                if (_elapsed >= _nextDropSpark)
                {
                    _nextDropSpark = _elapsed + (_isPrimary ? 0.045f : 0.08f);
                    SpawnBurstParticles(pos, _cMid, _cOuter, _isPrimary ? 10 : 5, 6.5f, 0.35f, _isPrimary ? 0.32f : 0.18f);
                }

                if (t >= 1f)
                {
                    Detonate();
                    if (_isPrimary) Destroy(gameObject);
                    else
                    {
                        _primaryExpl = _secondaryExpl = _smokeExpl = _firewall = null;
                        _impactSfx = null;
                        GetComponentInParent<CombatEffectPool>().Return(Kind.Satellite, gameObject);
                    }
                }
            }

            void Detonate()
            {
                // 镜头贴近落点时沿用副本的短爆发，避免火墙、黑烟和半球同时覆盖整个画面。
                var camera = Camera.main;
                bool vault = InMoonVault;
                bool close = camera && (camera.transform.position-_end).sqrMagnitude < 18f*18f;
                if (_isPrimary)
                {
                    var explClip = _impactSfx != null ? _impactSfx : ProceduralCombatSfx.GetImpactClip(104);
                    PlayPitchedClip(explClip, _end, .64f, 0.94f, 1.04f);

                    // 狭小战场保留冲击轮廓与命中节奏，去掉长时间遮挡预警的黑烟、火墙和半球。
                    if (vault || close)
                    {
                        SpawnAlphaShockwaveRing(_end+Vector3.up*.15f,.65f,_blastRadius,.42f,_cCore);
                        SpawnSkyBeam(_end,.94f,.08f,6f,.25f,new Color(1,.71f,.26f,.42f));
                        SpawnBurstParticles(_end+Vector3.up*.5f,_cCore,_cMid,25,10,.5f,.18f);
                        SpawnTransientLight(_end+Vector3.up*2,_cMid,4,9,.32f);
                        if (_isLocal) CombatCameraFeedback.AddImpactFeedback(Vector3.down,
                            vault ? .44f : .78f, vault ? -1.6f : -2.8f, .045f);
                        return;
                    }

                    // Scorched volcanic crater + expanding fiery blast dome + 18 flying burning meteorite chunks!
                    SpawnVolcanicCrater(_end, _blastRadius);
                    SpawnBlastDome(_end, _blastRadius * 1.35f, 0.48f);
                    SpawnFlyingMeteorDebris(_end + Vector3.up * 0.5f, 18, 13.0f);

                    // Tamed Cartoon FX Fire + WW + Dark Volcanic Smoke + Firewall (rich fire without screen whiteout!)
                    if (_primaryExpl != null)
                        InstantiateTamedVfx(_primaryExpl, _end + Vector3.up * 0.5f, Quaternion.identity, 3.6f, 3.6f);
                    if (_secondaryExpl != null)
                        InstantiateTamedVfx(_secondaryExpl, _end + Vector3.up * 0.3f, Quaternion.identity, 3.2f, 3.4f);
                    if (_smokeExpl != null)
                        InstantiateTamedVfx(_smokeExpl, _end + Vector3.up * 0.6f, Quaternion.identity, 3.4f, 3.8f);
                    if (_firewall != null)
                        InstantiateTamedVfx(_firewall, _end + Vector3.up * 0.12f, Quaternion.identity, 2.8f, 3.4f);

                    // High-contrast alpha-blended crimson/orange/gold shockwaves & impact sky pillar
                    SpawnSkyBeam(_end, 2.6f, 0.3f, 16f, 0.38f, new Color(_cMid.r, _cMid.g, _cMid.b, 0.65f));
                    SpawnAlphaShockwaveRing(_end + Vector3.up * 0.16f, 1.2f, _blastRadius * 1.15f, 0.38f, _cCore);
                    SpawnAlphaShockwaveRing(_end + Vector3.up * 0.28f, 1.6f, _blastRadius * 1.50f, 0.55f, _cOuter);
                    SpawnAlphaShockwaveRing(_end + Vector3.up * 0.12f, 2.0f, _blastRadius * 1.75f, 0.72f, _cSmoke);

                    SpawnBurstParticles(_end + Vector3.up * 1.0f, _cCore, _cMid, 52, 18f, 0.75f, 0.36f);
                    SpawnBurstParticles(_end + Vector3.up * 1.4f, _cMid, _cOuter, 42, 12f, 0.95f, 0.40f);
                    SpawnTransientLight(_end + Vector3.up * 2.8f, _cMid, 10.0f, 22.0f, 0.60f);

                    if (_isLocal)
                        CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.78f, -2.8f, 0.045f);
                }
                else
                {
                    if (vault || close)
                    {
                        SpawnBurstParticles(_end+Vector3.up*.3f,_cCore,_cMid,10,6,.32f,.14f);
                        if (!vault && _isLocal) CombatCameraFeedback.AddTrauma(.24f);
                        return;
                    }
                    SpawnFlyingMeteorDebris(_end + Vector3.up * 0.2f, 5, 7.5f);
                    if (_primaryExpl != null)
                        InstantiateTamedVfx(_primaryExpl, _end + Vector3.up * 0.25f, Quaternion.identity, 1.75f, 2.5f);
                    SpawnAlphaShockwaveRing(_end + Vector3.up * 0.15f, 0.6f, _blastRadius * 1.25f, 0.40f, _cOuter);
                    SpawnBurstParticles(_end + Vector3.up * 0.6f, _cCore, _cOuter, 24, 11f, 0.55f, 0.26f);
                    SpawnTransientLight(_end + Vector3.up * 1.4f, _cMid, 6.0f, 12.0f, 0.30f);
                    if (_isLocal)
                        CombatCameraFeedback.AddTrauma(0.24f);
                }
            }
        }

        sealed class SkyBeamBehaviour : MonoBehaviour
        {
            float _r0;
            float _r1;
            float _halfH;
            float _dur;
            float _elapsed;
            Color _color;
            Material _mat;

            public void Init(float r0, float r1, float halfH, float dur, Color color)
            {
                _r0 = r0;
                _r1 = r1;
                _halfH = halfH;
                _dur = Mathf.Max(0.08f, dur);
                _color = color;
                var mr = GetComponent<Renderer>();
                if (mr != null)
                    _mat = mr.sharedMaterial;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                var r = Mathf.Lerp(_r0, _r1, t);
                transform.localScale = new Vector3(r, _halfH, r);
                if (_mat != null)
                {
                    var c = _color;
                    c.a = _color.a * (1f - t);
                    SetMaterialColor(_mat, c);
                }
                if (t >= 1f)
                    Destroy(gameObject);
            }
        }

        sealed class LightFadeBehaviour : MonoBehaviour
        {
            float _startIntensity;
            float _dur;
            float _elapsed;
            Light _light;

            public void Init(float intensity, float dur)
            {
                _elapsed = 0;
                _startIntensity = intensity;
                _dur = Mathf.Max(0.05f, dur);
                _light = GetComponent<Light>();
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                if (_light != null)
                    _light.intensity = Mathf.Lerp(_startIntensity, 0f, t);
                if (t >= 1f)
                    GetComponentInParent<CombatEffectPool>().Return(Kind.Light,gameObject);
            }
        }
    }
}
