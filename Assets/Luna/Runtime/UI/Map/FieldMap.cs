using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Luna.Player;
using Luna.Bootstrap;
using System.Collections.Generic;

namespace Luna.UI
{
    public sealed class FieldMap : MonoBehaviour
    {
        const string Id="FieldMap";
        static FieldMap instance;
        public static bool IsOpen => instance && instance.panel && instance.panel.gameObject.activeInHierarchy;
        const float W=880,H=880;
        static readonly Color gold=Hex("f1d18c"),cream=Hex("f6efdb"),cyan=Hex("73eef0"),mute=Hex("a7bdc1"),ink=Hex("0b1d29"),line=Hex("354852");
        static readonly string[] dirs={"北","东北","东","东南","南","西南","西","西北"};
        static readonly string[] zones={"断月村","春樱溪谷","盛夏湖岸","赤枫古道","雾藤雨林","鸣砂荒漠","凛冬隘口","断月峰"};
        static readonly string[] shades={"9ddb95","eb9da9","74d7ee","ee9968","77d7a0","edc574","b3d8fa","d3b2ff"};
        RectTransform panel,frame,clip,land,arrow;
        readonly RectTransform[] pins=new RectTransform[30],links=new RectTransform[45];
        readonly List<(RectTransform rect, Vector2 p)> units=new();
        readonly Button[] choices=new Button[45],filters=new Button[8];
        readonly Image[] rows=new Image[30];
        readonly Text[] numbers=new Text[30];
        Text section;
        int zone;
        static int Slot(int i)=>i<15?2*i:i+15;
        void SelectZone(int n,bool focus){
            zone=n;section.text=zones[n];
            for(int i=0;i<8;i++)filters[i].image.color=i==n?Hex("415464"):Hex("193342");
            Vector2 center=default;int count=0;
            for(int i=0;i<30;i++){
                var g=FieldPath.Groups[Slot(i)];
                rows[i].gameObject.SetActive(g.zone==n);
                if(g.zone!=n)continue;
                Place(rows[i].rectTransform,1100,238+count*132,494,120);
                center+=g.Center;count++;
            }
            if(focus){zoom=3;origin=Vector2.zero;origin=new Vector2(W/2,H/2)-Project(center/count);Layout();}
        }
        Text coords,bearing,routeInfo,scale;
        Image scaleLine;
        AtlasRoute path;
        Vector2 origin,hero,dragStart,dragBase;
        float zoom=1,lastTick;
        int active=-2;
        bool dragging,dragged;
        static int closedAt=-1;
        public static bool OwnsClick => IsOpen || closedAt==Time.frameCount;
        static Color Hex(string h){ColorUtility.TryParseHtmlString("#"+h,out var c);return c;}
        static bool Available(LunaClient c)=>c && c.IsOnMap && !c.IsDungeon && c.Session.MapTemplateId==1002;
        public static void Toggle(){
            if(IsOpen){instance.Close();return;}
            if(!Available(LunaClient.Instance)){LunaMapLineWindow.Toggle();return;}
            if(!FirstMapView.AllowAtlas())return;
            var root=LunaUiRoot.Ensure();
            if(!instance){
                var go=new GameObject(Id,typeof(RectTransform));
                go.transform.SetParent(root.WindowLayer,false);LunaUiFactory.Stretch((RectTransform)go.transform);
                instance=go.AddComponent<FieldMap>();instance.Build();
            }
            if(LunaMapLineWindow.IsOpen)LunaMapLineWindow.Instance.SetOpen(false);
            instance.transform.SetAsLastSibling();
            instance.panel.gameObject.SetActive(true);
            instance.ResetView();
            instance.lastTick=0;
            root.RegisterOpenWindow(Id,instance.Close);
        }
        void Close(){
            closedAt=Time.frameCount;
            dragging=false;
            panel.gameObject.SetActive(false);
            LunaUiRoot.Instance?.UnregisterWindow(Id);
        }
        void OnDestroy(){if(instance==this){instance=null;LunaUiRoot.Instance?.UnregisterWindow(Id);}}
        static void Place(RectTransform r,float x,float y,float w,float h){
            r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(.5f,.5f);
            r.sizeDelta=new Vector2(w,h);r.anchoredPosition=new Vector2(x+w/2,-y-h/2);
        }
        static T Rect<T>(Transform p,string name,float x,float y,float w,float h) where T: Graphic{
            var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer));
            go.transform.SetParent(p,false);var t=go.AddComponent<T>();t.raycastTarget=false;
            Place(t.rectTransform,x,y,w,h);return t;
        }
        static Image Box(Transform p,float x,float y,float w,float h,Color col){
            var t=Rect<Image>(p,"Fill",x,y,w,h);t.color=col;return t;
        }
        static RawImage Art(Transform p,string name,float x,float y,float w,float h){
            var t=Rect<RawImage>(p,name,x,y,w,h);t.texture=Resources.Load<Texture2D>("Atlas/"+name);return t;
        }
        static Text Label(Transform p,string text,float x,float y,float w,int size,Color c,bool mid=false,bool bold=false){
            var t=LunaUiFactory.CreateText(p,"AtlasText",text,size,bold?FontStyle.Bold:FontStyle.Normal,mid?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft,c,false);
            Place(t.rectTransform,x,y,w,size+12);t.horizontalOverflow=HorizontalWrapMode.Overflow;
            return t;
        }
        static Button Click(Graphic bg,System.Action act){
            bg.raycastTarget=true;var button=bg.gameObject.AddComponent<Button>();button.targetGraphic=bg;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            var colors=button.colors;colors.highlightedColor=new Color(1.4f,1.55f,1.6f);colors.pressedColor=gold;button.colors=colors;
            button.onClick.AddListener(()=>act());return button;
        }
        static Button Key(Transform p,string name,float x,float y,float w,float h,System.Action act){
            var edge=Box(p,x,y,w,h,Hex("496273"));
            var bg=Box(edge.transform,1,1,w-2,h-2,Hex("193342"));
            Label(bg.transform,name,0,(h-35)/2,w-2,21,cream,true,true);
            return Click(bg,act);
        }
        Vector2 Project(Vector2 pos)=>origin+new Vector2(pos.x+2000,2000-pos.y)*(W/4000*zoom);
        static Vector2 Ui(Vector2 v)=>new Vector2(v.x,-v.y);
        void ResetView(){zoom=1;origin=Vector2.zero;dragging=false;Layout();}
        void Layout(){
            origin.x=Mathf.Clamp(origin.x,W*(1-zoom),0);origin.y=Mathf.Clamp(origin.y,H*(1-zoom),0);
            Place(land,origin.x,origin.y,W*zoom,H*zoom);
            foreach(var u in units){
                u.rect.anchoredPosition=Ui(Project(u.p));
                u.rect.localScale=Vector3.one*Mathf.Clamp(zoom*.56f,1,1.55f);
            }
            for(int i=0;i<30;i++){
                int k=Slot(i);
                var a=Project(FieldPath.Groups[k].Center);
                var b=i<15?Project(FieldPath.Groups[k+1].Center):a;
                var mid=(a+b)/2;var pin=mid;
                for(int t=0;t<96;t++){
                    float angle=t*2.4f+i;
                    pin=mid+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(23+5*(t/6));
                    bool clash=false;
                    for(int j=0;j<i;j++){
                        var delta=pin-Ui(pins[j].anchoredPosition);
                        if(Mathf.Abs(delta.x)<47 && Mathf.Abs(delta.y)<39){clash=true;break;}
                    }
                    if(!clash)break;
                }
                pins[i].anchoredPosition=Ui(pin);
                for(int j=0;j<(i<15?2:1);j++){
                    var start=j==0?a:b;var r=links[k+j];
                    r.anchoredPosition=Ui((start+pin)/2);
                    r.sizeDelta=new Vector2((pin-start).magnitude,2);
                    r.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(start.y-pin.y,pin.x-start.x)*Mathf.Rad2Deg);
                }
            }
            int metres=zoom>=4?50:zoom>=2?100:zoom>=1.25?250:500;
            scale.text=metres+" m";scaleLine.rectTransform.sizeDelta=new Vector2(metres*zoom*W/4000,3);
            lastTick=0;
        }
        void Magnify(float f,Vector2 point){
            float z=Mathf.Clamp(zoom*f,1,9);
            origin=point-(point-origin)*(z/zoom);zoom=z;Layout();
        }
        void Zoom(float f)=>Magnify(f,new Vector2(W/2,H/2));
        void Focus(){
            zoom=Mathf.Max(zoom,4f);origin=Vector2.zero;
            origin=new Vector2(W/2,H/2)-Project(hero);Layout();
        }
        void LateUpdate(){
            if(!IsOpen)return;
            var c=LunaClient.Instance;
            if(!Available(c)||c.Session.IsDead){Close();return;}
            var binder=c.GetComponent<LunaWorldBinder>();
            if(!binder||!binder.TryLocalPosition(out var p))return;
            var size=panel.rect.size;
            frame.localScale=Vector3.one*Mathf.Min(size.x/1648f,size.y/1024f,1.22f);
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(clip,Input.mousePosition,null,out var m)){
                var pt=Ui(m-new Vector2(-W/2,H/2));
                if(clip.rect.Contains(m)){
                    float wheel=Input.mouseScrollDelta.y;
                    if(wheel!=0)Magnify(Mathf.Pow(1.23f,Mathf.Sign(wheel)),pt);
                    if(Input.GetMouseButtonDown(0)||Input.GetMouseButtonDown(1)){dragging=true;dragged=false;dragBase=origin;dragStart=pt;}
                }
                if(!Input.GetMouseButton(0)&&!Input.GetMouseButton(1))dragging=false;
                if(dragging && (pt-dragStart).sqrMagnitude>30){dragged=true;origin=dragBase+pt-dragStart;Layout();}
            }
            if(Time.unscaledTime<lastTick)return;
            lastTick=Time.unscaledTime+.07f;
            Display(new Vector2(p.x,p.z),binder.LocalHeading,System.Array.IndexOf(FieldPath.Groups,FieldPath.Target),FieldPath.Route,FieldPath.Next);
        }
        void Display(Vector2 position,float yaw,int chosen,IReadOnlyList<Vector2> route,int step){
            hero=position;var pos=Project(hero);
            arrow.anchoredPosition=Ui(pos);arrow.localEulerAngles=new Vector3(0,0,-yaw);
            coords.text=$"X   {hero.x:F0}       Z   {hero.y:F0}";
            int deg=Mathf.RoundToInt(Mathf.Repeat(yaw,360))%360;
            bearing.text=dirs[((deg+22)/45)%8]+"   "+deg.ToString("000")+"°";
            if(active!=chosen){
                active=chosen;
                if(chosen>=0)SelectZone(FieldPath.Groups[chosen].zone,false);
                for(int i=0;i<30;i++){
                    int k=Slot(i);bool lit=chosen==k||(i<15&&chosen==k+1);
                    numbers[i].color=lit?gold:cream;
                    rows[i].color=lit?Hex("394134"):Hex(i%2==0?"142c38":"102632");
                }
                for(int i=0;i<45;i++)choices[i].image.color=i==chosen?Hex("976529"):Hex("193342");
            }
            path.points.Clear();
            float left=0;
            if(chosen>=0){
                path.points.Add(Ui(pos));var prev=hero;
                for(int i=step;i<route.Count;i++){
                    var p=route[i];left+=Vector2.Distance(prev,p);prev=p;
                    path.points.Add(Ui(Project(p)));
                }
                var g=FieldPath.Groups[chosen];
                string suffix=g.team==""?"入口":g.team+"组";
                routeInfo.text=$"{g.title} · {suffix}   约 {Mathf.Max(0,left-(g.team==""?4:11)):F0} m";
            }else routeInfo.text="点击编号或右侧目标自动寻路";
            path.SetVerticesDirty();
        }
        void Go(int id){
            if(dragging && dragged)return;
            var c=LunaClient.Instance;
            if(!Available(c)||c.Session.IsDead)return;
            var b=c.GetComponent<LunaWorldBinder>();
            if(b&&b.TryLocalPosition(out var p)&&FieldPath.Start(c,p,FieldPath.Groups[id])){
                SelectZone(FieldPath.Groups[id].zone,false);ResetView();
            }else LunaUiPopup.ShowToast("此处无法接入路线，请先回到开阔地");
        }
        void Nearest(int i){
            var groups=FieldPath.Groups;
            Go((groups[i].Center-hero).sqrMagnitude<=(groups[i+1].Center-hero).sqrMagnitude?i:i+1);
        }
        void Build(){
            var cover=Box(transform,0,0,0,0,Hex("020b14ed"));cover.raycastTarget=true;
            panel=cover.rectTransform;LunaUiFactory.Stretch(panel);
            frame=Box(panel,0,0,1620,996,ink).rectTransform;
            frame.anchorMin=frame.anchorMax=new Vector2(.5f,.5f);frame.anchoredPosition=Vector2.zero;
            foreach(int y in new[]{0,994})Box(frame,0,y,1620,2,Hex("997c49"));
            Label(frame,"断月行旅图",30,12,230,37,gold,false,true);
            Label(frame,"1002    /    4 000 × 4 000 m",255,24,320,21,mute);
            Label(frame,"滚轮缩放     ·     拖动查看",770,24,320,19,mute);
            Key(frame,"神器线索",1100,19,148,44,()=>{if(FirstMapView.ViewRelic())Close();else LunaUiPopup.ShowToast("修复武器后解锁神器线索");});
            Key(frame,"分线",1260,19,125,44,()=>{Close();LunaMapLineWindow.Toggle();});
            Key(frame,"收起地图    M",1397,19,197,44,Close);
            Box(frame,199,82,W+4,H+4,Hex("8a7653"));
            var viewport=Box(frame,201,84,W,H,ink);clip=viewport.rectTransform;viewport.raycastTarget=true;
            clip.gameObject.AddComponent<RectMask2D>();
            land=Art(clip,"Terrain",0,0,W,H).rectTransform;
            Key(frame,"全境总览",22,84,158,68,ResetView);
            for(int i=0;i<8;i++){
                int j=i;filters[i]=Key(frame,zones[i],22,171+99*i,158,87,()=>SelectZone(j,true));
                Box(frame,22,171+99*i,6,87,Hex(shades[i]));
            }
            path=Rect<AtlasRoute>(clip,"Trail",0,0,W,H);path.rectTransform.pivot=new Vector2(0,1);path.rectTransform.anchoredPosition=Vector2.zero;
            for(int i=0;i<45;i++){
                links[i]=Box(clip,0,0,2,1,Hex("f4ba85b0")).rectTransform;
                var target=FieldPath.Groups[i];
                if(i>=30){
                    var mark=Box(clip,0,0,11,11,target.key.StartsWith("B")?Hex("ff7777"):cyan);
                    units.Add((mark.rectTransform,target.Center));
                }
                foreach(var mob in target.mobs){
                    int id=i;
                    var dot=Box(clip,0,0,9,9,Hex("442422"));
                    dot.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                    Box(dot.transform,1.5f,1.5f,6,6,Hex("ff926b"));
                    units.Add((dot.rectTransform,new Vector2(mob.x,mob.z)));
                    Click(dot,()=>Go(id));
                }
            }
            for(int i=0;i<30;i++){
                int k=Slot(i);var g=FieldPath.Groups[k];
                var color=i<15?Hex("e7a452"):g.key.StartsWith("B")?Hex("ff6868"):cyan;
                var bg=Box(clip,0,0,42,34,color);
                pins[i]=bg.rectTransform;
                Box(bg.transform,2,2,38,30,ink);
                numbers[i]=Label(bg.transform,g.order.ToString("00"),0,0,42,20,cream,true,true);
                Click(bg,()=>{if(k<30)Nearest(k);else Go(k);});
            }
            arrow=Art(clip,"Player",0,0,66,66).rectTransform;
            Art(clip,"North",24,35,101,101);Label(clip,"N",50,4,50,20,cyan,true,true);
            Key(clip,"+",806,23,54,52,()=>Zoom(1.4f));
            Key(clip,"−",806,81,54,52,()=>Zoom(1/1.4f));
            Key(clip,"定位",777,806,82,51,Focus);
            var bar=Box(clip,20,795,136,62,Hex("081a22cf"));
            scale=Label(bar.transform,"",0,2,136,18,cream,true);
            scaleLine=Box(bar.transform,18,43,100,3,gold);
            var legend=Box(clip,184,800,460,52,Hex("0a1c25dd"));
            Label(legend.transform,"◆   野外怪群",18,10,130,18,Hex("ffa07f"));
            Label(legend.transform,"■   成长入口",165,10,142,18,cyan);
            Label(legend.transform,"■   首领入口",313,10,146,18,Hex("ff7777"));
            Box(frame,1100,84,494,88,Hex("173440"));
            Label(frame,"当前位置",1120,92,120,17,mute);
            coords=Label(frame,"",1120,121,285,24,cyan,false,true);
            Label(frame,"角色朝向",1420,92,160,17,mute);
            bearing=Label(frame,"",1420,121,180,24,cream,false,true);
            section=Label(frame,"",1104,184,250,25,gold,false,true);
            Label(frame,"96 只野怪    /    15 处入口",1360,188,230,18,mute);
            for(int i=0;i<30;i++){
                int j=Slot(i);var g=FieldPath.Groups[j];bool boss=g.key.StartsWith("B");
                var row=rows[i]=Box(frame,0,0,494,120,ink);
                Color color=i<15?Hex("e7a452"):boss?Hex("ff7777"):cyan;
                Box(row.transform,0,0,4,120,color);
                Label(row.transform,g.order.ToString("00"),10,10,48,22,color,true,true);
                Label(row.transform,g.title,64,9,285,23,cream,false,true);
                Label(row.transform,g.enemies,64,46,420,18,mute);
                string kind=i<15?"野外怪群":boss?"首领入口":"成长入口";
                Label(row.transform,$"{kind}    X {g.x}    Z {g.z}",64,78,408,17,color);
                if(i<15){
                    Click(row,()=>Nearest(j));
                    choices[j]=Key(row.transform,"甲",356,6,57,47,()=>Go(j));
                    choices[j+1]=Key(row.transform,"乙",422,6,57,47,()=>Go(j+1));
                }else choices[j]=Key(row.transform,"到入口",356,6,123,47,()=>Go(j));
            }
            SelectZone(0,false);
            Label(frame,"青色箭头为当前位置   ·   金线为寻路轨迹",1102,788,490,19,cyan);
            Label(frame,"野外默认就近选组   ·   副本仅导航至门口",1102,823,490,19,mute);
            Box(frame,1100,866,494,2,line);
            routeInfo=Label(frame,"",1103,877,377,21,gold,false,true);
            Label(frame,"收起地图后继续寻路",1103,919,360,18,mute);
            Key(frame,"停止",1484,884,108,58,FieldPath.Stop);
            panel.gameObject.SetActive(false);
        }
#if UNITY_EDITOR
        public void Preview(){
            Build();panel.gameObject.SetActive(true);ResetView();
            var p=new Vector2(148,260);
            for(int i=0;i<FieldPath.Groups.Length;i++){
                var target=FieldPath.Groups[i];
                if(!FieldPath.Plan(p,target))throw new System.Exception("unreachable "+target.key);
                Display(p,90,i,FieldPath.Route,0);
                if(path.points.Count<2 || Vector2.Distance(path.points[path.points.Count-1],Ui(Project(target.Center)))>6)
                    throw new System.Exception("route alignment "+target.key);
            }
            Zoom(3);Focus();
            if(Vector2.Distance(Project(p),new Vector2(W/2,H/2))>1)
                throw new System.Exception("recenter");
            Debug.Log("[Atlas] 45 projected routes and recenter PASS");
            ResetView();
            if(!FieldPath.Plan(p,FieldPath.Groups[10]))throw new System.Exception("preview path");
            Display(p,324,10,FieldPath.Route,0);
        }
#endif
    }
}
