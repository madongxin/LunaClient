using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    // 图鉴共用一个动态光效网格。弧线和符文使用相机朝向的带状面，特效不占用战斗对象池。
    internal sealed partial class GalleryLightArt
    {
        readonly Mesh mesh;
        readonly Material material;
        readonly GameObject root;
        readonly List<Vector3> vertices=new List<Vector3>(8192);
        readonly List<Vector3> uv=new List<Vector3>(8192);
        readonly List<Color> colors=new List<Color>(8192);
        readonly List<int> faces=new List<int>(24576);
        readonly Transform pivot,cam,leftArm,rightArm,chest;
        readonly int job;
        readonly Color baseGlow,accent;
        Color glow;
        float intensity = 1;
        static readonly Vector3 up=Vector3.up;
        Vector3 right => worldSpace ? pivot.right : Vector3.right;
        Vector3 front => worldSpace ? pivot.forward : Vector3.back;
        Renderer weapon;
        Transform grip,head;
        float time,age,wind;
        int move;
        bool released;
        public GalleryLightArt(Transform turntable,Transform camera,Animator rig,Shader shader,int role,bool heroine,Color color,Color gold)
        {
            pivot=turntable; cam=camera; job=role;
            if(rig && rig.isHuman)
            {
                leftArm=rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                rightArm=rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
                chest=rig.GetBoneTransform(HumanBodyBones.Chest) ?? rig.GetBoneTransform(HumanBodyBones.Spine);
            }
            alternate=heroine;
            glow=baseGlow=color;
            accent=gold;
            root=new GameObject("Constellations",typeof(MeshFilter),typeof(MeshRenderer));
            mesh=new Mesh{name="Moonlight ribbons"};
            mesh.MarkDynamic();
            material=new Material(shader);
            root.GetComponent<MeshFilter>().sharedMesh=mesh;
            var r=root.GetComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
        }
        public void Dispose()
        {
            // 退出播放时根对象可能先于图鉴销毁，动态资源仍需独立释放。
            if(root)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
            if(mesh) Object.Destroy(mesh);
            if(material) Object.Destroy(material);
        }
        public void LocateWeapon(Transform model)
        {
            var prefix=job==0?"Sword":job==1?"Bow":"Wand";
            foreach(var t in model.GetComponentsInChildren<Transform>())
            {
                if(t.name=="head") head=t;
                if(t.name==(job==1?"hand_l":"hand_r")) grip=t;
                if(t.name.StartsWith(prefix) && t.TryGetComponent<Renderer>(out var r)) weapon=r;
            }
        }
        readonly Transform[] volley=new Transform[15];
        GameObject missile;
        Vector3 source, facing;
        public Vector3 Origin=>grip?grip.position:stageOrigin+up*1.2f;
        void HideArrows()
        {
            foreach(var arrow in volley) if(arrow) arrow.gameObject.SetActive(false);
        }
        public void Begin(int index,GameObject arrow,MoonGallery.Technique technique)
        {
            HideArrows();
            if (job==1 && missile!=arrow)
            {
                foreach (var old in volley) if(old) Object.Destroy(old.gameObject);
                missile=arrow;
                for(int i=0;i<volley.Length;i++)
                {
                    var shot=Object.Instantiate(missile,root.transform).transform;
                    var bounds=shot.GetComponent<MeshFilter>().sharedMesh.bounds;
                    shot.localScale=Vector3.one*(.61f/bounds.size.y);
                    shot.gameObject.SetActive(false);
                    volley[i]=shot;
                }
            }
            skill=technique;
            chainCount=0;
            samples=0;
            startPoint=pivot.position;
            if(job==0 && (index==1 || index==3))
            {
                bladeFrom=shade;
                bladeReady=shadeUntil>Time.unscaledTime;
                bladeTo=pivot.position;
            }
            if (worldSpace)
                glow=Color.Lerp(LiveTints[job,index-1],baseGlow,.16f);
            move=index;
            age=wind=0;
            released=false;
        }
        public void Fire()
        {
            source=Origin;
            facing=pivot.forward;
            // 在展示台前侧留出可见落点，避开右侧技能面板。
            if(!locked)target=up*.62f+front*1.13f+right*Clamp(facing.x*.74f-.96f,-1.38f,-.64f);
            released=true;
            age=0;
        }
        void Point(Vector3 p,float x,float y,float mode,Color color)
        {
            if (worldSpace) color.a*=intensity;
            vertices.Add(p);
            colors.Add(color);
            uv.Add(new Vector3(x,y,mode));
        }
        void Join()
        {
            int a=vertices.Count-4;
            faces.Add(a);faces.Add(a+1);faces.Add(a+2);
            faces.Add(a+2);faces.Add(a+1);faces.Add(a+3);
        }
        void Star(Vector3 p,float radius,Color c,float light,bool pointed=true)
        {
            if(light<=.003f)return;
            c.a=light;
            if (worldSpace) radius*=sparkScale;
            var dx=cam.right*radius;
            var dy=cam.up*radius;
            int mode=pointed?1:0;
            Point(p-dx-dy,-1,-1,mode,c);
            Point(p+dx-dy,1,-1,mode,c);
            Point(p-dx+dy,-1,1,mode,c);
            Point(p+dx+dy,1,1,mode,c);
            Join();
        }
        void Pair(Vector3 p,Vector3 width,Color c,float light,bool connect)
        {
            c.a=light;
            if (worldSpace) width*=trailScale;
            Point(p-width,-1,0,0,c);
            Point(p+width,1,0,0,c);
            if(connect)Join();
        }
        void Beam(Vector3 a,Vector3 b,float w,Color c,float power,float tail=1)
        {
            Vector3 side=Vector3.Cross(b-a,cam.forward).normalized*w;
            Pair(a,side,c,power,false);
            Pair(b,side*tail,c,power*tail,true);
        }
        static Vector3 Circle(Vector3 x,Vector3 y,float t)=>x*Cos(t)+y*Sin(t);
        void Ring(Vector3 center,Vector3 x,Vector3 y,float radius,float w,Color color,float light,
            float start=0,float sweep=2*PI,bool slash=false)
        {
            int count=Max(10,CeilToInt(13*Abs(sweep)));
            for(int i=0;i<=count;i++)
            {
                float t=(float)i/count;
                float theta=start+t*sweep;
                Vector3 dir=Circle(x,y,theta);
                Vector3 side=Vector3.Cross(Circle(x,y,theta+PI*.5f),cam.forward).normalized;
                float k=slash ? Pow(Clamp01(Sin(PI*t)),.65f) : 1;
                Pair(center+dir*radius,side*w*k,color,k*light,i!=0);
            }
        }
        void Seal(Vector3 center,Vector3 x,Vector3 y,float radius,float spin,float power,int teeth)
        {
            Ring(center,x,y,radius,.013f,glow,power);
            Ring(center,x,y,radius*.91f,.008f,accent,power*.67f);
            for(int i=0;i<teeth;i++)
            {
                float a=spin+2*PI*i/teeth;
                var d=Circle(x,y,a);
                var h=Circle(x,y,a+PI*.5f);
                var p=center+radius*d;
                Beam(p,p+d*radius*.11f,.011f,accent,power,.12f);
                if(i%2==0)
                {
                    var tip=p+d*(radius*.12f);
                    var inside=p-d*(radius*.12f);
                    var e=h*(radius*.048f);
                    Beam(tip,p+e,.011f,glow,power);
                    Beam(tip,p-e,.011f,glow,power);
                    Beam(inside,p+e,.011f,glow,power);
                    Beam(inside,p-e,.011f,glow,power);
                    Star(p,.08f,glow,power*.65f);
                }
            }
        }
        void Gem(Vector3 pos,float size,float t,float power)
        {
            var a=pos+up*size;
            var b=pos-up*size;
            for(int i=0;i<4;i++)
            {
                var side=pos+Circle(right,front,t+i*PI*.5f)*size*.51f;
                Beam(a,side,size*.077f,glow,power);
                Beam(b,side,size*.077f,accent,power*.62f);
                Beam(side,pos,size*.33f,glow,power*.53f);
            }
            Star(pos,size*1.9f,glow,power*.66f,false);
            Star(pos,size*.91f,glow,power);
        }
        void Feathers(Vector3 center,float power,float expansion)
        {
            // 成对羽翼沿肩背展开，释放时向两侧张开，中心留出读脸空间。
            for(int side=-1;side<=1;side+=2)
            for(int i=0;i<7;i++)
            {
                var d=cam.right*side;
                var start=center+d*.23f+cam.up*(.14f-.055f*i);
                var end=center+d*(.83f+expansion-.048f*i)+cam.up*(.67f-.15f*i+.052f*Sin(time*2+i*.45f)+expansion*.28f);
                Vector3 mid=Vector3.Lerp(start,end,.6f)-cam.up*.11f;
                for(int j=0;j<=14;j++)
                {
                    float a=j/14f;
                    var p=Vector3.Lerp(Vector3.Lerp(start,mid,a),Vector3.Lerp(mid,end,a),a);
                    Pair(p,cam.up*(Sin(a*PI)*(.098f+.065f*expansion)),i%2==0?glow:accent,power*(.23f+a*.65f),j!=0);
                }
                if(i%2==0) Star(end,.059f,glow,power*.72f);
            }
        }
        void Whirl(float t,float strength)
        {
            var center=pivot.position+up*(.78f+.10f*Sin(PI*t));
            float radius=1.03f+t*.69f;
            const int count=3;
            for(int i=0;i<count;i++)
            {
                float turn=(i==1?-1:1);
                var tilt=Quaternion.AngleAxis((i==1?-34:i==2?7:29)*turn,front);
                var x=tilt*right;
                var y=tilt*(up*.29f+front*.957f);
                if(i==1){x=Quaternion.AngleAxis(-69,front)*x;y=Quaternion.AngleAxis(-69,front)*y;}
                float r=radius*(1-i*.115f);
                float a=Sign*(t*4.1f*turn+i*1.76f-1.03f);
                float arc=turn*4.5f*Sign;
                Ring(center,x,y,r,.165f,glow,strength*1.56f,a,arc,true);
                Ring(center,x,y,r+.073f,.038f,accent,strength*1.6f,a+.05f,arc,true);
                Ring(center,x,y,r-.105f,.019f,glow,strength,a-.38f,arc,true);
                Star(center+Circle(x,y,a+arc*.78f)*r,.29f,accent,strength);
            }
        }
        Vector3 BackAnchor()
        {
            // 武器会拉偏模型包围盒。以双肩为轴，羽翼贴肩，圆环略向上托住头部轮廓。
            var shoulders=leftArm && rightArm ? (leftArm.position+rightArm.position)*.5f :
                chest ? chest.position : pivot.position+up;
            return job==1 ? shoulders : shoulders+cam.up*.26f;
        }
        void Nova(Vector3 center,Vector3 orbit,float t,float strength)
        {
            float r=1.04f*(.72f+.48f*Sin(PI*t));
            float spin=Sign*(time*.21f-t*1.25f);
            Seal(center,cam.right,cam.up,r,spin,strength,18);
            for(int i=0;i<6;i++)
            {
                float theta=spin+i*PI/3;
                Vector3 a=Circle(cam.right,cam.up,theta);
                Vector3 b=Circle(cam.right,cam.up,theta+2*PI/3);
                Beam(center+a*r*.91f,center+b*r*.91f,.023f,glow,strength*.8f);
                float ang=theta-.34f;
                var p=orbit+cam.right*(Cos(ang)*r)+cam.up*(Sin(ang)*r*.82f);
                Gem(p,.15f*(.8f+t*.65f),ang+time*3,strength);
                Star(p,.34f,glow,strength*.61f,false);
            }
        }
        public void Draw(float elapsed)
        {
            time=Time.time;
            if(head)material.SetVector("_HeadWorld",head.position);
            vertices.Clear();colors.Clear();uv.Clear();faces.Clear();
            if(move!=0)
            {
                age=Max(0,elapsed-skill.windup);
                wind=Clamp01(elapsed/skill.windup);
            }
            float t=Clamp01(age);
            float fade=move==0?0:1-SmoothStep(0,1,InverseLerp(skill.LastHit+.055f,skill.duration,elapsed));
            float energy=move==0?0:released ? fade:wind*.53f;
            bool ult=move==6;
            float power=energy*(ult?1:move==1?.62f:.81f);
            float pulse=.5f+.5f*Sin(time*2.3f);
            // 相机为右侧面板留有偏移。沿视线退到背后，缩放时仍与肩线共用屏幕中轴。
            var anchor=BackAnchor();
            var sight=(anchor-cam.position).normalized;
            var center=anchor+sight*.61f;
            if(job==0 && !worldSpace)
            {
                for(int i=0;i<2;i++)
                {
                    float offset=i*PI+time*.17f;
                    Ring(center,cam.right,cam.up,.82f,.014f,accent,.68f,offset,2.6f,true);
                    for(int j=0;j<=7;j++)
                    {
                        var dir=Circle(cam.right,cam.up,offset+j*.36f);
                        Beam(center+dir*.83f,center+dir*(j%3==0?.96f:.87f),.012f,accent,.84f,.05f);
                    }
                }
            }
            if(job==1 && ult && power>0) Feathers(center,power*.96f,.12f+power*.66f);
            if(job==2 && !worldSpace)
            {
                Seal(center,cam.right,cam.up,.89f,time*.21f,.5f,12);
                for(int j=0;j<3;j++)
                {
                    var p=center+Circle(cam.right,cam.up,time*.42f+j*PI*2/3)*.89f;
                    Gem(p,.098f,time*2+j,.76f);
                }
            }
            if(grip && weapon)
            {
                Vector3 diff=weapon.bounds.center-grip.position;
                Vector3 tip=grip.position+diff*(job==1?1f:job==0?1.85f:1.68f);
                if(job==1)tip+=up*weapon.bounds.extents.y*.82f;
                if(job==2)tip=weapon.bounds.center+diff.normalized*weapon.bounds.extents.magnitude*.77f;
                // 镜头朝向变化时，在脸部轮廓附近渐隐武器高光。
                float visibility=1;
                if(head)
                {
                    Vector3 ray=(head.position-cam.position).normalized;
                    float gap=Vector3.Cross(tip-cam.position,ray).magnitude;
                    visibility=SmoothStep(0,1,InverseLerp(.25f,.5f,gap));
                }
                Star(tip,.15f+pulse*.06f+power*.17f,glow,(.67f+power)*visibility);
                Star(tip,.29f+power*.22f,glow,(.35f+energy*.7f)*visibility,false);
                if(job==0 && move==1) SlashTrail(tip,elapsed);
                if(job==0) Beam(grip.position+diff*.39f,tip,.047f,glow,.45f+power,.65f);
            }
            if(power>0)
            {
                if(job==1 && move==6) Seal(pivot.position+up*.054f,right,front,.69f+energy*.51f+t*.17f,Sign*time*1.42f,power,24);
                if(job==1) DrawSkill(center,anchor-sight*.54f,power);
                else if(job==0) MoonBlade(power);
                else Witchcraft(power);
            }
            for(int i=0;i<(worldSpace?12:44);i++)
            {
                float u=Repeat(i*.618f+time*.21f,1);
                float ang=i*2.4f+Sign*time*.38f;
                float r=(.72f+.53f*Sin(i*17.25f)*Sin(i*17.25f))*(1+power*t*.62f);
                var p=pivot.position+Circle(right,front,ang)*r+up*(u*2.45f);
                if(worldSpace || p.z>.05f || Abs(p.x)>.48f || p.y<1.17f)
                    Star(p,(.025f+.069f*power)*Sin(PI*u),i%3==0?accent:glow,.67f+power);
            }
            if(job==0 && move==3 && released && power>0 && age<.26f)
            {
                for(int i=0;i<(ult?58:30);i++)
                {
                    var dir=Circle(right,up,i*2.3999f);
                    dir.y*=.82f;
                    dir.z=Sin(i*7.8f)*.67f;
                    var p=stageOrigin+up*.96f+dir*(.53f+t*(1.1f+Repeat(i*.72f,1)));
                    Beam(p,p-dir*(.04f+.2f*t),.016f,i%2==0?accent:glow,1.26f*power,.07f);
                }
            }
            if(!worldSpace) TargetEffect();
            else if(job==1 && released && locked && move!=0) LiveImpact();
            DrawStatuses();
            Upload();
        }
        void Upload()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);
        }
    }
}
