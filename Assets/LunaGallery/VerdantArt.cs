using UnityEngine;
using static UnityEngine.Mathf;

namespace Luna.Gallery
{
    // 营地、图鉴与实战共享笔触。命中连线取服务器事件顺序，不在客户端模拟选敌。
    internal sealed partial class GalleryLightArt
    {
        static readonly Color Gold=new(1,.61f,.12f), Jade=new(.04f,1,.49f);
        static readonly Color ArcBlue=new(.12f,.40f,1), Hot=new(1,.15f,.012f), Ink=new(.71f,.045f,1);
        readonly Vector3[] jumps=new Vector3[4];
        int chainCount, lamps;
        float shadeUntil, fireUntil, dollUntil, burstUntil;
        Vector3 shade, bladeFrom, bladeTo, startPoint;
        bool bladeReady, residue;
        public bool Reverse { get; set; }
        public bool Showcase { get; set; }

        // 剑光沿实际剑尖扫过的路线收束。两套动作的挥剑面不同，固定圆弧会和刃口分离。
        readonly Vector3[] edges=new Vector3[28], guards=new Vector3[28];
        readonly float[] sampled=new float[28];
        int samples;
        void SlashTrail(Vector3 tip,float elapsed)
        {
            int index=samples%edges.Length;
            if(elapsed<=.275f && (samples==0 || elapsed>sampled[(samples-1)%edges.Length]))
            {
                edges[index]=tip;
                guards[index]=grip.position;
                sampled[index]=elapsed;
                samples++;
            }
            if(samples<2) return;
            // Pair 要求顶点连续，亮边和拖尾分两遍绘制。
            for(int layer=0;layer<2;layer++)
            {
                bool join=false;
                Vector3 previous=default;
                for(int i=Max(0,samples-edges.Length);i<samples;i++)
                {
                    int j=i%edges.Length;
                    float fade=Clamp01(1-(elapsed-sampled[j])/.108f);
                    if(fade<=0) continue;
                    Vector3 edge=edges[j], blade=edge-guards[j];
                    if(join && (edge-previous).sqrMagnitude>6.25f) join=false;
                    float flash=SmoothStep(0,1,InverseLerp(.025f,.10f,sampled[j]));
                    float width=.18f*fade*flash;
                    if(layer==0)
                        Pair(edge-blade*width,blade*width/(worldSpace?trailScale:1),Gold,fade*.78f*flash,join);
                    else if(join)
                        Beam(previous,edge,.022f,Jade,fade*flash*1.65f);
                    previous=edge;
                    join=true;
                }
            }
        }

        public void TraceBolt(Vector3 point)
        {
            if(job==2 && move==3 && chainCount<4) jumps[chainCount++]=point;
        }
        public void ForgetStatuses()
        {
            fireUntil=shadeUntil=dollUntil=burstUntil=0;
            bladeReady=false;
            lamps=0;
        }
        public void Status(uint id,float seconds,Vector3 point)
        {
            float end=Time.unscaledTime+seconds;
            switch(id)
            {
                case 1006: shadeUntil=end; if(seconds>0) shade=point; break;
                case 1204: fireUntil=end; lamps=seconds>0?3:0; break;
                case 1205: dollUntil=end; break;
                case 1207: burstUntil=end; break;
                case 1220: case 1221: case 1222: lamps=(int)id-1220; break;
            }
        }

        void Lantern(Vector3 p,float r,float k)
        {
            Star(p,r*2.2f,Hot,k*.63f,false);
            Star(p,r*1.23f,Gold,k*1.52f,false);
            Ring(p,cam.right,cam.up,r,.03f,Hot,k,time*3,5.4f,true);
            for(int i=0;i<5;i++)
            {
                float u=Repeat(time*1.7f+i*.2f,1);
                var d=cam.right*(Sin(i*7+time*9)*r*.64f);
                Beam(p+d+up*r*u,p+d*.55f+up*(r*(1.25f+u*1.4f)),.043f,Hot,k*(1-u),.05f);
            }
        }
        void Lights(int count,float k)
        {
            for(int i=0;i<count;i++)
            {
                var p=pivot.position+up*(1.57f+.12f*Sin(time*3+i))+
                      Circle(right,front,time*1.95f+2*PI*i/3)*.91f;
                Lantern(p,.149f,k);
            }
        }
        void Totem(Vector3 p,float k)
        {
            var r=cam.right;
            var straw=new Color(1,.64f,.25f);
            Star(p+up*.34f,.19f,straw,k,false);
            Ring(p+up*.34f,r,up,.134f,.033f,straw,k);
            for(int i=-1;i<=1;i+=2)
            {
                Beam(p+up*.12f,p+r*i*.34f+up*.23f,.058f,straw,k);
                Beam(p,p+r*i*.15f-up*.32f,.069f,straw,k);
                Beam(p+r*i*.1f+up*.17f,p-r*i*.11f-up*.09f,.027f,Hot,k*2);
            }
            Ring(p,r,front,.37f,.019f,Hot,k,time*6,5.2f,true);
        }
        void DrawStatuses()
        {
            float now=Time.unscaledTime;
            if(now<shadeUntil)
            {
                float k=Clamp01((shadeUntil-now)*4);
                var p=shade+up*.09f;
                Ring(p,right,front,.46f,.034f,Jade,k,time*2,5.2f,true);
                Beam(p,p+up*1.46f,.072f,Jade,k,.26f);
                Beam(p+up*1.03f-cam.right*.23f,p+up*1.03f+cam.right*.23f,.044f,Gold,k);
                Star(p+up*1.35f,.14f,Gold,k);
            }
            if(lamps>0 && fireUntil>now) Lights(lamps,.92f);
            if(dollUntil>now) Totem(pivot.position+up*1.22f-right*.81f,.94f);
            if(burstUntil>now)
            {
                float t=Clamp01((burstUntil-now)/.35f);
                Ring(pivot.position+up*.12f,right,front,4*(1-t*t),.071f,Hot,t);
            }
        }
        public void DrawIdle()
        {
            if(!worldSpace) return;
            if(Time.unscaledTime>=Max(Max(fireUntil,dollUntil),Max(shadeUntil,burstUntil)))
            {
                if(residue) mesh.Clear();
                residue=false;
                return;
            }
            residue=true;
            time=Time.time;
            vertices.Clear(); colors.Clear(); faces.Clear(); uv.Clear();
            DrawStatuses();
            Upload();
        }

        void MoonBlade(float power)
        {
            var waist=pivot.position+up*.91f;
            float side=Reverse?-Sign:Sign;
            if(!released)
            {
                if(move==3 && skill.windup>.5f)
                    Ring(pivot.position+up*.06f,right,front,wind*1.2f,.046f,Gold,power);
                Star(Origin,.20f,Gold,wind);
                return;
            }
            float u=Clamp01(age/.24f), k=power*(1-u*u);
            switch(move)
            {
                case 1:
                    if(samples>0) break;
                    Ring(waist,right,(front+up*side*.27f).normalized,1.47f,.105f,Gold,k*2,
                        side*(u*1.71f-.19f),side*2.61f,true);
                    break;
                case 2:
                    var end=waist+front*.83f;
                    var start=(startPoint-pivot.position).sqrMagnitude>.1f?startPoint+up*.86f:waist-front*1.45f;
                    for(int j=-1;j<=1;j++)
                        Beam(start+up*j*.24f,end+up*j*.13f,.085f,Jade,power,.12f);
                    Cut(waist,age,21*side,power,1.53f,side);
                    break;
                case 3:
                    var p=pivot.position+up*.12f+front*1.38f;
                    Ring(waist,front,up,1.36f,.185f,Gold,power*1.57f,1.98f-u,-2.72f,true);
                    Star(p,.71f,Gold,k);
                    for(int i=0;i<9;i++)
                    {
                        var d=Circle(right,front,i*2.4f);
                        Beam(p,p+d*(.61f+u*1.4f)+up*(i%3)*.23f,.06f,Gold,k,.08f);
                    }
                    break;
                case 4:
                    Ring(waist-up*.34f,right,front,.94f+u*.71f,.139f,Jade,k,age*9,5.8f,true);
                    if(age>.23f) Cut(waist,age-.23f,-7,power,1.82f,side);
                    break;
                case 5:
                    var shield=waist+front*.72f;
                    for(int i=0;i<2;i++)
                        Ring(shield,right,up,.74f+.09f*i,.038f,i==0?Gold:Jade,power);
                    Beam(shield-up*.58f,shield+up*.58f,.06f,Gold,power);
                    break;
                case 6:
                    var focus=locked ? target : waist+front;
                    float v=Clamp01((age-.44f)/.31f);
                    Ring(focus,cam.right,up,1.13f,.14f,Gold,k*2,-2.58f+u,3.18f,true);
                    if(age>=.44f)
                    {
                        Ring(focus,cam.right,up,1.21f,.18f,Jade,power*2,1.32f-v,-3.6f,true);
                        Beam(focus+up*2+cam.right,focus-up-cam.right*.52f,.115f,Gold,power*(1-v));
                        Star(focus,.62f,Jade,power*(1-v));
                    }
                    break;
            }
            if(bladeReady && (move==1 || move==3) && age<.24f)
            {
                Beam(bladeFrom+up*.64f,bladeTo+up*.93f,.099f,Jade,k*1.7f);
                Star(Vector3.Lerp(bladeFrom,bladeTo,u)+up*.79f,.31f,Gold,k);
            }
        }

        void Bolt(Vector3 a,Vector3 b,float width,float power,int seed)
        {
            var prev=a;
            int slices=Clamp(CeilToInt(Vector3.Distance(a,b)*3),9,28);
            for(int i=1;i<=slices;i++)
            {
                float t=i/(float)slices;
                float phase=i*73+Floor(time*21)*6.31f+seed;
                var d=(cam.right*Sin(phase)+cam.up*Cos(phase*1.74f))*Sin(t*PI)*width*3.85f;
                var tip=Vector3.Lerp(a,b,t)+d;
                Beam(prev,tip,width*2.65f,ArcBlue,power*.93f);
                Beam(prev,tip,width,Color.white,power*1.83f);
                if(i%4==0) Beam(tip,tip+d*2.26f+up*.28f,width*.75f,ArcBlue,power,.08f);
                prev=tip;
            }
        }
        void Witchcraft(float power)
        {
            var focus=locked?target:stageOrigin+front*1.15f+up;
            var soil=focus-up*.93f;
            float k=power*(1-Clamp01(age/.42f));
            if(!released)
            {
                Star(Origin,.30f,glow,power);
                if(move==6)
                {
                    Ring(soil,right,front,1.49f,.034f,ArcBlue,power);
                    Bolt(focus,focus+up*4,.018f,power,7);
                }
                return;
            }
            if(move==1 || move==3)
            {
                Vector3 next=chainCount>0?jumps[0]:focus;
                Bolt(Origin,next,move==1?.053f:.068f,k*1.5f,1);
                Star(next,.37f,ArcBlue,k);
                if(move==3 && (Showcase || !worldSpace) && chainCount==0)
                {
                    // 只在没有怪物的职业舞台展示分叉，实战严格按受击事件连线。
                    Bolt(next,next+cam.right*.62f+up*.73f,.038f,k,6);
                    Bolt(next,next+cam.right*.79f-up*.48f,.038f,k,9);
                }
                if(move==3)
                    for(int j=1;j<chainCount;j++)
                        Bolt(jumps[j-1],jumps[j],.058f,power,11*j);
                return;
            }
            if(move==2)
            {
                for(int i=0;i<5;i++)
                {
                    var d=Circle(right,front,i*1.257f+age*3);
                    var p=soil+d*(1.12f-Clamp01(age*2)*.82f);
                    Beam(p,p+up*.95f-d*.21f,.059f,Ink,power,.14f);
                    Beam(p+up*.54f,p+up*.94f+d*.27f,.042f,Ink,power,.05f);
                }
                Ring(focus,cam.right,up,.58f,.049f,Ink,power,-age*3,5.7f,true);
                Star(focus,.23f,Ink,power);
            }
            if(move==4 && lamps==0) Lights(3,power);
            if(move==5 && dollUntil<=Time.unscaledTime) Totem(pivot.position+up*1.21f-right*.81f,power);
            if(move==6)
            {
                for(int j=-1;j<=1;j++)
                    Bolt(focus+up*6+cam.right*j*1.1f,soil,.107f,k*1.36f,71+j*15);
                Star(focus,.76f,ArcBlue,k);
                Ring(soil,right,front,.81f+Min(3.19f,age*7),.114f,ArcBlue,power);
            }
        }
    }
}
