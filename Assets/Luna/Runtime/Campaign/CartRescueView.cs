using System;
using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Campaign;
using Luna.Combat;
using Luna.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // Only the line owner decides impact and credit. This view follows its telegraphs.
    public sealed class CartRescueView : MonoBehaviour
    {
        LunaClient client;
        CombatClient combat;
        MonsterEntityView boar;
        Transform canvas, empty, loaded, lure, flag, gate, survivor;
        GameObject sceneryCart;
        readonly List<Material> owned = new List<Material>();
        readonly List<Text> labels = new List<Text>();
        readonly List<Terrain> terrain = new List<Terrain>();
        readonly List<Transform> pieces = new List<Transform>();
        Material amber, blue, red, wood, flax;
        Text emptyTag, fullTag, lureTag, postTag;
        LineRenderer lane;
        Vector3 origin;
        float until, nextCheck, impact=-100;
        uint phase;
        string lastStep;
        ulong caster;
        Transform Group(string name, Vector3 pos)
        {
            var t=new GameObject(name).transform;
            t.SetParent(transform,false);
            t.position=pos;
            return t;
        }

        Material Paint(Color tint,bool unlit=false)
        {
            var shader=Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit");
            var mat=new Material(shader){color=tint};
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",.12f);
            owned.Add(mat);
            return mat;
        }

        Transform Shape(Transform p, PrimitiveType kind, Material mat, Vector3 pos, Vector3 size)
        {
            var go=GameObject.CreatePrimitive(kind);
            var col=go.GetComponent<Collider>();
            col.enabled=false;
            Destroy(col);
            go.transform.SetParent(p,false);
            go.transform.localPosition=pos;
            go.transform.localScale=size;
            go.GetComponent<Renderer>().sharedMaterial=mat;
            return go.transform;
        }

        Text Tag(string text,Color tint)
        {
            var t=LunaUiFactory.CreateText(canvas,"Rescue label",text,16,FontStyle.Bold,TextAnchor.MiddleCenter,tint);
            t.rectTransform.sizeDelta=new Vector2(208,30);
            t.raycastTarget=false;
            t.gameObject.AddComponent<Outline>().effectColor=new Color(.06f,.035f,.01f,.88f);
            labels.Add(t);
            return t;
        }

        static void Mark(Text t, Vector3 p, bool show)
        {
            var cam=Camera.main;
            var v=show && cam?cam.WorldToViewportPoint(p):Vector3.zero;
            t.enabled=v.z>0 && v.x>.04f && v.x<.96f && v.y>.08f && v.y<.91f;
            if (!t.enabled) return;
            t.rectTransform.anchorMin=t.rectTransform.anchorMax=new Vector2(v.x,v.y);
            t.rectTransform.anchoredPosition=Vector2.zero;
        }

        Vector3 Ground(Vector3 p)
        {
            foreach(var t in terrain)
            {
                if (!t || !t.terrainData) continue;
                var local=p-t.transform.position;
                var size=t.terrainData.size;
                if(local.x<0 || local.z<0 || local.x>size.x || local.z>size.z) continue;
                p.y=t.SampleHeight(p)+t.transform.position.y;
                break;
            }
            return p;
        }

        Anchor At(string id) => Array.Find(client.Chapter.anchors,p=>p.id==id);
        Transform Cart(Anchor a,bool cargo)
        {
            var root=Group(a.id,Ground(a.Position));
            root.rotation=Quaternion.Euler(0,a.yaw+(cargo?0:180),0);
            if (cargo)
            {
                var model=Instantiate(Resources.Load<GameObject>("Campaign/RescueCart"),root);
                model.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                model.transform.localScale=Vector3.one*1.15f;
                foreach(var c in model.GetComponentsInChildren<Collider>()) c.enabled=false;
                // The sampler has sacks and a barrel baked into the cart mesh.
                for(int i=-1;i<=1;i+=2) {
                    foreach(float z in new[]{-.78f,.78f})
                        Shape(root,PrimitiveType.Cylinder,wood,new Vector3(.68f*i,1.32f,z),new Vector3(.06f,.53f,.06f));
                    Shape(root,PrimitiveType.Cube,blue,new Vector3(.39f*i,1.88f,0),
                        new Vector3(.87f,.1f,1.98f)).localRotation=Quaternion.Euler(0,0,-i*19);
                    Shape(root,PrimitiveType.Cube,blue,new Vector3(.77f*i,1.53f,0),new Vector3(.065f,.44f,1.98f));
                    Shape(root,PrimitiveType.Cube,flax,new Vector3(.77f*i,1.3f,0),new Vector3(.07f,.055f,1.98f));
                }
            }
            else BuildEmptyBed(root);
            var pole=Shape(root,PrimitiveType.Cylinder,wood,new Vector3(.6f,1.53f,-.65f),new Vector3(.065f,.87f,.065f));
            Shape(root,PrimitiveType.Cube,cargo?blue:amber,pole.localPosition+new Vector3(0,.64f,.36f),new Vector3(.035f,.45f,.78f));
            return root;
        }

        // An open slatted bed makes the decoy readable even with the HUD turned off.
        void BuildEmptyBed(Transform root)
        {
            var planks=Paint(new Color(.52f,.275f,.103f));
            var rim=Paint(new Color(.17f,.09f,.045f));
            for(int i=-2;i<=2;i++)
                Shape(root,PrimitiveType.Cube,i%2==0?wood:planks,new Vector3(i*.295f,.67f,0),new Vector3(.29f,.09f,2.14f));
            foreach(float sign in new[]{-1f,1f})
            {
                for(int i=0;i<3;i++) {
                    var board=i%2==0?wood:planks;
                    Shape(root,PrimitiveType.Cube,board,new Vector3(sign*.73f,.8f+.18f*i,0),new Vector3(.08f,.17f,2.14f));
                    Shape(root,PrimitiveType.Cube,board,new Vector3(0,.8f+.18f*i,sign*1.04f),new Vector3(1.42f,.17f,.08f));
                }
                foreach(float z in new[]{-.92f,.92f})
                    Shape(root,PrimitiveType.Cube,rim,new Vector3(.79f*sign,.89f,z),new Vector3(.08f,.82f,.09f));
                Shape(root,PrimitiveType.Cube,wood,new Vector3(sign*.47f,.59f,1.07f),new Vector3(.1f,.1f,3.85f));
                var center=new Vector3(.93f*sign,.56f,-.1f);
                Shape(root,PrimitiveType.Cylinder,rim,center,new Vector3(.26f,.17f,.26f)).localRotation=Quaternion.Euler(0,0,90);
                for(int i=0;i<4;i++)
                    Shape(root,PrimitiveType.Cube,wood,center,new Vector3(.085f,1.04f,.07f)).localRotation=Quaternion.Euler(i*45,0,0);
                var wheel=Group("Wheel",root.position);
                wheel.SetParent(root,false);
                wheel.localPosition=center;
                wheel.localRotation=Quaternion.identity;
                var band=wheel.gameObject.AddComponent<LineRenderer>();
                band.useWorldSpace=false;
                band.alignment=LineAlignment.TransformZ;
                wheel.localRotation=Quaternion.Euler(0,90,0);
                band.loop=true; band.sharedMaterial=rim; band.widthMultiplier=.105f; band.positionCount=18;
                for(int i=0;i<18;i++) band.SetPosition(i,Quaternion.Euler(0,0,20*i)*Vector3.up*.52f);
            }
        }

        void PostProp(string model,float east,float north,float yaw,float height)
        {
            var pos=Ground(gate.position+new Vector3(east,0,north));
            var go=Instantiate(Resources.Load<GameObject>("Campaign/Rescue"+model),pos,Quaternion.Euler(0,yaw,0),gate);
            foreach(var c in go.GetComponentsInChildren<Collider>()) c.enabled=false;
            foreach(var lamp in go.GetComponentsInChildren<Light>()) lamp.enabled=false;
            Bounds bounds=default;
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>()) {
                if(bounds.size==Vector3.zero) bounds=r.bounds; else bounds.Encapsulate(r.bounds);
            }
            if (bounds.size.y<=.01f) return;
            float scale=height/bounds.size.y;
            go.transform.localScale*=scale;
            go.transform.position=pos+Vector3.up*((pos.y-bounds.min.y)*scale-.08f);
        }

        Transform Standard(string id, float height)
        {
            var t=Group(id,Ground(At(id).Position));
            Shape(t,PrimitiveType.Cylinder,wood,Vector3.up*(height*.5f),new Vector3(.115f,height*.5f,.115f));
            for(int i=0;i<4;i++) {
                float width=id=="OUTPOST"?1.35f:1.28f-.19f*((i+1)%3);
                Shape(t,PrimitiveType.Cube,blue,new Vector3(width*.5f,height-.22f-i*.24f,0),
                      new Vector3(width,.24f,.05f));
            }
            // The courier recognised the same crescent as the player's wristguard.
            foreach(int side in new[]{-1,1}) {
                var moon=new Vector3(.51f,height-.56f,side*.034f);
                Shape(t,PrimitiveType.Sphere,amber,moon,new Vector3(.64f,.64f,.025f));
                Shape(t,PrimitiveType.Sphere,blue,moon+new Vector3(.11f,.09f,side*.012f),
                      new Vector3(.57f,.57f,.025f));
            }
            t.rotation=Quaternion.Euler(0,id=="OUTPOST"?90:12,0);
            return t;
        }

        public void Open(LunaClient c, Transform hud)
        {
            client=c; canvas=hud; combat=c.Combat;
            Terrain.GetActiveTerrains(terrain);
            amber=Paint(new Color(1,.64f,.06f),true);
            red=Paint(new Color(1,.135f,.03f),true);
            blue=Paint(new Color(.05f,.49f,.8f));
            wood=Paint(new Color(.36f,.16f,.065f));
            flax=Paint(new Color(.96f,.76f,.42f));
            origin=Ground(At("BOAR_START").Position);
            var passenger=At("CART_LOADED");
            foreach(var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if(!t.name.StartsWith("Cart_A",StringComparison.Ordinal) ||
                   QuestTrail.Flat(t.position-passenger.Position).sqrMagnitude>4) continue;
                sceneryCart=t.gameObject;
                sceneryCart.SetActive(false);
                break;
            }
            loaded=Cart(passenger,true);
            empty=Cart(At("CART_EMPTY"),false);
            lure=Group("Lure",Ground(At("CART_LURE").Position));
            var ring=lure.gameObject.AddComponent<LineRenderer>();
            ring.sharedMaterial=amber; ring.loop=true; ring.widthMultiplier=.115f; ring.positionCount=40;
            for (int i=0;i<40;i++)
                ring.SetPosition(i,Ground(lure.position+Quaternion.Euler(0,i*9,0)*Vector3.right*At("CART_LURE").radius)+Vector3.up*.1f);
            lane=Group("Locked charge",origin).gameObject.AddComponent<LineRenderer>();
            lane.sharedMaterial=red; lane.widthMultiplier=.28f; lane.enabled=false;
            emptyTag=Tag("空车 · 引它撞这里",new Color(1,.81f,.3f));
            fullTag=Tag("载人粮车 · 保护",new Color(.52f,.9f,1));
            lureTag=Tag("站进金圈",Color.white);
            postTag=Tag("旧哨所",new Color(1,.85f,.37f));
            flag=Standard("WIND_SLOPE",3.3f); gate=Standard("OUTPOST",4);
            // Leave the exact route anchors clear. All scenery is local to this quest view.
            flag.position=Ground(flag.position+new Vector3(1.65f,0,-.9f));
            gate.position=Ground(gate.position+new Vector3(3.5f,0,1.55f));
            PostProp("Cottage",7,3,270,6.2f);
            PostProp("WoodFence",1,2.8f,90,1.15f);
            PostProp("WoodFence",1,-6.1f,90,1.05f);
            PostProp("Barrels",.8f,1.1f,12,1.32f);
            PostProp("LanternPost",0,-3.6f,90,3.4f);
            combat.RescueSignal+=Signal;
        }

        void Signal(CombatTelegraphPush p)
        {
            if (!this || client.CampaignState?.StepId!="P02_DEFEND" ||
                (boar && !boar.IsDead && p.CasterId!=boar.MonsterId)) return;
            phase=p.SkillId; caster=p.CasterId;
            until=Time.unscaledTime+Mathf.Clamp((p.TriggerAtMs-p.ServerTimeMs)*.001f,.2f,6f);
            lane.enabled=phase==2302 || phase==2307;
            if (lane.enabled)
            {
                var end=new Vector3(p.CenterX,origin.y,p.CenterZ);
                var f=(end-origin).normalized;
                var right=Vector3.Cross(Vector3.up,f);
                lane.positionCount=26;
                for (int i=0;i<=21;i++) lane.SetPosition(i,Ground(Vector3.Lerp(origin,end,i/21f))+Vector3.up*.22f);
                lane.SetPosition(22,Ground(end-f*1.6f+right)+Vector3.up*.22f);
                lane.SetPosition(23,Ground(end)+Vector3.up*.22f);
                lane.SetPosition(24,Ground(end-f*1.6f-right)+Vector3.up*.22f);
                lane.SetPosition(25,Ground(end)+Vector3.up*.22f);
            }
            if (boar && phase==2301) boar.RescueAnimation("Scream");
            if (phase==2303)
            {
                impact=Time.unscaledTime;
                if (boar) boar.RescueAnimation("Die");
                empty.gameObject.SetActive(false);
                for (int i=0;i<10;i++)
                    pieces.Add(Shape(transform,PrimitiveType.Cube,wood,empty.position+Vector3.up,new Vector3(.09f,.11f,.82f)));
            }
        }

        void Update()
        {
            if (Time.unscaledTime>=until) { phase=0; lane.enabled=false; }
            float t=Time.unscaledTime-impact;
            if (pieces.Count==0) return;
            for (int i=0;i<pieces.Count;i++)
            {
                var p=pieces[i];
                p.position=empty.position+Quaternion.Euler(0,i*137,0)*Vector3.forward*(t*2.45f)+
                    Vector3.up*(.9f+(3.5f+.35f*(i%5))*t-5.7f*t*t);
                p.rotation=Quaternion.Euler(t*235,i*46,t*335);
                if(t>1.3f) Destroy(p.gameObject);
            }
            if(t>1.3f) pieces.Clear();
        }

        async void Recover()
        {
            try
            {
                await client.RefreshCampaignAsync();
                if(this && client.CampaignState?.StepId=="P02_DEFEND" && !boar)
                    await client.RequestWorldSnapshotAsync(background:true);
            }
            catch(Exception ex) { Debug.LogWarning("[Cart] resume "+ex.Message); }
        }

        Transform latch,hinge,wellSern;
        Text latchTag,sernTag;
        bool unlocked;
        float openTime;
        void ShowPass(Vector3 player)
        {
            var c=client.CampaignState;
            bool open=c.Flags.Contains("OPEN_LATCH");
            if (!latch) {
                unlocked=open;
                openTime=open ? Time.unscaledTime-2 : float.PositiveInfinity;
                // The service checks the original anchor; the leaf swings away from the approach.
                var pass=StoryPlacement.Passage(At("BACK_LATCH").Position,At("R_08").Position);
                latch=Group("Sern pass",Ground(pass));
                latchTag=Tag("背面木闩",new Color(1,.82f,.27f));
                var pillar=Paint(new Color(.19f,.105f,.06f));
                foreach(int sign in new[]{-1,1}) {
                    Shape(latch,PrimitiveType.Cube,pillar,new Vector3(2*sign,1.72f,0),new Vector3(.35f,3.8f,.35f));
                    Shape(latch,PrimitiveType.Cube,amber,new Vector3(2*sign,2.96f,0),new Vector3(.37f,.075f,.37f));
                    var rail=Instantiate(Resources.Load<GameObject>("Campaign/RescueWoodFence"),latch);
                    rail.transform.localPosition=new Vector3(3.85f*sign,0,0);
                    rail.transform.localRotation=Quaternion.identity;
                    foreach(var col in rail.GetComponentsInChildren<Collider>()) col.enabled=false;
                }
                Shape(latch,PrimitiveType.Cube,wood,Vector3.up*3.52f,new Vector3(4.76f,.27f,.41f));
                Shape(latch,PrimitiveType.Cube,blue,Vector3.up*3.26f,new Vector3(1.52f,.68f,.45f));
                Shape(latch,PrimitiveType.Sphere,amber,new Vector3(0,3.26f,-.24f),new Vector3(.5f,.5f,.06f));
                Shape(latch,PrimitiveType.Sphere,blue,new Vector3(.08f,3.33f,-.27f),new Vector3(.44f,.44f,.05f));
                hinge=Group("Shortcut",latch.position+Vector3.left*1.83f);
                hinge.SetParent(latch,true);
                for(int i=0;i<10;i++) Shape(hinge,PrimitiveType.Cube,i%2==0?wood:pillar,
                    new Vector3(.185f+.36f*i,1.26f,0),new Vector3(.345f,2.62f,.12f));
                foreach(float y in new[]{.48f,2.1f}) Shape(hinge,PrimitiveType.Cube,pillar,
                    new Vector3(1.8f,y,-.08f),new Vector3(3.62f,.21f,.1f));
                Shape(hinge,PrimitiveType.Cube,flax,new Vector3(3.04f,1.25f,-.17f),new Vector3(1.72f,.18f,.14f));
                Shape(hinge,PrimitiveType.Cube,amber,new Vector3(3.04f,1.26f,-.28f),new Vector3(.27f,.3f,.13f));
                // Face west to keep both fences clear of the approach from the south.
                latch.rotation=Quaternion.Euler(0,-90,0);
            }
            if(open && !unlocked) {
                unlocked=true; openTime=Time.unscaledTime;
                var sound=Resources.Load<AudioClip>("Campaign/HammerEcho");
                if(sound) AudioSource.PlayClipAtPoint(sound,latch.position);
            }
            hinge.localRotation=Quaternion.Euler(0,unlocked?Mathf.SmoothStep(0,-105,(Time.unscaledTime-openTime)/.95f):0,0);
            latchTag.text=open?"回村捷径 · 已开启":"从背面松开木闩";
            Mark(latchTag,latch.position+Vector3.up*4,QuestTrail.Flat(player-latch.position).sqrMagnitude<225);
            if(open && (c.QuestId=="P04" || c.QuestId=="C101")) {
                if(!wellSern) {
                    var model=Resources.Load<GameObject>("Campaign/TrialSern");
                    wellSern=Instantiate(model,transform).transform;
                    wellSern.name="Sern at the well";
                    wellSern.position=Ground(At("WELL_ANVIL").Position+new Vector3(-3.15f,0,3.75f));
                    wellSern.rotation=Quaternion.Euler(0,125,0);
                    wellSern.localScale=Vector3.one*1.32f;
                    foreach(var col in wellSern.GetComponentsInChildren<Collider>()) col.enabled=false;
                    var anim=wellSern.GetComponentInChildren<Animator>();
                    if(anim) anim.applyRootMotion=false;
                    sernTag=Tag("瑟恩 · 守盾人",new Color(1,.84f,.34f));
                }
                Mark(sernTag,wellSern.position+Vector3.up*2.94f,QuestTrail.Flat(player-wellSern.position).sqrMagnitude<400);
            } else if(wellSern) {
                Destroy(wellSern.gameObject);
                sernTag.enabled=false;
            }
        }

        public bool InBattleArea { get; private set; }
        public string Present(string step)
        {
            if(!client.TryLastAcceptedPose(out var player)) return null;
            bool defense=step=="P02_DEFEND", after=client.CampaignState.QuestId=="P03" || client.CampaignState.Flags.Contains("OPEN_LATCH");
            if(after) ShowPass(player);
            bool close=QuestTrail.Flat(player-origin).sqrMagnitude<22*22;
            bool show=defense && close;
            // Rejoin the line even if another player's boar is already visible.
            if(show && !InBattleArea && lastStep=="P02_DEFEND") { nextCheck=Time.unscaledTime+4; Recover(); }
            InBattleArea=show;
            if (step!=lastStep)
            {
                lastStep=step;
                if (after) {
                    lane.enabled=false;
                    empty.gameObject.SetActive(false);
                    var resident=GameObject.Find("Miller") ?? GameObject.Find(StoryPlacement.CourierModel);
                    if(resident && !survivor) {
                        var pos=Ground(loaded.position+Vector3.left*1.8f);
                        survivor=Instantiate(resident,pos,Quaternion.Euler(0,115,0),transform).transform;
                        survivor.name="Rescued brother";
                    }
                }
            }
            flag.gameObject.SetActive(after); gate.gameObject.SetActive(after);
            lure.gameObject.SetActive(show && phase!=2303 && phase!=2304);
            Mark(fullTag,loaded.position+Vector3.up*2.9f,show);
            Mark(emptyTag,empty.position+Vector3.up*2.9f,show && empty.gameObject.activeSelf);
            Mark(lureTag,lure.position+Vector3.up*.7f,show && phase!=2302 && phase!=2307 && phase!=2303 && phase!=2304);
            bool atPost=step=="P03_TRIAL" && QuestTrail.Flat(player-gate.position).sqrMagnitude<225;
            Mark(postTag,gate.position+Vector3.up*4.4f,atPost);
            if(step=="P03_TRIAL" && atPost && client.CanEnterEmber)
                return "有人在敲盾！\n点右上角「进入余烬试炼」";
            if(!defense) return null;
            if (!close) { lane.enabled=false; return "返回麦田粮车继续救援\n距战场 "+Mathf.CeilToInt(QuestTrail.Flat(player-lure.position).magnitude)+" 米"; }
            if(!boar || boar.IsDead)
            {
                boar=null;
                var presenter=client.GetComponent<CombatWorldPresenter>();
                if(presenter) foreach(var mob in presenter.Monsters.Values)
                    if (mob && mob.TemplateId==1201 && !mob.IsDead) { boar=mob;break; }
                if (!boar && Time.unscaledTime>nextCheck) {
                    nextCheck=Time.unscaledTime+4;
                    Recover();
                }
            }
            if (boar && caster!=0 && caster!=boar.MonsterId) { phase=0; lane.enabled=false; }
            if (phase!=2303 && Time.unscaledTime-impact>2 && boar && !empty.gameObject.activeSelf)
                empty.gameObject.SetActive(true);
            switch(phase)
            {
                case 2302: case 2307: return "冲锋方向已锁定！\n按 X 侧翻，避开红线";
                case 2303: return "撞中空车！獠兽倒地了\n送货人正在救出弟弟";
                case 2304: return "载人车被撞！稍后自动重试\n这次把它引向金圈";
                case 2305: return "它撞空了，趁现在攻击\n也可以回金圈继续诱敌";
                case 2306: return "护车成功！獠兽踉跄了\n抓紧反击";
            }
            if (!boar) return "等待獠兽出现，准备保护粮车";
            bool on=QuestTrail.Flat(player-lure.position).magnitude<=At("CART_LURE").radius;
            return on?"保持站位，等红线锁定后侧翻":"站进金圈，诱它撞空车\n或直接击败赤鬃獠兽";
        }

        void OnDestroy()
        {
            if (combat!=null) combat.RescueSignal-=Signal;
            if (sceneryCart) sceneryCart.SetActive(true);
            foreach(var t in labels) if(t) Destroy(t.gameObject);
            foreach(var m in owned) if(m) Destroy(m);
        }
    }
}
