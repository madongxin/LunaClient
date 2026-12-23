using System;
using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Campaign;
using Luna.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // Personal reconstruction from the old wristguard. It is never a damageable
    // world entity and cannot advance a quest without a server receipt.
    public sealed class HoofWorld : MonoBehaviour
    {
        LunaClient client;
        Transform canvas, sites, trunk, echo, wagon, watch, farmer, roots, ambush;
        readonly Transform[] prints=new Transform[3];
        readonly LineRenderer[] marks=new LineRenderer[7];
        readonly List<Material> paints=new List<Material>();
        readonly Vector3[] p=new Vector3[7];
        Terrain[] tiles;
        Material ink, rose, gold, mint, bark, red, grass, ivory;
        LineRenderer aim, shock;
        Vector3 tree, chargeFrom;
        Animator boar;
        RectTransform choice, speech;
        Button ridge, tower;
        Text subtitle, routeName, routeHint, tag;
        AudioSource sound;
        CampaignSnapshot prev;
        float until, impact=-20;
        bool hit, cry;
        int lane;
        public ulong Owner {get;private set;}

        Material Paint(Color tint,bool flat=false) {
            var m=new Material(Shader.Find(flat?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit")){color=tint};
            if(m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",.07f);
            paints.Add(m);return m;
        }
        Vector3 Land(Vector3 v) {
            foreach(var t in tiles) {
                if(!t || !t.terrainData) continue;
                var d=v-t.transform.position;var size=t.terrainData.size;
                if(d.x>=0 && d.x<size.x && d.z>=0 && d.z<size.z) {
                    v.y=t.transform.position.y+t.SampleHeight(v);break;
                }
            }
            return v;
        }
        Anchor Spot(string id)=>Array.Find(client.Chapter.anchors,a=>a.id==id);
        Transform Group(Transform parent,string id,Vector3 world) {
            var obj=new GameObject(id).transform;obj.SetParent(parent,false);
            obj.position=world; return obj;
        }
        Transform Model(Transform parent,GameObject prefab,Vector3 at,float yaw,float scale) {
            var t=Instantiate(prefab,at,Quaternion.Euler(0,yaw,0),parent).transform;
            t.localScale*=scale;
            foreach(var col in t.GetComponentsInChildren<Collider>()) col.enabled=false;
            var animator=t.GetComponentInChildren<Animator>();
            if(animator) animator.applyRootMotion=false;
            return t;
        }
        Transform Piece(Transform parent,PrimitiveType kind,Material mat,Vector3 center,Vector3 scale) {
            var o=GameObject.CreatePrimitive(kind);
            var col=o.GetComponent<Collider>();col.enabled=false;Destroy(col);
            var t=o.transform;t.SetParent(parent,false);t.localPosition=center;t.localScale=scale;
            o.GetComponent<Renderer>().sharedMaterial=mat;return t;
        }
        void Limb(Transform parent,Vector3 a,Vector3 b,float r,Material m) {
            var t=Piece(parent,PrimitiveType.Cylinder,m,(a+b)*.5f,new Vector3(r,(b-a).magnitude*.52f,r));
            t.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);
        }
        LineRenderer Ring(Transform root,Vector3 center,float radius,Material m) {
            var line=Group(root,"Trail mark",center).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace=false;line.loop=true;line.positionCount=52;line.widthMultiplier=.055f;
            line.sharedMaterial=m;
            for(int i=0;i<52;i++) {
                var pt=Land(center+Quaternion.Euler(0,i*360f/52,0)*Vector3.forward*radius);
                line.SetPosition(i,pt-center+Vector3.up*.105f);
            }
            return line;
        }
        void Print(int i,Anchor a) {
            var root=prints[i]=Group(sites,a.id,p[i]);
            root.rotation=Quaternion.Euler(0,a.yaw,0);
            for(int j=-1;j<=1;j++) {
                var basePos=Land(root.TransformPoint(new Vector3(.15f*(j==0?1:-1),0,j*.86f)));
                foreach(int k in new[]{-1,1}) {
                    var t=Piece(root,PrimitiveType.Sphere,ink,root.InverseTransformPoint(basePos)+
                        new Vector3(.145f*k,.055f,0),new Vector3(.21f,.125f,.59f));
                    t.localRotation=Quaternion.Euler(0,-k*11,0);
                }
            }
            if(i==1) {
                Limb(root,new Vector3(-1,0,0),new Vector3(-.95f,1.4f,0),.54f,bark);
                for(int n=0;n<3;n++) Limb(root,new Vector3(-1.17f,.55f+n*.16f,-.23f),
                    new Vector3(-.81f,.78f+n*.16f,-.23f),.044f,gold);
            }
            for(int n=0;n<(i==2?12:3);n++) {
                float a0=n*2.4f;
                var offset=new Vector3(.8f*Mathf.Cos(a0),.12f,.7f*Mathf.Sin(a0));
                Piece(root,PrimitiveType.Sphere,rose,offset,new Vector3(.11f,.055f,.24f)).localRotation=Quaternion.Euler(0,n*71,0);
            }
        }
        void BuildGrove() {
            tree=Land(Spot("DRY_TRUNK").Position);
            trunk=Group(sites,"Split ash",tree);
            Limb(trunk,new Vector3(0,-.25f,0),new Vector3(.26f,3.3f,0),.77f,bark);
            Limb(trunk,new Vector3(.22f,3.16f,0),new Vector3(-.54f,5.1f,.11f),.42f,bark);
            Limb(trunk,new Vector3(.23f,2.35f,0),new Vector3(1.59f,3.95f,.16f),.36f,bark);
            Limb(trunk,new Vector3(1.5f,3.86f,.16f),new Vector3(1.46f,4.66f,.23f),.19f,bark);
            Limb(trunk,new Vector3(.2f,2.17f,0),new Vector3(-1.62f,3.02f,0),.32f,bark);
            for(int i=0;i<6;i++) Limb(trunk,new Vector3(0,.68f,0),Quaternion.Euler(0,60*i,0)*Vector3.forward*1.52f,.36f,bark);
            for(int i=0;i<3;i++) Limb(trunk,new Vector3(-.23f,1+i*.26f,-.26f),new Vector3(.36f,1.31f+i*.26f,-.29f),.072f,gold);
            var root=Group(sites,"Echo root",p[3]);
            Limb(root,Vector3.zero,Vector3.up*.69f,.88f,bark);
            Limb(root,Vector3.up*.68f,Vector3.up*.73f,.75f,ivory);
            Limb(root,Vector3.up*.73f,Vector3.up*.78f,.49f,ink);
            var resident=GameObject.Find("Miller") ?? GameObject.Find(StoryPlacement.CourierModel);
            var npc=Array.Find(client.Chapter.npcs,n=>n.id=="ORCHARD");
            farmer=Model(sites,resident?resident:Resources.Load<GameObject>("Campaign/TrialSern"),
                Land(Spot(npc.anchor).Position),Spot(npc.anchor).yaw,1);
            farmer.name="Orchard keeper";
            chargeFrom=Land(p[3]+Vector3.back*6);
            echo=Model(sites,Resources.Load<GameObject>("Campaign/RescueBoar"),chargeFrom,0,.89f);
            boar=echo.GetComponentInChildren<Animator>();
            echo.name="Wristguard echo";echo.gameObject.SetActive(false);
            aim=Group(sites,"Charge sight",chargeFrom).gameObject.AddComponent<LineRenderer>();
            aim.positionCount=2;aim.widthMultiplier=.17f;
            aim.sharedMaterial=red;aim.enabled=false;
            shock=Ring(sites,tree,1,gold);shock.enabled=false;
        }
        void BuildRoute() {
            watch=Group(transform,"Old watch",p[5]);
            Model(watch,Resources.Load<GameObject>("Campaign/RescueLanternPost"),Land(p[5]+Vector3.left*1.8f),105,1);
            Model(watch,Resources.Load<GameObject>("Campaign/RescueWoodFence"),Land(p[5]+Vector3.forward*2),180,.75f);
            wagon=Group(transform,"Blossom wagon",p[6]);
            var cart=Group(wagon,"Axle",Land(p[6]+Vector3.forward*2.3f));
            cart.rotation=Quaternion.Euler(0,45,0);
            Model(cart,Resources.Load<GameObject>("Campaign/RescueCart"),cart.position,45,1.2f);
            var whites=GameObject.Find("Wildflowers_White");
            var yellows=GameObject.Find("FlowerClump_Yellow");
            for(int i=0;i<20;i++) {
                var t=new Vector3((i%4-1.5f)*.36f,1.2f+.16f*Mathf.Cos(i*1.72f),(i/4-2)*.38f);
                Piece(cart,PrimitiveType.Sphere,grass,t,new Vector3(.52f,.48f,.5f));
                if(i%3==1 && whites && yellows) {
                    Model(cart,i%2==0?whites:yellows,cart.TransformPoint(t+Vector3.up*.11f),i*71,.84f);
                } else {
                    var bud=Group(cart,"Orchard bloom",cart.TransformPoint(t+Vector3.up*.22f));
                    bud.localRotation=Quaternion.Euler(i%2==0?37:-31,i*77,i%3==0?-28:24);
                    for(int j=0;j<5;j++) {
                        var angle=Quaternion.Euler(0,j*72,0);
                        var petal=Piece(bud,PrimitiveType.Sphere,i%3==0?ivory:rose,angle*Vector3.forward*.13f,new Vector3(.17f,.095f,.25f));
                        petal.localRotation=angle*Quaternion.Euler(-20,0,0);
                    }
                    Piece(bud,PrimitiveType.Sphere,gold,Vector3.up*.045f,Vector3.one*.124f);
                }
            }
            roots=Group(cart,"Binding roots",cart.position);
            foreach(int side in new[]{-1,1}) {
                for(int n=0;n<3;n++) {
                    var v=new Vector3(side*(.84f+n*.09f),.65f,n*.33f-.36f);
                    Limb(roots,new Vector3(side*1.98f,-.05f,n-.8f),v,.18f,bark);
                    Limb(roots,v,new Vector3(side*.67f,1,n*.55f-.33f),.12f,grass);
                }
            }
            ambush=Group(transform,"Scouting silhouettes",p[6]);
            foreach(int sign in new[]{-1,1}) {
                var pos=Land(p[6]+new Vector3(sign*3,0,-7));
                var shadow=Model(ambush,Resources.Load<GameObject>("Campaign/RescueBoar"),pos,sign*-32,.83f);
                foreach(var mesh in shadow.GetComponentsInChildren<SkinnedMeshRenderer>()) mesh.sharedMaterial=ink;
                Ring(ambush,pos,1.7f,red);
            }
        }
        Text Label(Transform parent,string name,int size,Color color) {
            var t=LunaUiFactory.CreateText(parent,name,"",size,FontStyle.Bold,TextAnchor.MiddleCenter,color,false);
            t.raycastTarget=false;return t;
        }
        Button RouteButton(bool scout) {
            var b=LunaUiFactory.CreateButton(choice,scout?"ViaWatch":"ViaRidge",scout?"旧岗 · 侦察":"田埂 · 快捷",
                LunaTheme.Part.Button,new Vector2(152,39),()=> {
                    if(client && client.CampaignState?.StepId=="C102_MEET" && client.Investigation!=null) {
                        client.Investigation.Choose(scout);
                        Say(scout?"绕道旧岗   ·   在灯柱旁查看伏兵":"穿过田埂   ·   直奔花车求救处",2);
                    }
                },16);
            LunaUiFactory.SetAnchorTopLeft(b.GetComponent<RectTransform>(),scout?186:17,-46,152,39);
            return b;
        }
        public void Bind(LunaClient c,Transform ui) {
            client=c;Owner=c.Session.PlayerId;canvas=ui;tiles=Terrain.activeTerrains;
            ink=Paint(new Color(.2f,.08f,.06f));bark=Paint(new Color(.41f,.205f,.12f));
            rose=Paint(new Color(1,.37f,.54f));ivory=Paint(new Color(1,.83f,.64f));grass=Paint(new Color(.23f,.37f,.13f));
            gold=Paint(new Color(1,.69f,.19f),true);mint=Paint(new Color(.25f,1,.89f),true);red=Paint(new Color(1,.19f,.12f),true);
            sites=Group(transform,"Investigation",Vector3.zero);
            for(int i=0;i<7;i++) {
                var item=Array.Find(c.Chapter.interactions,k=>k.id==HoofPlan.Keys[i]);
                var a=Spot(item.anchor);p[i]=Land(a.Position);
                if(i<3) Print(i,a);
                marks[i]=Ring(i<5?sites:transform,p[i],i<3?1.26f:i==6?2.8f:1.45f,gold);
            }
            BuildGrove(); BuildRoute();
            choice=LunaUiFactory.CreatePanel(canvas,"OrchardRoute",LunaTheme.Part.PanelRunestone,new Vector2(356,130),false);
            LunaUiFactory.SetAnchorTopLeft(choice,18,-278,356,130);
            routeName=Label(choice,"Road",18,LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(routeName.rectTransform,6,-6,344,34);
            routeHint=Label(choice,"Hint",15,Color.white);
            LunaUiFactory.SetAnchorTopLeft(routeHint.rectTransform,4,-89,348,32);
            ridge=RouteButton(false);tower=RouteButton(true);
            speech=LunaUiFactory.CreatePanel(canvas,"FieldNotes",LunaTheme.Part.PanelRunestone,new Vector2(666,76),false);
            LunaUiFactory.SetAnchorBottomCenter(speech,0,145,666,76);
            subtitle=Label(speech,"Line",19,LunaTheme.Gold);
            LunaUiFactory.Stretch(subtitle.rectTransform,10,6,10,6);
            tag=Label(canvas,"FieldTag",17,LunaTheme.Gold);
            tag.rectTransform.sizeDelta=new Vector2(300,40);
            tag.gameObject.AddComponent<Outline>().effectColor=Color.black;
            sound=gameObject.AddComponent<AudioSource>();
            sound.playOnAwake=false;sound.spatialBlend=0;sound.clip=Resources.Load<AudioClip>("Campaign/HammerEcho");
        }
        void Say(string line,float seconds=4.2f) {
            subtitle.text=line;until=Time.unscaledTime+seconds;
        }
        void Chime(float pitch) { if(sound.clip) { sound.pitch=pitch;sound.Play(); } }
        void Mark(Vector3 pos,string label) {
            var cam=Camera.main;var v=cam?cam.WorldToViewportPoint(pos):Vector3.zero;
            tag.enabled=v.z>0 && v.x>.09f && v.x<.9f && v.y>.22f && v.y<.91f;
            if(!tag.enabled) return;
            tag.text=label;
            tag.rectTransform.anchorMin=tag.rectTransform.anchorMax=new Vector2(v.x,v.y);
            tag.rectTransform.anchoredPosition=Vector2.zero;
        }
        void Changed(CampaignSnapshot s,float now) {
            bool Added(string key)=>prev!=null && !prev.Flags.Contains(key) && s.Flags.Contains(key);
            if(Added("READ_MUD")) Say("泥里有两道深槽。獠兽一路急奔，没在这里转向。");
            if(Added("READ_BARK")) Say("裂口上挂着一束红鬃。\n果农说，獠兽冲起来就刹不住。");
            if(Added("READ_BLOOM")) Say("花瓣压在蹄印最深处。它刚从春樱溪谷来！");
            if(Added("CALL_ECHO")) {
                Chime(.72f);Say("空心树根发出一声闷响。旧护腕重现了獠兽。\n试着绕到裂纹枯树背后，让冲锋线穿过树干。",6);
            }
            if(Added("LURE_TREE")) {
                impact=now;hit=false;Say("獠兽锁定了你的方向……",1.1f);
            }
            if(Added("SCOUT_CART")) {
                Chime(1.26f);Say("旧岗侦察   ·   花车南侧埋伏着两只獠兽。\n从北面的灯柱下坡，可以绕开它们。",6);
            }
            if(Added("JOIN_CART")) Say("果农    你来得正好！车轮被藤根勒住了。\n《护花车》汇合进度已保存。",6);
            if(prev==null && s.StepId=="C101_SEARCH" && s.StepCount==0)
                Say("果农    蹄印有三处。看那棵枯树，树皮全被撞裂了。");
            prev=s;
        }
        void AnimateCharge(CampaignSnapshot s,Vector3 player,float now) {
            float age=now-impact;
            bool waiting=s.Flags.Contains("CALL_ECHO") && !s.Flags.Contains("LURE_TREE");
            bool showing=waiting || age<3.15f;
            if(echo.gameObject.activeSelf!=showing) echo.gameObject.SetActive(showing);
            aim.enabled=waiting || age<1.05f;
            if(aim.enabled) {
                var stop=waiting?player:p[4];
                var heading=stop-chargeFrom;heading.y=0;
                if(heading.sqrMagnitude>.001f) echo.rotation=Quaternion.LookRotation(heading);
                aim.SetPosition(0,chargeFrom+Vector3.up*.31f);
                aim.SetPosition(1,Land(stop)+Vector3.up*.31f);
                aim.sharedMaterial=!waiting || HoofPlan.Distance(player,p[4])<=6?gold:red;
                aim.widthMultiplier=.13f+.05f*Mathf.Sin(now*10);
            }
            void Play(string state) {
                if(boar && boar.isActiveAndEnabled && boar.HasState(0,Animator.StringToHash("Base Layer."+state)))
                    boar.CrossFadeInFixedTime("Base Layer."+state,.07f);
            }
            int phase=age<.4f?1:age<1.05f?2:age<3.15f?3:0;
            if(phase!=lane) { Play(phase==1?"Scream":phase==2?"Run":phase==3?"Die":"Idle");lane=phase; }
            if(showing) echo.position=Land(Vector3.Lerp(chargeFrom,tree+Vector3.back*1.25f,waiting?0:Mathf.Clamp01((age-.4f)/.65f)));
            shock.enabled=age>=1.05f && age<1.75f;
            if(age>=1.05f && !hit && age<5) {
                hit=true; Chime(.49f);
                Say(s.StepId=="C101_SEARCH"?"枯树挡住了冲锋！趁獠兽失衡就能反击。\n剩余的蹄印还藏着它的来路。":"枯树挡住了冲锋！被撞断的树枝指向花车。",3.4f);
            }
            if(shock.enabled) shock.transform.localScale=Vector3.one*(1+(age-1.05f)*4);
            float tilt=s.Flags.Contains("LURE_TREE")?Mathf.SmoothStep(0,67,Mathf.InverseLerp(1.05f,1.72f,age)):0;
            trunk.rotation=Quaternion.Euler(0,0,-tilt);
        }
        public void Present(CampaignSnapshot s,Vector3 player) {
            float now=Time.unscaledTime;
            if(prev!=s) Changed(s,now);
            bool nearFork=HoofPlan.Distance(player,p[0])<42*42;
            bool travelling=s.StepId=="C102_MEET", known=s.Flags.Contains("SCOUT_CART");
            bool choosing=travelling && now-impact>1.5f;
            choice.gameObject.SetActive(choosing);
            if(choosing) {
                bool high=client.Investigation!=null && client.Investigation.Watch;
                routeName.text=high?"护花车    /    绕旧岗":"护花车    /    走田埂";
                ridge.interactable=high;tower.interactable=!high;
                routeHint.text=known?"已发现南侧伏兵  ·  从北边接近":high?"绕行约 37 米，可提前发现伏兵":"直奔求救处，途中可随时改道";
            }
            sites.gameObject.SetActive(nearFork);
            bool nearCart=HoofPlan.Distance(player,p[6])<50*50;
            bool close=HoofPlan.Distance(player,p[6])<26*26;
            bool nearTower=HoofPlan.Distance(player,p[5])<30*30;
            watch.gameObject.SetActive(nearTower);
            wagon.gameObject.SetActive(nearCart);
            ambush.gameObject.SetActive(travelling && known && (nearCart || nearTower));
            tag.enabled=false;
            if(nearFork) {
                AnimateCharge(s,player,now);
                if(HoofPlan.Distance(player,farmer.position)<144)
                    Mark(farmer.position+Vector3.up*2.55f,"果农  ·  留心枯树");
            }
            for(int i=0;i<7;i++) {
                bool done=s.Flags.Contains(HoofPlan.Keys[i]);
                marks[i].sharedMaterial=done?mint:gold;
                bool show=i<3?s.StepId=="C101_SEARCH":i==3?s.StepCount>0 && !done && s.StepId=="C101_SEARCH":
                    i==4?s.Flags.Contains("CALL_ECHO") && !done:i==5?travelling && nearTower:nearCart;
                marks[i].enabled=show;
                if(i<3) prints[i].gameObject.SetActive(s.StepId=="C101_SEARCH");
            }
            if(nearTower && travelling) Mark(p[5]+Vector3.up*3,known?"旧岗  ·  南侧有伏兵":"旧岗  ·  观察点");
            if(close) {
                Mark(p[6]+Vector3.up*3.4f,"受困的花车");
                if(travelling && !cry) {
                    cry=true; Chime(1.08f);
                    Say(known?"你避开了南侧的伏兵，花车就在前面。":"花车旁传来求救声    “快来帮忙！车轮动不了了！”");
                }
            }
            bool guide=s.StepId=="C101_SEARCH" && nearFork && s.StepCount>0 && !s.Flags.Contains("LURE_TREE");
            if(now>=until && guide) subtitle.text=s.Flags.Contains("CALL_ECHO")?
                "旧护腕   /   站到枯树背后的金圈，让獠兽撞上树干":"果农   /   看树根的空洞。敲一下，听听里面有没有回声。";
            speech.gameObject.SetActive(!FirstMapView.BlocksInput && (now<until || guide));
        }
        void OnDestroy() {
            if(choice) Destroy(choice.gameObject);
            if(speech) Destroy(speech.gameObject);
            if(tag) Destroy(tag.gameObject);
            foreach(var mat in paints) if(mat) Destroy(mat);
        }
    }
}
