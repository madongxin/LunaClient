using UnityEngine;
using UnityEngine.UI;

namespace Luna.Gallery
{
    public sealed partial class MoonGallery
    {
        public AnimationClip[] reactions,defeats;
        public GalleryRecording[] recordings;
        public Transform platform,grove;
        public bool Trial {get;private set;}
        public int OpponentHP=>foe?.Health??0;
        public int OpponentMax=>foe?.maximum??0;
        public int TrialHits {get;private set;}
        public int Defeated {get;private set;}
        public int TargetIndex {get;private set;}=2;
        GalleryOpponent foe;
        // 仅供本地图鉴展示，数值不读取角色存档。第五格防御或位移没有伤害。
        static readonly int[,] previewDamage={
            {145,153,378,102,0,272},
            {133,325,116,104,0,810},
            {137,337,117,351,0,269}
        };
        float trailing,comboTime;
        int combo,damage;
        RectTransform healthNow,healthLag;
        Text hpText,stats;
        const int Slots=8;
        readonly Text[] numbers=new Text[Slots];
        readonly Vector3[] startPoint=new Vector3[Slots];
        readonly float[] born=new float[Slots];
        int cursor;
        Transform floating;
        static readonly string[] shortNames={"史莱姆","岩甲龟","卫兵","巫妖","龙兽","古龙 BOSS"};

        void ChangeMode(bool trial,int index)
        {
            Trial=trial;
            if(!trial)CloseOpponent();
            else Defeated=0;
            platform.localPosition=trial?new Vector3(1.2f,0,0):Vector3.zero;
            platform.localScale=trial?new Vector3(1.55f,1,1.55f):Vector3.one;
            grove.gameObject.SetActive(!trial);
            Select(index);
            state=-1;
        }
        void CloseOpponent()
        {
            foe?.Dispose();
            foe=null;
            ClearNumbers();
        }
        void LoadTarget(int id)
        {
            if(!Trial || id<0 || id>=shortNames.Length)return;
            if(Acting)FinishSkill();
            StopFx();
            bool changed=foe==null || id!=TargetIndex;
            if(changed)
            {
                CloseOpponent();
                foe=new GalleryOpponent(roster[Heroes+id],id,reactions[id],defeats[id]);
            }
            else foe.Reset();
            TargetIndex=id;
            sound.Enter(id,changed && !muted);
            TrialHits=combo=damage=0;
            trailing=1;
            ClearNumbers();
            state=-1;
        }
        void TickTarget()
        {
            if(foe==null)return;
            foe.Tick(Time.deltaTime);
            if(foe.DeathTime>=2.45f && !Acting)LoadTarget(TargetIndex);
            comboTime-=Time.deltaTime;
            if(comboTime<=0)combo=0;
        }
        void ResolveHit()
        {
            if(Trial && cast==5)
            {
                FloatText(Job==1?"闪避":Job==2?"护盾":"格挡",pivot.position+Vector3.up*1.93f,new Color(.54f,1,.93f),24);
            }
            if(Trial && foe.Dead)return;
            bool critical=false,kill=false;
            if(Trial && cast!=5)
            {
                TrialHits++;
                combo++;
                comboTime=2.6f;
                critical=TrialHits%5==0;
                int amount=previewDamage[Job,cast-1];
                amount=foe.Damage(critical?amount*3/2:amount);
                damage+=amount;
                kill=foe.Dead;
                FloatText(critical?"暴击  "+amount:amount.ToString(),foe.Center+Vector3.up*.59f,
                    critical?new Color(1,.65f,.12f):Ivory,critical?43:34);
                if(kill)
                {
                    Defeated++;
                    FloatText(TargetIndex==5?"首领击破":"击  破",foe.Center+Vector3.up*.14f,Gold,35);
                }
            }
            shake=kill?1.24f:critical?1:cast==6?1:cast==1?.35f:cast==5?.26f:.63f;
            kickTime=0;
            flash=shake;
            if(!muted)sound.Strike(Job,cast,Heroine,HitCount,critical,kill,Trial?TargetIndex:-1,
                Trial && foe.Health*2<=foe.maximum);
        }
        void TrialPanel(float x,float h)
        {
            float left=x-270;
            Plate(new Rect(left,82,540,77));
            Box(new Rect(left,82,540,77),Pale);
            Text(new Rect(left+16,87,270,28),(TargetIndex==5?"BOSS    ":"试炼    ")+roster[Heroes+TargetIndex].title,18,Gold,true,TextAnchor.MiddleLeft);
            hpText=TextLabel(new Rect(left+285,87,238,28),"",16,Ivory,true,TextAnchor.MiddleRight);
            Fill(new Rect(left+16,117,508,10),Ink);
            healthLag=Bar(left+16,117,Gold);
            healthNow=Bar(left+16,117,TargetIndex==5?new Color(.95f,.16f,.22f):new Color(.98f,.39f,.14f));
            stats=TextLabel(new Rect(left+12,128,516,27),"",14,Muted,false,TextAnchor.MiddleCenter);
            Plate(new Rect(x-362,h-72,724,56));
            for(int i=0;i<6;i++)
            {
                int id=i;
                Button("Target"+id,()=>LoadTarget(id),x-352+id*98,h-63,93,38,shortNames[i],id==TargetIndex,false,id==5?14:16);
            }
            Button("ResetTarget",()=>LoadTarget(TargetIndex),x+242,h-63,110,38,"重置  R",false,true,15);
        }
        RectTransform Bar(float x,float y,Color color)
        {
            var strip=RectNode("Health",new Rect(x,y,508,10));
            strip.pivot=new Vector2(0,.5f);
            strip.anchoredPosition=new Vector2(x,-y-5);
            var image=strip.gameObject.AddComponent<Image>();
            image.color=color;
            image.raycastTarget=false;
            return strip;
        }
        void ClearNumbers()
        {
            foreach(var n in numbers) if(n)n.gameObject.SetActive(false);
        }
        void FloatText(string value,Vector3 point,Color color,int size)
        {
            // 独立于每次切换技能重建的菜单，连续施法时仍能读到上一击的数字。
            if(!floating)
            {
                var layer=new GameObject("Hit numbers",typeof(RectTransform));
                floating=layer.transform;
                floating.SetParent(canvas.transform,false);
                var rt=(RectTransform)floating;
                rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.sizeDelta=Vector2.zero;
            }
            int i=cursor++%Slots;
            if(!numbers[i])
            {
                var n=TextLabel(new Rect(0,0,250,62),"",size,color,true,TextAnchor.MiddleCenter);
                n.transform.SetParent(floating,false);
                n.gameObject.name="Combat number";
                var outline=n.gameObject.AddComponent<Outline>();
                outline.effectColor=new Color(.085f,.026f,.028f,.98f);
                outline.effectDistance=new Vector2(2,-2);
                numbers[i]=n;
            }
            var label=numbers[i];
            label.gameObject.SetActive(true);
            label.text=value;label.fontSize=size;label.color=color;
            startPoint[i]=point;
            born[i]=Time.time;
        }
        int displayedHP=-1,displayedCombo=-1;
        Text lastHp;
        void PresentTrial()
        {
            if(!Trial || !hpText || !healthNow || !stats)return;
            float fraction=(float)OpponentHP/OpponentMax;
            trailing=Mathf.MoveTowards(trailing,fraction,Time.deltaTime*.38f);
            healthNow.localScale=new Vector3(fraction,1,1);
            healthLag.localScale=new Vector3(trailing,1,1);
            if(lastHp!=hpText || displayedHP!=OpponentHP || displayedCombo!=combo)
            {
                hpText.text=foe.Dead?"已击破   ·   即将重生":OpponentHP+"  /  "+OpponentMax;
                stats.text=combo+" 连击      /      本轮伤害  "+damage+"      /      击破  "+Defeated+"      ·      离线试炼";
                displayedHP=OpponentHP;displayedCombo=combo;lastHp=hpText;
            }
            if(!floating)return;
            floating.SetAsLastSibling();
            for(int i=0;i<Slots;i++)
            {
                var n=numbers[i];
                if(!n || !n.gameObject.activeSelf)continue;
                float t=(Time.time-born[i])/.95f;
                if(t>=1){n.gameObject.SetActive(false);continue;}
                var v=lens.WorldToViewportPoint(startPoint[i]);
                float dx=(i%2==0?1:-1)*(27+65*t);
                float x=Mathf.Clamp(v.x*layout.x+dx,100,layout.x-506);
                float y=Mathf.Clamp((1-v.y)*layout.y-117*t,181,layout.y-104);
                n.rectTransform.anchoredPosition=new Vector2(x,-y);
                n.transform.localScale=Vector3.one*(1+.32f*Mathf.Exp(-t*9));
                var c=n.color;c.a=Mathf.Clamp01((1-t)*3.5f);n.color=c;
            }
        }
    }
}
