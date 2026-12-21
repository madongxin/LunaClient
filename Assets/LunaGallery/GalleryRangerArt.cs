using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    internal sealed partial class GalleryLightArt
    {
        // 从弓把起笔，所有箭矢都以原来的飞行时间和段间隔抵达。
        void DrawBow(float power)
        {
            var a=Origin;
            var axis=locked?(target-a).normalized:pivot.forward;
            Ring(a,axis,up,.45f,.021f,glow,power,-1.28f,2.56f,true);
            if(move==5)return;
            var pull=a-axis*(.07f+.36f*wind);
            for(int side=-1;side<=1;side+=2)
            {
                var limb=a+up*(side*.52f)-axis*.19f;
                Beam(limb,pull,.012f,accent,power);
                for(int j=0;j<4;j++)
                {
                    float u=Repeat(time*1.9f+j*.25f,1);
                    var p=Vector3.Lerp(limb,pull,u);
                    Star(p,.069f,accent,power*Sin(u*PI));
                }
            }
            Trace(pull,a+axis*.26f,.025f,power);
            Star(a+axis*.26f,.16f,accent,power);
        }

        // 男游侠的长翎和女游侠的蝶翼复用同一个光带网格。
        void Plume(Vector3 a,Vector3 b,float width,Color tint,float strength)
        {
            var side=Vector3.Cross(cam.forward,b-a).normalized;
            for(int j=0;j<=12;j++)
            {
                float u=j/12f;
                float curve=Sin(PI*u);
                var p=Vector3.Lerp(a,b,u)+side*(curve*width*.54f*Sign);
                Pair(p,side*(width*curve*(.65f+u)),tint,strength*(1-.45f*u),j>0);
            }
            Beam(a,b,.012f,accent,strength*.85f,.12f);
        }
        void Spirit(Vector3 p,float span,float strength,float phase)
        {
            float flap=Sin(phase);
            for(int s=-1;s<=1;s+=2)
            {
                Vector3 x=cam.right*s*span,y=cam.up*span;
                if(alternate)
                {
                    var top=x*(.54f+.21f*flap)+y*.69f;
                    var low=x*(.38f+.14f*flap)-y*.42f;
                    Plume(p,p+top,span*.26f,glow,strength);
                    Plume(p,p+top*.84f,span*.12f,accent,strength);
                    Plume(p,p+low,span*.2f,glow,strength);
                    Beam(p+low,p+low-y*.31f,.022f,accent,strength,.05f);
                    Star(p+top*.74f,.085f*span,accent,strength);
                }
                else
                {
                    Vector3 elbow=p+x*.49f+y*(.29f+.15f*flap);
                    Beam(p,elbow,.085f*span,glow,strength);
                    for(int i=0;i<6;i++)
                    {
                        var tip=p+x*(1.07f-.111f*i)+y*(.54f+.31f*flap-.14f*i);
                        Plume(Vector3.Lerp(elbow,p,i*.146f),tip,.091f*span,i%3==0?accent:glow,strength);
                    }
                    Plume(p,p-y*.43f+x*.14f,.09f*span,accent,strength);
                }
            }
            Star(p,.36f*span,accent,1.4f*strength);
        }

        void RangerImpact(Vector3 point,float dt,float power)
        {
            if(dt<0 || dt>.58f || move==5)return;
            float t=dt/.58f,fade=power*(1-t)*(1-t);
            var p=locked?Vector3.MoveTowards(point,cam.position,1.01f):point;
            if(move==6)
            {
                Spirit(p+up*t*.38f,.64f+Sqrt(t)*.97f,fade*1.15f,time*9);
                Ring(p,cam.right,cam.up,.21f+Sqrt(t)*1.19f,.072f,accent,fade);
                Ring(p,cam.right,cam.up,.08f+Sqrt(t)*1.13f,.025f,glow,fade);
            }
            int count=move==6?19:move==4?7:5;
            for(int i=0;i<count;i++)
            {
                var d=Circle(cam.right,cam.up,2.4f*i+Sign*t);
                float distance=(.29f+Sqrt(t)*(.53f+Repeat(i*.66f,1)))*(move==6?1:.59f);
                var end=p+d*distance-up*(t*t*.54f);
                Plume(end-d*(.11f+distance*.22f),end,move==6?.064f:.036f,i%2==0?accent:glow,fade);
            }
            if(!locked)Hit(p,dt,move==6?.64f:.38f);
        }

        void BowArt(float power)
        {
            float dt=age-skill.flight;
            float flight=Clamp01(age/skill.flight);
            var axis=(target-source).normalized;
            var across=Vector3.Cross(axis,cam.forward).normalized;
            var depth=Vector3.Cross(axis,across);
            switch(move)
            {
                case 1:
                    Arrow(0,source,(source+target)*.5f+up*.19f,target,age/skill.flight,power,.039f);
                    for(int i=0;i<2;i++)
                    {
                        var p=Vector3.Lerp(source,target,flight)+up*.095f;
                        float speedLine=power*Clamp01(1-age/skill.flight);
                        Plume(p-axis*.05f,p-axis*.36f+across*(i==0?.11f:-.11f),.043f,accent,speedLine);
                    }
                    break;
                case 2:
                    var end=Vector3.Lerp(source,target,flight);
                    float k=power*Clamp01(1-dt/.29f);
                    Arrow(0,source,(source+target)*.5f,target,age/skill.flight,power,.076f);
                    Spiral(source,end,.13f,k);
                    for(int j=1;j<=3;j++)
                    {
                        float t=flight-j*.21f;
                        if(t<=0)continue;
                        var p=Vector3.Lerp(source,target,j*.21f);
                        Ring(p,across,depth,.12f+t*.35f,.032f,accent,k);
                    }
                    if(dt>=0)Trace(target,target+axis*Clamp01(dt*8)*1.15f,.09f,k);
                    break;
                case 3:
                    for(int i=0;i<3;i++)
                    {
                        float u=age-i*skill.interval;
                        var delta=across*((i==0?0:i==1?1:-1)*Sign);
                        var a=source+delta*.31f;
                        if(i!=0 && u>-.11f && u<.25f)
                        {
                            var echo=power*Sin((u+.11f)*PI/.36f);
                            Ring(a,axis,across,.31f,.036f,glow,echo,-1.39f,2.78f,true);
                            Star(a,.14f,accent,echo);
                        }
                        Arrow(i,a,(a+target)*.5f+delta*.73f,target,u/skill.flight,power,.053f);
                        RangerImpact(target,u-skill.flight,power);
                    }
                    return;
                case 4:
                    var floor=locked?ground:target-up*.55f;
                    var sky=floor+up*(locked?2.15f:1.95f)-right*(locked?.26f:.23f);
                    var plane=(cam.up*.305f+front).normalized;
                    float radius=locked?.98f:.62f;
                    float veil=power*Clamp01(1-(dt-2*skill.interval)*3);
                    // 让法阵向镜头倾斜，正面也能分辨出内外圈。落箭从阵面开始。
                    Seal(sky,right,plane,radius,Sign*age*.62f,veil,15);
                    for(int n=0;n<5;n++)
                    {
                        float start=Sign*age*.62f+n*2*PI/5;
                        Beam(sky+Circle(right,plane,start)*radius*.87f,
                            sky+Circle(right,plane,start+4*PI/5)*radius*.87f,.022f,accent,veil*.88f);
                    }
                    for(int wave=0;wave<3;wave++)
                    {
                        float u=age-wave*skill.interval;
                        if(u<0)continue;
                        for(int j=0;j<5;j++)
                        {
                            int i=wave*5+j;
                            var d=Circle(right,front,j*PI*.4f+wave*1.53f);
                            var p=floor+d*(j==0?.24f:.69f+.14f*(wave%2));
                            var high=sky+Circle(right,plane,j*PI*.4f+wave*1.53f)*(radius*.83f);
                            Arrow(i,high,(high+p)*.5f,p,u/skill.flight,power,.055f);
                            float elapsed=u-skill.flight;
                            if(elapsed>=0 && elapsed<.33f)
                            {
                                float intensity=power*(1-elapsed/.33f);
                                Ring(p,right,front,.11f+elapsed*.86f,.027f,glow,intensity);
                                Plume(p,p+d*.15f+up*(.26f+elapsed),.043f,accent,intensity);
                            }
                        }
                        RangerImpact(target,u-skill.flight,power);
                    }
                    return;
                case 5:
                    float strength=power*Clamp01(1-age/.87f);
                    for(int i=0;i<12;i++)
                    {
                        float t=Repeat(i*.618f,1);
                        var p=Vector3.Lerp(worldSpace ? pivot.position-pivot.right*Sign*.45f : Vector3.zero,pivot.position,t)+up*(.21f+t*1.36f);
                        var d=cam.right*Sign*Sin(PI*t+age*5)+up*.58f;
                        Plume(p,p+d*(.23f+age*.45f),.048f,glow,strength);
                        if(alternate && i%4==0)Spirit(p,.17f,strength,time*13+i);
                    }
                    for(int j=0;j<3;j++)
                        Ring(pivot.position+up*(.08f+j*.14f),right,front,.58f+j*.11f,.063f,accent,strength,age*Sign*6+j*2,3.8f,true);
                    return;
                case 6:
                    var hub=source-axis*.13f;
                    for(int i=-3;i<=3;i++)
                    {
                        float angle=PI*.5f+i*.57f;
                        var d=Circle(across,depth,angle);
                        var a=hub+d*.61f;
                        var bend=Vector3.Lerp(a,target,.42f)+d*.88f+up*.28f;
                        Arrow(i+3,a,bend,target,age/skill.flight,power,.049f);
                        Star(a,.16f,accent,power*(1-flight));
                    }
                    if(dt<0)
                    {
                        var center=Vector3.Lerp(source,target,flight)+up*(Sin(flight*PI)*.58f);
                        Spirit(center,.52f+.38f*Sin(flight*PI),power*1.59f,flight*PI*2);
                        Trace(source,center,.049f,power);
                    }
                    break;
            }
            RangerImpact(target,dt,power);
        }
    }
}
