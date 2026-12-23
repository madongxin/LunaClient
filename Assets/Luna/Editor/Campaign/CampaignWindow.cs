using System;
using System.IO;
using System.Linq;
using Luna.Campaign;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.Editor.Campaign
{
    public sealed partial class CampaignWindow : EditorWindow
    {
        CampaignWorkspace ws;
        int tab, point, spawn;
        bool place, drawSpawns=true, drawPath=true, onlyIssues, settings, bends;
        string query="", report="", failure="", selectedQuest="";
        Vector2 listScroll, bodyScroll, reportScroll;
        static readonly Color Mint=new Color(.25f,1f,.77f);
        static readonly Color Amber=new Color(1f,.69f,.14f);
        static readonly Color Rose=new Color(1f,.28f,.28f);
        static readonly Color Sky=new Color(.27f,.72f,1f);

        [MenuItem("Luna/战役/1002 任务锚点与刷怪审校")]
        public static void ShowTool()
        {
            var win=GetWindow<CampaignWindow>("1002 · 任务与刷怪");
            win.minSize=new Vector2(440,500);
            win.Show();
        }

        void OnEnable()
        {
            SceneView.duringSceneGui+=DrawScene;
            Undo.undoRedoPerformed+=Review;
            EditorSceneManager.sceneOpened+=OnOpened;
            RefreshData();
        }
        void OnDisable()
        {
            SceneView.duringSceneGui-=DrawScene;
            Undo.undoRedoPerformed-=Review;
            EditorSceneManager.sceneOpened-=OnOpened;
            SceneView.RepaintAll();
        }
        void OnOpened(Scene scene, OpenSceneMode mode) => RefreshData();
        void Review()
        {
            ws?.Review();
            Repaint();
            SceneView.RepaintAll();
        }
        void RefreshData()
        {
            ws=null;
            failure="";
            try { ws=new CampaignWorkspace(); }
            catch (Exception e) { failure=e.Message; settings=true; }
            place=false;
            Review();
        }

        void ChooseSource()
        {
            var path=EditorUtility.OpenFolderPanel("选择 LunaFramework 根目录",CampaignWorkspace.Root,"");
            if (path.Length==0) return;
            if (!CampaignWorkspace.IsServer(path)) { failure="目录缺少 scripts/export_campaign.py"; return; }
            CampaignWorkspace.Root=path;
            RefreshData();
        }

        void OnGUI()
        {
            bodyScroll=EditorGUILayout.BeginScrollView(bodyScroll);
            try { Body(); }
            finally { EditorGUILayout.EndScrollView(); }
        }

        void Body()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("LUNA   /   1002   风车谷",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("重读配置",EditorStyles.toolbarButton)) RefreshData();
                settings=GUILayout.Toggle(settings,"设置",EditorStyles.toolbarButton);
            }
            if (settings)
            {
                EditorGUILayout.SelectableLabel(CampaignWorkspace.Root, EditorStyles.miniLabel, GUILayout.Height(18));
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("选择服务端目录")) ChooseSource();
                    if (GUILayout.Button("选择 Python 3"))
                    {
                        var p=EditorUtility.OpenFilePanel("选择 Python 3 解释器","","");
                        if (!string.IsNullOrEmpty(p)) CampaignWorkspace.Python=p;
                    }
                }
                EditorGUILayout.LabelField("解释器",CampaignWorkspace.Python);
            }
            if (failure.Length>0) EditorGUILayout.HelpBox(failure,MessageType.Error);
            if (ws==null || !ws.Points) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("退出运行模式后可以编辑和导出。",MessageType.Info);
                return;
            }
            if (!WorldAnchors.CorrectScene)
            {
                EditorGUILayout.HelpBox("点位与美术场景分开保存。请先打开 TerrainDemoScene。",MessageType.Info);
                if (GUILayout.Button("打开 1002 场景") && !EditorApplication.isPlaying &&
                    EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(WorldAnchors.Scene);
                return;
            }

            var points=ws.Points.anchors;
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField($"{points.Count} 个点位    {ws.Spawns.Length} 组 / {ws.Spawns.Sum(s=>s.count)} 只    " +
                $"{ws.Errors.Count} 错误    {ws.Warnings.Count} 风险", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                drawPath=GUILayout.Toggle(drawPath,"路线");
                bends=GUILayout.Toggle(bends,"道路折点");
                drawSpawns=GUILayout.Toggle(drawSpawns,"刷怪范围");
                onlyIssues=GUILayout.Toggle(onlyIssues,"只看冲突刷点");
                if (GUI.changed) SceneView.RepaintAll();
            }
            var quests=ws.Routes.quests;
            int selected=Array.FindIndex(quests,q=>q.id==selectedQuest)+1;
            int next=EditorGUILayout.Popup("任务筛选",selected,new[]{"全部任务"}.Concat(
                quests.Select(q=>q.id+"  "+q.title)).ToArray());
            if (next!=selected) { selectedQuest=next==0?"":quests[next-1].id; SceneView.RepaintAll(); }
            int nextTab=GUILayout.Toolbar(tab,new[]{"任务锚点","刷怪点","审校","双端导出","NPC 与交互"});
            if (tab!=nextTab) { tab=nextTab; place=false; query=""; listScroll=Vector2.zero; SceneView.RepaintAll(); }
            if (tab<2) query=EditorGUILayout.TextField("查找 ID / 名称",query);
            if (tab==0) AnchorPanel();
            else if (tab==1) SpawnPanel();
            else if (tab==2) ReviewPanel();
            else if (tab==3) ExportPanel();
            else PlacementPanel();
        }

        bool Matches(string text) => text.IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
        bool Selected(string quest) => selectedQuest=="" || selectedQuest==quest;
        bool Risk(Spawn s) => ws.Warnings.Any(w=>w.Source==s && Selected(w.Quest));
        static void Focus(Vector3 pos, float size)
        {
            var view=SceneView.lastActiveSceneView;
            if (!view) view=GetWindow<SceneView>();
            view.LookAt(pos,Quaternion.Euler(64,-12,0),size,false);
            view.Repaint();
        }
        static Vector3 Ground(Spawn s) => WorldAnchors.TryGround(s.x,s.z,out var y) ?
            new Vector3(s.x,y,s.z) : s.Center;

        void AnchorPanel()
        {
            var list=ws.Points.anchors;
            point=Mathf.Clamp(point,0,Mathf.Max(0,list.Count-1));
            listScroll=EditorGUILayout.BeginScrollView(listScroll,GUILayout.Height(148));
            for(int i=0;i<list.Count;i++)
            {
                var a=list[i];
                if (!bends && a.id.StartsWith("R_")) continue;
                if (!Matches(a.id+" "+a.label+" "+a.area)) continue;
                if (selectedQuest!="" && !ws.Paths.Any(p=>p.Quest==selectedQuest && p.A==a)) continue;
                if (GUILayout.Toggle(point==i,$"{a.label}   ·   {a.id}    {a.x:0.#} / {a.z:0.#}","Button") && point!=i)
                {
                    point=i;
                    place=false;
                    Focus(a.Position,14);
                }
            }
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("新增锚点"))
                {
                    int n=1;
                    while (list.Any(p=>p.id=="POINT_"+n)) ++n;
                    var copy=new Anchor{id="POINT_"+n, label="新站位", area="风车谷", radius=2};
                    copy.Move(list.Count>0 ? list[point].Position : new Vector3(148,0,260));
                    ws.Points.Modify("新增任务锚点",()=>list.Add(copy));
                    point=list.Count-1;
                    query=selectedQuest="";
                    place=true;
                    Review();
                }
                if (list.Count==0) return;
                if (GUILayout.Button("定位")) Focus(list[point].Position,13);
                place=GUILayout.Toggle(place,"点地放置","Button");
                if (GUILayout.Button("删除") && EditorUtility.DisplayDialog("删除锚点",list[point].id,"删除","取消"))
                {
                    ws.Points.Modify("删除任务锚点",()=>list.RemoveAt(point));
                    place=false;
                    Review();
                    return;
                }
            }
            if (place) EditorGUILayout.HelpBox("在 Scene 中左键点击地形。Esc 取消。Ctrl+Z 撤销。",MessageType.Info);
            var current=list[point];
            EditorGUI.BeginChangeCheck();
            string id=EditorGUILayout.DelayedTextField("稳定 ID",current.id);
            string label=EditorGUILayout.DelayedTextField("名称",current.label);
            string area=EditorGUILayout.DelayedTextField("区域",current.area);
            var pos=EditorGUILayout.Vector3Field("世界坐标",current.Position);
            float yaw=EditorGUILayout.Slider("朝向",current.yaw,0,359.99f);
            float radius=EditorGUILayout.FloatField("触发半径（米）",current.radius);
            if (EditorGUI.EndChangeCheck())
            {
                ws.Points.Modify("调整任务锚点",()=>{
                    current.id=id.Trim(); current.label=label; current.area=area;
                    current.Move(pos); current.yaw=yaw; current.radius=radius;
                });
                Review();
            }
            bool ok=ws.Grid.Walkable(current.x,current.z,out int x,out int z);
            bool ground=WorldAnchors.TryGround(current.x,current.z,out float h);
            EditorGUILayout.LabelField($"网格 {x}, {z}   {(ok?"可走":"阻挡")}   "+(ground?$"离地 {current.y-h:F2} m":"未找到地面"));
            var error=ws.Grid.Check(current);
            if (error!=null) EditorGUILayout.HelpBox(error,MessageType.Error);
            var old=ws.Previous.anchors.FirstOrDefault(p=>p.id==current.id);
            EditorGUILayout.LabelField(old==null?"新增点位":$"相对已导出坐标 Δ {(current.Position-old.Position).ToString("F2")}");
            EditorGUILayout.LabelField("关联路线",string.Join(" / ",ws.Paths.Where(p=>p.A==current).Select(p=>p.Quest).Distinct()));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("贴合地面") && ground) Move(current,new Vector3(current.x,h,current.z));
                if (GUILayout.Button("保存点位资产")) AssetDatabase.SaveAssetIfDirty(ws.Points);
                if (GUILayout.Button("查看规则源表")) EditorUtility.RevealInFinder(Path.Combine(CampaignWorkspace.Rules,"quests.csv"));
            }
        }

        void Move(Anchor a, Vector3 p)
        {
            if (WorldAnchors.TryGround(p.x,p.z,out float h)) p.y=h;
            ws.Points.Modify("移动 "+a.id,()=>a.Move(p));
            Review();
        }

        void SpawnPanel()
        {
            if (ws.Spawns.Length==0) return;
            listScroll=EditorGUILayout.BeginScrollView(listScroll,GUILayout.Height(225));
            for(int i=0;i<ws.Spawns.Length;i++)
            {
                var s=ws.Spawns[i];
                if (!Matches(s.spawn_id+" "+s.Monster+" "+s.monster_template_id) || (onlyIssues && !Risk(s))) continue;
                if (GUILayout.Toggle(spawn==s.spawn_id,$"{(Risk(s)?"! ":"")}{s.spawn_id}    {s.Monster} × {s.count}   {s.x:0.#}/{s.z:0.#}","Button")
                    && spawn!=s.spawn_id) Locate(s);
            }
            EditorGUILayout.EndScrollView();
            var a=ws.Spawns.FirstOrDefault(s=>s.spawn_id==spawn) ?? ws.Spawns[0];
            EditorGUILayout.LabelField($"{a.spawn_id}   {a.Monster}   ·   模板 {a.monster_template_id}",EditorStyles.boldLabel);
            EditorGUILayout.LabelField("服务器坐标",a.Center.ToString("F2"));
            EditorGUILayout.LabelField($"蓝色散布 {a.scatter_radius} m   黄色巡逻 {a.patrol_radius} m   红色仇恨 {a.Aggro} m");
            EditorGUILayout.HelpBox("圈按地表投影。红圈以固定中心估计，移动中的怪物还可能在圈外发现玩家。",MessageType.Info);
            if (GUILayout.Button("定位选中刷点")) Locate(a);
            if (GUILayout.Button("打开源表所在目录")) EditorUtility.RevealInFinder(CampaignWorkspace.Source);
        }

        void Locate(Spawn s)
        {
            spawn=s.spawn_id;
            drawSpawns=true;
            Focus(Ground(s),Math.Max(18,s.Aggro*1.6f));
        }

        void ReviewPanel()
        {
            if (GUILayout.Button("复核场景和源表")) Run(false);
            foreach (string e in ws.Errors) EditorGUILayout.HelpBox(e, MessageType.Error);
            EditorGUILayout.HelpBox("红色错误需修正后导出。仇恨重叠可继续导出，处理意见保存在本机。",MessageType.Info);
            foreach (var w in ws.Warnings.Where(w=>Selected(w.Quest)))
            {
                var s=w.Source;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button($"{w.Quest} {(w.Branch?"支路":"主路")}   {s.spawn_id}    距中心 {w.Distance:F1} / 仇恨 {s.Aggro:F1} 米")) Locate(s);
                    string key="Luna.Campaign.Note."+w.Quest+"."+w.Branch+"."+s.spawn_id;
                    string note=EditorPrefs.GetString(key,"");
                    string edited=EditorGUILayout.DelayedTextField("处理意见",note);
                    if (note!=edited) EditorPrefs.SetString(key,edited);
                }
            }
        }

        void Run(bool write)
        {
            try
            {
                RefreshData();
                if (ws==null) return;
                report=ws.Export(write);
                reportScroll=Vector2.zero;
                SceneView.RepaintAll();
                ShowNotification(new GUIContent(write?"双端导出完成":"校验通过"));
            }
            catch (Exception e) { failure=e.Message; report=""; }
        }

        void ExportPanel()
        {
            EditorGUILayout.LabelField("上次导出",ws.Previous.content_version.Length>=16 ? ws.Previous.content_version.Substring(0,16) : "待生成");
            EditorGUILayout.HelpBox("先预览变更。双端导出会保存点位资产、写入本地服务端候选配置和 Unity Resources。不会更新线上服。",MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("校验并预览差异",GUILayout.Height(32))) Run(false);
                if (GUILayout.Button("双端导出",GUILayout.Height(32))) Run(true);
            }
            if (GUILayout.Button("查看候选版本目录"))
                EditorUtility.RevealInFinder(Path.Combine(CampaignWorkspace.Rules,"generated/manifest.json"));
            reportScroll=EditorGUILayout.BeginScrollView(reportScroll,GUILayout.MinHeight(200));
            EditorGUILayout.TextArea(report,EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        void DrawScene(SceneView view)
        {
            if (ws==null || !ws.Points || !WorldAnchors.CorrectScene || EditorApplication.isPlaying) return;
            var points=ws.Points.anchors;
            using (new Handles.DrawingScope())
            {
                if (drawPath)
                {
                    foreach (var p in ws.Paths)
                        if (Selected(p.Quest) && p.A!=p.B)
                        {
                            Handles.color=p.Branch ? Amber : Mint;
                            Vector3 from=p.A.Position, to=p.B.Position;
                            int n=Mathf.CeilToInt(Vector3.Distance(from,to)/4f);
                            var path=new Vector3[n+1];
                            for(int i=0;i<=n;i++)
                            {
                                var sample=Vector3.Lerp(from,to,i/(float)n);
                                if (WorldAnchors.TryGround(sample.x,sample.z,out float y)) sample.y=y;
                                path[i]=sample+Vector3.up*.3f;
                            }
                            Handles.DrawAAPolyLine(3,path);
                        }
                }
                if (drawSpawns)
                foreach (var s in ws.Spawns)
                {
                    if ((onlyIssues && !Risk(s)) || (tab==1 && !Matches(s.spawn_id+" "+s.Monster+" "+s.monster_template_id))) continue;
                    Vector3 pos=Ground(s)+Vector3.up*.15f;
                    Handles.color=Sky; Handles.DrawWireDisc(pos,Vector3.up,s.scatter_radius);
                    Handles.color=Amber; Handles.DrawWireDisc(pos,Vector3.up,s.patrol_radius);
                    Handles.color=Rose; Handles.DrawWireDisc(pos,Vector3.up,s.Aggro);
                    if (s.spawn_id==spawn || HandleUtility.GetHandleSize(pos)<15f)
                        Handles.Label(pos,$"{s.spawn_id} ×{s.count}");
                }
                foreach (var a in points)
                {
                    if (!bends && a.id.StartsWith("R_")) continue;
                    Vector3 p=a.Position+Vector3.up*.2f;
                    Handles.color=ws.Grid.Check(a)==null?Mint:Rose;
                    Handles.DrawWireDisc(p,Vector3.up,a.radius);
                    Handles.DrawLine(p,p+Quaternion.Euler(0,a.yaw,0)*Vector3.forward*a.radius);
                    Handles.Label(p+Vector3.up*.4f,a.id+" · "+a.label);
                    if (tab!=4 && !place && Handles.Button(p,Quaternion.identity,.32f,.52f,Handles.SphereHandleCap))
                    { tab=0; point=points.IndexOf(a); Repaint(); }
                }
                if ((tab!=0 && tab!=4) || point<0 || point>=points.Count) return;
                if (tab==4) DrawPlacement(points[point]);
                var selected=points[point];
                if (!place)
                {
                    EditorGUI.BeginChangeCheck();
                    var p=Handles.PositionHandle(selected.Position, Quaternion.identity);
                    if (EditorGUI.EndChangeCheck()) Move(selected,p);
                    return;
                }
                var e=Event.current;
                if (e.type==EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
                if (e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape) { place=false; e.Use(); Repaint(); }
                if (e.type!=EventType.MouseDown || e.button!=0 || e.alt) return;
                var ray=HandleUtility.GUIPointToWorldRay(e.mousePosition);
                if (WorldAnchors.TryPickGround(ray,out var ground)) { place=false; Move(selected,ground); }
                else ShowNotification(new GUIContent("未命中 1002 地形"));
                e.Use();
            }
        }
    }
}
