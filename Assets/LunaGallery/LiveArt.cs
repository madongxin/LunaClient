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

        bool worldSpace;
        Vector3 stageOrigin => worldSpace ? pivot.position : Vector3.zero;
        // 按招式给出不同的视觉轮廓和色相，保留一部分角色本色。
        static readonly Color[,] LiveTints = {
            { new(1,.63f,.13f),new(.28f,.83f,1),new(1,.18f,.045f),new(.14f,.89f,1),new(1,.82f,.24f),new(1,.42f,.08f) },
            { new(.12f,1,.62f),new(.42f,.73f,1),new(.75f,1,.18f),new(.19f,.86f,1),new(.13f,1,.82f),new(1,.68f,.12f) },
            { new(1,.19f,.04f),new(.1f,.82f,1),new(.65f,.23f,1),new(.38f,.98f,1),new(.24f,.48f,1),new(1,.23f,.73f) }
        };

        public void UseWorldAxes(bool foreground)
        {
            worldSpace=true;
            intensity=foreground ? 1.55f : .88f;
        }

        // 逐段生成着点，不绘制图鉴靶圈；仍然只提交原先的单张动态网格。
        void LiveImpact()
        {
            if (move==5)
            {
                float grow=1-Exp(-age*11);
                float fade=1-SmoothStep(0,1,Clamp01((age-.24f)/.54f));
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
            if(!close) Hit(contact,dt,radius);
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

        // 实战和图鉴共用出手、箭矢、剑光与法阵。实战只在施法时绘制，不附带图鉴的常驻背景。
        public void DrawLive(float elapsed)
        {
            if(move==0) return;
            Draw(elapsed);
        }
    }
}
