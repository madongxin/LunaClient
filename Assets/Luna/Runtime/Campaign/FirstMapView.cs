using System;
using Luna.Bootstrap;
using Luna.Campaign;
using Luna.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    public sealed class FirstMapView : MonoBehaviour
    {
        const string Key="W11FirstMap";
        static readonly Color Gold=RelicChartArt.Gold, Rose=RelicChartArt.Rose,
            Muted=new Color(.72f,.79f,.83f), Ink=new Color(.067f,.101f,.165f);
        static readonly string[] Areas={"春樱溪谷","盛夏湖岸","赤枫古道","雾藤雨林","鸣砂荒漠","凛冬隘口"};
        static readonly string[] Bosses={"花角獠王","潮汐巨龟","执旗将军","织雨蛛母","吞日砂蝎","霜翼古龙"};
        static readonly string[] Keys={"春锋","潮脊","枫铆","藤柄","日环","霜心"};
        static readonly string[] Clues={"溪水断了，樱花却开了。\n蹄印里嵌着新鲜的花瓣。","夏日的渡口空无一人。\n湖底的钟还在响。","枫红时，山口又响起了\n十年前的军号。","密林深处有人在呼唤你。\n别急着应声。","沙下埋着一座熄灭的炉。\n找出倒刻的锻纹。","风雪尽头，最后一位守护者\n还在等母亲归来。"};
        const string Voice="“孩子，若你听见这两声，就去找那条开满樱花的溪流。\n六处缺口补齐时，你就能找到通往断月峰的路。”";
        static FirstMapView showing,journal;
        public static bool AllowAtlas(){
            if(!showing || !showing.sheet)return true;
            if(!showing.folding)return false;
            showing.Close();return true;
        }
        public static bool ViewRelic(){
            if(!journal || !journal.access || !journal.access.gameObject.activeInHierarchy)return false;
            journal.OpenChart();return true;
        }
        public static bool BlocksInput => showing && showing.sheet;
        LunaClient client;
        RectTransform sheet,panel;
        Button access,confirm;
        Text status,area,shard,blurb,caption,chapter;
        RelicChartArt chart;
        FirstMapTrail trail;
        ulong owner,version,shownFor;
        bool waiting,forging,scene,folding;
        float begin;
        int beat;
        readonly Text[] names=new Text[6];

        static RectTransform Pos(RectTransform t,float x,float y,float w,float h)
        {
            t.anchorMin=t.anchorMax=t.pivot=Vector2.one*.5f;
            t.anchoredPosition=new Vector2(x,y); t.sizeDelta=new Vector2(w,h);
            return t;
        }
        static RectTransform Box(Transform parent,string name,float x,float y,float w,float h,Color color,bool hit=false)
        {
            var o=new GameObject(name,typeof(RectTransform),typeof(Image));
            o.transform.SetParent(parent,false);
            var img=o.GetComponent<Image>();
            img.color=color; img.raycastTarget=hit;
            return Pos(img.rectTransform,x,y,w,h);
        }
        static Text Label(Transform parent,string name,string value,float x,float y,float w,int size,Color tint,
                          TextAnchor align=TextAnchor.MiddleCenter,float height=50)
        {
            var t=LunaUiFactory.CreateText(parent,name,value,size,FontStyle.Bold,align,tint,false);
            Pos(t.rectTransform,x,y,w,height);
            t.lineSpacing=1.13f;
            t.supportRichText=false;
            return t;
        }
        static Button Btn(Transform parent,string name,string title,float x,float y,float w,Action action,bool primary=false)
        {
            var btn=LunaUiFactory.CreateButton(parent,name,title,primary?LunaTheme.Part.Primary:LunaTheme.Part.Button,
                new Vector2(w,54),action,20);
            Pos(btn.GetComponent<RectTransform>(),x,y,w,54);
            return btn;
        }
        static RelicChartArt Art(Transform parent,Vector2 p,int job=0)
        {
            var o=new GameObject("Etching",typeof(RectTransform),typeof(CanvasRenderer));
            o.transform.SetParent(parent,false);
            var g=o.AddComponent<RelicChartArt>();
            g.raycastTarget=false;
            g.weapon=job;
            Pos(g.rectTransform,p.x,p.y,job==0?730:280,job==0?530:280);
            return g;
        }
        public void Bind(Transform hud)
        {
            journal=this;
            access=Btn(hud,"ArtifactJournal","冒险地图",0,0,188,FieldMap.Toggle);
            LunaUiFactory.SetAnchorTopRight(access.GetComponent<RectTransform>(),-53,-294,250,45);
            access.gameObject.SetActive(false);
        }
        void Close()
        {
            if(sheet) {
                sheet.gameObject.SetActive(false);
                Destroy(sheet.gameObject);
            }
            if(showing==this) showing=null;
            sheet=null; panel=null; chart=null;
            if(LunaUiRoot.Instance) LunaUiRoot.Instance.UnregisterWindow(Key);
            scene=forging=folding=waiting=false;
            if(trail) trail.StopEcho();
        }
        void Frame(string name,float w,float h,float dim)
        {
            Close();
            var root=LunaUiRoot.Ensure();
            owner=client.Session.PlayerId;
            version=client.CampaignState.Version;
            sheet=Box(root.WindowLayer,name,0,0,0,0,new Color(.01f,.02f,.045f,dim),true);
            LunaUiFactory.Stretch(sheet);
            panel=Box(sheet,"Frame",0,0,w,h,Ink);
            if(dim>0) {
                var line=new Color(.79f,.63f,.39f);
                foreach(var k in new[]{-1,1}) {
                    Box(panel,"Edge",0,k*(h/2-5),w-10,2,line);
                    Box(panel,"Edge",k*(w/2-5),0,2,h-10,line);
                }
            } else panel.GetComponent<Image>().color=Color.clear;
            showing=this;
            root.RegisterOpenWindow(Key,Close);
            begin=Time.unscaledTime;
        }
        public void Preview(LunaClient c)
        {
            if(sheet || !c || !c.CanInteractCampaign || c.CampaignState.StepId!="P04_FORGE") return;
            client=c;
            var s=c.CampaignState;
            var actor=c.Session.Attributes;
            var job=c.Chapter.Job(actor.ProfessionId);
            if(job==null) return;
            Frame("ForgePreview",894,528,.65f);
            forging=true;
            Label(panel,"Title","第一张图   /   井边铁砧",0,210,810,23,Gold);
            Box(panel,"Rule",0,177,796,1,new Color(.41f,.37f,.32f));
            Art(panel,new Vector2(-242,24),job.profession);
            Label(panel,"Weapon",job.Weapon,-242,-132,316,24,Gold);
            Label(panel,"Name","修复武器     +0  →  +1",149,130,474,31,Color.white,TextAnchor.MiddleLeft);
            int bonus=job.WeaponBonus(1);
            int stat=Mathf.RoundToInt(job.Magic?actor.SpellPower:actor.Attack);
            int level=job.Magic?job.spell_power:job.attack;
            string benefit="武器"+job.Stat+"   "+job.weapon_base+"  →  "+(job.weapon_base+bonus)+"     (+"+bonus+")";
            Label(panel,"WeaponGain",benefit,149,64,474,23,Gold,TextAnchor.MiddleLeft);
            Label(panel,"TotalGain","角色"+job.Stat+"   "+stat+"  →  "+(stat+bonus+level)+"    含升至 4 级的 +"+level,
                149,17,474,20,Muted,TextAnchor.MiddleLeft);
            Label(panel,"Materials","消耗锻材   2 / "+s.ForgeMaterial+"    ·    锻印保留",149,-32,474,21,Color.white,TextAnchor.MiddleLeft);
            Label(panel,"Smith","瑟恩：把护腕贴近铁砧。听，它记得你母亲的锤声。",149,-86,474,18,Muted,TextAnchor.MiddleLeft,60);
            status=Label(panel,"Status","",149,-142,475,17,Rose,TextAnchor.MiddleLeft);
            Btn(panel,"ForgeCancel","稍后再来",22,-202,192,Close);
            confirm=Btn(panel,"ForgeConfirm","确认修复",265,-202,235,Repair,true);
            if(s.ForgeMaterial<2 || s.WeaponRank!=0 || !s.Flags.Contains("FORGE_SEAL") || !s.Flags.Contains("OPEN_LATCH")) {
                status.text="需要锻印、两份锻材和未修复的训练武器";
                confirm.interactable=false;
            }
        }
        async void Repair()
        {
            if(waiting || !forging || !confirm || !confirm.interactable) return;
            var original=sheet;
            waiting=true;
            confirm.interactable=false;
            status.text="正在确认修复…";
            bool ok=await client.ConfirmRepairAsync(version);
            if(!this || !original || sheet!=original || !forging) return;
            if(!ok && !client.CampaignPending) {
                status.text=string.IsNullOrEmpty(client.CampaignError)?"靠近铁砧后再试":client.CampaignError;
                waiting=false; confirm.interactable=true;
            }
        }
        void Echo(bool replay)
        {
            Frame("WristEcho",960,780,0);
            scene=true;
            beat=replay?2:0;
            if(replay) begin-=1.35f;
            var ribbon=Box(panel,"Subtitle",0,-256,906,118,new Color(.035f,.06f,.115f,.94f));
            caption=Label(ribbon,"Mother","锻印亮起，铁砧响了两声。",0,0,872,23,Gold,TextAnchor.MiddleCenter,108);
            Btn(panel,"EchoSkip","展开地图",0,-365,202,OpenChart,true);
        }
        public static string SlotState(int id,uint mask,uint fitted)
        {
            var bit=1u<<id;
            return (fitted&bit)!=0?"已镶入":(mask&bit)!=0?"已持有":id==0?"已发现线索":"未发现";
        }
        void Inspect(int i)
        {
            chart.selected=i; chart.SetVerticesDirty();
            for(int j=0;j<6;j++) names[j].color=j==i?Gold:Color.white;
            chapter.text="第"+"一二三四五六"[i]+"章    /    "+(i==0?"当前线索":"尚未开放");
            area.text=Areas[i];
            shard.text=Keys[i]+"   /   "+SlotState(i,chart.owned,chart.inlaid);
            blurb.text=Clues[i]+"\n\n守护者   "+Bosses[i];
        }
        public static string JournalLead(string step) => step=="C101_TRAIL"
            ? "当前目标   三处蹄印\n沿花瓣前往村东岔口"
            : step=="C101_SEARCH" ? "三处蹄印   ·   调查中\n查看足迹，借枯树挡住冲锋"
            : step=="C102_MEET" ? "护花车   ·   前往花车\n田埂更快，旧岗可侦察"
            : "护花车   ·   已汇合\n车轮被藤根缠住了";
        void OpenChart()
        {
            if(!client || client.CampaignState==null || client.CampaignState.WeaponRank==0) return;
            var s=client.CampaignState;
            Frame("ArtifactMap",1180,762,.76f);
            folding=true;
            Label(panel,"Title","断月锻图", -359,320,348,37,Gold,TextAnchor.MiddleLeft);
            Label(panel,"Subtitle","母亲留下的六处缺口", -33,316,520,23,Muted,TextAnchor.MiddleLeft);
            int count=0;
            for(int i=0;i<6;i++) if((s.InlaidMask&(1u<<i))!=0) count++;
            Label(panel,"Count","碎片镶入    "+count+" / 6",410,316,258,23,Gold,TextAnchor.MiddleRight);
            var left=Box(panel,"World",-175,0,730,534,RelicChartArt.Sea);
            chart=Art(left,Vector2.zero);
            chart.owned=s.FragmentMask; chart.inlaid=s.InlaidMask;
            Label(left,"Peak","断月峰",0,-36,124,18,Gold);
            Label(left,"Home","断月村",-289,-54,130,17,Gold);
            for(int i=0;i<6;i++) {
                int index=i;
                var p=RelicChartArt.Sockets[i];
                var b=Box(left,"Shard"+i,p.x,p.y-21,172,116,Color.clear,true);
                var button=b.gameObject.AddComponent<Button>();
                button.transition=Selectable.Transition.None;
                button.onClick.AddListener(()=>Inspect(index));
                var tab=Box(b,"Plaque",0,-35,152,33,new Color(.04f,.075f,.13f,.89f));
                names[i]=Label(tab,"Name",Areas[i]+" · "+Keys[i],0,0,151,16,Color.white);
            }
            var right=Box(panel,"Leaf",373,0,334,534,new Color(.10f,.15f,.22f));
            chapter=Label(right,"Act","",0,218,282,17,Rose,TextAnchor.MiddleLeft);
            area=Label(right,"Region","",0,148,282,34,Gold,TextAnchor.MiddleLeft);
            shard=Label(right,"Discovery","",0,89,282,21,Color.white,TextAnchor.MiddleLeft);
            Box(right,"Line",0,48,280,1,new Color(.58f,.5f,.38f));
            blurb=Label(right,"Clue","",0,-40,282,20,Muted,TextAnchor.MiddleLeft,160);
            Label(right,"Lead",JournalLead(s.StepId),0,-191,282,20,Rose,TextAnchor.MiddleLeft,84);
            Inspect(0);
            Btn(panel,"EchoReplay","重温回声",-436,-320,205,()=>Echo(true));
            Btn(panel,"OpenFieldMap","野外地图   M",-32,-320,240,FieldMap.Toggle,true);
            Btn(panel,"FollowSpring",s.StepId=="C101_TRAIL"?"追踪三处蹄印":"收起地图",418,-320,236,Close,true);
        }
        void Update()
        {
            var c=LunaClient.Instance;
            var s=c?c.CampaignState:null;
            if(!access) return;
            bool valid=c && c.IsOnSuzhou && s!=null && s.PlayerId==c.Session.PlayerId && !c.Session.IsDead;
            bool unlocked=valid && s.WeaponRank>0 && s.CompletedQuests.Contains("P04");
            if(access.gameObject.activeSelf!=unlocked) access.gameObject.SetActive(unlocked);
            if(!valid || (sheet && (c.Session.PlayerId!=owner || c!=client))) {
                if(sheet) Close();
                if(trail) { Destroy(trail.gameObject); trail=null; }
                return;
            }
            client=c;
            if(unlocked && !trail) {
                trail=new GameObject("Spring approach").AddComponent<FirstMapTrail>();
                trail.Bind(c);
            }
            if(unlocked && shownFor!=s.PlayerId) {
                shownFor=s.PlayerId;
                if(forging || (s.StepId=="C101_TRAIL" && c.LastCampaignReceipt?.RewardId=="R_P04" &&
                    c.TryLastAcceptedPose(out var v) && (v-Array.Find(c.Chapter.anchors,a=>a.id=="WELL_ANVIL").Position).sqrMagnitude<16))
                    Echo(false);
            }
            if(!sheet) return;
            if(forging) {
                if(unlocked) { Echo(false); return; }
                if(!c.CampaignPending && c.ObjectiveReady && !c.CanInteractCampaign) { Close(); return; }
                if(waiting && !c.CampaignPending && c.CanInteractCampaign && !string.IsNullOrEmpty(c.CampaignError)) {
                    confirm.interactable=true; waiting=false; status.text=c.CampaignError;
                }
            }
            float t=Time.unscaledTime-begin;
            float fit=Mathf.Min(1,(sheet.rect.width-24)/Mathf.Max(1,panel.sizeDelta.x),(sheet.rect.height-24)/Mathf.Max(1,panel.sizeDelta.y));
            panel.localScale=new Vector3(folding?Mathf.Lerp(.055f,1,Mathf.SmoothStep(0,1,t/.53f)):1,1,1)*Mathf.Clamp(fit,.2f,1);
            if(!scene) return;
            if(beat==0) { c.WristguardGuide?.Strike(.79f); beat++; }
            if(t>.64f && beat==1) { c.WristguardGuide?.Strike(1.02f); beat++; }
            if(beat==2 && t>1.31f) {
                beat++; if(trail) trail.Echo();
                caption.text="旧护腕中传来母亲的声音\n"+Voice;
            }
            if(t>7.5f) OpenChart();
        }
        void OnDestroy()
        {
            if(journal==this)journal=null;
            Close();
            if(trail) Destroy(trail.gameObject);
        }
    }
}
