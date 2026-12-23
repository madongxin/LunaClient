using System;
using System.IO;
using System.Linq;
using Luna.Campaign;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Luna.Editor.Campaign
{
    public static class CampaignBatch
    {
        static CampaignWorkspace Start()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("只限批处理");
            EditorSceneManager.OpenScene(WorldAnchors.Scene);
            return new CampaignWorkspace();
        }

        public static void Bake()
        {
            var ws=Start();
            Debug.Log("[Campaign] "+ws.Export(true));
        }

        [Serializable] sealed class Layout { public Anchor[] anchors; }

        // Explicitly requested, checked import for a new layout or a previously archived bake.
        public static void ImportLayout()
        {
            var ws=Start();
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-lunaCampaignLayout");
            if (index<0 || index+1>=args.Length) throw new InvalidOperationException("需指定点位文件");
            var layout=JsonUtility.FromJson<Layout>(File.ReadAllText(args[index+1]));
            var original=ws.Points;
            var draft=UnityEngine.Object.Instantiate(original);
            try
            {
                draft.anchors=layout.anchors.ToList();
                foreach (var a in draft.anchors)
                {
                    if (!WorldAnchors.TryGround(a.x,a.z,out float h)) throw new InvalidDataException("缺少地形 "+a.id);
                    a.Move(new Vector3(a.x,h,a.z));
                }
                ws.Points=draft;
                Debug.Log("[Campaign] "+ws.Export(false));
                ws.Points=original;
                original.Modify("导入已校验的路线点位",()=>original.anchors=draft.anchors.ToList());
                Debug.Log("[Campaign] "+ws.Export(true));
            }
            finally { UnityEngine.Object.DestroyImmediate(draft); }
        }

        public static void Verify()
        {
            var ws=Start();
            if (ws.Errors.Count!=0) throw new InvalidDataException(string.Join("\n",ws.Errors));
            var required = new[] {"WELL_ANVIL","GRAIN_CART","OUTPOST","HOOF_FORK","FLOWER_CART","SLUICE","ROOT_GATE"};
            foreach (var id in required) ws.Points.anchors.Single(a=>a.id==id);
            Physics.SyncTransforms();
            foreach (var id in required)
            {
                var p=ws.Points.anchors.Single(a=>a.id==id);
                if (!WorldAnchors.TryPickGround(new Ray(p.Position+Vector3.up*100,Vector3.down),out var hit) ||
                    Mathf.Abs(hit.y-p.y)>.25f)
                    throw new InvalidDataException("场景射线拾取失败 "+id);
            }
            Debug.Log("[Campaign] terrain picks 7/7");
            if (!ws.Paths.Any(p=>p.Quest=="C101" && p.Branch) ||
                ws.Warnings.Any(w=>w.Quest=="P01"))
                throw new InvalidDataException("策划路线偏移");
            var prior=File.ReadAllBytes(WorldAnchors.Asset);
            var clone=UnityEngine.Object.Instantiate(ws.Points);
            ws.Points=clone;
            try
            {
                Anchor Well() => clone.anchors.Single(p=>p.id=="WELL_ANVIL");
                var keeper=clone.anchors.Single(p=>p.id=="KEEPER");
                if (!GameObject.Find(StoryPlacement.KeeperModel) || !GameObject.Find(StoryPlacement.CourierModel))
                    throw new InvalidDataException("缺少村民模型");
                var saved=keeper.yaw;
                var radius=Well().radius;
                clone.Modify("预览朝向和交互范围",()=>{keeper.yaw=(saved+15)%360; Well().radius=radius+.2f;});
                var report=ws.Export(false);
                var changes=report.Split('\n').Where(l=>l.StartsWith("~ ")).ToArray();
                if (changes.Length!=2 || !changes.Any(l=>l.Contains("anchors/KEEPER.yaw")) ||
                    !changes.Any(l=>l.Contains("anchors/WELL_ANVIL.radius")))
                    throw new InvalidDataException("放置字段差异错误 "+report);
                keeper.yaw=saved;
                Well().radius=radius;
                Debug.Log("[W30] live models and isolated yaw / radius delta PASS");
                float x=Well().x;
                Undo.IncrementCurrentGroup();
                clone.Modify("移动验收锚点",()=> Well().x=x+.1f);
                Undo.FlushUndoRecordObjects();
                string diff=ws.Export(false);
                if (!diff.Contains("anchors/WELL_ANVIL.x")) throw new InvalidDataException("未发现移动差异 "+diff);
                Debug.Log("[Campaign] "+diff.Split('\n').First(l=>l.Contains("WELL_ANVIL.x")));
                Undo.PerformUndo();
                if (Well().x!=x) throw new InvalidDataException("撤销位置失败");
                Well().x=8000;
                bool blocked=false;
                try { ws.Export(false); }
                catch (InvalidOperationException e) { blocked=e.Message.Contains("越界"); }
                if (!blocked) throw new InvalidDataException("越界未阻断");
                Debug.Log("[Campaign] undo + out of bounds OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clone);
                ws.Points=WorldAnchors.Open();
            }
            var first=ws.Export(true);
            var second=ws.Export(false);
            if (!second.Contains("0 条变更") || !prior.SequenceEqual(File.ReadAllBytes(WorldAnchors.Asset)))
                throw new InvalidDataException("导出不稳定或改变了点位");
            // Probe conflict detection in memory even when the prologue has no ambient enemies.
            var savedSpawns=ws.Spawns;
            try
            {
                var cart=ws.Points.anchors.Single(p=>p.id=="GRAIN_CART");
                ws.Spawns=new[] { new Spawn { spawn_id=100213, map_template_id=1002,
                    monster_template_id=1001, x=cart.x, y=cart.y, z=cart.z, count=1, Aggro=8 } };
                ws.Review();
                if (!ws.Warnings.Any(w=>w.Quest=="P02" && w.Source==ws.Spawns[0]))
                    throw new InvalidDataException("未检出粮车路线的模拟冲突");
            }
            finally
            {
                ws.Spawns=savedSpawns;
                ws.Review();
            }
            Debug.Log($"[Campaign] PASS points={ws.Points.anchors.Count}, spawns={ws.Spawns.Length}, count={ws.Spawns.Sum(s=>s.count)}, warnings={ws.Warnings.Count}, version={CampaignData.Load().content_version}");
        }
    }
}
