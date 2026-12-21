using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.LoginCamp
{
    /// <summary>
    /// 四级纵深 3D《月光营地》环境构建与动态表现器（Round 2 精修版）：
    /// - Layer 1 前景：低矮摇曳草叶、苔石、柔和圆光萤火虫与飘落树叶
    /// - Layer 2 主体：程序化手绘苔藓/林道地表、天然岩石篝火堆（木柴+火芯+CFXR火焰/火星+柔烟）、木纹坐桩、补给木箱、旅人帐篷、吊灯柱与路牌
    /// - Layer 3 中景：马蹄形环抱松林（严格避让中心营地与镜头视线，中后方留出宏大月光山谷走廊）
    /// - Layer 4 远景：垂直渐变深蓝夜空穹顶、环形山纹理巨型明月与三层月晕、柔圆闪烁星空、缓动云带、剪影群山与带锥顶/暖窗的远处奇幻城堡
    /// </summary>
    public sealed partial class LoginCampEnvironment : MonoBehaviour
    {
        public Vector3 CampFireLocalPos { get; private set; } = new Vector3(0.10f, 0f, 1.65f);
        public Vector3 LanternLightLocalPos { get; private set; } = new Vector3(3.85f, 2.30f, -2.25f);
        public Vector3 ExitPathDirection { get; private set; } = new Vector3(-0.08f, 0f, -0.99f).normalized;

        readonly List<Transform> _cloudRibbons = new List<Transform>(6);
        readonly List<Material> _createdMaterials = new List<Material>(32);
        readonly List<Mesh> _createdMeshes = new List<Mesh>(10);
        readonly List<Texture2D> _createdTextures = new List<Texture2D>(8);
        readonly List<Renderer> _castleWindowRenderers = new List<Renderer>(12);
        Transform _moonGroup;
        Texture2D _panorama;
        Material _fireCoreMat;
        Material _lanternGlassMat;
        Shader _litShader;
        Shader _unlitShader;
        Shader _softShader;
        Texture2D _softGlowTex;
        Texture2D _woodTex;
        Texture2D _canvasTex;

        public void Build(LoginCampConfig cfg) => Build(cfg, Resources.Load<Texture2D>("LunaMoonrise"));

        internal void Build(LoginCampConfig cfg, Texture2D panorama)
        {
            _litShader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit")
                           ?? Shader.Find("Unlit/Color");

            _softShader = Resources.Load<Shader>("CampSoft");
            _softGlowTex = CreateRadialGlowTexture(64);
            _woodTex = CreateWoodGrainTexture(128);
            _canvasTex = CreateCanvasWeaveTexture(128);

            BuildGroundTerrain();
            BuildNightSkyAndMoon(panorama);
            if (!_panorama) BuildDistantMountainsAndCastle();
            BuildCampfireAndProps(cfg);
            BuildForestAndFoliage(cfg);
            BuildCampDetails();
            BuildAtmosphericParticles(cfg);
        }

        void OnDestroy()
        {
            for (var i = 0; i < _createdMaterials.Count; i++)
                if (_createdMaterials[i] != null) DestroyImmediate(_createdMaterials[i]);
            for (var i = 0; i < _createdMeshes.Count; i++)
                if (_createdMeshes[i] != null) DestroyImmediate(_createdMeshes[i]);
            for (var i = 0; i < _createdTextures.Count; i++)
                if (_createdTextures[i] != null) DestroyImmediate(_createdTextures[i]);
            _createdMaterials.Clear();
            _createdMeshes.Clear();
            _createdTextures.Clear();
        }

        /// <summary>
        /// 精确解析营地任意 (lx, lz) 处的地面局部高度，保证所有角色、篝火、岩石与树木 100% 贴地无悬空。
        /// </summary>
        public static float SampleLocalGroundY(float x, float z)
        {
            var r = Mathf.Sqrt(x * x + z * z);
            // 中心 6.2m 半径为平整微起伏的林间营地空地，外围自然隆起形成森林山坡与幽径
            var clearingFlat = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r - 5.2f) / 9.5f));
            var rolling = Mathf.Sin(x * 0.13f + 0.5f) * Mathf.Cos(z * 0.11f - 0.25f) * 0.95f
                        + Mathf.Sin((x + z) * 0.07f) * 0.45f;
            // 后方通往城堡山谷的林间小路保持平缓下凹
            var pathDist = Mathf.Abs(x - (-0.18f * (-z)));
            var pathCarve = z < -1.8f ? Mathf.Exp(-pathDist * pathDist * 0.16f) * -0.25f : 0f;
            // 两侧山坡缓抬，中后方谷口压低以显露城堡与明月
            var valleyOpen = 1f - (z < -6f ? Mathf.Exp(-(x * x) / 240f) * 0.78f : 0f);
            var edgeLift = Mathf.Clamp01((r - 14f) / 30f) * 2.4f * valleyOpen;
            return (rolling + edgeLift) * clearingFlat + pathCarve;
        }

        Material MakeLitMat(Color color, float smoothness = 0.22f, Color? emission = null, Texture2D mainTex = null, Vector2? tiling = null)
        {
            var mat = new Material(_litShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
                if (tiling.HasValue)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling.Value);
                    if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", tiling.Value);
                }
            }
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", emission.Value);
            }
            mat.enableInstancing = true;
            _createdMaterials.Add(mat);
            return mat;
        }

        Material MakeUnlitMat(Color color, bool transparent = false, Texture2D mainTex = null, bool additive = false)
        {
            if (transparent) return MakeSoftMaterial(color, mainTex, additive, additive ? 3050 : 3000);
            var mat = new Material(_unlitShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
            }
            mat.enableInstancing = true;
            _createdMaterials.Add(mat);
            return mat;
        }

        void BuildGroundTerrain()
        {
            const int segs = 72;
            const float size = 104f;
            var mesh = new Mesh { name = "MoonlitCampGround" };
            var verts = new Vector3[(segs + 1) * (segs + 1)];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segs * segs * 6];

            var vi = 0;
            for (var iz = 0; iz <= segs; iz++)
            {
                var tz = iz / (float)segs;
                var z = (tz - 0.5f) * size;
                for (var ix = 0; ix <= segs; ix++)
                {
                    var tx = ix / (float)segs;
                    var x = (tx - 0.5f) * size;
                    var y = SampleLocalGroundY(x, z);
                    verts[vi] = new Vector3(x, y, z);
                    // 1:1 UV 映射整张手绘营地地表贴图（含苔藓、林道与篝火烤土柔和过渡）
                    uvs[vi] = new Vector2(tx, tz);
                    vi++;
                }
            }

            var ti = 0;
            for (var iz = 0; iz < segs; iz++)
            {
                for (var ix = 0; ix < segs; ix++)
                {
                    var a = iz * (segs + 1) + ix;
                    var b = a + segs + 1;
                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = a + 1;
                    tris[ti++] = a + 1; tris[ti++] = b; tris[ti++] = b + 1;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _createdMeshes.Add(mesh);

            var groundTex = CreateCampGroundTexture(768, size);
            var go = new GameObject("Ground");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MakeLitMat(new Color(.73f, .81f, .94f), smoothness: .04f, mainTex: groundTex);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        // 营地专用星纹，共用环境材质与纹理的释放流程，不改战斗锁定圈。
        public GameObject CreateHeroSeal(Transform parent)
        {
            const int size = 384;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "CampStarSeal" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; ++y)
            for (int x = 0; x < size; ++x)
            {
                float u = (x + .5f) * 2 / size - 1;
                float v = (y + .5f) * 2 / size - 1;
                float radius = Mathf.Sqrt(u * u + v * v);
                float angle = Mathf.Atan2(u, v);
                float rim = Mathf.Clamp01(1 - Mathf.Abs(radius - .84f) * 72);
                float inner = Mathf.Clamp01(1 - Mathf.Abs(radius - .72f) * 95);
                float facet = Mathf.Abs(Mathf.Sin(6 * angle)) * .17f + Mathf.Abs(radius - .78f);
                float star = Mathf.Clamp01(1 - facet * 9);
                float halo = .21f * Mathf.Clamp01(1 - Mathf.Abs(radius - .78f) * 4.8f);
                pixels[y * size + x] = new Color(1, .83f, .45f,
                    Mathf.Clamp01(halo + rim + inner * .8f + star));
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            _createdTextures.Add(tex);
            var root = new GameObject("StarSeal");
            root.transform.SetParent(parent, false);
            CreatePrimitive("Filigree", PrimitiveType.Quad, root.transform, Vector3.zero,
                Quaternion.Euler(90, 0, 0), new Vector3(2.2f, 2.2f, 1),
                MakeUnlitMat(Color.white, true, tex, true), false);

            var motes = root.AddComponent<ParticleSystem>();
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = motes.main;
            main.useUnscaledTime = true;
            main.maxParticles = 20;
            main.startLifetime = 1.2f;
            main.startSize = new ParticleSystem.MinMaxCurve(.035f, .085f);
            var emission = motes.emission;
            emission.rateOverTime = 10;
            var shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(-90, 0, 0);
            shape.radius = .87f;
            shape.radiusThickness = .12f;
            main.startSpeed = 0;
            var velocity = motes.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = .64f;
            var fade = motes.sizeOverLifetime;
            fade.enabled = true;
            fade.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
            motes.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                MakeParticleSoftMat(new Color(1, .81f, .39f, .87f));
            motes.Play();
            return root;
        }

        void BuildNightSkyAndMoon(Texture2D panorama)
        {
            var skyRoot = new GameObject("SkyAndMoon").transform;
            skyRoot.SetParent(transform, false);

            // 1. 垂直渐变深蓝奇幻夜空穹顶（顶空深靛蓝 -> 中空宝蓝 -> 地平月青微光，彻底告别纯色背景）
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "NightSkyDome";
            dome.transform.SetParent(skyRoot, false);
            dome.transform.localScale = Vector3.one * 240f;
            DestroyImmediate(dome.GetComponent<Collider>());
            var srcMesh = dome.GetComponent<MeshFilter>().sharedMesh;
            var invMesh = Instantiate(srcMesh);
            invMesh.name = "NightSkyDomeInverted";
            var tris = invMesh.triangles;
            for (var i = 0; i < tris.Length; i += 3)
            {
                var tmp = tris[i + 1];
                tris[i + 1] = tris[i + 2];
                tris[i + 2] = tmp;
            }
            invMesh.triangles = tris;
            invMesh.RecalculateNormals();
            _createdMeshes.Add(invMesh);
            dome.GetComponent<MeshFilter>().sharedMesh = invMesh;
            var skyMr = dome.GetComponent<MeshRenderer>();
            var skyTex = CreateNightSkyGradientTexture(128, 256);
            skyMr.sharedMaterial = MakeUnlitMat(Color.white, transparent: false, mainTex: skyTex);
            skyMr.shadowCastingMode = ShadowCastingMode.Off;
            skyMr.receiveShadows = false;

            // 远景固定在世界坐标，镜头推近时保留营火、树梢和城堡之间的视差。
            _panorama = panorama;
            if (_panorama)
            {
                CreatePrimitive("MoonriseValley", PrimitiveType.Quad, skyRoot,
                    new Vector3(1.6f, .2f, -35f), Quaternion.Euler(0, 180, 0),
                    new Vector3(125f, 52f, 1f), MakeUnlitMat(Color.white, false, _panorama), false);
                // 山脚处以柔边薄雾连接实景与远处林线，无需开启全屏后处理。
                var mist = MakeUnlitMat(new Color(.32f, .55f, .91f, .33f), true, _softGlowTex);
                for (int i = -2; i <= 2; i++)
                    CreatePrimitive("ValleyMist", PrimitiveType.Quad, skyRoot,
                        new Vector3(i * 10, .8f + .35f * Mathf.Cos(i * 3f), -14 + i % 2),
                        Quaternion.Euler(0, 180, 0), new Vector3(31, 5.4f, 1), mist, false);
                return;
            }

            // 2. 巨型手绘质感明月与柔和月晕（位于构图左上方夜空，所有大景镜头清晰可见）
            _moonGroup = new GameObject("MoonGroup").transform;
            _moonGroup.SetParent(skyRoot, false);
            _moonGroup.localPosition = new Vector3(-11.5f, 18.8f, -72f);

            var moonTex = CreateMoonSurfaceTexture(128);
            var moonMat = MakeUnlitMat(new Color(1.22f, 1.32f, 1.48f, 1f), transparent: false, mainTex: moonTex);
            CreatePrimitive("MoonDisc", PrimitiveType.Sphere, _moonGroup, Vector3.zero, Quaternion.Euler(0f, 35f, 12f),
                Vector3.one * 9.8f, moonMat, castShadow: false);

            // 使用正面广告牌圆光叠加柔和月晕（绝无生硬圆球切边）
            var haloInner = CreatePrimitive("MoonHaloInner", PrimitiveType.Quad, _moonGroup,
                new Vector3(0f, 0f, 1.2f), Quaternion.Euler(0f, 180f, 0f),
                Vector3.one * 22f, MakeUnlitMat(new Color(0.62f, 0.82f, 1.0f, 0.34f), transparent: true, mainTex: _softGlowTex, additive: true),
                castShadow: false);
            var haloOuter = CreatePrimitive("MoonHaloOuter", PrimitiveType.Quad, _moonGroup,
                new Vector3(0f, 0f, 1.4f), Quaternion.Euler(0f, 180f, 0f),
                Vector3.one * 42f, MakeUnlitMat(new Color(0.36f, 0.60f, 0.94f, 0.16f), transparent: true, mainTex: _softGlowTex, additive: true),
                castShadow: false);
            _ = haloInner;
            _ = haloOuter;

            // 3. 柔和月光云带（柔光透明纹理，层次飘逸）
            var cloudMat = MakeUnlitMat(new Color(0.54f, 0.72f, 0.94f, 0.22f), transparent: true, mainTex: _softGlowTex);
            Vector3[] cloudPositions =
            {
                new Vector3(-22f, 17.5f, -64f),
                new Vector3(-4f, 20.5f, -67f),
                new Vector3(16f, 16.5f, -65f),
                new Vector3(-12f, 12.8f, -58f),
                new Vector3(10f, 12.2f, -60f)
            };
            for (var i = 0; i < cloudPositions.Length; i++)
            {
                var c = CreatePrimitive("Cloud_" + i, PrimitiveType.Quad, skyRoot,
                    cloudPositions[i], Quaternion.Euler(0f, 180f, 0f),
                    new Vector3(26f + (i % 3) * 8f, 5.2f + (i % 2) * 2.0f, 1f),
                    cloudMat, castShadow: false);
                _cloudRibbons.Add(c.transform);
            }

            // 4. 柔和圆点闪烁星空
            var starGo = new GameObject("Starfield");
            starGo.transform.SetParent(skyRoot, false);
            starGo.transform.localPosition = new Vector3(0f, 24f, -76f);
            var ps = starGo.AddComponent<ParticleSystem>();
            // 活跃对象上的粒子系统会自动播放。先完全停止，再设置周期和预热参数。
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.duration = 20f;
            main.startLifetime = 18f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.90f, 1f, 0.85f), new Color(1f, 0.94f, 0.78f, 0.9f));
            main.maxParticles = 210;
            main.prewarm = true;
            var em = ps.emission;
            em.rateOverTime = 20f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(130f, 34f, 10f);
            var pr = starGo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = MakeParticleSoftMat(new Color(0.95f, 0.98f, 1f, 0.95f));
            ps.Play();
        }

        void BuildDistantMountainsAndCastle()
        {
            var vista = new GameObject("DistantVista").transform;
            vista.SetParent(transform, false);

            var farMtnMat = MakeLitMat(new Color(0.08f, 0.15f, 0.27f, 1f), 0.04f);
            var midMtnMat = MakeLitMat(new Color(0.06f, 0.13f, 0.22f, 1f), 0.05f);
            var coneMesh = CreateConeMesh(12, 1f, 1f);

            // 两层错落奇幻山峰剪影（左右拱卫谷口，让明月与城堡坐落于山脊视觉焦点）
            Vector4[] peaks =
            {
                // (x, z, radius, height)
                new Vector4(-44f, -52f, 24f, 22f),
                new Vector4(-24f, -62f, 26f, 25f),
                new Vector4(-6f,  -66f, 22f, 16f),
                new Vector4(12f,  -60f, 24f, 22f),
                new Vector4(34f,  -56f, 26f, 24f),
                new Vector4(52f,  -46f, 22f, 20f),
                // 中景略暗矮峰（加宽城堡托峰，保证城堡 100% 稳固座落山巅绝不悬空）
                new Vector4(-32f, -40f, 16f, 12f),
                new Vector4(3.2f, -53f, 20f, 10.6f),  // 城堡托峰
                new Vector4(26f,  -42f, 16f, 13f)
            };
            for (var i = 0; i < peaks.Length; i++)
            {
                var pk = peaks[i];
                var mGo = new GameObject("Mountain_" + i);
                mGo.transform.SetParent(vista, false);
                mGo.transform.localPosition = new Vector3(pk.x, -1.5f, pk.y);
                mGo.transform.localRotation = Quaternion.Euler(0f, i * 31f, 0f);
                mGo.transform.localScale = new Vector3(pk.z, pk.w, pk.z * 0.72f);
                mGo.AddComponent<MeshFilter>().sharedMesh = coneMesh;
                var mr = mGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = i < 6 ? farMtnMat : midMtnMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // 远处灯火通明的奇幻城堡（坐落于山谷中后方山巅，清晰呈现于开场、大景与登录画面）
            var castle = new GameObject("DistantCastle").transform;
            castle.SetParent(vista, false);
            castle.localPosition = new Vector3(3.2f, 6.2f, -52f);
            castle.localRotation = Quaternion.Euler(0f, -14f, 0f);

            var stoneMat = MakeLitMat(new Color(0.14f, 0.20f, 0.30f, 1f), 0.14f);
            var roofMat = MakeLitMat(new Color(0.12f, 0.26f, 0.42f, 1f), 0.28f);
            var winMat = MakeUnlitMat(new Color(1.85f, 1.28f, 0.50f, 1f));

            // 主堡、深扎山体的石质基座与城墙（彻底消除城堡底边悬空感）
            var foundationMat = MakeLitMat(new Color(0.08f, 0.13f, 0.22f, 1f), 0.06f);
            CreatePrimitive("CastleFoundation", PrimitiveType.Cylinder, castle, new Vector3(0f, -3.4f, 0.1f), Quaternion.identity, new Vector3(13.8f, 3.8f, 7.6f), foundationMat, false);
            CreatePrimitive("KeepMain", PrimitiveType.Cube, castle, new Vector3(0f, 2.8f, 0f), Quaternion.identity, new Vector3(5.6f, 5.6f, 4.4f), stoneMat, false);
            CreatePrimitive("WallLeft", PrimitiveType.Cube, castle, new Vector3(-4.6f, 1.7f, 0.4f), Quaternion.identity, new Vector3(4.2f, 3.4f, 1.6f), stoneMat, false);
            CreatePrimitive("WallRight", PrimitiveType.Cube, castle, new Vector3(4.4f, 1.6f, 0.5f), Quaternion.identity, new Vector3(3.8f, 3.2f, 1.6f), stoneMat, false);

            var castleGlow = CreatePrimitive("CastleWarmGlow", PrimitiveType.Quad, castle,
                new Vector3(0f, 4.5f, 2.8f), Quaternion.Euler(0f, 180f, 0f),
                new Vector3(18f, 12f, 1f),
                MakeUnlitMat(new Color(1.0f, 0.72f, 0.32f, 0.16f), transparent: true, mainTex: _softGlowTex, additive: true),
                castShadow: false);
            _ = castleGlow;

            // 高耸尖顶圆塔（真锥形尖顶）
            Vector3[] towerPos = { new Vector3(0f, 5.6f, 0f), new Vector3(-3.6f, 4.2f, 0.6f), new Vector3(3.4f, 4.6f, -0.4f), new Vector3(-6.4f, 3.0f, 0.8f), new Vector3(6.0f, 2.8f, 0.8f) };
            float[] towerH = { 5.8f, 4.4f, 4.8f, 3.6f, 3.4f };
            float[] towerR = { 1.50f, 1.18f, 1.24f, 0.96f, 0.92f };
            for (var i = 0; i < towerPos.Length; i++)
            {
                CreatePrimitive("Tower_" + i, PrimitiveType.Cylinder, castle, towerPos[i], Quaternion.identity,
                    new Vector3(towerR[i] * 2f, towerH[i] * 0.5f, towerR[i] * 2f), stoneMat, false);

                var spire = new GameObject("Spire_" + i);
                spire.transform.SetParent(castle, false);
                spire.transform.localPosition = towerPos[i] + Vector3.up * (towerH[i] * 0.5f - 0.1f);
                spire.transform.localScale = new Vector3(towerR[i] * 1.28f, towerR[i] * 2.4f, towerR[i] * 1.28f);
                spire.AddComponent<MeshFilter>().sharedMesh = coneMesh;
                var smr = spire.AddComponent<MeshRenderer>();
                smr.sharedMaterial = roofMat;
                smr.shadowCastingMode = ShadowCastingMode.Off;

                // 城堡塔窗暖灯
                var w = CreatePrimitive("CastleLight_" + i, PrimitiveType.Cube, castle,
                    towerPos[i] + new Vector3(0f, 0.45f, towerR[i] + 0.12f), Quaternion.identity,
                    new Vector3(0.50f, 0.82f, 0.12f), winMat, false);
                _castleWindowRenderers.Add(w.GetComponent<Renderer>());
            }
            // 主堡门厅暖窗
            for (var x = -1.7f; x <= 1.71f; x += 1.7f)
            {
                var w = CreatePrimitive("KeepWin_" + x, PrimitiveType.Cube, castle,
                    new Vector3(x, 3.2f, 2.26f), Quaternion.identity,
                    new Vector3(0.52f, 0.86f, 0.12f), winMat, false);
                _castleWindowRenderers.Add(w.GetComponent<Renderer>());
            }
        }

        void BuildCampfireAndProps(LoginCampConfig cfg)
        {
            var camp = new GameObject("CampProps").transform;
            camp.SetParent(transform, false);
            var fy = SampleLocalGroundY(CampFireLocalPos.x, CampFireLocalPos.z);
            CampFireLocalPos = new Vector3(CampFireLocalPos.x, fy, CampFireLocalPos.z);

            // 1. 天然岩石围成的篝火坑（9 块小巧 URP 岩石自然围合）
            var fireRoot = new GameObject("CampFire").transform;
            fireRoot.SetParent(camp, false);
            fireRoot.localPosition = CampFireLocalPos;

            for (var i = 0; i < 9; i++)
            {
                var ang = i * (Mathf.PI * 2f / 9f) + 0.25f;
                var dist = 0.72f + (i % 2) * 0.06f;
                var pos = new Vector3(Mathf.Cos(ang) * dist, -0.04f, Mathf.Sin(ang) * dist);
                var rockPrefab = (i % 2 == 0) ? cfg?.rockA : cfg?.rockB;
                if (rockPrefab != null)
                {
                    var r = InstantiateSafeProp(rockPrefab, fireRoot, pos,
                        Quaternion.Euler(0f, i * 47f, 0f), Vector3.one * (0.16f + (i % 3) * 0.03f), castShadow: false);
                    r.name = "FireRock_" + i;
                }
                else
                {
                    CreatePrimitive("FireRock_" + i, PrimitiveType.Sphere, fireRoot, pos + Vector3.up * 0.08f,
                        Quaternion.Euler(10f, i * 40f, 8f), new Vector3(0.32f, 0.20f, 0.28f),
                        MakeLitMat(new Color(0.26f, 0.25f, 0.24f), 0.12f), castShadow: false);
                }
            }

            // 2. 交错燃烧的木柴与炽热炭芯
            var barkMat = MakeLitMat(new Color(0.28f, 0.17f, 0.10f), 0.10f, mainTex: _woodTex, tiling: new Vector2(1f, 2f));
            for (var i = 0; i < 5; i++)
            {
                var ang = i * 72f;
                CreatePrimitive("FireLog_" + i, PrimitiveType.Cylinder, fireRoot,
                    new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad) * 0.15f, 0.12f, Mathf.Sin(ang * Mathf.Deg2Rad) * 0.15f),
                    Quaternion.Euler(68f, ang, 0f), new Vector3(0.12f, 0.38f, 0.12f), barkMat, castShadow: true);
            }
            _fireCoreMat = MakeLitMat(new Color(1f, 0.52f, 0.14f), 0.1f, new Color(2.4f, 0.95f, 0.22f));
            CreatePrimitive("EmberCore", PrimitiveType.Sphere, fireRoot, new Vector3(0f, 0.13f, 0f),
                Quaternion.identity, new Vector3(0.50f, 0.22f, 0.50f), _fireCoreMat, castShadow: false);

            // 3. 真实 Cartoon FX 火焰（关闭其自带巨型不透明灰烟子物体）+ 火星 + 柔和上升余烬轻烟
            if (cfg != null && cfg.cfxrFire != null)
            {
                var f = InstantiateSafeProp(cfg.cfxrFire, fireRoot, new Vector3(0f, 0.12f, 0f),
                    Quaternion.identity, Vector3.one * 0.54f, castShadow: false);
                DisableEmbeddedLights(f);
                DisableNamedChildren(f, "Smoke");
            }
            if (cfg != null && cfg.cfxrSparks != null)
            {
                var sp = InstantiateSafeProp(cfg.cfxrSparks, fireRoot, new Vector3(0f, 0.34f, 0f),
                    Quaternion.identity, Vector3.one * 0.38f, castShadow: false);
                DisableEmbeddedLights(sp);
            }
            BuildSoftCampfireEmbersAndSmoke(fireRoot);

            // 4. 营地故事道具（注意左手系镜头朝 -Z 时：+X 在画面左侧，-X 在画面右侧；将帐篷与灯笼置于画面左景避免被右面板遮挡）
            var woodMat = MakeLitMat(new Color(0.52f, 0.36f, 0.24f), 0.16f, mainTex: _woodTex, tiling: new Vector2(1.5f, 1.5f));
            var woodDarkMat = MakeLitMat(new Color(0.36f, 0.24f, 0.16f), 0.14f, mainTex: _woodTex, tiling: new Vector2(1f, 2f));
            var canvasMat = MakeLitMat(new Color(0.76f, 0.66f, 0.50f), 0.08f, mainTex: _canvasTex, tiling: new Vector2(2f, 2f));
            var ironMat = MakeLitMat(new Color(0.24f, 0.28f, 0.34f), 0.62f);

            // 坐木桩（篝火左前外缘）
            PlaceGrounded(CreatePrimitive("CampLogSeat", PrimitiveType.Cylinder, camp, Vector3.zero,
                Quaternion.Euler(0f, -24f, 90f), new Vector3(0.34f, 0.76f, 0.34f), woodDarkMat, true).transform,
                1.55f, 2.85f, 0.16f);

            // 补给木箱堆（画面左缘）
            PlaceGrounded(CreatePrimitive("SupplyCrate_A", PrimitiveType.Cube, camp, Vector3.zero,
                Quaternion.Euler(0f, -18f, 0f), new Vector3(0.80f, 0.66f, 0.80f), woodMat, true).transform,
                4.55f, 0.55f, 0.33f);
            PlaceGrounded(CreatePrimitive("SupplyCrate_B", PrimitiveType.Cube, camp, Vector3.zero,
                Quaternion.Euler(0f, 14f, 0f), new Vector3(0.56f, 0.50f, 0.56f), woodDarkMat, true).transform,
                5.15f, -0.15f, 0.25f);

            // 旅人 A 字形帆布帐篷（画面左中景，完全避开右侧 UI）
            var tent = new GameObject("AdventurerTent").transform;
            tent.SetParent(camp, false);
            var tentY = SampleLocalGroundY(5.8f, -3.2f);
            tent.localPosition = new Vector3(5.8f, tentY, -3.2f);
            tent.localRotation = Quaternion.Euler(0f, -38f, 0f);
            CreatePrimitive("TentSideL", PrimitiveType.Cube, tent, new Vector3(-0.76f, 1.02f, 0f),
                Quaternion.Euler(0f, 0f, -34f), new Vector3(0.10f, 2.58f, 2.85f), canvasMat, true);
            CreatePrimitive("TentSideR", PrimitiveType.Cube, tent, new Vector3(0.76f, 1.02f, 0f),
                Quaternion.Euler(0f, 0f, 34f), new Vector3(0.10f, 2.58f, 2.85f), canvasMat, true);
            CreatePrimitive("TentRidge", PrimitiveType.Cylinder, tent, new Vector3(0f, 2.08f, 0f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(0.10f, 1.60f, 0.10f), woodDarkMat, false);
            CreatePrimitive("TentBedroll", PrimitiveType.Cylinder, tent, new Vector3(-0.15f, 0.16f, 0.3f),
                Quaternion.Euler(0f, -20f, 90f), new Vector3(0.28f, 0.62f, 0.28f),
                MakeLitMat(new Color(0.22f, 0.42f, 0.34f), 0.1f, mainTex: _canvasTex), false);

            // 营地吊灯笼木柱（位于画面左中后侧，温暖映亮帐篷与女勇者/弓箭手）
            var lPos = new Vector3(3.85f, SampleLocalGroundY(3.85f, -2.25f), -2.25f);
            var lantern = new GameObject("CampLanternPost").transform;
            lantern.SetParent(camp, false);
            lantern.localPosition = lPos;
            CreatePrimitive("Post", PrimitiveType.Cylinder, lantern, new Vector3(0f, 1.32f, 0f),
                Quaternion.identity, new Vector3(0.13f, 1.32f, 0.13f), woodDarkMat, true);
            CreatePrimitive("Arm", PrimitiveType.Cube, lantern, new Vector3(-0.32f, 2.50f, 0f),
                Quaternion.Euler(0f, 0f, -10f), new Vector3(0.76f, 0.09f, 0.09f), woodDarkMat, false);
            _lanternGlassMat = MakeLitMat(new Color(1f, 0.84f, 0.46f), 0.3f, new Color(2.2f, 1.38f, 0.45f));
            CreatePrimitive("LanternBulb", PrimitiveType.Cube, lantern, new Vector3(-0.58f, 2.22f, 0f),
                Quaternion.identity, new Vector3(0.24f, 0.32f, 0.24f), _lanternGlassMat, false);
            CreatePrimitive("LanternCap", PrimitiveType.Cube, lantern, new Vector3(-0.58f, 2.42f, 0f),
                Quaternion.Euler(0f, 45f, 0f), new Vector3(0.30f, 0.08f, 0.30f), ironMat, false);
            LanternLightLocalPos = lPos + new Vector3(-0.58f, 2.18f, 0f);

            // 森林路牌（小路入口左侧，引导冒险者走向远方城堡）
            var sign = new GameObject("ForestSignpost").transform;
            sign.SetParent(camp, false);
            sign.localPosition = new Vector3(2.85f, SampleLocalGroundY(2.85f, -4.6f), -4.6f);
            sign.localRotation = Quaternion.Euler(0f, 22f, 0f);
            CreatePrimitive("SignPost", PrimitiveType.Cylinder, sign, new Vector3(0f, 1.08f, 0f),
                Quaternion.identity, new Vector3(0.12f, 1.08f, 0.12f), woodDarkMat, true);
            CreatePrimitive("BoardTop", PrimitiveType.Cube, sign, new Vector3(-0.22f, 1.88f, 0f),
                Quaternion.Euler(0f, 8f, -4f), new Vector3(1.12f, 0.24f, 0.08f), woodMat, false);
            CreatePrimitive("BoardLow", PrimitiveType.Cube, sign, new Vector3(0.18f, 1.50f, 0f),
                Quaternion.Euler(0f, -12f, 3f), new Vector3(0.90f, 0.22f, 0.08f), woodMat, false);
        }

        void BuildSoftCampfireEmbersAndSmoke(Transform fireRoot)
        {
            // 上升暖色火星
            var emberGo = new GameObject("RisingEmbers");
            emberGo.transform.SetParent(fireRoot, false);
            emberGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            var ep = emberGo.AddComponent<ParticleSystem>();
            var em = ep.main;
            em.loop = true;
            em.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
            em.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
            em.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            em.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.72f, 0.22f, 0.95f), new Color(1f, 0.42f, 0.12f, 0.90f));
            em.maxParticles = 45;
            em.prewarm = true;
            var eEm = ep.emission;
            eEm.rateOverTime = 14f;
            var eSh = ep.shape;
            eSh.shapeType = ParticleSystemShapeType.Cone;
            eSh.angle = 20f;
            eSh.radius = 0.28f;
            emberGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var eNoise = ep.noise;
            eNoise.enabled = true;
            eNoise.strength = 0.28f;
            eNoise.frequency = 0.8f;
            emberGo.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                MakeParticleSoftMat(new Color(1f, 0.72f, 0.28f, 1f));

            // 极轻薄的半透明缕烟（绝不遮挡角色与顶部 Logo）
            var smokeGo = new GameObject("SoftFireSmoke");
            smokeGo.transform.SetParent(fireRoot, false);
            smokeGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            smokeGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var sp = smokeGo.AddComponent<ParticleSystem>();
            var sm = sp.main;
            sm.loop = true;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            sm.startColor = new Color(0.68f, 0.74f, 0.84f, 0.07f);
            sm.maxParticles = 18;
            sm.prewarm = true;
            var sEm = sp.emission;
            sEm.rateOverTime = 5f;
            var sSh = sp.shape;
            sSh.shapeType = ParticleSystemShapeType.Cone;
            sSh.angle = 14f;
            sSh.radius = 0.18f;
            smokeGo.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                MakeParticleAlphaMat(new Color(0.75f, 0.80f, 0.88f, 0.10f));
        }

        void BuildForestAndFoliage(LoginCampConfig cfg)
        {
            var forest = new GameObject("ForestAndFoliage").transform;
            forest.SetParent(transform, false);

            GameObject[] trees = { cfg?.pineA, cfg?.pineB, cfg?.pineC, cfg?.conifer, cfg?.fantasyTree };
            // 严密编排的 V 字型林间山谷构图：
            // 中心半径 >= 8.5m 完全开阔；正前方 z < -4m 的 |x| < 8.5m 留出完整月光山谷走廊以显露巨月、山脉与远处城堡！
            // 注意字段约定：(x, z, scale, prefabIdx) -> x=p.x, z=p.y, scale=p.z, prefabIdx=p.w
            Vector4[] treeLayout =
            {
                // 左侧森林翼
                new Vector4(-9.2f,   1.8f, 0.72f, 0),
                new Vector4(-10.8f, -3.2f, 0.82f, 1),
                new Vector4(-9.6f,  -8.4f, 0.78f, 2),
                new Vector4(-14.2f, -6.5f, 0.92f, 0),
                new Vector4(-12.5f,-13.5f, 0.88f, 1),
                new Vector4(-16.5f,-11.5f, 0.98f, 2),
                new Vector4(-15.5f,  2.5f, 0.85f, 3),
                new Vector4(-9.8f, -18.5f, 0.85f, 0),
                new Vector4(-16.2f,-21.0f, 1.05f, 1),
                // 右侧森林翼（形成登录面板后方深邃暗林层次，绝不越界遮挡角色）
                new Vector4(9.2f,    2.2f, 0.74f, 1),
                new Vector4(10.4f,  -2.8f, 0.82f, 0),
                new Vector4(9.8f,   -8.2f, 0.78f, 2),
                new Vector4(14.0f,  -5.6f, 0.90f, 1),
                new Vector4(12.2f, -13.8f, 0.88f, 0),
                new Vector4(16.2f, -11.0f, 0.96f, 3),
                new Vector4(10.6f, -19.2f, 0.86f, 2),
                new Vector4(15.8f, -21.5f, 1.02f, 1),
                // 远谷两侧低矮框景松（|x| >= 9m，保持中心城堡与月亮走廊完全通透）
                new Vector4(-11.2f,-26.5f, 0.78f, 2),
                new Vector4(11.8f, -26.0f, 0.76f, 0),
                new Vector4(-18.5f,-27.0f, 0.95f, 1)
            };

            for (var i = 0; i < treeLayout.Length; i++)
            {
                var p = treeLayout[i];
                var prefab = PickValidPrefab(trees, (int)p.w);
                if (prefab == null)
                    continue;
                var tx = p.x;
                var tz = p.y;      // 修正：p.y 是 Z 坐标，p.z 是缩放！
                var tScale = p.z;
                var ty = SampleLocalGroundY(tx, tz) - 0.12f;
                var t = InstantiateSafeProp(prefab, forest, new Vector3(tx, ty, tz),
                    Quaternion.Euler(0f, (i * 67f) % 360f, 0f), Vector3.one * tScale, castShadow: i < 8);
                t.name = "CampTree_" + i;
            }

            // 营地外围小巧岩石点缀（使用 Rock_A_01 / Rock_B_01，严禁在中心放巨型悬崖石）
            GameObject[] smallRocks = { cfg?.rockA, cfg?.rockB };
            Vector4[] rockCoords =
            {
                // (x, z, scale, idx)
                new Vector4(-5.4f,  2.6f, 0.30f, 0),
                new Vector4(-6.2f, -0.6f, 0.34f, 1),
                new Vector4( 5.2f, -2.2f, 0.32f, 0),
                new Vector4( 5.8f,  2.0f, 0.28f, 1),
                new Vector4(-4.6f, -6.2f, 0.36f, 0),
                new Vector4( 4.4f, -7.0f, 0.34f, 1),
                new Vector4(-2.2f,  4.4f, 0.22f, 0)  // 左前景低石
            };
            for (var i = 0; i < rockCoords.Length; i++)
            {
                var rc = rockCoords[i];
                var prefab = PickValidPrefab(smallRocks, (int)rc.w);
                if (prefab == null)
                    continue;
                var y = SampleLocalGroundY(rc.x, rc.y) - 0.06f;
                var r = InstantiateSafeProp(prefab, forest, new Vector3(rc.x, y, rc.y),
                    Quaternion.Euler(0f, i * 53f, 0f), Vector3.one * rc.z, castShadow: false);
                r.name = "CampRock_" + i;
            }

            // 远侧苔藓崖石（仅作左右林缘远景框景，绝不进入中心空地）
            GameObject[] bluffRocks = { cfg?.rockOvergrownA, cfg?.rockOvergrownB };
            Vector4[] bluffCoords =
            {
                new Vector4(-14.5f, -12.0f, 0.32f, 0),
                new Vector4( 15.2f, -13.0f, 0.34f, 1)
            };
            for (var i = 0; i < bluffCoords.Length; i++)
            {
                var bc = bluffCoords[i];
                var prefab = PickValidPrefab(bluffRocks, (int)bc.w);
                if (prefab == null) continue;
                var y = SampleLocalGroundY(bc.x, bc.y) - 0.15f;
                var b = InstantiateSafeProp(prefab, forest, new Vector3(bc.x, y, bc.y),
                    Quaternion.Euler(0f, i * 110f + 25f, 0f), Vector3.one * bc.z, castShadow: false);
                b.name = "DistantBluff_" + i;
            }

            // 蕨类、灌木与草丛（自然黄金角散布，避开角色、篝火与前景通道）
            GameObject[] details = { cfg?.fernA, cfg?.fernB, cfg?.bushA, cfg?.bushB, cfg?.grassA, cfg?.grassB, cfg?.shrub };
            for (var i = 0; i < 42; i++)
            {
                var prefab = PickValidPrefab(details, i);
                if (prefab == null)
                    continue;
                var ang = i * 2.39996f;
                var dist = 4.2f + (i % 10) * 1.15f;
                var x = Mathf.Cos(ang) * dist;
                var z = Mathf.Sin(ang) * dist;
                // 避开前景中心相机走廊与角色站位附近
                if (z > 2.0f && Mathf.Abs(x) < 3.6f)
                    continue;
                if (z > -2.2f && z < 2.2f && x > -3.6f && x < 2.8f)
                    continue;
                var y = SampleLocalGroundY(x, z) - 0.04f;
                var sc = 0.72f + (i % 4) * 0.20f;
                var d = InstantiateSafeProp(prefab, forest, new Vector3(x, y, z),
                    Quaternion.Euler(0f, (i * 41f) % 360f, 0f), Vector3.one * sc, castShadow: false);
                d.name = "CampFoliage_" + i;
            }
        }

        void BuildAtmosphericParticles(LoginCampConfig cfg)
        {
            var fx = new GameObject("CampAtmosphereFX").transform;
            fx.SetParent(transform, false);

            // 1. 森林萤火虫（柔和圆点金绿微光，绝无方块锯齿，零点光源开销）
            var fireflyGo = new GameObject("Fireflies");
            fireflyGo.transform.SetParent(fx, false);
            fireflyGo.transform.localPosition = new Vector3(-0.6f, 1.5f, -1.6f);
            var ff = fireflyGo.AddComponent<ParticleSystem>();
            var fMain = ff.main;
            fMain.loop = true;
            fMain.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            fMain.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            fMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
            fMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.82f, 1.0f, 0.56f, 0.85f),
                new Color(1.0f, 0.86f, 0.44f, 0.85f));
            fMain.maxParticles = 36;
            fMain.prewarm = true;
            var fEm = ff.emission;
            fEm.rateOverTime = 6f;
            var fSh = ff.shape;
            fSh.shapeType = ParticleSystemShapeType.Box;
            fSh.scale = new Vector3(13f, 2.5f, 11f);
            var fNoise = ff.noise;
            fNoise.enabled = true;
            fNoise.strength = 0.32f;
            fNoise.frequency = 0.35f;
            fireflyGo.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                MakeParticleSoftMat(new Color(1f, 0.96f, 0.65f, 0.95f));

            // 2. 低空月光薄雾（柔光圆形粒子，沿森林山谷缓慢流动）
            var mistGo = new GameObject("ForestMist");
            mistGo.transform.SetParent(fx, false);
            mistGo.transform.localPosition = new Vector3(0f, 1.1f, -14.5f);
            var mist = mistGo.AddComponent<ParticleSystem>();
            var mMain = mist.main;
            mMain.loop = true;
            mMain.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            mMain.startSpeed = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
            mMain.startSize = new ParticleSystem.MinMaxCurve(6.5f, 11.5f);
            mMain.startColor = new Color(0.48f, 0.70f, 0.92f, 0.055f);
            mMain.maxParticles = 22;
            mMain.prewarm = true;
            var mEm = mist.emission;
            mEm.rateOverTime = 2.2f;
            var mSh = mist.shape;
            mSh.shapeType = ParticleSystemShapeType.Box;
            mSh.scale = new Vector3(28f, 2.0f, 14f);
            mistGo.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                MakeParticleAlphaMat(new Color(0.62f, 0.80f, 0.98f, 0.14f));
        }

        void Update()
        {
            var t = Time.unscaledTime;
            for (var i = 0; i < _cloudRibbons.Count; i++)
            {
                var c = _cloudRibbons[i];
                if (c == null) continue;
                var p = c.localPosition;
                p.x += (0.20f + (i % 3) * 0.08f) * Time.unscaledDeltaTime;
                if (p.x > 46f) p.x = -46f;
                c.localPosition = p;
            }

            var n = Mathf.PerlinNoise(t * 2.4f, 1.7f);
            if (_fireCoreMat != null && _fireCoreMat.HasProperty("_EmissionColor"))
            {
                var mult = Mathf.Lerp(1.8f, 2.7f, n);
                _fireCoreMat.SetColor("_EmissionColor", new Color(1f * mult, 0.40f * mult, 0.09f * mult));
            }
            if (_lanternGlassMat != null && _lanternGlassMat.HasProperty("_EmissionColor"))
            {
                var ln = Mathf.PerlinNoise(t * 1.4f, 9.2f);
                var mult = Mathf.Lerp(1.6f, 2.2f, ln);
                _lanternGlassMat.SetColor("_EmissionColor", new Color(1f * mult, 0.65f * mult, 0.22f * mult));
            }
        }

        // ==================== 程序化风格化贴图与网格生成 ====================

        Texture2D CreateRadialGlowTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - half) / half;
                    var dy = (y - half) / half;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a) * a; // 柔和中心亮斑 + 零硬边衰减
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Texture2D CreateNightSkyGradientTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var horizon = new Color(0.11f, 0.23f, 0.36f, 1f);
            var midSky = new Color(0.07f, 0.14f, 0.28f, 1f);
            var zenith = new Color(0.035f, 0.065f, 0.16f, 1f);
            var pixels = new Color[w * h];
            for (var y = 0; y < h; y++)
            {
                var v = y / (float)(h - 1);
                // Sphere UV: v=0.5 为地平线，v=1 为天顶
                var elev = Mathf.Clamp01((v - 0.44f) / 0.56f);
                var col = elev < 0.38f
                    ? Color.Lerp(horizon, midSky, Mathf.SmoothStep(0f, 1f, elev / 0.38f))
                    : Color.Lerp(midSky, zenith, Mathf.SmoothStep(0f, 1f, (elev - 0.38f) / 0.62f));
                for (var x = 0; x < w; x++)
                    pixels[y * w + x] = col;
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Texture2D CreateMoonSurfaceTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            var bright = new Color(0.95f, 0.97f, 1.0f, 1f);
            var maria = new Color(0.74f, 0.82f, 0.93f, 1f);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var v = y / (float)size;
                    var n = Mathf.PerlinNoise(u * 5.5f + 1.3f, v * 5.5f + 2.7f) * 0.65f
                          + Mathf.PerlinNoise(u * 12f + 4.1f, v * 12f + 0.9f) * 0.35f;
                    pixels[y * size + x] = Color.Lerp(maria, bright, Mathf.SmoothStep(0.32f, 0.72f, n));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Texture2D CreateCampGroundTexture(int size, float worldSize)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;

            var mossDark = new Color(0.08f, 0.16f, 0.14f, 1f);
            var mossMid = new Color(0.13f, 0.24f, 0.19f, 1f);
            var pathDirt = new Color(0.20f, 0.16f, 0.12f, 1f);
            var campDirt = new Color(0.22f, 0.16f, 0.11f, 1f);
            var scorch = new Color(0.08f, 0.06f, 0.05f, 1f);

            var pixels = new Color[size * size];
            for (var iy = 0; iy < size; iy++)
            {
                var tz = iy / (float)(size - 1);
                var wz = (tz - 0.5f) * worldSize;
                for (var ix = 0; ix < size; ix++)
                {
                    var tx = ix / (float)(size - 1);
                    var wx = (tx - 0.5f) * worldSize;

                    var n1 = Mathf.PerlinNoise(tx * 18f + 3.1f, tz * 18f + 7.4f);
                    var n2 = Mathf.PerlinNoise(tx * 48f + 11.2f, tz * 48f + 2.8f);
                    var n3 = Mathf.PerlinNoise(tx * 96f + 1.9f, tz * 96f + 5.6f);
                    var grain = n1 * 0.55f + n2 * 0.30f + n3 * 0.15f;

                    var col = Color.Lerp(mossDark, mossMid, Mathf.SmoothStep(0.28f, 0.76f, grain));

                    // 通往远方山谷的蜿蜒林间小路
                    var pathCenter = -0.18f * (-wz) + Mathf.Sin(wz * 0.16f) * 1.1f;
                    var pathDist = Mathf.Abs(wx - pathCenter);
                    if (wz < 2.5f)
                    {
                        var pMask = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.1f, 3.2f, pathDist + (n2 - 0.5f) * 0.9f));
                        col = Color.Lerp(col, pathDirt * (0.85f + grain * 0.32f), pMask * 0.72f);
                    }

                    // 营地中心篝火区泥土与柔边炭火圈（完全无缝贴合，杜绝硬边圆盘）
                    var dFire = Vector2.Distance(new Vector2(wx, wz), new Vector2(CampFireLocalPos.x, CampFireLocalPos.z));
                    var campMask = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.0f, 5.4f, dFire + (n1 - 0.5f) * 1.4f));
                    col = Color.Lerp(col, campDirt * (0.82f + grain * 0.36f), campMask * 0.78f);

                    var scorchMask = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 1.35f, dFire + (n2 - 0.5f) * 0.25f));
                    col = Color.Lerp(col, scorch, scorchMask * 0.85f);

                    pixels[iy * size + ix] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(true, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Texture2D CreateWoodGrainTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var v = y / (float)size;
                    var streak = Mathf.PerlinNoise(u * 4f + 1.2f, v * 28f + 3.4f);
                    var knot = Mathf.PerlinNoise(u * 10f + 5.7f, v * 10f + 2.1f);
                    var val = Mathf.Lerp(0.58f, 1.0f, streak * 0.72f + knot * 0.28f);
                    pixels[y * size + x] = new Color(val, val * 0.94f, val * 0.86f, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(true, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Texture2D CreateCanvasWeaveTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var v = y / (float)size;
                    var weave = ((x % 4 == 0) || (y % 4 == 0)) ? 0.91f : 1.0f;
                    var blotch = Mathf.PerlinNoise(u * 7f + 2f, v * 7f + 4f);
                    var val = weave * Mathf.Lerp(0.84f, 1.02f, blotch);
                    pixels[y * size + x] = new Color(val, val * 0.98f, val * 0.94f, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(true, false);
            _createdTextures.Add(tex);
            return tex;
        }

        Mesh CreateConeMesh(int segments, float radius, float height)
        {
            var mesh = new Mesh { name = "StylizedCone" };
            var verts = new Vector3[segments + 2];
            var tris = new int[segments * 3];
            verts[0] = new Vector3(0f, height, 0f); // 峰顶
            for (var i = 0; i <= segments; i++)
            {
                var ang = i * (Mathf.PI * 2f / segments);
                var jitter = 1f + Mathf.Sin(i * 2.7f) * 0.08f;
                verts[i + 1] = new Vector3(Mathf.Cos(ang) * radius * jitter, 0f, Mathf.Sin(ang) * radius * jitter);
            }
            for (var i = 0; i < segments; i++)
            {
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 2;
                tris[i * 3 + 2] = i + 1;
            }
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _createdMeshes.Add(mesh);
            return mesh;
        }

        static GameObject PickValidPrefab(GameObject[] list, int index)
        {
            if (list == null || list.Length == 0) return null;
            for (var k = 0; k < list.Length; k++)
            {
                var cand = list[(index + k) % list.Length];
                if (cand != null) return cand;
            }
            return null;
        }

        static void PlaceGrounded(Transform tr, float x, float z, float yOffset)
        {
            tr.localPosition = new Vector3(x, SampleLocalGroundY(x, z) + yOffset, z);
        }

        GameObject CreatePrimitive(string name, PrimitiveType type, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat, bool castShadow)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            return go;
        }

        static GameObject InstantiateSafeProp(GameObject prefab, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, bool castShadow)
        {
            var go = Instantiate(prefab, parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var cols = go.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < cols.Length; i++)
                if (cols[i] != null) cols[i].enabled = false;
            var rends = go.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < rends.Length; i++)
                if (rends[i] != null && !(rends[i] is ParticleSystemRenderer))
                    rends[i].shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        static void DisableEmbeddedLights(GameObject root)
        {
            if (root == null) return;
            var lights = root.GetComponentsInChildren<Light>(true);
            for (var i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].enabled = false;
        }

        static void DisableNamedChildren(GameObject root, string nameContains)
        {
            if (root == null) return;
            var trs = root.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < trs.Length; i++)
            {
                if (trs[i] != null && trs[i] != root.transform &&
                    trs[i].name.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    trs[i].gameObject.SetActive(false);
                }
            }
        }

        // 雾片和粒子共享同一个透明通道。明确使用纹理和顶点透明度，避免构建时裁掉透明变体。
        Material MakeSoftMaterial(Color tint, Texture2D texture, bool additive, int queue)
        {
            var mat = new Material(_softShader) { color = tint, mainTexture = texture, renderQueue = queue };
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            _createdMaterials.Add(mat);
            return mat;
        }

        Material MakeParticleSoftMat(Color tint) => MakeSoftMaterial(tint, _softGlowTex, true, 3100);
        Material MakeParticleAlphaMat(Color tint) => MakeSoftMaterial(tint, _softGlowTex, false, 3080);
    }
}
