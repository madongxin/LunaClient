using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // Coordinates on the fold-out illustration only. World navigation uses QuestTrail.
    public sealed class RelicChartArt : MaskableGraphic
    {
        public static readonly Vector2[] Sockets={
            new Vector2(-204,87),new Vector2(-12,174),new Vector2(211,106),
            new Vector2(220,-101),new Vector2(8,-157),new Vector2(-181,-127)
        };
        public static readonly Color Gold=Hex(0xffdb90), Rose=Hex(0xffa8af), Sea=Hex(0x101e32);
        static readonly Color[] biome={Hex(0x795363),Hex(0x346680),Hex(0x83523c),
            Hex(0x27605d),Hex(0x8c6944),Hex(0x537293)};
        public int selected, weapon;
        public uint owned,inlaid;
        VertexHelper vh;
        static Color Hex(int v) => new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);
        static Vector2 V(float x,float y) => new Vector2(x,y);
        static Vector2 Dir(float a) => V(Mathf.Cos(a),Mathf.Sin(a));
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color col)
        {
            int n=vh.currentVertCount;
            vh.AddVert(a,col,Vector2.zero); vh.AddVert(b,col,Vector2.zero); vh.AddVert(c,col,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2);
        }
        void Line(Vector2 a,Vector2 b,float w,Color col)
        {
            var d=Vector2.Perpendicular(b-a).normalized*(w*.5f);
            Tri(a+d,b+d,b-d,col); Tri(a-d,a+d,b-d,col);
        }
        void Disc(Vector2 p,float r,Color col,int n=32)
        {
            for(int i=0;i<n;i++) Tri(p,p+Dir(i*6.2831853f/n)*r,p+Dir((i+1)*6.2831853f/n)*r,col);
        }
        void Arc(Vector2 p,float r,float width,Color col,float start=0,float span=6.2831853f,int n=60)
        {
            for(int i=0;i<n;i++) Line(p+Dir(start+span*i/n)*r,p+Dir(start+span*(i+1)/n)*r,width,col);
        }
        void Crystal(Vector2 p,float r,Color c)
        {
            var top=p+V(0,r*1.22f); var foot=p-V(0,r); var l=p+V(-r*.69f,r*.1f); var k=p+V(r*.69f,r*.1f);
            Tri(l,top,p,Color.Lerp(c,Color.white,.67f)); Tri(top,k,p,c);
            Tri(l,p,foot,Color.Lerp(c,Sea,.34f)); Tri(k,p,foot,Color.Lerp(c,Sea,.62f));
        }
        void Peak(Vector2 p,float r)
        {
            Tri(p+V(-1,-.28f)*r,p+V(0,1.12f)*r,p+V(.91f,-.28f)*r,Hex(0x52708c));
            Tri(p+V(.08f,.25f)*r,p+V(0,1.12f)*r,p+V(.91f,-.28f)*r,Hex(0x213249));
            Tri(p+V(-.44f,.51f)*r,p+V(0,1.12f)*r,p+V(.37f,.54f)*r,Hex(0xf8edcc));
            Tri(p+V(-.2f,.54f)*r,p+V(.12f,.22f)*r,p+V(.27f,.59f)*r,Hex(0xf8edcc));
        }
        void Land(int i)
        {
            var p=Sockets[i]*.91f;
            var ink=biome[i];
            Vector2 Edge(int k,float scale) {
                float a=k*6.2831853f/48;
                float r=(1+.09f*Mathf.Sin(7*a+i)+.12f*Mathf.Sin(3*a-i)+.065f*Mathf.Cos(13*a+i))*scale;
                return p+V(119*r*Mathf.Cos(a),72*r*Mathf.Sin(a));
            }
            for(int k=0;k<48;k++) {
                Tri(p,Edge(k,1),Edge(k+1,1),Color.Lerp(ink,Sea,.27f));
                Line(Edge(k,1),Edge(k+1,1),1.65f,Color.Lerp(ink,Gold,.32f));
                Line(Edge(k,.86f),Edge(k+1,.86f),1.2f,ink);
                Line(Edge(k,1.11f),Edge(k+1,1.11f),1,Color.Lerp(ink,Sea,.43f));
            }
            for(int j=0;j<7;j++) {
                float dx=(j<3?-1:1)*(54+j%3*12);
                var q=p+V(dx,Mathf.Sin(j*4+i)*25);
                if(i==5) Peak(q,10+j%3*3);
                if(i==0 || i==2 || i==3) {
                    var c=i==0?Rose:i==2?Hex(0xeb9e56):Hex(0x75b8a4);
                    Line(q+V(0,-8),q+V(0,7),1.5f,c);
                    if(i==3) Tri(q+V(-6,-2),q+V(0,14),q+V(6,-2),c);
                    else Disc(q+V(0,5),5+j%3,c,7);
                }
                if(i==4 || i==1) {
                    for(int k=0;k<2;k++) Arc(q+V(0,k*6),13,1.5f,i==4?Gold:Hex(0x7fc4e2),.6f,1.95f,9);
                }
            }
        }
        void Route(Vector2 start,Vector2 end,bool active)
        {
            var v=end-start;
            int n=Mathf.CeilToInt(v.magnitude/12);
            for(int j=1;j<n;j++) {
                float t=(float)j/n;
                var p=start+t*v+Vector2.Perpendicular(v).normalized*(11*Mathf.Sin(t*Mathf.PI));
                Disc(p,active?3:1.75f,active?Gold:Hex(0xa4a5a4),6);
            }
        }
        void DrawWeapon()
        {
            for(int i=0;i<3;i++) Arc(Vector2.zero,99+i*8,i==1?2:1,Hex(0x6a5c4a));
            for(int i=0;i<16;i++) {
                var d=Dir(i*Mathf.PI/8);
                Line(d*114,d*(i%4==0?129:120),i%4==0?3:1,Gold);
            }
            if(weapon==1) {
                Line(V(0,-76),V(0,-23),9,Hex(0xc98c50));
                Disc(V(0,-76),8,Gold,4);
                Tri(V(-15,-22),V(0,95),V(0,-22),Hex(0xf6ecd2));
                Tri(V(15,-22),V(0,95),V(0,-22),Hex(0x85aec3));
                Line(V(-43,-14),V(0,-27),9,Gold); Line(V(43,-14),V(0,-27),9,Gold);
                Crystal(V(0,-25),11,Hex(0x42bfda));
            } else if(weapon==2) {
                Arc(V(-40,0),85,7,Gold,-1.39f,2.78f);
                Line(V(-24,85),V(-54,0),2,Color.white); Line(V(-54,0),V(-24,-85),2,Color.white);
                Line(V(-68,0),V(70,0),4,Gold); Tri(V(86,0),V(58,9),V(58,-9),Color.white);
                Crystal(V(45,0),12,Hex(0x42bfda));
            } else {
                Line(V(0,-96),V(0,20),9,Hex(0xb17a44));
                Arc(V(0,50),34,7,Gold,2.26f,4.91f);
                Crystal(V(0,55),29,Hex(0x68cedc));
            }
        }
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            vh=helper; vh.Clear();
            if(weapon!=0) { DrawWeapon(); return; }
            var grid=Hex(0x23374b);
            for(int i=-8;i<=8;i++) Line(V(i*40,-250),V(i*40,250),.8f,grid);
            for(int i=-6;i<=6;i++) Line(V(-354,i*40),V(354,i*40),.8f,grid);
            for(int r=60;r<=240;r+=60) Arc(Vector2.zero,r,1,grid);
            for(int i=0;i<6;i++) Land(i);
            for(int i=1;i<6;i++) Route(Sockets[i-1],Sockets[i],false);
            var home=V(-287,-25);
            Route(home,Sockets[0],true);
            Disc(home,13,Sea); Disc(home,7,Gold,4);
            Arc(Vector2.zero,75,1.5f,Hex(0xa18867));
            Disc(Vector2.zero,70,Sea); Peak(V(-27,-9),25); Peak(V(26,-8),27); Peak(V(0,-5),42);
            Disc(V(0,51),14,Gold); Disc(V(5,55),12,Sea);
            for(int i=0;i<6;i++) {
                var p=Sockets[i]; uint bit=1u<<i;
                var col=(inlaid&bit)!=0 ? Gold : (owned&bit)!=0?Hex(0x87e5da):i==0?Rose:Hex(0x8294a5);
                Disc(p,29,Sea);
                if(i==selected) Arc(p,34,2.5f,Gold);
                Arc(p,26,2,col);
                Crystal(p,15,col);
                if(((inlaid|owned)&bit)==0) Disc(p,8,Sea,4);
                if(i==0) for(int j=0;j<5;j++) Disc(p+V(20,20)+Dir(j*1.257f)*5,4,Rose,8);
            }
            var compass=V(312,202);
            Arc(compass,18,1,Gold);
            for(int k=0;k<4;k++){
                var v=Dir(k*Mathf.PI*.5f);
                Tri(compass+v*(k==1?32:22),compass+Vector2.Perpendicular(v)*5,compass-Vector2.Perpendicular(v)*5,k==1?Rose:Gold);
            }
        }
    }
}
