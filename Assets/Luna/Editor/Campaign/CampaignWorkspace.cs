using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using Luna.Campaign;
using UnityEditor;
using UnityEngine;

namespace Luna.Editor.Campaign
{
    [Serializable] public sealed class Spawn
    {
        public int spawn_id, monster_template_id, count, map_template_id;
        public float x, y, z, scatter_radius, patrol_radius;
        public Vector3 Center => new Vector3(x,y,z);
        [NonSerialized] public float Aggro;
        [NonSerialized] public string Monster;
    }

    public sealed class CampaignWorkspace
    {
        const string RootKey = "Luna.Campaign.ServerRoot";
        const string InterpreterKey = "Luna.Campaign.Python";
        public static string Project => Directory.GetParent(Application.dataPath).FullName;
        public static string Root
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-lunaCampaignServer");
                if (i >= 0 && i+1 < args.Length) return args[i+1];
                var parent = Directory.GetParent(Project).FullName;
                return EditorPrefs.GetString(RootKey, new[] { Path.Combine(parent,"LunaFramework"),
                    Path.Combine(parent,"Desktop","LunaFramework") }.FirstOrDefault(IsServer) ?? "");
            }
            set => EditorPrefs.SetString(RootKey, value);
        }

        public static string Python
        {
            get => EditorPrefs.GetString(InterpreterKey, Application.platform == RuntimePlatform.WindowsEditor ?
                "python.exe" : "python3");
            set => EditorPrefs.SetString(InterpreterKey, value);
        }

        public static bool IsServer(string root) => File.Exists(Path.Combine(root, "scripts/export_campaign.py"));
        public static string Rules => Path.Combine(Root,"config/campaign");
        public static string Source => Path.Combine(Root,"config/tables/spawns.json");
        public WorldAnchors Points;
        public WorldGrid Grid;
        public Spawn[] Spawns;
        public CampaignData Previous, Routes;
        public readonly List<Segment> Paths = new List<Segment>();
        public readonly List<Conflict> Warnings = new List<Conflict>();
        public readonly List<string> Errors = new List<string>();
        public sealed class Segment { public Anchor A,B; public string Quest; public bool Branch; }
        public sealed class Conflict { public Spawn Source; public string Quest; public bool Branch; public float Distance; }
        [Serializable] sealed class Monster { public int template_id; public string name; public float aggro_radius; }
        [Serializable] sealed class Monsters { public Monster[] monsters; }
        [Serializable] sealed class SpawnFile { public Spawn[] spawns; }

        public CampaignWorkspace()
        {
            if (!IsServer(Root)) throw new DirectoryNotFoundException("请选择含 scripts/export_campaign.py 的 LunaFramework 目录");
            Points = WorldAnchors.Open();
            if (!Points) throw new InvalidDataException("缺少 " + WorldAnchors.Asset);
            Grid = new WorldGrid();
            var last=Path.Combine(Rules,"generated/client.json");
            Previous = File.Exists(last) ? JsonUtility.FromJson<CampaignData>(File.ReadAllText(last)) :
                new CampaignData { anchors=Array.Empty<Anchor>(), quests=Array.Empty<Quest>(), content_version="" };
            Routes = Previous;
            var monsters = JsonUtility.FromJson<Monsters>(File.ReadAllText(
                Path.Combine(Root, "config/tables/monsters.json"))).monsters.ToDictionary(m=>m.template_id);
            Spawns = JsonUtility.FromJson<SpawnFile>(File.ReadAllText(Source)).spawns
                .Where(s=>s.map_template_id==1002).OrderBy(s=>s.spawn_id).ToArray();
            foreach (var s in Spawns)
            {
                if (!monsters.TryGetValue(s.monster_template_id, out var m))
                    throw new InvalidDataException("spawns.json 缺少怪物模板，刷点 " + s.spawn_id);
                s.Aggro=m.aggro_radius;
                s.Monster=m.name;
            }
            Review();
        }

        public static float Distance(Vector3 p, Vector3 start, Vector3 end)
        {
            Vector3 v=end-start, d=p-start;
            v.y=d.y=0;
            float t=v.sqrMagnitude>0 ? Mathf.Clamp01(Vector3.Dot(d,v)/v.sqrMagnitude) : 0;
            return (d-t*v).magnitude;
        }

        public void Review()
        {
            Errors.Clear();
            Paths.Clear();
            Warnings.Clear();
            var found = new Dictionary<string, Anchor>();
            foreach (var a in Points.anchors)
            {
                var err=Grid.Check(a);
                if (err!=null) Errors.Add(a.id+" "+err);
                if (string.IsNullOrEmpty(a.id)) continue;
                if (found.ContainsKey(a.id)) Errors.Add(a.id+" 重复 ID");
                foreach (var b in found.Values)
                    if (Distance(a.Position,b.Position,b.Position)<.1f) Errors.Add(a.id+" 与 "+b.id+" 同点");
                found[a.id]=a;
            }
            foreach (var q in Routes.quests)
            foreach (bool branch in new[]{false,true})
            {
                if (branch && string.IsNullOrEmpty(q.alt_route)) continue;
                var path = new List<Anchor>();
                foreach (string id in (branch ? q.alt_route : q.route).Split('>'))
                {
                    if (!found.TryGetValue(id, out var a))
                    {
                        Errors.Add(q.id+" 上版路线找不到 "+id+"，请核对 quests.csv");
                        path.Clear();
                        break;
                    }
                    path.Add(a);
                }
                var start=Paths.Count;
                for (int i=0;i<path.Count;++i)
                    Paths.Add(new Segment { A=path[i], B=path[Math.Min(i+1,path.Count-1)], Quest=q.id, Branch=branch });
                foreach (var s in Spawns)
                {
                    var min=float.PositiveInfinity;
                    for (int j=start;j<Paths.Count;++j)
                        min=Math.Min(min,Distance(s.Center,Paths[j].A.Position,Paths[j].B.Position));
                    if (min<=s.Aggro) Warnings.Add(new Conflict { Source=s, Quest=q.id, Branch=branch, Distance=min });
                }
            }
        }

        public static void CheckResources(CampaignData doc)
        {
            foreach (var r in doc.resources)
            {
                Type type = r.kind=="audio" ? typeof(AudioClip) :
                    r.kind=="texture" ? typeof(Texture2D) : typeof(GameObject);
                if (!Resources.Load(r.key,type))
                    throw new InvalidDataException("resources.csv "+r.id+" 无法加载 "+r.key);
            }
        }

        public string Export(bool write)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("请先退出运行模式");
            if (!WorldAnchors.CorrectScene) throw new InvalidOperationException("请先打开 1002");
            var bake = Path.Combine(Project, "Library/CampaignPreview.json");
            Points.WriteBake(bake, Grid);
            var report = Run(false, bake, "");
            var candidate = JsonUtility.FromJson<CampaignData>(
                File.ReadAllText(Path.Combine(Project,"Library/CampaignCandidate.json")));
            CheckResources(candidate);
            Routes = candidate;
            Review();
            if (!write) return report;
            report=Run(true, bake, candidate.content_version);
            AssetDatabase.SaveAssetIfDirty(Points);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Previous = CampaignData.Load();
            if (Previous.content_version!=candidate.content_version)
                throw new InvalidDataException("Unity 导入版本与导出版本不同");
            return report;
        }

        static string Run(bool write, string bake, string version)
        {
            string Quote(string value) => "\"" + value.Replace("\"","") + "\"";
            var info=new ProcessStartInfo {
                WorkingDirectory=Root, FileName=Python,
                Arguments="-X utf8 scripts/export_campaign.py --unity "+Quote(Project)+" --anchors "+Quote(bake)
                          + (write?" --write --expect "+version:" --preview"),
                StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8,
                RedirectStandardError=true, RedirectStandardOutput=true, UseShellExecute=false, CreateNoWindow=true
            };
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
            using (var process=Process.Start(info))
            {
                var output=process.StandardOutput.ReadToEndAsync();
                var error=process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(45000))
                {
                    process.Kill();
                    throw new TimeoutException("导出超时，请核对 Python 与清单版本");
                }
                string report=output.Result+error.Result;
                if (process.ExitCode!=0) throw new InvalidDataException(report);
                return report;
            }
        }
    }
}
