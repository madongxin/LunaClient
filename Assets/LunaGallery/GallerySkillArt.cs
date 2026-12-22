using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    internal sealed partial class GalleryLightArt
    {
        MoonGallery.Technique skill;
        readonly bool alternate;
        float Sign=>alternate?-1:1;
        Vector3 target,ground;
        bool locked;
        float death=-1;
        public void Aim(Vector3 aim,Vector3 feet,float dying)
        {
            locked=true;target=aim;ground=feet;death=dying;
        }
        void TargetEffect()
        {
            if(!locked)return;
            var hot=new Color(1,.21f,.047f);
            if(death<0)
            {
                Ring(ground,right,front,.64f,.024f,hot,.77f);
                for(int i=0;i<4;i++)
                    Ring(ground,right,front,.70f,.046f,hot,.91f,i*PI*.5f+time*.47f,.74f,true);
                if(released && move!=5 && age>=skill.flight)
                {
                    float dt=age-skill.flight;
                    if(skill.hits>1)dt-=Min(skill.hits-1,Floor(dt/skill.interval))*skill.interval;
                    // 只把火花沿视线移到目标表面，弹道终点和飘字仍跟随受击骨骼所在区域。
                    var contact=Vector3.MoveTowards(target,cam.position,1.03f);
                    Hit(contact,dt,move==6?.53f:.35f);
                }
                return;
            }
            float fade=Clamp01(1-death/1.66f);
            if(fade<=0)return;
            var p=ground+up*.75f;
            Hit(p,death,1.04f);
            Ring(ground,right,front,.6f+death*.85f,.072f,accent,fade);
            for(int i=0;i<42;i++)
            {
                float u=Repeat(i*.3853f,1);
                var d=Circle(right,front,i*2.4f+death*1.8f);
                var shard=ground+d*(.17f+u*.79f)*Min(1,death*4)+up*(.13f+(u+.21f)*(death*1.7f+.62f));
                Star(shard,.118f,i%3==0?glow:accent,fade);
                Beam(shard,shard-up*.18f,.017f,accent,fade,.01f);
            }
        }

        public void Cancel()
        {
            HideArrows();
            move=0;
            wind=age=0;
            released=false;
        }
        void Trace(Vector3 a,Vector3 b,float width,float energy)
        {
            Beam(a,b,width,glow,energy);
            Beam(a,b,width*.23f,accent,energy*1.14f);
        }
        // 冲击波的亮核、扩散环和方向火花共用命中时刻，避免每一帧重新随机散射。
        void Hit(Vector3 p,float dt,float radius)
        {
            if(dt<0 || dt>.42f)return;
            float t=dt/.42f;
            float k=(1-t)*(1-t),r=radius*(.14f+.86f*Sqrt(t));
            // 外圈负责形状。收紧本人招式的白芯，避免多层叠加把命中点染成白块。
            float flash = foregroundCast ? k*.67f : k;
            Star(p,radius*.91f,glow,flash*2.1f);
            Star(p,radius*1.46f,glow,flash,false);
            Ring(p,cam.right,cam.up,r,.039f,accent,k*1.4f);
            if(job==1)
            {
                for(int i=0;i<4;i++)
                {
                    var d=Circle(cam.right,cam.up,PI*.5f*i+(alternate?PI*.25f:0));
                    Beam(p+d*r*.52f,p+d*r*1.34f,.03f,glow,k,.05f);
                }
            }
            else if(job==2)
            {
                for(int i=0;i<6;i++)
                {
                    var d=Circle(cam.right,cam.up,PI*i/3+Sign*t);
                    var q=p+d*r*.70f;
                    if(alternate) Ring(q,d,Vector3.Cross(cam.forward,d),r*.28f,.02f,accent,k);
                    else Beam(p+d*r*.42f,p+d*r*1.17f,.067f,glow,k,.02f);
                }
            }
            else Ring(p,cam.right,cam.up,r*.81f,.087f,glow,k*.96f);
            for(int i=0;i<14;i++)
            {
                var d=Circle(cam.right,cam.up,2.4f*i+Sign*.17f);
                var tip=p+d*(r*(.62f+Repeat(i*.346f,1)));
                Beam(tip,tip-d*radius*.33f,.016f,i%3==0?glow:accent,k*1.6f,.06f);
                if(alternate && i%3==0)Star(tip,.11f,glow,k);
            }
        }
        void DrawSkill(Vector3 center,Vector3 orbit,float power)
        {
            if(!released)
            {
                if(job==1)
                {
                    DrawBow(wind);
                    return;
                }
                var focus=move==5?center:Origin;
                float r=(move==6?.61f:.33f)*(1.24f-.64f*wind);
                Ring(focus,cam.right,cam.up,r,.032f,glow,wind,Sign*time*6,4.8f,true);
                for(int i=0;i<9;i++)
                {
                    var d=Circle(cam.right,cam.up,Sign*(time*3+i*2*PI/9));
                    Beam(focus+d*r,focus+d*r*(1.16f+.46f*Repeat(i*.61f-time*3,1)),.025f,accent,wind,.04f);
                }
                Star(focus,r*.92f,glow,wind);
                return;
            }
            if(job==0) SwordArt(power);
            else if(job==1) BowArt(power);
            else ArcaneArt(center,orbit,power);
        }
        void Cut(Vector3 pivotPoint,float dt,float tilt,float power,float radius,float direction)
        {
            if(dt<0 || dt>.58f)return;
            float t=dt/.58f;
            float p=power*(1-t*t);
            var rot=Quaternion.AngleAxis(tilt,front);
            var x=rot*right;
            var y=rot*(up*.30f+front*.954f);
            float a=direction*(4.35f*t-.64f);
            float arc=direction*3.71f;
            float r=radius*(.88f+.34f*t);
            Ring(pivotPoint,x,y,r,.168f,glow,p*1.36f,a,arc,true);
            Ring(pivotPoint,x,y,r+.072f,.042f,accent,p*1.9f,a+.04f,arc,true);
            Ring(pivotPoint,x,y,r-.118f,.022f,glow,p,a-.24f,arc,true);
            Star(pivotPoint+Circle(x,y,a+arc*.75f)*r,.25f,accent,p);
        }
        void SwordArt(float power)
        {
            float dt=age-skill.flight;
            var middle=up*.85f+pivot.position;
            var impact=locked?target:middle+front*.48f-right*(Sign*.69f);
            switch(move)
            {
                case 1:
                    Cut(middle,age,Sign*27,power,1.24f,Sign);
                    if(!locked)Hit(impact,dt,.37f);
                    break;
                case 2:
                    for(int i=0;i<2;i++)
                    {
                        float u=age-i*skill.interval;
                        float side=Sign*(i==0?1:-1);
                        Cut(middle,u,side*42,power,1.35f,side);
                        if(!locked)Hit(middle+front*.60f+right*side*.56f,u-skill.flight,.49f);
                    }
                    break;
                case 3:
                    var strike=locked?ground:front*.66f+up*.12f-right*Sign*.58f;
                    Cut(pivot.position+up*.94f,age,Sign*78,power,1.03f,Sign);
                    Hit(strike,dt,.80f);
                    if(dt>=0)
                    {
                        for(int i=0;i<11;i++)
                        {
                            var d=Circle(right,front,i*2*PI/11+Sign*.22f);
                            var tip=strike+d*(.29f+.94f*Clamp01(dt*2.4f));
                            var kink=Vector3.Lerp(strike,tip,.52f)+Vector3.Cross(d,up)*.089f;
                            Trace(strike,kink,.07f,power);
                            Beam(kink,tip,.045f,glow,power,.05f);
                            Beam(tip,tip+(up+d*.34f)*(.31f+.38f*Sin(i*4)*Sin(i*4))*power,.088f,accent,power,.03f);
                        }
                    }
                    break;
                case 4:
                    Whirl(Clamp01(age*1.18f),power);
                    for(int i=0;i<3;i++)
                    {
                        float u=dt-i*skill.interval;
                        if(!locked)Hit(up*(.47f+.22f*i)+Circle(right,front,i*2.1f)*.9f,u,.53f);
                        if(u>=0)Ring(pivot.position+up*(.11f+.46f*u),right,front,1.16f+u*.57f,.064f,glow,power*Clamp01(1-u*1.66f),Sign*(time*5+i),4.8f,true);
                    }
                    break;
                case 5:
                    // 盾墙面向观察者，中央留空以保留角色表情。
                    var shield=stageOrigin+up*.96f+front*.47f+right*.27f;
                    float scale=SmoothStep(.3f,1,Clamp01(age*5));
                    for(int i=0;i<6;i++)
                    {
                        float a=PI*(.5f+i/3f);
                        var v=Circle(cam.right,cam.up,a);
                        var w=Circle(cam.right,cam.up,a+PI/3);
                        var pt=shield+v*scale*.83f;
                        Trace(pt,shield+w*scale*.83f,.055f,power);
                        Gem(pt,.09f,time*2,power);
                        Beam(pt,pt-front*.60f,.047f,accent,power,.06f);
                    }
                    Ring(shield,cam.right,cam.up,.91f*scale,.032f,glow,power);
                    Hit(shield+right*.6f,dt,.48f);
                    break;
                case 6:
                    Whirl(Clamp01(age*.89f),power);
                    for(int wave=0;wave<3;wave++)
                    {
                        float u=dt-wave*skill.interval;
                        if(u< -skill.flight || u>.63f)continue;
                        for(int side=-1;side<=1;side+=2)
                        {
                            var foot=(locked?ground:up*.11f)+right*side*(locked?.68f-wave*.145f:1.24f-wave*.28f)+front*(wave*.39f-.32f);
                            var axis=(up+right*side*(alternate?.36f:.14f)).normalized;
                            float fade=power*Clamp01(1-u*1.63f);
                            var tip=foot+axis*(2.32f*Pow(Clamp01(-u/skill.flight),2));
                            var hilt=tip+axis*1.22f;
                            var cross=Vector3.Cross(front,axis);
                            Beam(hilt,tip,.136f,glow,fade*1.4f,.06f);
                            Beam(hilt,tip,.035f,accent,fade*2,.20f);
                            Trace(hilt-cross*.23f,hilt+cross*.23f,.056f,fade);
                            Trace(hilt,hilt+axis*.29f,.048f,fade);
                            Gem(hilt,.105f,time*3,fade);
                            Hit(foot,u,.48f);
                        }
                    }
                    break;
            }
        }
        // 同一个箭池展示直射、连射、箭雨与聚合齐射。每支箭的轨迹按本次出手时刻求值。
        void Arrow(int slot,Vector3 a,Vector3 bend,Vector3 end,float clock,float power,float width)
        {
            var arrow=volley[slot];
            if(clock<0 || clock>1.5f)
            {
                if(arrow && arrow.gameObject.activeSelf)arrow.gameObject.SetActive(false);
                return;
            }
            float travel=Clamp01(clock);
            Vector3 tip=a,dir=facing;
            float k=power*Clamp01(3-2*clock);
            for(int j=0;j<=20;j++)
            {
                float q=j/20f,t=travel*q;
                var prev=tip;
                tip=Vector3.Lerp(Vector3.Lerp(a,bend,t),Vector3.Lerp(bend,end,t),t);
                if(j!=0 && (tip-prev).sqrMagnitude>.000001f)dir=(tip-prev).normalized;
                Pair(tip,Vector3.Cross(cam.forward,dir).normalized*(.12f+q)*width,glow,q*k*1.42f,j!=0);
            }
            if(arrow)
            {
                arrow.gameObject.SetActive(clock<1);
                arrow.SetPositionAndRotation(tip,Quaternion.FromToRotation(up,dir));
            }
            var perp=Vector3.Cross(dir,cam.forward).normalized;
            for(int n=-1;n<=1;n+=2)Beam(tip,tip-dir*.22f+perp*n*.06f,.033f,accent,k,.1f);
            Star(tip,move==4?.099f:.15f,glow,k);
        }
        void Spiral(Vector3 a,Vector3 b,float width,float power)
        {
            var axis=(b-a).normalized;
            var across=Vector3.Cross(axis,up).normalized;
            var vertical=Vector3.Cross(axis,across);
            Trace(a,b,width*.41f,power);
            for(int strand=0;strand<2;strand++)
            {
                for(int i=0;i<=46;i++)
                {
                    float t=i/46f;
                    var normal=Circle(across,vertical,Sign*(t*PI*5-age*14)+strand*PI);
                    var p=Vector3.Lerp(a,b,t)+normal*(width*Sin(t*PI));
                    Pair(p,normal*.029f,strand==0?glow:accent,power,i!=0);
                }
            }
        }
        void ArcaneArt(Vector3 center,Vector3 orbit,float power)
        {
            float dt=age-skill.flight;
            var origin=source+facing*.13f;
            switch(move)
            {
                case 1:
                    var ball=Vector3.Lerp(origin,target,Clamp01(age/skill.flight));
                    Beam(ball,origin,.101f,glow,power,.02f);
                    Gem(ball,.124f,time*6,power);
                    Star(ball,.35f,glow,power);
                    if(!locked)Hit(target,dt,.44f);
                    break;
                case 2:
                    var spear=Vector3.Lerp(origin,target,Clamp01(age/skill.flight));
                    Spiral(origin,spear,.23f,power);
                    Seal(origin,cam.right,cam.up,.36f,age*3*Sign,power,10);
                    Beam(spear,spear+(target-origin).normalized*.45f,.124f,accent,power,.02f);
                    if(!locked)Hit(target,dt,.59f);
                    break;
                case 3:
                    var from=origin;
                    for(int i=0;i<3;i++)
                    {
                        var to=locked?target+up*.38f*i+right*(i%2)*.23f:i==0?target:i==1?up*1.85f-right*1.06f:up*.63f-right*1.18f+front*.54f;
                        float t=age-skill.interval*i;
                        if(t<0)break;
                        float strength=power*Clamp01(1.5f-t*2.6f);
                        var prev=from;
                        for(int n=1;n<=13;n++)
                        {
                            float u=n/13f*Clamp01(t/skill.flight);
                            var v=Vector3.Lerp(from,to,u)+Circle(right,up,Sign*(n*2.87f+Floor(t*17)))*(.122f*Sin(PI*u));
                            Trace(prev,v,.054f,strength);
                            if(n%4==0)Beam(v,v+right*.11f+up*.20f,.023f,glow,strength,.03f);
                            prev=v;
                        }
                        Hit(to,t-skill.flight,.47f);
                        from=to;
                    }
                    break;
                case 4:
                    for(int i=0;i<14;i++)
                    {
                        var dir=Circle(right,front,i*PI/7+Sign*.13f);
                        var p=locked?ground+dir*.69f:dir*1.13f+up*.09f;
                        float h=SmoothStep(0,1,Clamp01(age/skill.flight))*power*(.54f+.74f*Abs(dir.x))*(i%2==0?1:.66f);
                        var tip=p+(up+dir*.46f)*h;
                        Beam(p,tip,.15f,glow,power,.01f);
                        var side=Vector3.Cross(dir,up)*.095f;
                        for(int j=-1;j<=1;j+=2)
                        {
                            var edge=p+side*j+up*.19f;
                            Trace(p,edge,.021f,power);
                            Trace(edge,tip,.028f,power);
                        }
                        Star(tip,.18f,accent,power);
                        if(i%3==0)Hit(p,dt,.44f);
                    }
                    break;
                case 5:
                    for(int i=0;i<3;i++)
                    {
                        var tilt=Quaternion.AngleAxis(i*60+time*19*Sign,front);
                        var x=tilt*right;
                        var y=tilt*(up*.3f+front*.95f);
                        float ang=age*4*Sign+i*PI*.67f;
                        var p=stageOrigin+up*1.06f;
                        Ring(p,x,y,1.08f,.029f,glow,power,ang,PI*2);
                        Gem(p+Circle(x,y,ang)*1.08f,.131f,time*3,power);
                        Gem(p-Circle(x,y,ang)*1.08f,.131f,time*3,power);
                    }
                    Hit(center,dt,.82f);
                    break;
                case 6:
                    Nova(center,orbit,Clamp01(age/(skill.duration-skill.windup)),power);
                    for(int i=0;i<3;i++)
                    {
                        float u=dt-i*skill.interval;
                        if(u< -skill.flight || u>.52f)continue;
                        var p=locked?ground+right*((i-1)*.35f)+front*.29f:up*.16f+right*(i==0?-1.04f:i==1?1.04f:0)+front*(i==2?1.17f:.34f);
                        var high=p+up*2.81f+right*(i==2?-1.48f*Sign:(i==0?-.38f:.38f));
                        var head=Vector3.Lerp(high,p,Clamp01(1+u/skill.flight));
                        float val=power*Clamp01(1-u*3.1f);
                        Beam(head,high,.138f,glow,val,.05f);
                        Gem(head,.14f,i+time*4,val);
                        Star(head,.49f,accent,val);
                        Hit(p,u,.71f);
                    }
                    break;
            }
        }
    }
}
