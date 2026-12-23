using System;
using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Combat;
using Luna.Player;
using Luna.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // T01 presentation. The map owner sends a safe centre, a radius and a
    // remaining interval. Nothing here awards credit or mutates health.
    public sealed class EmberTrialView : MonoBehaviour
    {
        LunaClient client;
        CombatClient combat;
        Transform shadow, sern, bind, beam, marker, wall;
        Animator guardian;
        Transform[] spears=new Transform[7];
        LineRenderer rim, tether;
        Light glow;
        AudioSource echo;
        Text label, caption;
        Image clock;
        Material teal, ice, gold, violet, dark, iron;
        readonly List<Material> owned=new List<Material>();
        uint state;
        float until, duration, nextPulse, warningAt, landed=-20, refresh;
        bool complete;
        public Vector3 Shelter {get; private set;}
        public uint Phase => state;
        public int Stage {get; private set;}
        public string Hint {get; private set;}="循着回声，靠近举盾的守卫";
        public string Counter => complete?"瑟恩获救":("黑钉  "+(Stage+1)+" / 3");

        Transform Node(string name,Transform parent,Vector3 offset)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false); t.localPosition=offset;
            return t;
        }
        Material Paint(Color col,bool bright=true)
        {
            var mat=new Material(Shader.Find(bright?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit")){color=col};
            if(mat.HasProperty("_Cull")) mat.SetFloat("_Cull",0);
            owned.Add(mat);
            return mat;
        }
        Transform Piece(Transform parent,Vector3 offset,Vector3 size,Material mat,PrimitiveType type=PrimitiveType.Cube)
        {
            var obj=GameObject.CreatePrimitive(type);
            var collider=obj.GetComponent<Collider>(); collider.enabled=false; Destroy(collider);
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition=offset; obj.transform.localScale=size;
            obj.GetComponent<Renderer>().sharedMaterial=mat;
            return obj.transform;
        }
        LineRenderer Circle(Transform parent,float radius,float y,float width,Material mat)
        {
            var r=Node("Moon arc",parent,Vector3.up*y).gameObject.AddComponent<LineRenderer>();
            r.loop=true; r.positionCount=72; r.widthMultiplier=width; r.useWorldSpace=false;
            r.sharedMaterial=mat;
            for(int i=0;i<72;i++) r.SetPosition(i,Quaternion.Euler(0,i*5,0)*Vector3.forward*radius);
            return r;
        }
        Text Copy(Transform root,string name,int size,Color color)
        {
            var t=LunaUiFactory.CreateText(root,name,"",size,FontStyle.Bold,TextAnchor.MiddleCenter,color);
            t.rectTransform.sizeDelta=new Vector2(780,52);
            t.raycastTarget=false;
            t.gameObject.AddComponent<Outline>().effectColor=new Color(.018f,.02f,.06f,.96f);
            return t;
        }
        public void Bind(LunaClient c,Transform hud)
        {
            client=c; combat=c.Combat;
            teal=Paint(new Color(.05f,.95f,1)); ice=Paint(new Color(.77f,1,1));
            gold=Paint(new Color(1,.68f,.15f)); violet=Paint(new Color(1,.13f,.52f));
            dark=Paint(new Color(.06f,.028f,.14f),false);
            iron=Paint(new Color(.08f,.19f,.31f),false);
            echo=gameObject.AddComponent<AudioSource>();
            echo.clip=Resources.Load<AudioClip>("Campaign/HammerEcho");
            echo.playOnAwake=false; echo.spatialBlend=0; echo.volume=.56f;
            label=Copy(hud,"Ember bearing",19,ice.color);
            caption=Copy(hud,"Ember call",23,ice.color);
            var top=caption.rectTransform;
            top.anchorMin=top.anchorMax=new Vector2(.5f,.77f); top.anchoredPosition=Vector2.zero;
            var bar=new GameObject("Spear clock",typeof(RectTransform),typeof(Image));
            bar.transform.SetParent(top,false); clock=bar.GetComponent<Image>();
            clock.rectTransform.sizeDelta=new Vector2(345,4);
            clock.rectTransform.anchoredPosition=Vector2.down*23;
            clock.raycastTarget=false;

            shadow=Node("Shield shadow",transform,Vector3.zero);
            rim=Circle(shadow,1,.095f,.055f,teal);
            Circle(shadow,.88f,.092f,.018f,ice);
            for(int i=0;i<12;i++) {
                var a=Quaternion.Euler(0,30*i,0);
                Piece(shadow,a*Vector3.forward*.76f+Vector3.up*.09f,new Vector3(.033f,.025f,i%3==0?.24f:.11f),ice).localRotation=a;
            }
            marker=Node("Sern and shield",transform,Vector3.zero);
            sern=Instantiate(Resources.Load<GameObject>("Campaign/TrialSern"),marker).transform;
            sern.localPosition=Vector3.zero; sern.localRotation=Quaternion.Euler(0,90,0);
            sern.localScale=Vector3.one*1.45f;
            foreach(var col in sern.GetComponentsInChildren<Collider>()) col.enabled=false;
            guardian=sern.GetComponentInChildren<Animator>();
            if(guardian) guardian.applyRootMotion=false;
            wall=Node("Oath shield",marker,new Vector3(.68f,1.45f,0));
            // Faceted moon shield faces the black spears coming from the far end.
            for(int i=-3;i<=3;i++) {
                float h=2.62f-Mathf.Abs(i)*.31f;
                var p=new Vector3(-i*i*.047f,.08f+Mathf.Abs(i)*.046f,i*.49f);
                Piece(wall,p,new Vector3(.17f,h,.5f),iron);
                foreach(float sign in new[]{-1f,1f})
                    Piece(wall,p+Vector3.up*h*.5f*sign,new Vector3(.2f,.075f,.5f),teal);
            }
            foreach(float sign in new[]{-1f,1f})
                Piece(wall,new Vector3(-.59f,.19f,sign*1.66f),new Vector3(.08f,1.72f,.08f),gold);
            bind=Node("Sern's bonds",marker,Vector3.zero);
            Circle(bind,1.05f,.43f,.052f,violet); Circle(bind,1.1f,1.45f,.035f,violet);
            tether=bind.gameObject.AddComponent<LineRenderer>();
            tether.widthMultiplier=.085f; tether.positionCount=3; tether.sharedMaterial=violet;
            glow=Node("Shield light",marker,new Vector3(-.6f,2,0)).gameObject.AddComponent<Light>();
            glow.range=7; glow.intensity=3; glow.color=teal.color;
            beam=Node("Black spear volley",transform,Vector3.zero);
            for(int i=0;i<spears.Length;i++) {
                var p=Node("Obsidian lance",beam,Vector3.zero);
                spears[i]=p;
                Piece(p,Vector3.up*2.45f,new Vector3(.115f,4.65f,.115f),dark);
                Piece(p,new Vector3(0,2.45f,.068f),new Vector3(.035f,4.35f,.035f),violet);
                Piece(p,new Vector3(0,2.45f,-.068f),new Vector3(.035f,4.35f,.035f),violet);
                Piece(p,Vector3.up*.51f,new Vector3(.39f,.8f,.39f),dark).localRotation=Quaternion.Euler(0,45,0);
                Piece(p,Vector3.up*.5f,new Vector3(.18f,.96f,.18f),violet).localRotation=Quaternion.Euler(0,45,0);
                p.localRotation=Quaternion.Euler(0,0,-51);
            }
            shadow.gameObject.SetActive(false); marker.gameObject.SetActive(false); beam.gameObject.SetActive(false);
            combat.EmberSignal+=OnCue;
            refresh=Time.unscaledTime+3;
        }
        void Knock(float pitch)
        {
            if (echo && echo.clip) { echo.pitch=pitch; echo.PlayOneShot(echo.clip); }
        }
        void OnCue(CombatTelegraphPush push)
        {
            if(!this || !client.InEmberTrial || complete) return;
            float left=Mathf.Max(0,(push.TriggerAtMs-push.ServerTimeMs)*.001f);
            bool changed=state!=push.SkillId || Mathf.Abs(Shelter.x-push.CenterX)>.3f;
            until=Time.unscaledTime+left;
            if(!changed) return;
            state=push.SkillId;
            duration=Mathf.Max(.1f,left);
            Shelter=new Vector3(push.CenterX,MoonVault.Floor,push.CenterZ);
            Stage=push.CenterX < -15 ? 0 : push.CenterX < -5 ? 1 : 2;
            shadow.position=Shelter; shadow.localScale=new Vector3(push.Radius,1,push.Radius);
            if(state!=2413 && state!=2415) marker.position=Shelter+new Vector3(1.93f,0,0);
            marker.gameObject.SetActive(true);
            tether.SetPosition(0,marker.position+Vector3.up*1.45f);
            tether.SetPosition(1,marker.position+new Vector3(1.55f,1.13f,.08f));
            tether.SetPosition(2,Shelter+new Vector3(4,2.35f,0));
            if(state==2412) {
                warningAt=Time.unscaledTime;
                nextPulse=warningAt+.42f; Knock(.74f);
                if(guardian) guardian.SetTrigger("Cast");
            } else if(state==2413 || state==2414 || state==2416) {
                landed=Time.unscaledTime;
                Knock(state==2413?1.42f:.52f);
            } else if(state==2415) Knock(1.7f);
            if(state==2413) combat.State.SelectedTargetId=push.CasterId;
        }
        void PointTo(Vector3 p,string text)
        {
            var cam=Camera.main;
            if(!cam) return;
            var v=cam.WorldToViewportPoint(p);
            if(v.z<0) v.x=v.x>.5f?0:1;
            bool off=v.z<0 || v.x<.16f || v.x>.84f;
            label.text=off ? (v.x<.5f?"◀  ":"▶  ")+text : text;
            label.rectTransform.anchorMin=label.rectTransform.anchorMax=
                new Vector2(Mathf.Clamp(v.x,.19f,.81f),off?.47f:Mathf.Clamp(v.y,.27f,.68f));
            label.rectTransform.anchoredPosition=Vector2.zero;
        }
        void Update()
        {
            if (!client || !client.InEmberTrial) return;
            if (!client.TryLastAcceptedPose(out var player)) return;
            float now=Time.unscaledTime;
            if(client.CampaignState?.StepId=="P03_LATCH") {
                if(!complete) {
                    complete=true; Knock(1.25f);
                    marker.gameObject.SetActive(true);
                    // Keep the cleared melee lane free when the captive turns to speak.
                    marker.position=new Vector3(2.93f,MoonVault.Floor,-7.15f);
                    var toPlayer=player-marker.position;
                    toPlayer.y=0;
                    sern.localRotation=toPlayer.sqrMagnitude>.05f ?
                        Quaternion.LookRotation(toPlayer) : Quaternion.Euler(0,180,0);
                    bind.gameObject.SetActive(false); shadow.gameObject.SetActive(false);
                    beam.gameObject.SetActive(false); clock.enabled=false;
                    wall.gameObject.SetActive(false);
                }
                Hint="三枚黑钉已碎，瑟恩获救\n点右上角返回旧哨所，松开木闩";
                caption.color=gold.color; caption.text="瑟恩：你母亲的锻印还在。跟我走后门！";
                PointTo(marker.position+Vector3.up*3.25f,"瑟恩 · 已获救");
                return;
            }
            if(!complete && now>refresh && (state==0 || now>until+3)) {
                refresh=now+5;
                _=client.RefreshCampaignAsync();
            }
            if (state==0 || complete) return;
            bool warn=state==2412, open=state==2413, hit=state==2414;
            float remain=Mathf.Max(0,until-now);
            float d=Vector2.Distance(new Vector2(player.x,player.z),new Vector2(Shelter.x,Shelter.z));
            bool safe=d<=shadow.localScale.x;
            if(warn && nextPulse>0 && now>nextPulse) { Knock(.87f); nextPulse=0; }
            shadow.gameObject.SetActive(!open && state!=2415);
            rim.widthMultiplier=.06f+.012f*Mathf.Sin(now*6);
            bind.gameObject.SetActive(!open && state!=2415);
            glow.color=open ? gold.color : teal.color;
            glow.intensity=3+.45f*Mathf.Sin(now*4);
            // After impact Sern steps aside and lowers the shield, keeping
            // the player and the exposed nail visible to a melee camera.
            float step=open || state==2415 ? Mathf.SmoothStep(0,1,(now-landed-.1f)/.32f) : 0;
            marker.position=Shelter+new Vector3(1.93f,0,step*3.1f);
            wall.localScale=Vector3.one*(1-.98f*step);
            wall.gameObject.SetActive(step<.99f);
            bool falling=now-landed<.57f;
            beam.gameObject.SetActive(warn || falling);
            if(warn || falling) for(int i=0;i<spears.Length;i++) {
                var line=spears[i];
                var aim=Shelter+new Vector3(2.5f,.55f+.36f*(i%3),(i-3)*1.48f);
                var approach=line.up*(warn?2.75f+1.2f*Mathf.Min(2,remain)+.09f*i:Mathf.Lerp(2.75f,0,(now-landed)*6));
                line.position=aim+approach;
            }
            clock.enabled=warn || open;
            clock.color=open?gold.color:safe?teal.color:violet.color;
            clock.rectTransform.sizeDelta=new Vector2(345*Mathf.Clamp01(remain/duration),4);
            caption.color=clock.color;
            if(open) {
                Hint="黑矛已被挡下！攻击发光的黑钉\n每枚黑钉需要单独破除";
                caption.text="破绽  ·  攻击黑钉    "+remain.ToString("0.0")+" 秒";
                PointTo(Shelter+new Vector3(4,3.3f,0),"黑钉 · 可攻击");
            } else if (state==2415) {
                Hint="黑钉破碎！跟随新的盾影"; caption.text="封印崩解"; label.text="";
            } else {
                PointTo(Shelter+Vector3.up*.43f,"盾影  ·  "+Mathf.CeilToInt(d)+" 米");
                Hint=warn ? (safe?"保持站位，等黑矛落下":"快进蓝圈！盾后才能破除封印") :
                    hit?"避开黑矛还不够，躲在盾后才能破封":state==2416?"试炼失败，复活后从第一枚重试":"瑟恩：听到两声敲盾，就来我身后！";
                caption.text=warn?(safe?"盾影庇护":"黑矛将至  ·  躲进蓝圈")+"    "+remain.ToString("0.0")+" 秒":
                    state==2416?"重新集结":hit?"未能破封":"靠近瑟恩的盾影";
            }
        }
        void OnDestroy()
        {
            if(combat!=null) combat.EmberSignal-=OnCue;
            if(label) Destroy(label.gameObject);
            if(caption) Destroy(caption.gameObject);
            foreach(var mat in owned) if(mat) Destroy(mat);
        }
    }
}
