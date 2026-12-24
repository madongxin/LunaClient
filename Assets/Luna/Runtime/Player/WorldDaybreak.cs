using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.Player
{
    // 只随大世界角色启停。切回营地前恢复原场景的光照、雾和天空。
    public sealed class WorldDaybreak : MonoBehaviour
    {
        Material originalSky, sky, petals;
        byte[] mainRoads;
        bool IsMainRoad(float x,float z)
        {
            int k=Mathf.RoundToInt((z+2000)*.5f)*2001+Mathf.RoundToInt((x+2000)*.5f);
            return mainRoads!=null && k>=0 && k/8<mainRoads.Length && (mainRoads[k>>3]&(1<<(k&7)))!=0;
        }
        Light sun;
        Camera view;
        CameraClearFlags previousClear;
        float previousFar;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        RenderPipelineAsset pipeline;
        System.Reflection.PropertyInfo shadowRange;
        float oldShadowDistance, activeShadowDistance;
        Coroutine releasing;
        object aoSettings;
        System.Reflection.FieldInfo aoDownsample;

        // URP 14 的 SSAO 参数没有公开访问器。仅在 Windows 低显存大世界切换一次，
        // 找不到匹配的设置时沿用管线原值，不动相机分辨率、HUD 或阴影精度。
        void LimitOcclusion()
        {
            if (!pipeline || System.Array.IndexOf(System.Environment.GetCommandLineArgs(),
                "-luna-full-ssao") >= 0) return;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var data = pipeline.GetType().GetProperty("scriptableRendererData", flags)?.GetValue(pipeline);
            var features = data?.GetType().GetProperty("rendererFeatures", flags)?.GetValue(data)
                as System.Collections.IEnumerable;
            if (features == null) return;
            foreach (var feature in features)
            {
                if (feature == null || feature.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var settings = feature.GetType().GetField("m_Settings", flags)?.GetValue(feature);
                var field = settings?.GetType().GetField("Downsample", flags);
                if (field == null || field.FieldType != typeof(bool) || field.IsInitOnly ||
                    (bool)field.GetValue(settings)) continue;
                field.SetValue(settings, true);
                aoSettings = settings;
                aoDownsample = field;
                break;
            }
        }
#endif
        float intensity, fogDensity;
        Color sunlight, fogColor, upper, middle, lower;
        AmbientMode ambient;
        FogMode fogMode;
        bool fog, applied;
        Mesh meadow;
        GameObject patch;
        Transform hero;
        Vector2Int cell;
        readonly List<Vector3> points = new List<Vector3>(8192);
        readonly List<Color32> colors = new List<Color32>(8192);
        readonly List<int> triangles = new List<int>(8192);

        // 低显存档只调整地表和远树的显示成本。离开大世界时还原每块地形的原值。
        readonly List<(Terrain tile, float distance, float density, float basemap,
            float billboard, float trees, float pixelError, ShadowCastingMode shadows)> grass =
            new List<(Terrain, float, float, float, float, float, float, ShadowCastingMode)>();

        void LimitGrass()
        {
            int memory = SystemInfo.graphicsMemorySize;
            if (memory <= 0 || memory > 4096) return;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // 与营地一样只在切换场景时查找可选 URP 属性，避免运行时程序集硬依赖 URP。
            pipeline = GraphicsSettings.currentRenderPipeline;
            shadowRange = pipeline ? pipeline.GetType().GetProperty("shadowDistance") : null;
            if (shadowRange != null && shadowRange.CanWrite && shadowRange.CanRead &&
                shadowRange.PropertyType == typeof(float))
            {
                oldShadowDistance = (float)shadowRange.GetValue(pipeline);
                activeShadowDistance = Mathf.Min(oldShadowDistance, 38f);
                shadowRange.SetValue(pipeline, activeShadowDistance);
            }
            else shadowRange = null;
            LimitOcclusion();
#endif
            foreach (var tile in Terrain.activeTerrains)
            {
                if (!tile || tile.gameObject.scene != gameObject.scene) continue;
                grass.Add((tile, tile.detailObjectDistance, tile.detailObjectDensity,
                    tile.basemapDistance, tile.treeBillboardDistance, tile.treeDistance, tile.heightmapPixelError, tile.shadowCastingMode));
                // 不影响碰撞高度和导航。仅放宽地形显示网格的细分误差。
                tile.heightmapPixelError = Mathf.Max(tile.heightmapPixelError, 36f);
                tile.basemapDistance = Mathf.Min(tile.basemapDistance, 32f);
                tile.treeBillboardDistance = Mathf.Min(tile.treeBillboardDistance, 76f);
                tile.treeDistance = Mathf.Min(tile.treeDistance, 550f);
                if (tile.shadowCastingMode == ShadowCastingMode.TwoSided)
                    tile.shadowCastingMode = ShadowCastingMode.On;
                tile.detailObjectDistance = Mathf.Min(tile.detailObjectDistance,24f);
                tile.detailObjectDensity = Mathf.Min(tile.detailObjectDensity,.18f);
            }
        }

        public void Enter(Transform player)
        {
            hero = player;
            if (applied || !hero || gameObject.scene.name != "TerrainDemoScene") return;
            originalSky = RenderSettings.skybox;
            mainRoads=Resources.Load<TextAsset>("HorizonRoads")?.bytes;
            fog = RenderSettings.fog;
            fogDensity = RenderSettings.fogDensity;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            ambient = RenderSettings.ambientMode;
            upper = RenderSettings.ambientSkyColor;
            middle = RenderSettings.ambientEquatorColor;
            lower = RenderSettings.ambientGroundColor;
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional && l.enabled && l.gameObject.scene == gameObject.scene &&
                    l.name == "MorningSun") { sun = l; break; }
            if (sun)
            {
                intensity = sun.intensity;
                sunlight = sun.color;
                sun.color = new Color(1f,.86f,.69f);
                sun.intensity = 2.35f;
            }
            var shader = Resources.Load<Shader>("LunaDaybreak");
            if (shader && shader.isSupported)
            {
                var morning = Object.FindAnyObjectByType<Luna.Valley.ValleyMorning>();
                sky = morning && morning.clouds && morning.clouds.shader.isSupported
                    ? new Material(morning.clouds) : new Material(shader);
                if (sun && sky.shader == shader) sky.SetVector("_SunDir", -sun.transform.forward);
                RenderSettings.skybox = sky;
                // 第三人称相机预制体使用纯色清屏，单独替换天空材质不会显示。
                view = Camera.main;
                if (view)
                {
                    previousClear = view.clearFlags;
                    previousFar = view.farClipPlane;
                    // 低显存设备保留远山层次。
                    if (SystemInfo.graphicsMemorySize > 0 && SystemInfo.graphicsMemorySize <= 4096)
                        view.farClipPlane = Mathf.Min(previousFar, 2600f);
                    view.clearFlags = CameraClearFlags.Skybox;
                }
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.60f,.71f,.97f);
            RenderSettings.ambientEquatorColor = new Color(.47f,.52f,.72f);
            RenderSettings.ambientGroundColor = new Color(.33f,.26f,.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(.62f,.72f,.92f);
            RenderSettings.fogDensity = .00114f;
            applied = true;
            LimitGrass();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (grass.Count > 0 && !System.Array.Exists(System.Environment.GetCommandLineArgs(),
                    arg => arg == "-luna-keep-terrain-cpu"))
                releasing = StartCoroutine(ReleaseStaticWeights());
#endif

            // 小片野花只贴合地表，不创建碰撞体、导航对象或网络实体。
            var flowerShader = Shader.Find("Luna/Valley/SummerWind") ?? Shader.Find("Sprites/Default");
            if (!flowerShader) return;
            petals = new Material(flowerShader);
            meadow = new Mesh { name = "Daybreak meadow" };
            meadow.indexFormat=IndexFormat.UInt32;
            meadow.MarkDynamic();
            patch = new GameObject("Meadow", typeof(MeshFilter), typeof(MeshRenderer));
            patch.transform.SetParent(transform,false);
            patch.GetComponent<MeshFilter>().sharedMesh = meadow;
            var renderer = patch.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = petals;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            cell = new Vector2Int(int.MinValue,int.MinValue);
        }

        void LateUpdate()
        {
            if (!applied || !hero || !patch) return;
            var pos = hero.position;
            var next = new Vector2Int(Mathf.FloorToInt(pos.x / 12), Mathf.FloorToInt(pos.z / 12));
            if (cell == next) return;
            cell = next;
            points.Clear(); colors.Clear(); triangles.Clear();
            var tiles = Terrain.activeTerrains;
            for (int z = cell.y - 2; z <= cell.y + 2; ++z)
            for (int x = cell.x - 2; x <= cell.x + 2; ++x)
            {
                var rng = new System.Random(unchecked(x * 73856093 ^ z * 19349663));
                int biome = Luna.Map.World1002LightingController.DetectZone(new Vector3(x*12+6,0,z*12+6));
                int density = biome switch { 4=>188, 5=>34, 6=>38, 7=>26, _=>158 };
                for (int j = 0; j < density; ++j)
                {
                    float wx = (x + (float)rng.NextDouble()) * 12;
                    float wz = (z + (float)rng.NextDouble()) * 12;
                    if (IsMainRoad(wx,wz)) continue;
                    if (Mathf.PerlinNoise(wx*.14f,wz*.14f) < .47f) continue;
                    foreach (var tile in tiles)
                    {
                        var origin = tile.GetPosition();
                        var data = tile.terrainData;
                        if (!data) continue;
                        float u=(wx-origin.x)/data.size.x, v=(wz-origin.z)/data.size.z;
                        if (u<0 || v<0 || u>=1 || v>=1 || data.GetSteepness(u,v)>29) continue;
                        var ground = new Vector3(wx,origin.y + data.GetInterpolatedHeight(u,v),wz);
                        float variation=(float)rng.NextDouble();
                        if (!ValleyLandscape.IsCleared(tile,u,v) && ground.y > -163f)
                        {
                            if (biome < 5 && j%16==0) Bloom(ground, variation, biome==1 ? 3 : biome==3 ? 0 : j/16%3);
                            else if (!(wx>24 && wx<280 && wz>140 && wz<332))
                                Tuft(ground,variation,biome);
                        }
                        break;
                    }
                }
            }
            meadow.Clear();
            meadow.SetVertices(points);
            meadow.SetColors(colors);
            meadow.SetTriangles(triangles,0);
        }

        void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 tint)
        {
            int i = points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            colors.Add(tint); colors.Add(tint); colors.Add(tint);
            triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2);
        }

        static readonly Color32[] Tips={
            new(121,167,38,255),new(143,190,62,255),new(61,168,88,255),new(210,125,35,255),
            new(44,128,69,255),new(204,141,58,255),new(166,202,227,255),new(96,62,133,255)
        };
        void Tuft(Vector3 p,float variation,int zone)
        {
            var tip=Tips[zone];
            float shade=.34f+variation*.24f;
            tip=new Color32((byte)(tip.r*shade),(byte)(tip.g*shade),(byte)(tip.b*shade),255);
            Color32 baseColor=new Color32((byte)(tip.r/4),(byte)(tip.g/3),(byte)(tip.b/3),0);
            float h=(.15f+.19f*variation)*(zone==4?1.42f:zone>=5?.73f:1f);
            for(int j=0;j<5;j++)
            {
                float a=1.256637f*j+variation*6.28f;
                var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var foot=p+d*.085f-Vector3.up*.07f;
                var width=Vector3.Cross(d,Vector3.up)*.052f;
                Tri(foot-width,foot+width,foot+d*.17f+Vector3.up*h*(1.22f-.07f*j),baseColor);
                colors[colors.Count-1]=tip;
            }
        }

        void Bloom(Vector3 p, float seed, int tone)
        {
            Color32 petal = tone == 3 ? new Color32(255,143,166,255) : tone == 0 ? new Color32(255,206,116,255) :
                tone == 1 ? new Color32(167,164,255,255) : new Color32(227,232,255,255);
            for (int j=0;j<3;j++)
            {
                var stem = p + Quaternion.Euler(0,120*j+seed*360,0)*Vector3.right*.15f;
                var crown = stem + Vector3.up*(.34f+seed*.24f-j*.05f);
                Tri(stem-Vector3.right*.025f-Vector3.up*.1f,stem+Vector3.right*.025f-Vector3.up*.1f,crown,
                    new Color32(85,120,83,255));
                for(int k=0;k<5;k++)
                {
                    var dir = Quaternion.Euler(0,72*k,0)*Vector3.forward;
                    var edge = crown+dir*.068f+Vector3.up*.04f;
                    var width = Vector3.Cross(dir,Vector3.up)*.034f;
                    Tri(crown,edge-width,edge+width,petal);
                }
            }
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // 正式地表按只读方式使用。只释放混合权重的 CPU 副本，保留原有 mip、地形高度和碰撞。
        // 不处理编辑器资产及运行时绘制的地形。每帧至多处理一张，离图即停止。
        System.Collections.IEnumerator ReleaseStaticWeights()
        {
            yield return null;
#if DEVELOPMENT_BUILD
            int released = 0;
            double peak = 0;
#endif
            foreach (var item in grass)
            {
                var tile = item.tile;
                if (!tile || !tile.terrainData || !tile.transform.parent ||
                    tile.transform.parent.name != "TerrainHigh") continue;
                var data = tile.terrainData;
                for (int i = 0; i < data.alphamapTextureCount; ++i)
                {
                    var texture = data.GetAlphamapTexture(i);
                    if (!texture || !texture.isReadable || texture.width != 2048 || texture.height != 2048 ||
                        !texture.name.StartsWith("SplatAlpha", System.StringComparison.Ordinal)) continue;
#if DEVELOPMENT_BUILD
                    long begin = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                    texture.Apply(false, true);
#if DEVELOPMENT_BUILD
                    if (!texture.isReadable) ++released;
                    peak = System.Math.Max(peak, 1000d * (System.Diagnostics.Stopwatch.GetTimestamp() - begin)
                        / System.Diagnostics.Stopwatch.Frequency);
#endif
                    yield return null;
                }
            }
#if DEVELOPMENT_BUILD
            Debug.Log($"[Daybreak] released={released} peakMs={peak:F3} shadows={activeShadowDistance}");
#endif
            releasing = null;
        }
#endif

        public void Leave()
        {
            if (!applied) return;
            applied = false;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (releasing != null) StopCoroutine(releasing);
            releasing = null;
            if (pipeline && shadowRange != null &&
                Mathf.Approximately((float)shadowRange.GetValue(pipeline), activeShadowDistance))
                shadowRange.SetValue(pipeline, oldShadowDistance);
            if (aoSettings != null && (bool)aoDownsample.GetValue(aoSettings))
                aoDownsample.SetValue(aoSettings, false);
            aoDownsample = null;
            aoSettings = null;
            shadowRange = null;
            pipeline = null;
#endif
            foreach (var item in grass)
            {
                if (!item.tile) continue;
                item.tile.detailObjectDistance = item.distance;
                item.tile.detailObjectDensity = item.density;
                item.tile.basemapDistance = item.basemap;
                item.tile.treeDistance = item.trees;
                item.tile.heightmapPixelError = item.pixelError;
                item.tile.treeBillboardDistance = item.billboard;
                item.tile.shadowCastingMode = item.shadows;
            }
            grass.Clear();
            if (sun) { sun.color = sunlight; sun.intensity = intensity; }
            if (view)
            {
                view.clearFlags = previousClear;
                view.farClipPlane = previousFar;
            }
            view = null;
            RenderSettings.skybox = originalSky;
            RenderSettings.ambientMode = ambient;
            RenderSettings.ambientSkyColor = upper;
            RenderSettings.ambientEquatorColor = middle;
            RenderSettings.ambientGroundColor = lower;
            RenderSettings.fog = fog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogColor = fogColor;
            if (patch) Destroy(patch);
            if (meadow) Destroy(meadow);
            if (petals) Destroy(petals);
            if (sky) Destroy(sky);
            hero = null;
        }

        void OnDisable() => Leave();
    }
}
