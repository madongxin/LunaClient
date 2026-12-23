using System;
using System.Linq;
using Luna.Campaign;
using UnityEditor;
using UnityEngine;

namespace Luna.Editor.Campaign
{
    public sealed partial class CampaignWindow
    {
        int placementIndex, previewIndex;
        string previewLine, previewName;
        bool previewActive;
        string placementId="";
        static readonly string[] Subjects={"守井人","小望 · 路标","送货人","井边铁砧"};
        static readonly string[] Ids={"WELL_KEEPER","XIAOWANG","COURIER","ANSWER_ANVIL"};

        void PlacementPanel()
        {
            var doc=ws.Routes;
            var list=ws.Points.anchors;
            int choice=EditorGUILayout.Popup("场景对象",placementIndex,Subjects);
            if (choice!=placementIndex) { placementIndex=choice; place=false; }
            string id=Ids[choice];
            var npc=Array.Find(doc.npcs,n=>n.id==id);
            var action=Array.Find(doc.interactions,a=>a.id==id);
            string spot=npc?.anchor ?? action?.anchor;
            point=list.FindIndex(a=>a.id==spot);
            if (point<0) { previewActive=false; EditorGUILayout.HelpBox("对象没有匹配锚点",MessageType.Error); return; }
            var a=list[point];
            var steps=doc.quest_steps.Where(s=>s.quest=="P01"||s.quest=="P02").ToArray();
            if (steps.Length==0) return;
            if (placementId!=id)
            {
                placementId=id;
                previewIndex=Mathf.Max(0,Array.FindIndex(steps,s=>s.target==id ||
                    doc.dialogues.Any(d=>d.npc==id && d.step==s.id)));
                Focus(a.Position,8);
            }
            previewIndex=EditorGUILayout.Popup("个人步骤",Mathf.Clamp(previewIndex,0,steps.Length-1),
                steps.Select(s=>s.id+"  "+s.text).ToArray());
            var step=steps[previewIndex];
            string model=id=="WELL_KEEPER" ? StoryPlacement.KeeperModel :
                id=="COURIER" ? StoryPlacement.CourierModel : id=="XIAOWANG" ? "Campaign/Xiaowang" : "WellAnvil";
            EditorGUILayout.LabelField("运行时模型",model+"    /    "+a.id);
            bool flying=id=="XIAOWANG";
            if (npc!=null && !flying)
            {
                var obj=GameObject.Find(model);
                if (!obj) EditorGUILayout.HelpBox("当前场景未找到模型 "+model,MessageType.Warning);
                else
                {
                    EditorGUILayout.ObjectField("场景来源",obj,typeof(GameObject),true);
                    EditorGUILayout.LabelField("待机动画",obj.GetComponentInChildren<Animator>() ? "复用村民动画" : "未发现 Animator");
                }
            }
            var lines=doc.dialogues.Where(d=>d.npc==id && d.step==step.id).ToArray();
            previewActive=action!=null ? step.target==id : lines.Length!=0;
            previewName=Subjects[choice];
            previewLine=action!=null ? (previewActive ? "交互 · "+action.prompt : "当前步骤不能回敲") :
                previewActive ? string.Join("\n",lines.Select(d=>d.text)) : "当前步骤无交谈入口";
            EditorGUILayout.HelpBox(previewLine,previewActive ? MessageType.Info : MessageType.None);
            if (id=="COURIER") EditorGUILayout.HelpBox("以粮车为交互中心，调整半径会同步改变到达与交谈范围。",MessageType.Info);
            if (flying) EditorGUILayout.HelpBox("站位控制飞行路标和到达范围，交谈位置随小望移动。",MessageType.Info);
            if (action!=null) EditorGUILayout.LabelField("音效 / 标记",action.sound+"   /   "+action.marker);
            EditorGUILayout.LabelField("交互顺序","任务动作优先，其次为当前步骤最近的可交谈对象");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("定位")) Focus(a.Position,8);
                place=GUILayout.Toggle(place,"点地放置","Button");
                if (GUILayout.Button("贴地") && WorldAnchors.TryGround(a.x,a.z,out float y))
                    Move(a,new Vector3(a.x,y,a.z));
            }
            EditorGUI.BeginChangeCheck();
            float yaw=EditorGUILayout.Slider("锚点朝向",a.yaw,0,359.9f);
            float radius=EditorGUILayout.DelayedFloatField("触发半径（米）",a.radius);
            if (EditorGUI.EndChangeCheck())
            {
                ws.Points.Modify("调整 "+id,()=>{a.yaw=(float)Math.Round(yaw,2); a.radius=Mathf.Clamp(radius,.1f,100);});
                Review();
            }
            EditorGUILayout.HelpBox("仅编辑 World1002 锚点。Ctrl+Z 撤销，切到双端导出预览差异。",MessageType.Info);
            if (GUI.changed) SceneView.RepaintAll();
        }

        void DrawPlacement(Anchor a)
        {
            if (string.IsNullOrEmpty(placementId)) return;
            var p=StoryPlacement.Position(placementId,a);
            var rotation=StoryPlacement.Rotation(placementId,a);
            Handles.color=previewActive?Amber:Color.gray;
            Handles.DrawWireDisc(a.Position+Vector3.up*.1f,Vector3.up,a.radius);
            Handles.DrawWireDisc(p+Vector3.up*.18f,Vector3.up,.43f);
            Handles.ArrowHandleCap(0,p+Vector3.up*.5f,rotation,1.6f,EventType.Repaint);
            Handles.Label(p+Vector3.up*2.6f,previewName+"   "+(previewActive?"◆ 可交互":"无交互")+"   "+a.radius+" m\n"+
                (previewLine??"").Split('\n')[0], EditorStyles.helpBox);
        }
    }
}
