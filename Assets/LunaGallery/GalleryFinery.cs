using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    // 饰件按 Modular RPG Heroes 的初始姿态缝合，转成骨骼局部坐标后由原动画带动。
    // 每位角色只新增头饰和腰饰两个网格，共享一份图鉴材质。
    internal sealed class GalleryFinery
    {
        readonly List<Vector3> points=new List<Vector3>();
        readonly List<Color> colors=new List<Color>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<int> triangles=new List<int>();
        readonly int job;
        readonly Color hair,cloth,gold,gem;
        readonly Color pearl=new Color(1f,.91f,.84f);
        readonly Material surface;
        readonly List<MeshRenderer> pieces=new List<MeshRenderer>(2);
        public void Reveal()
        {
            foreach(var piece in pieces) piece.enabled=true;
        }
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);

        public GalleryFinery(int role,Material material,Color silk,Color metal,Color locks,Color jewel)
        {
            job=role;
            surface=material;
            cloth=silk.linear;
            gold=metal.linear;
            hair=locks.linear*(job==1?.51f:job==0?.72f:.56f);
            gem=jewel;
        }
        void Point(Vector3 p,Color color,Vector2 coord)
        {
            points.Add(p);
            uv.Add(coord);
            color.a=1;
            colors.Add(color);
        }
        void Connect(int a,int b,int c,int d)
        {
            triangles.Add(a);triangles.Add(b);triangles.Add(c);
            triangles.Add(c);triangles.Add(b);triangles.Add(d);
        }
        // 沿二次曲线铺设逐渐收尖的发束、滚边和叶片。截面绕切线连续旋转。
        void Lock(Vector3 a,Vector3 b,Vector3 c,float start,float waist,float end,Color color,float flat=.72f)
        {
            const int sides=9,steps=10;
            var axis=Vector3.forward;
            if(Abs(Vector3.Dot((b-a).normalized,axis))>.9f) axis=Vector3.up;
            for(int j=0;j<=steps;j++)
            {
                float t=j/(float)steps,u=1-t;
                var origin=a*(u*u)+b*(2*t*u)+c*(t*t);
                var tangent=Vector3.Lerp(b-a,c-b,t).normalized;
                var x=Vector3.Cross(axis,tangent).normalized;
                axis=Vector3.Cross(tangent,x);
                float r=Max(.0005f,Lerp(start,end,t)+(waist-(start+end)*.5f)*Sin(t*PI));
                for(int k=0;k<=sides;k++)
                {
                    float angle=k*2*PI/sides;
                    int i=points.Count;
                    Point(origin+r*(Cos(angle)*x+Sin(angle)*axis*flat),color*(.54f+.42f*Sin(t*PI)+.145f*Cos(3*angle)),new Vector2(k/(float)sides,t));
                    if(j>0 && k>0)Connect(i-sides-2,i-sides-1,i-1,i);
                }
            }
        }
        void Jewel(Vector3 p,float w,float h,Color color)
        {
            Lock(p+Vector3.up*h,p,p-Vector3.up*h,0,w,0,color,.85f);
        }
        void Star(Vector3 p,float r)
        {
            for(int i=0;i<4;i++)
            {
                var d=V(Cos(i*PI*.5f),Sin(i*PI*.5f),0)*r;
                Lock(p,p+d*.4f,p+d,r*.29f,r*.17f,0,gold);
            }
            Jewel(p+Vector3.forward*.013f,r*.32f,r*.42f,pearl);
        }
        void Silver()
        {
            // 高束马尾从发冠后面向外翻，银蓝缎带和两侧碎发压住肩甲轮廓。
            var knot=V(0,1.70f,-.18f);
            for(int k=-1;k<=1;k++)
                Lock(knot,V(.36f+k*.10f,2.01f,-.40f),V(.40f+k*.072f,1.14f+k*.11f,-.47f),.061f,.095f,0,hair*(1+k*.14f));
            for(int side=-1;side<=1;side+=2)
            {
                Lock(knot,V(side*.28f,1.88f,-.25f),V(side*.22f,1.66f,-.24f),.022f,.063f,.01f,cloth);
                Lock(V(side*.194f,1.55f,.155f),V(side*.232f,1.45f,.177f),V(side*.212f,1.35f,.173f),.005f,.009f,0,gold);
                Jewel(V(side*.212f,1.354f,.176f),.013f,.032f,gem);
                Lock(V(side*.16f,1.53f,.14f),V(side*.22f,1.29f,.23f),V(side*.165f,1.10f,.225f),.026f,.041f,0,hair);
                var ear=V(side*.203f,1.33f,.062f);
                Jewel(ear,.027f,.03f,gold);
                Jewel(ear-Vector3.up*.072f,.024f,.064f,gem);
            }
            Jewel(knot,.091f,.096f,gold);
            Star(V(0,1.735f,.217f),.053f);
        }
        void Forest()
        {
            // 共用现有高马尾和缎带，保留游侠的叶片发夹。
            Silver();
            var pin=V(-.19f,1.54f,.178f);
            for(int i=0;i<3;i++)
            {
                var v=V(-.19f+i*.061f,.044f+i*.071f,-.032f);
                Lock(pin,pin+v*.5f+V(-.02f,.035f,.01f),pin+v,.013f,.039f,0,i==1?gold:cloth*1.6f);
            }
            Jewel(pin,.05f,.058f,gold);
            Jewel(pin+Vector3.forward*.025f,.035f,.042f,gem);

        }
        void Rose()
        {
            for(int side=-1;side<=1;side+=2)
            {
                // 帽檐下伸出双股卷发，沿领口外侧收尾。
                float x=side;
                Lock(V(x*.12f,1.48f,-.06f),V(x*.387f,1.28f,-.17f),V(x*.26f,.81f,-.24f),.10f,.126f,0,hair*.75f);
                Lock(V(x*.165f,1.44f,.095f),V(x*.18f,1.28f,.188f),V(x*.32f,1.20f,.15f),.045f,.067f,.057f,hair);
                Lock(V(x*.30f,1.21f,.155f),V(x*.41f,1.08f,.14f),V(x*.218f,1.035f,.275f),.061f,.06f,0,hair*1.25f);
                Lock(V(x*.173f,1.44f,.123f),V(x*.14f,1.29f,.21f),V(x*.20f,1.16f,.194f),.025f,.031f,0,Color.Lerp(hair,pearl,.18f));
            }
            var pin=V(-.188f,1.553f,.289f);
            for(int i=0;i<2;i++)
            {
                float sign=i==0?-1:1;
                Lock(pin+Vector3.left*.077f,pin+V(-.065f,sign*.087f,0),pin+V(.04f,sign*.094f,0),.023f,.019f,0,gold);
            }
            Star(pin,.059f);
            var chain=V(-.32f,1.412f,.24f);
            Lock(chain,chain+V(-.013f,-.084f,0),chain+V(0,-.166f,0),.005f,.005f,.005f,gold);
            Star(chain+Vector3.down*.175f,.046f);
        }
        void Hem()
        {
            // 裙甲、短叶摆与分层法袍。每列共用一条轮廓，金线直接织进下缘。
            const int steps=96;
            float[] rows={0,.06f,.18f,.24f,.78f,.84f,.92f,1};
            for(int i=0;i<=steps;i++)
            {
                float a=i*2*PI/steps;
                float petal=.5f-.5f*Cos(a*(job==2?8:12));
                float back=(1-Cos(a))*.5f;
                float length=job==0?.37f:job==1?.32f:.42f+.19f*back;
                float top=job==2?.736f:.625f;
                for(int j=0;j<rows.Length;j++)
                {
                    float t=rows[j];
                    float flare=(job==1?.17f:job==2?.212f:.182f)*t+.042f*petal*t;
                    float y=top-(length-.064f*petal)*t;
                    float radius=job==2?.243f:.263f;
                    var p=V(Sin(a)*(radius+flare),y,Cos(a)*(radius+flare*(job==2?.95f:.77f)));
                    var tint=cloth*(.41f+.53f*petal);
                    if(job==0 && Cos(a*4)>.63f) tint=Color.Lerp(tint,pearl,.29f);
                    if(job==1 && Cos(a*6)>.5f) tint=Color.Lerp(tint,gem,.29f);
                    if(job==2) tint=Color.Lerp(tint,hair*.77f,t*t*.62f);
                    if(j==0 || j==6 || j==7) tint=gold;
                    if(j==2 && job==2) tint=cloth*.24f;
                    int n=points.Count;
                    Point(p,tint,new Vector2(2+i/(float)steps,t));
                    if(j>0 && i>0)Connect(n-rows.Length-1,n-rows.Length,n-1,n);
                }
            }
            if(job==2)
            {
                var buckle=V(0,.64f,.313f);
                Jewel(buckle,.065f,.084f,gold);
                Jewel(buckle+V(0,0,.03f),.046f,.058f,gem);
            }
        }
        Mesh Attach(Transform model,Transform bone,string name)
        {
            var toBone=bone.worldToLocalMatrix*model.localToWorldMatrix;
            for(int i=0;i<points.Count;i++)points[i]=toBone.MultiplyPoint3x4(points[i]);
            var mesh=new Mesh{name=name};
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(bone,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=surface;
            pieces.Add(renderer);
            renderer.enabled=false;
            points.Clear();colors.Clear();triangles.Clear();uv.Clear();
            return mesh;
        }
        public void Fit(Transform model,Animator rig,List<Mesh> owned)
        {
            if(job==0)Silver();
            else if(job==1)Forest();
            else Rose();
            owned.Add(Attach(model,rig.GetBoneTransform(HumanBodyBones.Head),"Gallery hair ornaments"));
            Hem();
            owned.Add(Attach(model,rig.GetBoneTransform(HumanBodyBones.Hips),"Gallery embroidered hem"));
        }
    }
}
