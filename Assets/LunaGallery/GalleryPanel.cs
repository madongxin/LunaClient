using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace Luna.Gallery
{
    public sealed partial class MoonGallery
    {
        Font font;
        Texture2D panel;
        Canvas canvas;
        RectTransform page;
        Vector2 layout;
        int state = -1;
        static readonly Color Ivory = new Color(1,.968f,.866f);
        static readonly Color Gold = new Color(1,.816f,.485f);
        static readonly Color Muted = new Color(.69f,.79f,.87f);
        static readonly Color Ink = new Color(.055f,.075f,.13f);
        static readonly Color Pale = new Color(.94f,.80f,.53f,.42f);
        static readonly Color Base = new Color(.15f,.23f,.33f,.75f);
        static readonly string[] Roles = {"剑士","弓箭手","魔法师"};
        static readonly string[] RoleEn = {"VANGUARD","RANGER","ARCANIST"};

        // 使用相机 Canvas，让编辑器验收截图也能覆盖交互界面。
        void SetupType()
        {
            if(!EventSystem.current)
                new GameObject("Gallery Input",typeof(EventSystem),typeof(StandaloneInputModule));
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},32);
            var go=new GameObject("Moonlight",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            canvas=go.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=lens;
            canvas.planeDistance=.45f;

            panel=new Texture2D(1,96,TextureFormat.RGBA32,false);
            panel.wrapMode=TextureWrapMode.Clamp;
            for(int y=0;y<96;y++) panel.SetPixel(0,y,Color.Lerp(new Color(.025f,.052f,.102f,.98f),new Color(.06f,.115f,.20f,.95f),y/95f));
            panel.Apply();
        }
        RectTransform RectNode(string name,Rect r)
        {
            var rt=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rt.SetParent(page,false);
            rt.anchorMin=rt.anchorMax=new Vector2(0,1);
            rt.pivot=new Vector2(.5f,.5f);
            rt.sizeDelta=r.size;
            rt.anchoredPosition=new Vector2(r.center.x,-r.center.y);
            return rt;
        }
        void Text(Rect r,string value,int size,Color color,bool bold=false,TextAnchor align=TextAnchor.MiddleCenter)
        {
            TextLabel(r,value,size,color,bold,align);
        }
        Text TextLabel(Rect r,string value,int size,Color color,bool bold,TextAnchor align)
        {
            var label=RectNode(value,r).gameObject.AddComponent<UnityEngine.UI.Text>();
            label.font=font;
            label.alignment=align;
            label.fontSize=size;
            label.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            label.color=color;
            label.text=value;
            label.raycastTarget=false;
            label.horizontalOverflow=HorizontalWrapMode.Overflow;
            label.verticalOverflow=VerticalWrapMode.Overflow;
            if(size>=20)
            {
                var sh=label.gameObject.AddComponent<Shadow>();
                sh.effectColor=new Color(0,0,0,.45f);
                sh.effectDistance=new Vector2(1,-2);
            }
            return label;
        }
        void Plate(Rect r)
        {
            var bg=RectNode("Panel",r).gameObject.AddComponent<RawImage>();
            bg.texture=panel;
            bg.raycastTarget=false;
        }
        void Fill(Rect r,Color c)
        {
            var img=RectNode("Rule",r).gameObject.AddComponent<Image>();
            img.color=c;
            img.raycastTarget=false;
        }
        void Box(Rect r,Color c)
        {
            Fill(new Rect(r.x,r.y,r.width,1),c);
            Fill(new Rect(r.x,r.yMax-1,r.width,1),c);
            Fill(new Rect(r.x,r.y,1,r.height),c);
            Fill(new Rect(r.xMax-1,r.y,1,r.height),c);
        }
        void Ornament(float x,float y,float w)
        {
            Fill(new Rect(x-w/2,y,w/2-14,1),Pale);
            Fill(new Rect(x+14,y,w/2-14,1),Pale);
            var gem=RectNode("Star",new Rect(x-4,y-4,8,8));
            gem.localRotation=Quaternion.Euler(0,0,45);
            var img=gem.gameObject.AddComponent<Image>();
            img.color=Gold;
            img.raycastTarget=false;
        }
        void Button(string id,UnityAction click,float x,float y,float width,float height,string label,bool active=false,bool strong=false,int size=17)
        {
            var r=new Rect(x,y,width,height);
            var bg=RectNode(id,r).gameObject.AddComponent<Image>();
            bg.color=strong ? Gold:active ? new Color(.19f,.31f,.43f) : Base;
            var button=bg.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic=bg;
            var tint=button.colors;
            tint.highlightedColor=new Color(1.25f,1.3f,1.4f);
            tint.fadeDuration=.09f;
            button.colors=tint;
            button.onClick.AddListener(click);
            Box(r,active || strong ? Gold : new Color(.67f,.79f,.88f,.24f));
            if(active) Fill(new Rect(r.x+1,r.y+1,3,r.height-2),Gold);
            Text(r,label,size,strong ? Ink:active ? Gold:Ivory,strong || active);
        }
        void RefreshPanel()
        {
            if(!canvas) SetupType();
            float scale=Mathf.Max(.01f,Mathf.Min(lens.pixelWidth/1280f,lens.pixelHeight/720f));
            canvas.scaleFactor=scale;
            var area=new Vector2(lens.pixelWidth/scale,lens.pixelHeight/scale);
            int next=(Welcome?100:0)+Selected*2+(Alternate?1:0)+cast*200;
            if (state==next && area==layout) return;
            if (page) {page.gameObject.SetActive(false);Destroy(page.gameObject);}
            state=next;
            layout=area;
            page=(RectTransform)new GameObject("Controls",typeof(RectTransform)).transform;
            page.SetParent(canvas.transform,false);
            page.anchorMin=Vector2.zero;
            page.anchorMax=Vector2.one;
            page.sizeDelta=Vector2.zero;
            float w=area.x,h=area.y;
            float mid=w/2;
            float t=(h-720)*.5f;
            if(Welcome)
            {
                Plate(new Rect(0,h-124,w,124));
                Text(new Rect(0,t+22,w,31),"L  U  N  A     W  O  R  L  D",20,Gold,true);
                Text(new Rect(0,t+53,w,70),"月 轮 之 约",48,Ivory,true);
                Ornament(mid,t+132,300);
                Text(new Rect(0,t+142,w,29),"月光营地    /    英雄与魔物图鉴",17,Ivory);
                Button("Login",()=>Open(false),mid-162,h-105,324,53,"离 线 登 录     ›",false,true,21);
                Text(new Rect(0,h-49,w,34),"本地展示    ·    不连接服务器    ·    不写入存档",15,Muted);
            }
            else
            {
                Plate(new Rect(0,0,w,66));
                Fill(new Rect(0,65,w,1),Pale);
                Text(new Rect(34,0,275,65),"L U N A   /   月光营地",21,Gold,true,TextAnchor.MiddleLeft);
                Button("Heroes",()=>ChangeMode(false,Hero?Selected:0),mid-241,11,152,43,"选择角色",Hero && !Trial);
                Button("Trial",()=>ChangeMode(true,Hero?Selected:0),mid-76,11,152,43,"战斗试炼",Trial,!Trial);
                Button("Bestiary",()=>ChangeMode(false,Heroes),mid+89,11,152,43,"魔物图鉴",!Hero);
                Button("Return",()=>Open(true),w-164,13,132,39,"返回登录",false,false,16);
                float x=w-410,y=t+90;
                var b=new Rect(x,y,380,604);
                Plate(b);
                Box(b,Pale);
                Box(new Rect(x+5,y+5,370,594),new Color(.68f,.84f,1,.12f));
                x+=24;
                Text(new Rect(x,y+19,332,26),Hero ? "H E R O E S    /    0"+(Selected+1) : Selected==roster.Length-1 ? "B O S S    /    月轮圣殿" : "B E S T I A R Y    /    0"+(Selected-Heroes+1),14,Gold,true);
                Text(new Rect(x,y+47,332,49),Current.title,31,Ivory,true);
                Text(new Rect(x,y+94,332,27),Current.caption,16,Muted);
                Ornament(x+166,y+135,324);
                if(Hero)
                {
                    for (int row=0;row<3;row++)
                    {
                        float yy=y+149+row*48;
                        Text(new Rect(x,yy,118,25),Roles[row],18,row==Job ? Gold:Ivory,true,TextAnchor.MiddleLeft);
                        Text(new Rect(x,yy+22,118,21),RoleEn[row],11,Muted,false,TextAnchor.MiddleLeft);
                        for(int sex=0;sex<2;sex++)
                            { int id=row*2+sex; Button("Select"+id,()=>Select(id),x+120+sex*109,yy,103,40,sex==0 ? "男":"女",Selected==id); }
                    }
                    Text(new Rect(x,y+296,198,42),(Job==1?BirchBow:Alternate)?Current.alt:Current.weapon,17,Ivory,true,TextAnchor.MiddleLeft);
                    Button("Swap",Swap,x+207,y+296,125,41,"换武器  Q",false,false,16);
                }
                else
                {
                    for(int i=Heroes;i<roster.Length;i++)
                    {
                        int n=i-Heroes;
                        int id=i; Button("Select"+id,()=>Select(id),x+(n%2)*170,y+158+55*(n/2),162,46,roster[id].title,Selected==id,false,16);
                    }
                    Text(new Rect(x,y+351,332,44),Current.kind,18,Gold,true);
                }
                if(Hero)
                {
                    Ornament(x+166,y+349,324);
                    Text(new Rect(x,y+357,200,31),"职业技能    /    1 – 6",15,Gold,true,TextAnchor.MiddleLeft);
                    Button("Audio",ToggleAudio,x+220,y+357,112,29,muted?"音效关   M":"音效开   M",false,false,14);
                    for(int k=0;k<SkillCount;k++)
                    {
                        int n=k+1;
                        float xx=x+(k%2)*171, yy=y+395+(k/2)*49;
                        var entry=Book[Job,k];
                        Button("Act"+n,()=>Act(n),xx,yy,161,42,n+"   "+entry.title,cast==n,k==5 && cast!=n,16);
                    }
                    Text(new Rect(x,y+546,332,35),cast==0 ? (Trial?"1–6  施放技能    ·    R  重置目标":"点击技能或按数字键演示") :
                        categories[cast-1]+"   ·   "+Skill.detail,15,cast==0?Muted:Gold,cast!=0);
                }
                else
                {
                    Ornament(x+166,y+421,324);
                    Text(new Rect(x,y+434,332,29),"动作演示",15,Muted);
                    Button("Act1",()=>Act(1),x,y+473,161,47,"1   "+Current.first,cast==1);
                    Button("Act2",()=>Act(2),x+171,y+473,161,47,"2   "+Current.second,cast==2);
                    Button("Confirm",()=>Act(2),x,y+535,332,45,"演示招牌动作",false,true,17);
                }
                if(Trial){TrialPanel((w-410)*.5f,h);return;}
                float cx=w*.365f;
                Plate(new Rect(cx-242,h-66,484,44));
                Text(new Rect(cx-242,h-66,484,44),"拖动旋转     /     滚轮缩放     /     ←   切换   →",16,Ivory);
            }
        }
    }
}
