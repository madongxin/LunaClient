using System.Collections.Generic;
using Luna.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace Luna.Player
{
    // 月轮圣殿。地面只使用 1001 网格，装饰不参与角色碰撞或目标选择。
    [DefaultExecutionOrder(-300)]
    public sealed class MoonVault : MonoBehaviour
    {
        public const string SceneName = "MoonVault";
        public const float Floor = -.244f;
        static readonly Vector3 Center = new Vector3(0, Floor, -7.25f);
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> indices = new List<int>();
        readonly List<Mesh> meshes = new List<Mesh>();
        Material stone, sky, haze;
        static readonly Color Slate = new Color(.19f,.25f,.41f);
        static readonly Color Cap = new Color(.36f,.42f,.59f);
        static readonly Color Brass = new Color(.86f,.59f,.27f);
        static readonly Color Ice = new Color(.22f,.95f,1f,.25f);
        static readonly Color Fire = new Color(1,.65f,.19f,.25f);

        [System.Serializable]
        sealed class Grid
        {
            public int grid_width, grid_height;
            public float nav_sample_step;
            public float[] bounds_min;
            public List<int> walkable_rle;
        }

        void Awake()
        {
            stone = new Material(Resources.Load<Shader>("VaultStone"));
            sky = new Material(Resources.Load<Shader>("LunaDaybreak"));
            sky.SetVector("_SunDir", new Vector3(.93f,.21f,.21f));
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .014f;
            RenderSettings.fogColor = new Color(.29f,.39f,.64f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.66f,.75f,.99f);
            RenderSettings.ambientEquatorColor = new Color(.45f,.5f,.72f);
            RenderSettings.ambientGroundColor = new Color(.38f,.30f,.37f);
            var light = new GameObject("Amber key").AddComponent<Light>();
            light.transform.SetParent(transform,false);
            light.type = LightType.Directional;
            light.color = new Color(1,.81f,.63f);
            light.intensity = 2.35f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(32,-46,0);
            BuildFloor();
            BuildGallery();
            BuildLights();
            // 静态几何上传后不再保留构造缓冲。
            vertices.TrimExcess(); indices.TrimExcess(); colors.TrimExcess();
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
        {
            int n = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (int i=0;i<4;i++) colors.Add(tint);
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        void Finish(string label, bool ground)
        {
            var part = new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            part.transform.SetParent(transform,false);
            var mesh = new Mesh { name=label, indexFormat=IndexFormat.UInt32 };
            meshes.Add(mesh);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = stone;
            renderer.shadowCastingMode = ground ? ShadowCastingMode.Off : ShadowCastingMode.TwoSided;
            if (ground) part.AddComponent<MeshCollider>().sharedMesh = mesh;
            vertices.Clear(); colors.Clear(); indices.Clear();
        }

        void BuildFloor()
        {
            var grid = JsonUtility.FromJson<Grid>(Resources.Load<TextAsset>("VaultGrid").text);
            int w=grid.grid_width, h=grid.grid_height;
            var cells=MapStaticData.DecodeRle(grid.walkable_rle,w*h);
            float step=grid.nav_sample_step;
            // 同行相邻可行走格拼成连续条带，边缘加透明挡板避免走出地图。
            var edge = new GameObject("Boundary");
            edge.transform.SetParent(transform,false);
            for (int row=0;row<h;row++)
            {
                for (int x=0;x<w;)
                {
                    if (!cells[row*w+x]) { x++; continue; }
                    int start=x;
                    while (x<w && cells[row*w+x]) x++;
                    var p=new Vector3(grid.bounds_min[0]+start*step,Floor,grid.bounds_min[2]+row*step);
                    var right=Vector3.right*((x-start)*step);
                    var up=Vector3.forward*step;
                    Quad(p,p+up,p+up+right,p+right,new Color(1,1,1,0));
                    Wall(edge,p+up*.5f-Vector3.right*.05f,.1f,step);
                    Wall(edge,p+right+up*.5f+Vector3.right*.05f,.1f,step);
                    for(int side=-1;side<=1;side+=2)
                    {
                        int next=row+side;
                        for(int i=start;i<x;)
                        {
                            if(next>=0 && next<h && cells[next*w+i]) { i++; continue; }
                            int from=i++;
                            while(i<x && (next<0 || next>=h || !cells[next*w+i])) i++;
                            Wall(edge,p+Vector3.right*((from+i-2*start)*step*.5f)+
                                Vector3.forward*(side>0?step+.05f:-.05f),(i-from)*step,.1f);
                        }
                    }
                }
            }
            Finish("Star court",true);
        }

        static void Wall(GameObject go, Vector3 pos, float width, float depth)
        {
            var box=go.AddComponent<BoxCollider>();
            box.center=pos+Vector3.up*2;
            box.size=new Vector3(width,6,depth);
        }

        static Vector3 Ray(float degrees) => Quaternion.Euler(0,degrees,0)*Vector3.right;

        void Spire(Vector3 basePos,float height,float bottom,float top,Color color,int sides=8)
        {
            var tip=basePos+Vector3.up*height;
            for(int j=0;j<sides;j++)
            {
                var a=Ray(360f*j/sides);
                var b=Ray(360f*(j+1)/sides);
                Quad(basePos+a*bottom,basePos+b*bottom,tip+b*top,tip+a*top,color);
                if(top>0) Quad(tip,tip+a*top,tip+b*top,tip,color);
            }
        }

        void Column(Vector3 p,float h)
        {
            var y=Vector3.up;
            Spire(p,.21f,1.68f,1.58f,Slate);
            Spire(p+y*.21f,.09f,1.55f,1.55f,Brass);
            Spire(p+y*.30f,.27f,1.54f,1.26f,Cap);
            Spire(p+y*.57f,.82f,1.24f,1.24f,Slate);
            Spire(p+y*1.39f,.16f,1.35f,1.35f,Brass);
            Spire(p+y*1.55f,.26f,1.35f,1.04f,Cap);
            Spire(p+y*1.81f,h-1.81f,1f,.86f,Slate,12);
            for(int k=0;k<12;k++)
            {
                var outwards=Ray(k*30);
                var rib=p+outwards*.945f;
                Spire(rib+y*1.85f,h-2.35f,.121f,.082f,Cap,6);
                if(k%2!=0) continue;
                var stud=rib+outwards*.12f+y*2.2f;
                Spire(stud,.95f,.11f,0,Brass,4);
                Spire(stud+y*(h-4.5f),1.76f,0,.29f,Brass,4);
                Spire(stud+y*(h-3.55f),.34f,.145f,0,Ice,4);
            }
            Spire(p+y*1.83f,.09f,1.12f,1.12f,Ice);
            Spire(p+y*1.94f,.11f,1.16f,1.16f,Brass);
            Spire(p+y*(h-1.18f),.08f,1.06f,1.06f,Brass);
            Spire(p+y*(h-.9f),.5f,1,1.22f,Cap);
            Spire(p+y*(h-.55f),.22f,.96f,1.04f,Brass);
            Spire(p+y*(h-.33f),.78f,1.03f,1.43f,Cap);
            Spire(p+y*(h+.45f),.15f,1.46f,1.46f,Brass);
            Spire(p+y*(h+.6f),1.6f,1.25f,.55f,Slate);
            Spire(p+y*(h+2.2f),.6f,.06f,.44f,Ice,5);
            Spire(p+y*(h+2.8f),1.45f,.44f,0,Ice,5);
        }

        void Arc(Vector3 p,Vector3 axis,float radius,float width,Color color,float sweep)
        {
            var a=axis*radius;
            for(int k=1;k<=32;k++)
            {
                float t=k*sweep/32;
                var b=(axis*Mathf.Cos(t)+Vector3.up*Mathf.Sin(t))*radius;
                float ratio=1-width/radius;
                // 拱券按楔石分段，内外侧与背面封闭，斜视时也保留立体厚度。
                var normal=Vector3.Cross(axis,Vector3.up);
                if (Vector3.Dot(normal,Center-p)<0) normal=-normal;
                if (width>.6f)
                {
                    var front=p+normal*.48f;
                    var back=p-normal*.48f;
                    var key=Vector3.Lerp(a,b,.974f);
                    Quad(front+a,front+key,front+key*ratio,front+a*ratio,k%4==0?Slate:color);
                    Quad(back+a,back+key,back+key*ratio,back+a*ratio,color);
                    Quad(front+a,back+a,back+key,front+key,Cap);
                    Quad(front+a*ratio,back+a*ratio,back+key*ratio,front+key*ratio,Slate);
                }
                else
                {
                    var face=p+normal*.51f;
                    Quad(face+a,face+b,face+b*ratio,face+a*ratio,color);
                }
                a=b;
            }
        }

        void BuildGallery()
        {
            var y=Vector3.up;
            var rng=new System.Random(2102);
            for(int i=0;i<84;i++)
            {
                var p=Center+Ray(i*360f/84)*(72+rng.Next(25));
                float h=rng.Next(4,23);
                Spire(p-y*14,h+14,11,2,Slate,6);
                Spire(p+y*h,4,2.5f,0,Cap,6);
            }
            // 外环石栏和尖塔低于主拱，给每个视角提供远景参照。
            for (int i=0;i<72;i++)
            {
                var p=Center+Ray(i*5)*38;
                var next=Center+Ray(i*5+5)*38;
                Quad(p,next,next+y*1.82f,p+y*1.82f,Slate);
                Quad(p+y*1.82f,next+y*1.82f,next+y*1.98f,p+y*1.98f,Brass);
                Spire(p,2.3f,.57f,.39f,Cap);
                Spire(p+y*2.3f,.48f,.45f,.06f,Brass);
                if (i%4!=0) continue;
                var foot=Center+Ray(i*5)*48;
                Spire(foot,10,2.7f,1.84f,Slate);
                Spire(foot+y*10,.55f,2.34f,2.04f,Cap);
                Spire(foot+y*10.55f,.2f,2.04f,2.04f,Brass);
                Spire(foot+y*10.75f,6,2.04f,.02f,new Color(.12f,.28f,.49f));
                Spire(foot+y*16.75f,1.7f,.16f,0,Brass);
            }
            for(int i=0;i<20;i++)
            {
                var a=Center+Ray(i*18-9)*30;
                var b=Center+Ray(i*18+9)*30;
                float h=i%5==0 || (i+1)%5==0 ? 13 : 8;
                Column(a,h);
                if(i==10 || i%5==2) continue;
                if(i%5!=0)
                {
                    var center=(a+b)*.5f+y*8.7f;
                    var across=(a-b).normalized;
                    var blue=new Color(.11f,.48f,.73f);
                    // 双燕尾旗与中央金色星徽
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var side=across*sign;
                        Quad(center,center+side*1.55f,center+side*1.55f-y*6,center-y*5,blue);
                        var offset=(Center-center).normalized*.04f;
                        var edge=center+side*1.4f+offset;
                        Quad(edge,edge+side*.08f,edge+side*.08f-y*5.85f,edge-y*5.85f,Brass);
                        var star=center-y*2.6f+offset;
                        Quad(star+y*1.55f,star+side*.46f,star-y*1.55f,star,new Color(1,.85f,.43f,.25f));
                    }
                }
                var mid=(a+b)*.5f+y*(i%5==0?12:7);
                float radius=Vector3.Distance(a,b)*.5f;
                Arc(mid,(a-b).normalized,radius,.84f,Cap,Mathf.PI);
                Arc(mid,(a-b).normalized,radius-.69f,.12f,Brass,Mathf.PI);
                Arc(mid,(a-b).normalized,radius-.91f,.068f,Ice,Mathf.PI);
                Arc(mid,(a-b).normalized,radius+.12f,.105f,Brass,Mathf.PI);
                Spire(mid+y*(radius-.52f),1.25f,.42f,.02f,Fire,4);
            }
            // 主轴悬浮星盘与菱形晶核。
            var seal=Center+Vector3.right*29+y*10;
            Arc(seal,Vector3.forward,4.2f,.18f,Brass,Mathf.PI*2);
            Arc(seal,Vector3.forward,3.75f,.07f,Ice,Mathf.PI*2);
            Spire(seal-y*3,3,0,1.14f,Ice,5);
            Spire(seal,3,1.14f,0,Ice,5);
            for(int i=0;i<12;i++)
            {
                float t=i*Mathf.PI/6;
                var p=seal+(y*Mathf.Sin(t)+Vector3.forward*Mathf.Cos(t))*4.2f;
                Spire(p-y*.36f,.72f,.29f,0,Fire,4);
            }
            for(int i=0;i<12;i++)
            {
                var p=Center+Ray(i*30+15)*19;
                Spire(p,.23f,.94f,.83f,Cap);
                Spire(p+y*.23f,.11f,.82f,.82f,Brass);
                Spire(p+y*.34f,.76f,.73f,.4f,Slate);
                Spire(p+y*.95f,.15f,.57f,.57f,Brass);
                Spire(p+y*1.53f,.12f,.92f,.92f,Slate);
                for(int k=0;k<6;k++)
                    Spire(p+Ray(k*60)*.72f+y*1.57f,.64f,.15f,0,Brass,4);
                Spire(p+y*1.1f,.52f,.44f,.82f,Brass);
                for(int k=0;k<5;k++)
                    Spire(p+y*1.56f+Ray(k*72)*.27f,.75f+(float)rng.NextDouble(),.24f,0,Fire,5);
            }
            Finish("Crown of dawn",false);
        }

        // 以单个网格绘制灯晕、余烬和星尘，避免为每个火盆创建实时点光源。
        void BuildLights()
        {
            var uv=new List<Vector2>();
            void LightQuad(Vector3 pos,float size,Color tint)
            {
                var dx=Vector3.right*size;
                var dy=Vector3.up*size;
                Quad(pos-dx-dy,pos+dx-dy,pos+dx+dy,pos-dx+dy,tint);
                uv.Add(new Vector2(-size,-size)); uv.Add(new Vector2(size,-size));
                uv.Add(new Vector2(size,size)); uv.Add(new Vector2(-size,size));
            }
            var rng=new System.Random(163);
            float Noise() => (float)rng.NextDouble();
            for(int i=0;i<12;i++)
            {
                var fire=Center+Ray(i*30+15)*19+Vector3.up*2.01f;
                LightQuad(fire,3.1f,new Color(1,.36f,.05f,1));
                for(int j=0;j<14;j++)
                    LightQuad(fire+Ray(360*Noise())*Noise()*.55f+Vector3.up*Noise()*3,.05f+Noise()*.07f,Fire);
            }
            for(int i=0;i<20;i++)
                LightQuad(Center+Ray(i*18-9)*30+Vector3.up*((i%5==0 || (i+1)%5==0 ? 13 : 8)+3),2.7f,Ice);
            LightQuad(Center+Vector3.right*29+Vector3.up*10,8,Ice);
            for(int i=0;i<230;i++)
                LightQuad(Center+Ray(360*Noise())*(8+Noise()*25)+Vector3.up*(Noise()*12+.25f),
                    .04f+Noise()*.055f,i%5==0?Fire:Ice);
            Finish("Starlight",false);
            var mesh=meshes[meshes.Count-1];
            mesh.SetUVs(0,uv);
            var renderer=transform.Find("Starlight").GetComponent<MeshRenderer>();
            haze=new Material(Resources.Load<Shader>("VaultEmbers"));
            renderer.sharedMaterial=haze;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
        }

        void OnDestroy()
        {
            foreach (var mesh in meshes) Destroy(mesh);
            Destroy(stone);
            Destroy(sky);
            Destroy(haze);
        }
    }
}
