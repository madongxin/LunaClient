using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
            var terrains = Terrain.activeTerrains;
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

            var inst = parent != null
                ? Object.Instantiate(prefab, parent)
                : Object.Instantiate(prefab, pos, rot);
            if (parent != null)
            {
                inst.transform.position = pos;
                inst.transform.rotation = rot;
            }
            if (scale > 0.01f)
                inst.transform.localScale = Vector3.one * scale;

            // Disable embedded point lights inside stacked CFXR prefabs (we drive controlled lights ourselves)
            var lights = inst.GetComponentsInChildren<Light>(true);
            for (var i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].intensity = 0f;
                    lights[i].enabled = false;
                }
            }

            // Clamp HDR particle start colors so additive stacking never flashes the whole viewport white
            var systems = inst.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < systems.Length; i++)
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
            var go = new GameObject("CombatSfxOneShot");
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Random.Range(minPitch, maxPitch);
            src.spatialBlend = 0.55f;
            src.minDistance = 4f;
            src.maxDistance = 45f;
            src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.25f, Mathf.Abs(src.pitch)) + 0.15f);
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

            var primary = isQuickCombo
                ? new Color(0.55f, 0.92f, 1.0f, 0.95f)
                : new Color(1.0f, 0.72f, 0.18f, 0.95f);
            var secondary = isQuickCombo
                ? new Color(0.85f, 0.98f, 1.0f, 0.9f)
                : new Color(1.0f, 0.34f, 0.08f, 0.85f);

            var reach = isQuickCombo ? 2.8f : 3.7f;
            var dur = isQuickCombo ? 0.22f : 0.32f;
            var tilt = isQuickCombo ? (Time.frameCount % 2 == 0 ? 22f : -22f) : -10f;

            // Main outer fiery/energy crescent arc
            var arc1 = CreateMeshObject("CrescentOuter", GetCrescentMesh(),
                CreateGlowMaterial(primary, true), root.transform);
            arc1.transform.localRotation = Quaternion.Euler(0f, -68f, tilt);
            arc1.transform.localScale = Vector3.one * reach;
            var sweep1 = arc1.AddComponent<ArcSweepBehaviour>();
            sweep1.Init(-72f, 76f, tilt, reach * 0.75f, reach * 1.08f, dur, primary);

            // Inner white-hot core blade arc
            var arc2 = CreateMeshObject("CrescentCore", GetCrescentMesh(),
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
                isQuickCombo ? 18 : 34, isQuickCombo ? 5.5f : 8.5f, 0.35f, 0.16f);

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
            var deepBlue = new Color(0.06f, 0.32f, 0.90f, 0.96f);
            var iceCyan = new Color(0.24f, 0.86f, 1.0f, 0.96f);
            var iceWhite = new Color(0.84f, 0.98f, 1.0f, 1.0f);

            var dir = (end - start);
            var castRot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized) : Quaternion.identity;
            SpawnCastSigil(start, castRot, iceCyan, 1.6f, 0.30f);

            var root = new GameObject("Vfx_FrostNovaLance");
            root.transform.position = start;
            root.transform.rotation = castRot;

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

            var dist = Vector3.Distance(start, end);
            var dur = Mathf.Clamp(dist / Mathf.Max(8f, speed), 0.14f, 0.58f);
            var beh = root.AddComponent<ProjectileFlightBehaviour>();
            beh.Init(start, end, dur, burstRadius > 1.0f ? burstRadius : 6.0f, iceWhite, deepBlue,
                true, extraImpactPrefab);
        }

        /// <summary>
        /// Spawns a dramatic 6.0m-radius Glacial Spike Nova AOE: 12 solid 3D crystal ice spikes bursting
        /// up out of the terrain, frozen sapphire ground patch, double deep-blue shockwaves, and CFXR ice burst!
        /// </summary>
        static void SpawnGlacialNovaExplosion(Vector3 impactPos, float radius, GameObject extraImpactPrefab)
        {
            var r = radius > 1.5f ? radius : 6.0f;
            var ground = new Vector3(impactPos.x, SampleGroundHeight(impactPos, impactPos.y - 1.0f), impactPos.z);
            var deepBlue = new Color(0.05f, 0.32f, 0.92f, 0.92f);
            var iceCyan = new Color(0.24f, 0.88f, 1.0f, 0.95f);
            var iceWhite = new Color(0.86f, 0.98f, 1.0f, 1.0f);

            // 1) Frozen glacial ground circle so the entire 6m AOE radius is unmistakable on grass
            var floorRoot = new GameObject("Vfx_GlacialFrostFloor");
            floorRoot.transform.position = ground + Vector3.up * 0.10f;
            var disk = CreateMeshObject("FrostDisk", GetRingMesh(0.01f, 0.96f),
                CreateGlowMaterial(new Color(0.06f, 0.42f, 0.95f, 0.48f), false), floorRoot.transform);
            disk.transform.localScale = Vector3.one * r;
            var rim = CreateMeshObject("FrostRim", GetRingMesh(0.84f, 1.0f),
                CreateGlowMaterial(iceCyan, false), floorRoot.transform);
            rim.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            rim.transform.localScale = Vector3.one * r;
            var floorFade = floorRoot.AddComponent<FrostFloorFadeBehaviour>();
            floorFade.Init(disk, rim, 2.0f);

            // 2) 12 GIANT SOLID 3D JAGGED ICE SPIKES bursting straight out of the ground!
            var spikeMatOuter = CreateOpaqueEmissiveMaterial(new Color(0.05f, 0.35f, 0.92f), new Color(0.25f, 2.1f, 4.4f));
            var spikeMatInner = CreateOpaqueEmissiveMaterial(new Color(0.45f, 0.90f, 1.0f), new Color(0.8f, 3.2f, 5.2f));

            // Center giant crystal spire
            SpawnSingleIceSpike(ground, 1.45f, 5.4f, Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f)),
                spikeMatInner, 0.0f, 1.55f);

            // Inner ring (4 tall spikes) + Outer ring (8 outward-tilted glacier spikes)
            for (var i = 0; i < 12; i++)
            {
                var isInner = i < 4;
                var idx = isInner ? i : (i - 4);
                var count = isInner ? 4 : 8;
                var ang = (idx / (float)count) * Mathf.PI * 2f + (isInner ? 0.4f : 0.0f);
                var dist = isInner ? (r * 0.36f) : (r * 0.78f);
                var pos = ground + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                pos.y = SampleGroundHeight(pos, ground.y);

                var outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var tiltAxis = Vector3.Cross(Vector3.up, outDir);
                var tiltDeg = isInner ? Random.Range(14f, 24f) : Random.Range(24f, 38f);
                var rot = Quaternion.AngleAxis(tiltDeg, tiltAxis) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                var width = isInner ? Random.Range(0.95f, 1.25f) : Random.Range(0.75f, 1.1f);
                var height = isInner ? Random.Range(3.8f, 4.8f) : Random.Range(2.8f, 3.9f);
                var delay = isInner ? 0.02f : (0.04f + (idx % 3) * 0.03f);

                SpawnSingleIceSpike(pos, width, height, rot,
                    isInner ? spikeMatInner : spikeMatOuter, delay, 1.45f);
            }

            // 3) High-contrast deep-blue & cyan double expanding shockwaves + CFXR Ice Burst
            SpawnAlphaShockwaveRing(ground + Vector3.up * 0.16f, 0.8f, r * 1.18f, 0.38f, iceCyan);
            SpawnAlphaShockwaveRing(ground + Vector3.up * 0.28f, 1.2f, r * 1.45f, 0.54f, deepBlue);
            SpawnBurstParticles(ground + Vector3.up * 1.4f, iceWhite, iceCyan, 65, 15f, 0.68f, 0.34f);
            SpawnTransientLight(ground + Vector3.up * 2.2f, iceCyan, 12.0f, 20.0f, 0.50f);

            if (extraImpactPrefab != null)
            {
                InstantiateTamedVfx(extraImpactPrefab, ground + Vector3.up * 0.6f, Quaternion.identity, 3.2f, 2.6f);
            }

            PlayPitchedClip(ProceduralCombatSfx.GetImpactClip(102), ground + Vector3.up * 0.8f, 0.88f, 0.94f, 1.08f);
            CombatCameraFeedback.AddImpactFeedback(Vector3.down, 0.42f, -1.6f, 0.025f);
        }

        static void SpawnSingleIceSpike(Vector3 groundPos, float width, float height, Quaternion rot,
            Material mat, float delay, float lifeSec)
        {
            var pivot = new GameObject("Vfx_IceSpike");
            pivot.transform.position = groundPos;
            pivot.transform.rotation = rot;

            // Reuse faceted lance mesh rotated vertically (+Z -> +Y) so it forms a razor-sharp 3D crystal spire!
            var crystal = CreateMeshObject("SpikeCrystal", GetLanceMesh(), mat, pivot.transform);
            crystal.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            crystal.transform.localPosition = new Vector3(0f, height * 0.45f, 0f);
            crystal.transform.localScale = new Vector3(width, width, height);

            var beh = pivot.AddComponent<IceSpikeEruptionBehaviour>();
            beh.Init(delay, lifeSec);
        }

        /// <summary>
        /// Tempest Whirlwind (103): Sleek, camera-friendly waist-height 360° blade cyclone around the hero
        /// with ground storm rings showing the full AOE zone — clearly visible without ever blocking the camera!
        /// </summary>
        public static void SpawnWhirlwind(Transform followTarget, Vector3 fallbackOrigin, float radius,
            GameObject extraVfxPrefab, GameObject impactWavePrefab = null)
        {
            var r = radius > 1.0f ? radius : 6.5f;
            // Keep waist-level 3D blades sleek & compact (~3.0m) so they never sweep into the 7.2m camera lens!
            var bladeR = Mathf.Clamp(r * 0.46f, 2.4f, 3.2f);
            var dur = 0.92f;
            var deepBlue = new Color(0.06f, 0.38f, 0.96f, 0.78f);
            var electricCyan = new Color(0.22f, 0.90f, 1.0f, 0.82f);
            var iceWhite = new Color(0.88f, 0.98f, 1.0f, 0.95f);

            var root = new GameObject("Vfx_TempestWhirlwind");
            root.transform.position = fallbackOrigin;

            var follower = root.AddComponent<FollowPositionBehaviour>();
            follower.Init(followTarget, Vector3.zero, dur + 0.30f);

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

                var tierR = bladeR * (i == 0 ? 1.0f : 0.82f);
                var mat = i == 0 ? matSapphire : matCyan;

                for (var j = 0; j < 2; j++)
                {
                    var wall = CreateMeshObject($"BladeArc_{i}_{j}", GetVolumetricWaveMesh(), mat, ringPivot.transform);
                    wall.transform.localRotation = Quaternion.Euler(0f, j * 180f + i * 60f, 0f);
                    wall.transform.localScale = new Vector3(tierR, 0.46f, tierR);
                }
            }

            // 2) Crisp flat ground storm rings showing the wide AOE radius without blocking the viewport
            var groundRingOuter = CreateMeshObject("GroundStormOuter", GetRingMesh(0.86f, 1.0f),
                CreateGlowMaterial(deepBlue, false), root.transform);
            groundRingOuter.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            groundRingOuter.transform.localScale = Vector3.one * Mathf.Min(r * 0.82f, 5.2f);
            var gs1 = groundRingOuter.AddComponent<SpinBehaviour>();
            gs1.Axis = Vector3.up;
            gs1.SpeedDeg = 420f;

            var groundRingInner = CreateMeshObject("GroundStormInner", GetRingMesh(0.76f, 0.90f),
                CreateGlowMaterial(electricCyan, false), root.transform);
            groundRingInner.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            groundRingInner.transform.localScale = Vector3.one * bladeR;
            var gs2 = groundRingInner.AddComponent<SpinBehaviour>();
            gs2.Axis = Vector3.up;
            gs2.SpeedDeg = -540f;

            // 3) 3 sleek orbiting sword-energy blades at waist height with crisp thin ribbons
            var orbitPivot = new GameObject("CycloneOrbitBlades");
            orbitPivot.transform.SetParent(root.transform, false);
            orbitPivot.transform.localPosition = Vector3.up * 0.95f;
            var orbitSpin = orbitPivot.AddComponent<SpinBehaviour>();
            orbitSpin.Axis = Vector3.up;
            orbitSpin.SpeedDeg = 780f;
            var orbMat = CreateOpaqueEmissiveMaterial(new Color(0.25f, 0.88f, 1.0f), new Color(0.6f, 2.8f, 4.8f));
            for (var i = 0; i < 3; i++)
            {
                var ang = i * 120f * Mathf.Deg2Rad;
                var orb = CreateMeshObject($"CycloneOrb_{i}", GetLanceMesh(), orbMat, orbitPivot.transform);
                orb.transform.localPosition = new Vector3(Mathf.Cos(ang) * bladeR, (i % 2) * 0.25f, Mathf.Sin(ang) * bladeR);
                orb.transform.localRotation = Quaternion.Euler(0f, i * 120f + 90f, 0f);
                orb.transform.localScale = new Vector3(0.24f, 0.24f, 1.15f);

                var tr = orb.AddComponent<TrailRenderer>();
                tr.time = 0.20f;
                tr.startWidth = 0.42f;
                tr.endWidth = 0.05f;
                tr.material = CreateGlowMaterial(deepBlue, false);
                tr.startColor = electricCyan;
                tr.endColor = new Color(deepBlue.r, deepBlue.g, deepBlue.b, 0f);
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
            }

            // 4) Low-profile pulsing ground shockwaves + crisp sparks
            var pulseBeh = root.AddComponent<WhirlwindPulseBehaviour>();
            pulseBeh.Init(Mathf.Min(r * 0.85f, 5.4f), dur, deepBlue, electricCyan, iceWhite);

            SpawnVortexParticles(root.transform, bladeR * 0.9f, deepBlue, electricCyan, 42, dur);
            SpawnTransientLight(fallbackOrigin + Vector3.up * 1.4f, electricCyan, 6.0f, r * 2.0f, dur);

            if (extraVfxPrefab != null)
            {
                var extra = InstantiateTamedVfx(extraVfxPrefab, root.transform.position + new Vector3(0f, 0.95f, 0f),
                    Quaternion.identity, 1.9f, 1.9f, root.transform);
                if (extra != null)
                    extra.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            }
            if (impactWavePrefab != null)
            {
                InstantiateTamedVfx(impactWavePrefab, fallbackOrigin + Vector3.up * 0.16f, Quaternion.identity, 1.85f, 1.9f);
            }

            Object.Destroy(root, dur + 0.30f);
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
            var wallOuter = CreateMeshObject("WaveWallCrimson", GetVolumetricWaveMesh(),
                CreateOpaqueEmissiveMaterial(new Color(0.85f, 0.08f, 0.02f), new Color(3.6f, 0.45f, 0.05f)), root.transform);
            wallOuter.transform.localScale = new Vector3(3.4f, 2.3f, 2.5f);

            var wallInner = CreateMeshObject("WaveWallGoldEdge", GetVolumetricWaveMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.72f, 0.12f), new Color(4.8f, 2.2f, 0.25f)), root.transform);
            wallInner.transform.localPosition = new Vector3(0f, 0.12f, 0.28f);
            wallInner.transform.localScale = new Vector3(2.9f, 1.65f, 2.15f);

            // 2) Sweeping horizontal glowing energy wings
            var hWing = CreateMeshObject("WaveHorizWing", GetCrescentMesh(),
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
            trail.material = CreateGlowMaterial(fieryOrange, false);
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
            var deepCrimson = new Color(0.86f, 0.08f, 0.04f, 0.92f);
            var moltenOrange = new Color(1.0f, 0.42f, 0.06f, 0.96f);
            var brightGold = new Color(1.0f, 0.86f, 0.22f, 0.98f);
            var darkSmoke = new Color(0.14f, 0.09f, 0.08f, 0.86f);

            // 1) Hero cast invocation: runic aura + fiery crimson-gold rising ring at hero feet
            if (castAuraPrefab != null)
            {
                InstantiateTamedVfx(castAuraPrefab, casterGround + Vector3.up * 0.14f, Quaternion.identity, 2.0f, 1.8f);
            }
            SpawnAlphaShockwaveRing(casterGround + Vector3.up * 0.18f, 0.8f, 3.8f, 0.45f, moltenOrange);

            // 2) High-contrast Alpha-Blended Target Ground Circle + Shrinking Impact Countdown Ring (0.68s)
            var sigilRoot = new GameObject("Vfx_MeteorTargetZone");
            sigilRoot.transform.position = targetGround + Vector3.up * 0.14f;

            var outerRing = CreateMeshObject("TargetOuterRing", GetRingMesh(0.82f, 1.0f),
                CreateGlowMaterial(deepCrimson, false), sigilRoot.transform);
            outerRing.transform.localScale = Vector3.one * r;
            var spin1 = outerRing.AddComponent<SpinBehaviour>();
            spin1.Axis = Vector3.up;
            spin1.SpeedDeg = 70f;

            // Danger fill disk so ground target zone is unmistakably visible on bright grass
            var dangerDisk = CreateMeshObject("TargetDangerDisk", GetRingMesh(0.01f, 0.82f),
                CreateGlowMaterial(new Color(0.75f, 0.06f, 0.03f, 0.34f), false), sigilRoot.transform);
            dangerDisk.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            dangerDisk.transform.localScale = Vector3.one * r;

            // Shrinking bright-gold countdown ring: tightens from r -> 0.45m right as the giant boulder hits!
            var shrinkRing = CreateMeshObject("TargetCountdownRing", GetRingMesh(0.72f, 0.92f),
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
            var root = new GameObject(isPrimary ? "Vfx_PrimaryMeteorBoulder" : "Vfx_CompanionMeteorBoulder");
            root.transform.position = start;

            var visualHolder = new GameObject("MeteorVisual");
            visualHolder.transform.SetParent(root.transform, false);

            var boulderDiameter = isPrimary ? 5.4f : 2.4f;

            // Opaque jagged volcanic meteorite rock (dark obsidian basalt + blazing molten lava emission!)
            var rockObj = CreateMeshObject("MeteorRock", GetMeteorRockMesh(),
                CreateMeteorRockMaterial(false), visualHolder.transform);
            rockObj.transform.localScale = Vector3.one * boulderDiameter;
            var rockSpin = rockObj.AddComponent<SpinBehaviour>();
            rockSpin.Axis = new Vector3(0.7f, 1.0f, 0.45f).normalized;
            rockSpin.SpeedDeg = isPrimary ? 210f : 310f;

            // Slightly larger molten lava-crack ridges peeking around the dark volcanic crust
            var magmaObj = CreateMeshObject("MeteorMagmaCrust", GetMeteorRockMesh(),
                CreateMeteorRockMaterial(true), visualHolder.transform);
            magmaObj.transform.localRotation = Quaternion.Euler(42f, 68f, 25f);
            magmaObj.transform.localScale = Vector3.one * (boulderDiameter * 0.96f);
            var magmaSpin = magmaObj.AddComponent<SpinBehaviour>();
            magmaSpin.Axis = new Vector3(-0.5f, 0.8f, 0.6f).normalized;
            magmaSpin.SpeedDeg = -180f;

            // Solid 3D fiery comet tail streaming directly behind the falling boulder across the sky!
            var tailDir = (start - end).normalized;
            var cometTail = CreateMeshObject("MeteorCometTail", GetLanceMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.32f, 0.04f), new Color(4.2f, 1.2f, 0.12f)),
                visualHolder.transform);
            cometTail.transform.localRotation = Quaternion.LookRotation(tailDir);
            cometTail.transform.localPosition = tailDir * (boulderDiameter * 0.65f);
            cometTail.transform.localScale = new Vector3(
                boulderDiameter * 0.48f,
                boulderDiameter * 0.48f,
                isPrimary ? 10.5f : 5.2f);

            // Alpha-blended blazing crimson-orange fire envelope around the rock
            var fireShell = CreateMeshObject("MeteorFireEnvelope", GetMeteorRockMesh(),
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
            coreTrail.material = CreateGlowMaterial(coreColor, false);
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

            var beh = root.AddComponent<MeteorDescentBehaviour>();
            beh.Init(visualHolder, start, end, delaySec, fallDuration, blastRadius, isPrimary, isLocal,
                primaryExplosionPrefab, secondaryExplosionPrefab, smokeExplosionPrefab, firewallPrefab,
                coreColor, midColor, outerColor, smokeColor, impactSfx);
        }

        static void SpawnAlphaShockwaveRing(Vector3 pos, float startRadius, float endRadius,
            float duration, Color color)
        {
            var go = CreateMeshObject("Vfx_AlphaShockwaveRing", GetRingMesh(0.65f, 1.0f),
                CreateGlowMaterial(color, false), null);
            go.transform.position = pos;
            var beh = go.AddComponent<ShockwaveRingBehaviour>();
            beh.Init(startRadius, endRadius, duration, color, false);
        }

        static void SpawnVolcanicCrater(Vector3 groundPos, float radius)
        {
            var crater = new GameObject("Vfx_VolcanicCrater");
            crater.transform.position = groundPos + Vector3.up * 0.08f;

            // Dark charred scorch rim
            var scorch = CreateMeshObject("CraterScorch", GetRingMesh(0.01f, 1.0f),
                CreateGlowMaterial(new Color(0.09f, 0.05f, 0.04f, 0.82f), false), crater.transform);
            scorch.transform.localScale = Vector3.one * (radius * 0.92f);

            // Glowing molten lava core cracks in the center
            var magma = CreateMeshObject("CraterMagma", GetRingMesh(0.01f, 0.55f),
                CreateGlowMaterial(new Color(1.0f, 0.32f, 0.04f, 0.85f), false), crater.transform);
            magma.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            magma.transform.localScale = Vector3.one * (radius * 0.65f);

            var fade = crater.AddComponent<CraterFadeBehaviour>();
            fade.Init(scorch, magma, 3.2f);
        }

        static void SpawnBlastDome(Vector3 groundPos, float maxRadius, float duration)
        {
            var dome = CreateMeshObject("Vfx_FieryBlastDome", GetMeteorRockMesh(),
                CreateOpaqueEmissiveMaterial(new Color(1.0f, 0.36f, 0.04f), new Color(4.6f, 1.35f, 0.12f)), null);
            dome.transform.position = groundPos + Vector3.up * 0.6f;
            var beh = dome.AddComponent<BlastDomeBehaviour>();
            beh.Init(1.6f, maxRadius, duration);
        }

        static void SpawnFlyingMeteorDebris(Vector3 origin, int count, float power)
        {
            var rockMesh = GetMeteorRockMesh();
            var rockMat = CreateMeteorRockMaterial(false);
            var moltenMat = CreateMeteorRockMaterial(true);

            for (var i = 0; i < count; i++)
            {
                var angle = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                var horiz = Random.Range(power * 0.45f, power * 1.05f);
                var up = Random.Range(power * 0.65f, power * 1.25f);
                var vel = new Vector3(Mathf.Cos(angle) * horiz, up, Mathf.Sin(angle) * horiz);

                var chunk = CreateMeshObject($"MeteorShard_{i}", rockMesh,
                    (i % 3 == 0) ? moltenMat : rockMat, null);
                chunk.transform.position = origin + new Vector3(Mathf.Cos(angle), 0.35f, Mathf.Sin(angle));
                chunk.transform.localScale = Vector3.one * Random.Range(0.45f, 1.15f);

                var tr = chunk.AddComponent<TrailRenderer>();
                tr.time = 0.25f;
                tr.startWidth = 0.45f;
                tr.endWidth = 0.05f;
                tr.material = CreateGlowMaterial(new Color(1.0f, 0.35f, 0.05f, 0.85f), false);
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;

                var beh = chunk.AddComponent<MeteorDebrisBehaviour>();
                beh.Init(vel, Random.Range(0.75f, 1.35f));
            }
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

            // 2) Tamed Cartoon FX Remaster Electric prefabs (no stacked blinding lights)
            if (electricHitPrefab != null)
                InstantiateTamedVfx(electricHitPrefab, centerGround + Vector3.up * 1.15f, Quaternion.identity, 2.8f, 2.4f);
            if (electrifiedPrefab != null)
                InstantiateTamedVfx(electrifiedPrefab, centerGround + Vector3.up * 0.9f, Quaternion.identity, 2.2f, 2.2f);
            if (sparksRainPrefab != null)
                InstantiateTamedVfx(sparksRainPrefab, centerGround + Vector3.up * 2.2f, Quaternion.identity, 2.0f, 2.5f);

            // 3) 8 radiating jagged 3D lightning bolts splitting outward across the 8.5m AOE zone
            const int boltCount = 8;
            for (var i = 0; i < boltCount; i++)
            {
                var ang = (i / (float)boltCount) * Mathf.PI * 2f + Random.Range(-0.14f, 0.14f);
                var endPos = centerGround + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                endPos.y = SampleGroundHeight(endPos, centerGround.y) + 0.35f;
                SpawnJaggedLightningBolt(centerGround + Vector3.up * 1.1f, endPos, electricCyan, arcWhite, 0.42f);

                if (i % 2 == 0 && electricHitPrefab != null)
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
            var riftOuter = CreateMeshObject("RiftOuter", GetRingMesh(0.78f, 1.0f),
                CreateGlowMaterial(darkViolet, false), riftRoot.transform);
            riftOuter.transform.localScale = Vector3.one * r;
            var spin1 = riftOuter.AddComponent<SpinBehaviour>();
            spin1.Axis = Vector3.up;
            spin1.SpeedDeg = -85f;

            var riftFill = CreateMeshObject("RiftFill", GetRingMesh(0.01f, 0.78f),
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

                var sRing = CreateMeshObject("ShieldRing", GetRingMesh(0.84f, 1.0f),
                    CreateGlowMaterial(new Color(1.0f, 0.82f, 0.18f, 0.82f), false), shieldRoot.transform);
                sRing.transform.localScale = Vector3.one * (1.55f * heroScale);
                var sSpin = sRing.AddComponent<SpinBehaviour>();
                sSpin.Axis = Vector3.up;
                sSpin.SpeedDeg = 95f;

                var sRing2 = CreateMeshObject("ShieldRingMid", GetRingMesh(0.88f, 1.0f),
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

        static void SpawnJaggedLightningBolt(Vector3 start, Vector3 end, Color outerColor, Color coreColor, float duration)
        {
            var go = new GameObject("Vfx_LightningBolt");
            var lr = go.AddComponent<LineRenderer>();
            const int segs = 9;
            lr.positionCount = segs;
            lr.useWorldSpace = true;
            lr.startWidth = 0.34f;
            lr.endWidth = 0.14f;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.material = CreateGlowMaterial(outerColor, false);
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
            Object.Destroy(go, duration);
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

            var arc = CreateMeshObject("ClawArc", GetCrescentMesh(),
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
            SpawnShockwaveRing(hitPos, 0.22f, isCrit ? 2.3f : 1.35f, isCrit ? 0.26f : 0.19f, ringColor, true);
            if (isCrit)
            {
                SpawnShockwaveRing(hitPos, 0.15f, 1.45f, 0.18f, new Color(1f, 0.45f, 0.10f, 0.85f), true);
            }
            SpawnBurstParticles(hitPos, ringColor, isCrit ? new Color(1f, 0.96f, 0.72f, 0.9f) : Color.white,
                isCrit ? 36 : 20, isCrit ? 10.5f : 6.8f, isCrit ? 0.34f : 0.24f, isCrit ? 0.22f : 0.15f);
            SpawnTransientLight(hitPos, ringColor, isCrit ? 5.5f : 2.8f, isCrit ? 6.5f : 4.2f, 0.15f);

            if (extraHitPrefab != null)
            {
                InstantiateTamedVfx(extraHitPrefab, hitPos, Quaternion.identity, isCrit ? 1.55f : 1.15f, 1.6f);
            }
        }

        /// <summary>
        /// Glowing double-ring red boss telegraph circle with radial progress fill and rising embers.
        /// </summary>
        public static GameObject CreateTelegraphDisk(Vector3 center, float radius)
        {
            var root = new GameObject("CombatTelegraph");
            root.transform.position = center + Vector3.up * 0.08f;

            // Crisp outer danger perimeter ring
            var outerRing = CreateMeshObject("OuterRing", GetRingMesh(0.86f, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.16f, 0.08f, 0.95f), true), root.transform);
            outerRing.transform.localScale = Vector3.one * radius;

            // Subtle translucent warning floor
            var floor = CreateMeshObject("FloorTint", GetRingMesh(0.01f, 0.98f),
                CreateGlowMaterial(new Color(0.85f, 0.08f, 0.05f, 0.24f), false), root.transform);
            floor.transform.localScale = Vector3.one * radius;

            // Inner expanding fill ring (animated by CombatWorldPresenter from 0.15 -> 1.0)
            var fill = CreateMeshObject("FillDisk", GetRingMesh(0.01f, 1.0f),
                CreateGlowMaterial(new Color(1.0f, 0.32f, 0.08f, 0.42f), true), root.transform);
            fill.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            fill.transform.localScale = new Vector3(0.15f * radius, 1f, 0.15f * radius);

            // Rising warning embers
            SpawnVortexParticles(root.transform, radius * 0.85f,
                new Color(1f, 0.35f, 0.08f), new Color(1f, 0.78f, 0.2f), 28, 3.0f);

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

            var isBoss = templateId == 2001;
            var isElite = templateId == 1101 || templateId == 1102;
            var ringRadius = isBoss ? 2.4f : (isElite ? 2.05f : Mathf.Clamp(0.85f * scale * 0.55f, 0.9f, 1.7f));
            var ringColor = new Color(tint.r, tint.g, tint.b, isBoss ? 0.72f : (isElite ? 0.68f : 0.42f));

            var halo = CreateMeshObject("GroundHalo", GetRingMesh(0.76f, 1.0f),
                CreateGlowMaterial(ringColor, true), aura.transform);
            halo.transform.localScale = Vector3.one * ringRadius;
            var spin = halo.AddComponent<SpinBehaviour>();
            spin.Axis = Vector3.up;
            spin.SpeedDeg = isBoss ? 36f : (isElite ? 28f : 18f);

            if (isElite)
            {
                var innerHalo = CreateMeshObject("EliteInnerHalo", GetRingMesh(0.56f, 0.68f),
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
            var outer = CreateMeshObject("ReticleOuter", GetRingMesh(0.84f, 1.0f),
                CreateGlowMaterial(gold, true), root.transform);
            outer.transform.localScale = Vector3.one * radius;

            var inner = CreateMeshObject("ReticleInner", GetRingMesh(0.62f, 0.72f),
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
            var ring = CreateMeshObject("BuffRing", GetRingMesh(0.75f, 0.95f),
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
            var go = CreateMeshObject("CastSigil", GetRingMesh(0.72f, 1.0f),
                CreateGlowMaterial(color, true), null);
            go.transform.position = pos;
            go.transform.rotation = rot * Quaternion.Euler(90f, 0f, 0f);
            var beh = go.AddComponent<ShockwaveRingBehaviour>();
            beh.Init(radius * 0.25f, radius, dur, color, false);
        }

        public static void SpawnShockwaveRing(Vector3 pos, float startRadius, float endRadius,
            float duration, Color color, bool faceCamera = false)
        {
            var go = CreateMeshObject("Vfx_ShockwaveRing", GetRingMesh(0.68f, 1.0f),
                CreateGlowMaterial(color, true), null);
            go.transform.position = pos;
            if (faceCamera && Camera.main != null)
            {
                go.transform.rotation = Quaternion.LookRotation(Camera.main.transform.forward) *
                                        Quaternion.Euler(90f, 0f, 0f);
            }
            var beh = go.AddComponent<ShockwaveRingBehaviour>();
            beh.Init(startRadius, endRadius, duration, color, faceCamera);
        }

        static void SpawnBurstParticles(Vector3 pos, Color c1, Color c2, int count, float speed,
            float lifetime, float size)
        {
            var go = new GameObject("Vfx_Sparks");
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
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
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = GetSoftParticleMaterial();
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.08f;
                psr.lengthScale = 1.4f;
            }

            ps.Play();
            Object.Destroy(go, lifetime + 0.35f);
        }

        static void SpawnVortexParticles(Transform parent, float radius, Color c1, Color c2,
            int rate, float duration)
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

            ps.Play();
            Object.Destroy(go, duration + 0.6f);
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
            var go = new GameObject("Vfx_Light");
            go.transform.position = pos;
            var lt = go.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = color;
            lt.intensity = tamedIntensity;
            lt.range = Mathf.Min(range, 20f);
            var fade = go.AddComponent<LightFadeBehaviour>();
            fade.Init(tamedIntensity, dur);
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
            float _fromR;
            float _toR;
            float _dur;
            float _elapsed;
            Color _baseColor;
            Material _mat;
            bool _billboard;

            public void Init(float fromR, float toR, float duration, Color color, bool billboard)
            {
                _fromR = fromR;
                _toR = toR;
                _dur = Mathf.Max(0.06f, duration);
                _baseColor = color;
                _billboard = billboard;
                var mr = GetComponent<MeshRenderer>();
                if (mr != null)
                    _mat = mr.sharedMaterial;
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
                    Destroy(gameObject);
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

            public void Init(Vector3 start, Vector3 end, float dur, float burstRadius, Color c1, Color c2,
                bool isFrost, GameObject extraImpact)
            {
                _start = start;
                _end = end;
                _dur = Mathf.Max(0.06f, dur);
                _burstRadius = burstRadius;
                _c1 = c1;
                _c2 = c2;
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

            public void Init(float delay, float life)
            {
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
                    Destroy(gameObject);
            }
        }

        sealed class FrostFloorFadeBehaviour : MonoBehaviour
        {
            Material _diskMat;
            Material _rimMat;
            float _dur;
            float _elapsed;

            public void Init(GameObject disk, GameObject rim, float dur)
            {
                _dur = Mathf.Max(0.5f, dur);
                var dr = disk != null ? disk.GetComponent<Renderer>() : null;
                var rr = rim != null ? rim.GetComponent<Renderer>() : null;
                if (dr != null) _diskMat = dr.material;
                if (rr != null) _rimMat = rr.material;
            }

            void Update()
            {
                _elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(_elapsed / _dur);
                if (t > 0.55f)
                {
                    var a = 1f - ((t - 0.55f) / 0.45f);
                    if (_diskMat != null)
                        SetMaterialColor(_diskMat, new Color(0.06f, 0.42f, 0.95f, 0.48f * a));
                    if (_rimMat != null)
                        SetMaterialColor(_rimMat, new Color(0.24f, 0.88f, 1.0f, 0.95f * a));
                }
                if (t >= 1f)
                    Destroy(gameObject);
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
                if (sr != null) _scorchMat = sr.material;
                if (mr != null) _magmaMat = mr.material;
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

            public void Init(Vector3 vel, float dur)
            {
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
                    Destroy(gameObject);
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

            public void Init(
                GameObject visual,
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
                _visual = visual;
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
                    Destroy(gameObject);
                }
            }

            void Detonate()
            {
                if (_isPrimary)
                {
                    var explClip = _impactSfx != null ? _impactSfx : ProceduralCombatSfx.GetImpactClip(104);
                    PlayPitchedClip(explClip, _end, 0.96f, 0.94f, 1.04f);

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
                    _mat = mr.material;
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
                    Destroy(gameObject);
            }
        }
    }
}
