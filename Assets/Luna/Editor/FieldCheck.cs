using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using System;
using System.IO;
using System.Linq;
using Luna.UI;
using Luna.Combat;

namespace Luna.Editor
{
    public static class FieldCheck
    {
        const string Folder="Assets/Luna/Resources/FieldUnits/";
        static void Model(string key,string path,string run=null)
        {
            var src=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/"+path+".prefab");
            var obj=UnityEngine.Object.Instantiate(src);
            try{
                var anim=obj.GetComponentInChildren<Animator>();
                if(!anim)anim=obj.AddComponent<Animator>();
                anim.applyRootMotion=false;
                if(run!=null){
                    var original=(AnimatorController)anim.runtimeAnimatorController;
                    var source=original?original.animationClips:null;
                    string file=Folder+key+".controller";
                    var ctrl=AssetDatabase.LoadAssetAtPath<AnimatorController>(file);
                    if(!ctrl){
                        ctrl=AnimatorController.CreateAnimatorControllerAtPath(file);
                        var sm=ctrl.layers[0].stateMachine;
                        AnimatorState State(string name){
                            var s=sm.AddState(name);
                            if(key=="Sand"||key=="Widow"){
                                string clip=name switch {"Attack01"=>"Attack1","GetHit"=>"TakeDamage.002","Die"=>"Death","IdleNormal"=>"Idle",_=>"Walk"};
                                s.motion=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Spiders/Animations/"+clip+".anim");
                            }else s.motion=source.First(c=>c.name.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0);
                            if(!s.motion)throw new Exception("Missing "+name);
                            return s;
                        }
                        ctrl.AddParameter("Speed",AnimatorControllerParameterType.Float);
                        ctrl.AddParameter("Dead",AnimatorControllerParameterType.Bool);
                        var idle=State("IdleNormal");var move=State(run);var dead=State("Die");
                        sm.defaultState=idle;
                        void Link(AnimatorStateTransition t,AnimatorConditionMode mode,string param){
                            t.hasExitTime=false;t.duration=.06f;t.canTransitionToSelf=false;
                            t.AddCondition(mode,.2f,param);
                        }
                        Link(idle.AddTransition(move),AnimatorConditionMode.Greater,"Speed");
                        Link(move.AddTransition(idle),AnimatorConditionMode.Less,"Speed");
                        Link(sm.AddAnyStateTransition(dead),AnimatorConditionMode.If,"Dead");
                        Link(dead.AddTransition(idle),AnimatorConditionMode.IfNot,"Dead");
                        foreach(var trigger in new[]{"Attack","Hit"}){
                            ctrl.AddParameter(trigger,AnimatorControllerParameterType.Trigger);
                            var act=State(trigger=="Attack"?"Attack01":"GetHit");
                            var t=sm.AddAnyStateTransition(act);
                            Link(t,AnimatorConditionMode.If,trigger);
                            t.AddCondition(AnimatorConditionMode.IfNot,0,"Dead");
                            var back=act.AddTransition(idle);back.hasExitTime=true;back.exitTime=.86f;back.duration=.08f;
                        }
                    }
                    anim.runtimeAnimatorController=ctrl;
                }
                foreach(var rend in obj.GetComponentsInChildren<SkinnedMeshRenderer>()){
                    Debug.Log($"[Field] {key} {rend.bounds.size} {rend.sharedMaterial?.shader?.name}");
                    var mats=rend.sharedMaterials;
                    for(int j=0;j<mats.Length;j++){
                        var mat=mats[j];if(!mat||mat.shader.name.StartsWith("Universal Render Pipeline/"))continue;
                        var file=Folder+key+AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mat))+".mat";
                        var existing=AssetDatabase.LoadAssetAtPath<Material>(file);
                        if(existing){mats[j]=existing;continue;}
                        var lit=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        lit.mainTexture=mat.mainTexture;lit.color=mat.color;
                        AssetDatabase.CreateAsset(lit,file);mats[j]=lit;
                    }
                    rend.sharedMaterials=mats;
                }
                PrefabUtility.SaveAsPrefabAsset(obj,Folder+key+".prefab",out bool ok);
                if(!ok)throw new Exception(path);
            }finally{UnityEngine.Object.DestroyImmediate(obj);}
        }
        public static void Prepare(){
            Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
            Model("Mushroom","RPGMonsterBuddiesPBRPA/Prefab/MushroomAngryPBR","RunFWD");
            Model("Cactus","RPGMonsterBuddiesPBRPA/Prefab/CactusPBR","RunFWD");
            Model("Widow","Spiders/Prefabs/Black Widow","Walk");
            Model("Sand","Spiders/Prefabs/Sand Spider","Walk");
            Model("Chest","RPGMonsterPartnersPBRPolyart/Prefabs/Character/ChestMonsterPBRDefault","Run");
            Model("Slime","Luna/Content/Combat/Monsters/LunaSlime");
            Model("Footman","Luna/Content/Combat/Monsters/LunaBossFootman");
            Model("Turtle","RPG Monster DUO PBR Polyart/Prefabs/PBRDefault/TurtleShellPBR","RunFWD");
            Model("Eye","RPGMonsterPartnersPBRPolyart/Prefabs/Character/BeholderPBRDefault","Run");
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();Validate();
        }
        public static void Validate(){
            var groups=FieldPath.Groups;
            if(groups.Length!=127 || groups.Select(g=>g.UniqueId).Distinct().Count()!=127 ||
               groups.Count(g=>g.IsPortal)!=15 || groups.Count(g=>g.Layer==0)!=63 ||
               groups.Where(g=>g.Layer==0).Sum(g=>g.mobs.Length)!=168 ||
               groups.Count(g=>g.team=="路" && g.mobs.Length==3)!=32 ||
               groups.Count(g=>g.team=="营" && g.mobs.Length==5)!=16 ||
               groups.Count(g=>g.team=="稀" && g.mobs.Length==1 && g.mobs[0].elite)!=16 ||
               groups.SelectMany(g=>g.mobs).Select(m=>(m.x,m.z)).Distinct().Count()!=360)throw new Exception($"group size {groups.Length}/{groups.Sum(g=>g.mobs.Length)}");
            var from=new Vector2(148,260);
            foreach(var g in groups.OrderBy(g=>g.order)){
                foreach(var origin in new[]{new Vector2(179.3f,324.2f),new Vector2(148,260),from}){
                    if(!FieldPath.Plan(origin,g) || FieldPath.Route.Count==0)
                        throw new Exception("No path: "+g.UniqueId+" from "+origin);
                    if(!g.IsPortal && !FieldPath.IsOutsideTargetActivation(FieldPath.Route.Last(),g))
                        throw new Exception("Unsafe end: "+g.UniqueId);
                }
                from=g.Center;
            }
            var data=JsonUtility.FromJson<Luna.Campaign.CampaignData>(Resources.Load<TextAsset>("Campaign/campaign").text);
            if(data.skill_unlocks.Length!=18||data.skill_unlocks.Any(r=>r.level!=1))throw new Exception("skills");
            Debug.Log("[Field] 381 routes (127 targets / 360 mobs) and skills PASS");
            foreach(uint id in new uint[]{1401,1402,1500,1501,1502,1503,1504,1505,1506,1507,1508,1509,1510,1511,1512,1513,1514,1515,1516,1517,1518,1519,1520,1521,1522,1523,1524,1525,1526,1527,1528,1529,1531}){
                var s=new Luna.Aoi.RemoteEntityState{EntityId=id,EntityType=1,TemplateId=id,Hp=260,MaxHp=260,LifeState="ALIVE"};
                var v=MonsterEntityView.Spawn(s,null,Vector3.zero);
                var a=v.GetComponentInChildren<Animator>();
                if(!a||!a.runtimeAnimatorController)throw new Exception("missing actor "+id);
                a.Rebind();a.Update(0);v.TriggerAttack();a.Update(.15f);v.TriggerDeath();a.Update(.2f);
                Debug.Log("[Field] actor "+id+" "+a.runtimeAnimatorController.name);
                UnityEngine.Object.DestroyImmediate(v.gameObject);
            }
            Debug.Log("[Field] PASS");
        }
    }
}
