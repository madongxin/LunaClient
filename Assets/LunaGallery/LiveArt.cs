using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    internal sealed partial class GalleryLightArt
    {
        public void ClearLive()
        {
            Cancel();
            mesh.Clear();
        }

        bool worldSpace, foregroundCast;
        float sparkScale, trailScale;
        Vector3 stageOrigin => worldSpace ? pivot.position : Vector3.zero;
        // 按招式给出不同的视觉轮廓和色相，保留一部分角色本色。
        static readonly Color[,] LiveTints = {
            { new(1,.63f,.13f),new(.04f,1,.51f),new(1,.45f,.08f),new(.27f,1,.63f),new(1,.82f,.24f),new(1,.42f,.08f) },
            { new(.12f,1,.62f),new(.42f,.73f,1),new(.75f,1,.18f),new(.19f,.86f,1),new(.13f,1,.82f),new(1,.68f,.12f) },
            { new(.10f,.49f,1),new(.73f,.08f,1),new(.17f,.45f,1),new(1,.22f,.01f),new(1,.13f,.07f),new(.24f,.41f,1) }
        };

        public void UseWorldAxes(bool foreground)
        {
            worldSpace=true;
            foregroundCast=foreground;
            intensity=foreground ? 1.64f : .88f;
            sparkScale=1.2f;
            trailScale=1.45f;
        }

        // 逐段生成着点，不绘制图鉴靶圈；仍然只提交原先的单张动态网格。
        void LiveImpact()
        {
            if (move==5)
            {
                float grow=1-Exp(-age*11);
                float fade=1-SmoothStep(0,1,Clamp01((age-.24f)/.54f));
                if(foregroundCast)
                {
                    var floor=pivot.position+up*.12f;
                    Ring(floor,right,front,grow*1.31f,.05f,glow,fade);
                    for(int j=0;j<8;j++)
                    {
                        var v=floor+Circle(right,front,j*PI*.25f+age)*grow*1.2f;
                        Beam(v,v+up*(grow*(j%2==0?1.25f:.64f)),.04f,glow,fade,.06f);
                    }
                }
                for(int i=0;i<=job;i++)
                {
                    var radial=Quaternion.AngleAxis(i*60+age*140,up)*right;
                    Ring(pivot.position+up*1.03f,radial,up,grow*1.26f,.035f,glow,fade*1.16f,
                        time*3+i*PI,PI*1.65f,true);
                }
                return;
            }
            float dt=age-skill.flight;
            if(dt<0)return;
            int beat=skill.hits>1 ? Min(skill.hits-1,FloorToInt(dt/skill.interval)) : 0;
            dt-=beat*skill.interval;
            if(dt>.42f)return;
            float t=dt/.42f,pow=(1-t)*(1-t);
            float radius=move==6 ? 1.19f : move==1 ? .56f : .84f;
            var contact=Vector3.MoveTowards(target,cam.position,.48f);
            bool close=move==4 && job!=1;
            if(!close) Hit(contact,dt,foregroundCast ? radius*.87f : radius);
            if(foregroundCast) Echo(close ? ground+up*.45f : contact,t,beat,radius);
            var basePoint=ground+up*.14f;
            if (job==0 && move<=3)
            {
                // 快斩横切，十字第二击反向，重斩以纵劈收束。
                float tilt=move==1 ? 12 : move==2 ? (beat==0?42:-42) : 82;
                var dir=Quaternion.AngleAxis(tilt*Sign,cam.forward)*cam.right;
                Beam(contact-dir*(1.5f+t),contact+dir*(1.5f+t),.082f,glow,pow*1.5f,.16f);
            }
            if (job==1 && move!=4)
            {
                int arrows=move==6?7:move==3?3:1;
                for (int i=0;i<arrows;i++)
                {
                    float offset=(i-(arrows-1)*.5f)*.25f;
                    var start=source+right*offset;
                    var end=target-right*offset;
                    Beam(Vector3.Lerp(start,end,t),end,move==2?.092f:.045f,glow,pow,.24f);
                }
            }
            if (job==2 && move==3)
            {
                var p=contact;
                for(int i=1;i<=8;i++)
                {
                    var next=contact+up*(i*.47f)+right*(.38f*Sin(i*5.5f+beat*3));
                    Beam(p,next,.056f,glow,pow*1.8f,.52f);
                    p=next;
                }
            }
            if(move>=4 || (move==3 && job==0))
            {
                float radiusXZ=(move==6 ? 3.1f : 2.35f)*(.22f+.78f*Sqrt(t));
                Ring(basePoint,right,front,radiusXZ,.078f,glow,pow*1.3f);
                for(int i=0;i<10;i++)
                {
                    var dir=Circle(right,front,i*.2f*PI+Sign*beat*.16f);
                    var p=basePoint+dir*radiusXZ;
                    var spike=job==2 ? up*(.64f+Abs(Sin(7*i)))+dir*.18f : dir*.62f+up*.25f;
                    Beam(p,p+spike*(1-t),.082f,glow,pow*1.4f,.04f);
                }
            }
        }

        // 只有自己的招式和试演使用第二层着点。用同一张网格，随原命中段结束或被打断。
        void Echo(Vector3 p,float t,int beat,float radius)
        {
            float fade=1-SmoothStep(0,1,t);
            float outer=radius*(.38f+Sqrt(t)*1.04f);
            float spin=Sign*(beat*1.17f+t*.64f);
            Color core=Color.Lerp(glow,Color.white,.58f);
            if(job==0)
            {
                var cut=Quaternion.AngleAxis(Sign*(move==1?12:move==2?(beat==0?42:-42):82),cam.forward);
                var axis=cut*cam.right;
                var rise=cut*cam.up;
                for(int side=-1;side<=1;side+=2)
                    Ring(p+rise*side*.22f,axis,rise,outer,.044f,glow,.88f*fade,
                        spin+(side<0?PI:0),PI*.72f,true);
            }
            else if(job==1)
            {
                var ray=(target-source).normalized;
                var side=Vector3.Cross(ray,cam.up).normalized;
                if(side.sqrMagnitude<.01f) side=cam.right;
                for(int i=-2;i<=2;i++)
                {
                    var d=(ray+side*(.29f*i)+up*(.13f*Abs(i))).normalized;
                    Beam(p+d*outer*.26f,p+d*outer*(i==0?2.5f:1.58f),.053f,glow,fade,.05f);
                }
            }
            else
            {
                for(int i=0;i<3;i++)
                {
                    float a=spin+i*(2*PI/3);
                    Ring(p,cam.right,cam.up,outer,.035f,glow,.83f*fade,a,1.56f,true);
                    Star(p+Circle(cam.right,cam.up,a)*outer,.13f,core,fade);
                }
            }
            for(int i=0;i<8;i++)
            {
                var d=Circle(cam.right,cam.up,spin+i*PI*.25f);
                var tip=p+d*outer*(i%2==0?1.62f:1.21f);
                Beam(tip-d*radius*.34f,tip,.028f,core,fade,.1f);
            }
        }

        // 实战和图鉴共用出手、箭矢、剑光与法阵。实战只在施法时绘制，不附带图鉴的常驻背景。
        public void DrawLive(float elapsed)
        {
            if(move==0) return;
            if(foregroundCast)
            {
                // 拉远镜头时增加笔触的屏幕宽度，落点和范围仍跟随原目标。
                float distance=Vector3.Distance(pivot.position,cam.position);
                float far=InverseLerp(6,19,distance);
                sparkScale=1.26f+far*.58f;
                trailScale=1.70f+far*.88f;
            }
            Draw(elapsed);
        }
    }
}
