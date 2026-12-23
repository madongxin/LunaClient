using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Luna.Editor.Windmill
{
    public sealed partial class WindmillValleyBuilder
    {
        const string Market = "Assets/MedievalMarketDemo/Prefabs/Props/General/Fish_Market_";
        const string Hamlet = "Assets/MedievalEnvironmentPack/Prefabs/URP/SM_";
        const string Heath = "Assets/msVFX_Free Smoke Effects Pack/Prefabs/msVFX_Stylized Smoke ";
        const string Human = "Assets/Kevin Iglesias/Human Animations/";
        const string ToolsPath = Human+"Unity Demo Scenes/Human Crafting Animations/Prefabs/Tools/Human_";
        const string Structures = Pack+"Structures/Temperate/Prefabs/";
        static GameObject Asset(string path)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path+".prefab");
            if(!prefab)throw new System.IO.FileNotFoundException(path);
            return prefab;
        }

        static Bounds Extent(GameObject go)
        {
            var rs=go.GetComponentsInChildren<Renderer>().Where(r=>r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if(rs.Length==0)throw new InvalidOperationException("No renderers in "+go.name);
            var b=rs[0].bounds;
            foreach(var r in rs)b.Encapsulate(r.bounds);
            return b;
        }

        public static void InspectSources()
        {
            var test=new[]{Hamlet+"Bucket",Hamlet+"Sack",Hamlet+"Hay_Bale",Hamlet+"Bench_Wood",Hamlet+"Crate",Hamlet+"Table_Wood",
                Market+"Barrel",Market+"Bag.002",Market+"Bag.003",Market+"Box",Market+"Box1",Market+"Box2",Market+"Table",Market+"Bucket_with_Fish2",
                ToolsPath+"Plow",ToolsPath+"Hammer",ToolsPath+"WateringCan",ToolsPath+"Basket",
                Structures+"TimberHouse_A",Structures+"Cottage_A",Structures+"Cart_A",Structures+"MarketStall_A",Structures+"Windmill_A",Structures+"Well_A"};
            foreach(var path in test)
            {
                var src=Asset(path);
                var o=(GameObject)PrefabUtility.InstantiatePrefab(src);
                o.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var b=Extent(o);
                var mats=o.GetComponentsInChildren<Renderer>().SelectMany(r=>r.sharedMaterials).Select(m=>m?m.name:"+MISSING").Distinct();
                Debug.Log($"[Survey] {src.name} mid={b.center:F2} size={b.size:F2} scale={o.transform.localScale:F2} mats={string.Join(",",mats).Substring(0,Math.Min(75,string.Join(",",mats).Length))}");
                if(path.Contains("House")||path.Contains("Cottage")||path.Contains("Plow"))
                {
                    var mesh=o.GetComponentsInChildren<MeshFilter>().Where(m=>m.sharedMesh).OrderByDescending(m=>m.sharedMesh.vertexCount).First();
                    var vertices=mesh.sharedMesh.vertices.Select(v=>mesh.transform.TransformPoint(v)).ToArray();
                    var hi=vertices.Max(p=>p.y);
                    var top=vertices.Where(p=>p.y>hi-.03f).ToArray();
                    var center=top.Aggregate(Vector3.zero,(s,p)=>s+p)/top.Length;
                    Debug.Log($"[Survey] {o.name} peak={center:F3}, max={hi:F3} n={top.Length}");
                }
                Object.DestroyImmediate(o);
            }
            foreach(string name in new[]{"Male/Social/Conversation/HumanM@Talk01","Male/Work/Farming/HumanM@FarmingWithPlow01_R - Loop","Male/Work/Hammering/HumanM@HammeringGround01_R - Loop","Female/Work/Gathering/HumanF@Gathering01"})
            {
                var list=AssetDatabase.LoadAllAssetsAtPath(Human+"Animations/"+name+".fbx").OfType<AnimationClip>();
                foreach(var c in list.Where(c=>!c.name.StartsWith("__preview__")))Debug.Log($"[Survey] {name} = {c.name} human={c.isHumanMotion} loop={c.isLooping} length={c.length}");
            }
            foreach(var sex in new[]{"Male","Female"})
            {
                var r=Asset("Assets/ModularRPGHeroesPBR/Prefabs/BasicCharacters/Basic"+sex+"01");
                var anim=r.GetComponentInChildren<Animator>();
                Debug.Log($"[Survey] {r.name} human={anim.avatar.isHuman} valid={anim.avatar.isValid} avatar={AssetDatabase.GetAssetPath(anim.avatar)}");
                foreach(var s in r.GetComponentsInChildren<SkinnedMeshRenderer>().Where(o=>o.enabled))
                    Debug.Log($"[Outfit] {sex} {s.name} {string.Join(",",s.sharedMaterials.Select(m=>m.name))}");
            }
        }
    }
}
