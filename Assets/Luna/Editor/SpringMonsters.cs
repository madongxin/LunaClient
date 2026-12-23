using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Luna.Combat;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Luna.Editor
{
    public static class SpringMonsters
    {
        const string Source=SpringImport.Folder;
        const string Prefabs="Assets/Luna/Resources/SpringMonsters/";
        static void Require(bool ok,string problem) { if(!ok) throw new InvalidDataException("Spring: "+problem); }
        static AnimatorController MakeController(string id)
        {
            string path=Source+id+".controller";
            var existing=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if(existing)
            {
                var machine=existing.layers[0].stateMachine;
                foreach(var t in machine.states.SelectMany(s=>s.state.transitions).Concat(machine.anyStateTransitions))
                {
                    t.interruptionSource=TransitionInterruptionSource.None;
                    t.orderedInterruption=true;
                    EditorUtility.SetDirty(t);
                }
                return existing;
            }
            var clips=AssetDatabase.LoadAllAssetsAtPath(Source+"UAL1_Standard.fbx").OfType<AnimationClip>()
                .Where(c=>c.humanMotion && !c.name.StartsWith("__")).ToDictionary(c=>c.name.Split('|').Last());
            var ctrl=AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed",AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack",AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Hit",AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Dead",AnimatorControllerParameterType.Bool);
            var sm=ctrl.layers[0].stateMachine;
            AnimatorState State(string key,string clip,float speed,int x,int y)
            {
                var s=sm.AddState(key,new Vector3(x,y,0));
                s.motion=clips[clip];s.speed=speed;s.iKOnFeet=false;
                return s;
            }
            var idle=State("Idle","Sword_Idle",1,300,40);
            var run=State("Run","Jog_Fwd_Loop",id=="Puglin"?1.34f:1.09f,600,40);
            var attack=State("Attack","Sword_Attack",id=="Puglin"?1.70f:1.34f,300,150);
            var hit=State("Hit","Hit_Chest",1,600,150);
            var dead=State("Death","Death01",1.45f,300,265);
            sm.defaultState=idle;
            AnimatorStateTransition Link(AnimatorState from, AnimatorState to,float seconds)
            {
                var t=from==null?sm.AddAnyStateTransition(to):from.AddTransition(to);
                t.hasExitTime=false;t.hasFixedDuration=true;t.duration=seconds;t.canTransitionToSelf=false;
                t.interruptionSource=TransitionInterruptionSource.None;
                t.orderedInterruption=true;
                return t;
            }
            Link(null,dead,.055f).AddCondition(AnimatorConditionMode.If,0,"Dead");
            Link(dead,idle,0).AddCondition(AnimatorConditionMode.IfNot,0,"Dead");
            foreach(var key in new[]{attack,hit})
            {
                var trigger=Link(null,key,.035f);
                trigger.AddCondition(AnimatorConditionMode.IfNot,0,"Dead");
                trigger.AddCondition(AnimatorConditionMode.If,0,key.name);
                var exit=Link(key,idle,.09f);
                exit.hasExitTime=true;exit.exitTime=.86f;
            }
            Link(idle,run,.11f).AddCondition(AnimatorConditionMode.Greater,.48f,"Speed");
            Link(run,idle,.11f).AddCondition(AnimatorConditionMode.Less,.32f,"Speed");
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }
        // Import just the original FBX and create a Unity wrapper. Network position stays on the parent.
        static void BuildOne(string id)
        {
            var src=AssetDatabase.LoadAssetAtPath<GameObject>(Source+id+".fbx");
            var root=new GameObject(id);
            try
            {
                var rig=Object.Instantiate(src,root.transform,false);
                rig.name="Rig";
                var anim=rig.GetComponent<Animator>();
                Require(anim && anim.avatar && anim.avatar.isValid && anim.isHuman,id+" avatar");
                anim.applyRootMotion=false;
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                anim.runtimeAnimatorController=MakeController(id);
                var shader=Shader.Find("Universal Render Pipeline/Lit");
                Require(shader!=null,"URP Lit missing");
                var path=Source+id+".mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}
                mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"T_"+id+"_BaseColor_1.png"));
                mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"T_"+id+"_Normal.png"));
                mat.EnableKeyword("_NORMALMAP");mat.SetFloat("_Smoothness",.22f);
                Require(mat.GetTexture("_BaseMap") && mat.GetTexture("_BumpMap"),"textures absent");
                EditorUtility.SetDirty(mat);
                var skins=rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach(var s in skins) {
                    s.sharedMaterials=Enumerable.Repeat(mat,Math.Max(1,s.sharedMaterials.Length)).ToArray();
                    s.updateWhenOffscreen=true;
                }
                var pose=root.AddComponent<SpringMonsterPose>();
                pose.rig=anim;pose.isPuglin=id=="Puglin";
                pose.body=skins.Single(s=>s.name.EndsWith("_Body"));
                pose.weapon=skins.Single(s=>s.name.EndsWith(pose.isPuglin?"_Stick":"_Mace"));
                PrefabUtility.SaveAsPrefabAsset(root,Prefabs+id+".prefab",out bool ok);
                Require(ok,id+" prefab save");
            }finally{Object.DestroyImmediate(root);}
        }
        public static void Generate()
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(Source+"UAL1_Standard.fbx");
            var clips=importer.clipAnimations;
            var idle=clips.Single(c=>c.name.EndsWith("Sword_Idle",StringComparison.Ordinal));
            if(!idle.loopTime){idle.loopTime=true;importer.clipAnimations=clips;importer.SaveAndReimport();}
            Directory.CreateDirectory(Prefabs);AssetDatabase.Refresh();
            BuildOne("Puglin");BuildOne("Imp");
            AssetDatabase.SaveAssets();
            Validate();
        }

        static float MinY(SkinnedMeshRenderer skin,Mesh mesh,Transform origin)
        {
            skin.BakeMesh(mesh);
            var t=skin.transform;
            return mesh.vertices.Min(v=>t.TransformPoint(v).y)-origin.position.y;
        }
        static void Test(uint id)
        {
            var entry=SpringMonsterPose.Entry(id);
            Require(entry.Prefab!=null,"Missing "+id);
            var go=Object.Instantiate(entry.Prefab);
            var temp=new Mesh();
            try
            {
                go.transform.localScale=Vector3.one*entry.Scale;
                var pose=go.GetComponent<SpringMonsterPose>();
                Animator anim=pose.rig;
                anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();anim.Update(0);
                Require(anim.avatar.isValid && anim.isHuman && !anim.applyRootMotion,"animator");
                void Tick() {anim.Update(1f/60);pose.Conform();}
                bool Is(string s)=>anim.GetCurrentAnimatorStateInfo(0).shortNameHash==Animator.StringToHash(s);
                anim.SetFloat("Speed",4);
                for(int i=0;i<18;i++)Tick();
                var info=anim.GetCurrentAnimatorStateInfo(0);
                Debug.Log($"[Spring] chase hash={info.shortNameHash} expected={Animator.StringToHash("Run")} speed={anim.GetFloat("Speed")} norm={info.normalizedTime} active={anim.isActiveAndEnabled} fade={anim.IsInTransition(0)}");
                Require(Is("Run"),"no chase");
                anim.SetFloat("Speed",0);
                for(int i=0;i<18;i++)Tick();
                anim.SetTrigger("Attack");
                int swings=0;float bottom=999;
                for(int i=0;i<85;i++){
                    Tick();
                    if(Is("Attack"))swings++;
                    var depth=MinY(pose.weapon,temp,go.transform);
                    if(depth<.015f && depth<bottom)Debug.Log($"[Spring] low at frame {i}, y={depth:F5}, state={anim.GetCurrentAnimatorStateInfo(0).shortNameHash}");
                    bottom=Mathf.Min(bottom,depth);
                }
                Require(swings>20,"attack missing");
                anim.SetTrigger("Hit");
                for(int i=0;i<8;i++)Tick();
                Require(Is("Hit"),"hit missing");
                anim.SetBool("Dead",true);
                float death=999,rest=999;
                for(int i=0;i<114;i++){
                    Tick();
                    if(i<4)continue;
                    rest=Mathf.Min(MinY(pose.body,temp,go.transform),MinY(pose.weapon,temp,go.transform));
                    death=Mathf.Min(death,rest);
                }
                Debug.Log($"[Spring] id={id} attack_frames={swings} weapon_min={bottom:F4} death_min={death:F4} rest={rest:F4} death_time={anim.GetCurrentAnimatorStateInfo(0).normalizedTime:F2}");
                Require(bottom>=.005f && death>=-.012f && Mathf.Abs(rest)<.03f,entry.DisplayName+" floor check");
                Require(Is("Death") && anim.GetCurrentAnimatorStateInfo(0).normalizedTime>=.99f,"incomplete death");
                pose.ResetPose();Tick();
                Require(Is("Idle") && pose.rig.transform.localPosition.sqrMagnitude<.0001f,"revive");
            } finally {Object.DestroyImmediate(temp);Object.DestroyImmediate(go);}
        }
        // Exercise the same view and damage/death signals as an AOI enter on map 1002.
        static void Field(uint id,float x,float z,float yaw)
        {
            var p=new Vector3(x,0,z);
            var tile=Terrain.activeTerrains.Single(t=>{
                var d=p-t.transform.position;var size=t.terrainData.size;
                return d.x>=0 && d.z>=0 && d.x<size.x && d.z<size.z;
            });
            var baseY=tile.transform.position.y;
            p.y=tile.SampleHeight(p)+baseY;
            Physics.SyncTransforms();
            var hits=Physics.OverlapCapsule(p+Vector3.up*.7f,p+Vector3.up*1.8f,.65f,~0,QueryTriggerInteraction.Ignore)
                .Where(o=>!(o is TerrainCollider)).Select(o=>o.name).ToArray();
            var local=p-tile.transform.position;
            var size=tile.terrainData.size;
            float slope=tile.terrainData.GetSteepness(local.x/size.x,local.z/size.z);
            Debug.Log($"[Spring] spawn {id} ({x},{z}) y={p.y:F3} slope={slope:F1} blockers={string.Join(",",hits)}");
            Require(hits.Length==0,"spawn blocked "+id);
            var state=new Luna.Aoi.RemoteEntityState{EntityId=id,EntityType=1,TemplateId=id,
                X=p.x,Y=p.y,Z=p.z,Yaw=yaw,Hp=260,MaxHp=260,LifeState="ALIVE"};
            var view=MonsterEntityView.Spawn(state,null,p);
            var mesh=new Mesh();
            var verts=new List<Vector3>();
            float Bottom(SkinnedMeshRenderer skin)
            {
                skin.BakeMesh(mesh);mesh.GetVertices(verts);
                var m=skin.transform.localToWorldMatrix;
                float lowest=999;
                foreach(var v in verts)
                {
                    var pos=m.MultiplyPoint3x4(v);
                    lowest=Mathf.Min(lowest,pos.y-baseY-tile.SampleHeight(pos));
                }
                return lowest;
            }
            try
            {
                var pose=view.GetComponentInChildren<SpringMonsterPose>();
                Require(pose!=null && pose.rig && !pose.rig.applyRootMotion,"view lost rig");
                var anim=pose.rig;
                void Step(){anim.Update(1f/60);pose.Conform();}
                anim.Rebind();anim.Update(0);
                view.TriggerAttack();
                float swing=999,fall=999,rest=999,club=999;
                int attacks=0;
                for(int i=0;i<85;i++)
                {
                    Step();
                    if(anim.GetCurrentAnimatorStateInfo(0).shortNameHash==Animator.StringToHash("Attack"))attacks++;
                    swing=Mathf.Min(swing,Bottom(pose.weapon));
                }
                state.Hp=0;state.LifeState="DEAD";view.ApplyState(state,p);view.TriggerDeath();
                for(int i=0;i<115;i++)
                {
                    Step();rest=Bottom(pose.body);club=Bottom(pose.weapon);
                    fall=Mathf.Min(fall,Mathf.Min(rest,club));
                }
                Debug.Log($"[Spring] field {id} ({x},{z}) swing={swing:F4} death_min={fall:F4} rest_body={rest:F4} rest_weapon={club:F4}");
                Require(attacks>20 && swing>.001f && fall>-.018f && Mathf.Abs(rest)<.055f,"field contact "+id);
                Require(view.IsDead && anim.GetCurrentAnimatorStateInfo(0).normalizedTime>=1f,"field death");
                state.LifeState="ALIVE";state.Hp=260;view.ApplyState(state,p);Step();
                Require(!view.IsDead && !anim.GetBool("Dead"),"field respawn");
            }finally{Object.DestroyImmediate(view.gameObject);Object.DestroyImmediate(mesh);}
        }
        public static void Validate()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Test(SpringMonsterPose.Puglin);
            Test(SpringMonsterPose.Imp);
            EditorSceneManager.OpenScene("Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity",OpenSceneMode.Single);
            Field(1401,136,257,76);
            Field(1402,138,267,125);
            Field(1401,412,356,180);
            Field(1402,436,364,225);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Debug.Log("[Spring] client validation PASS");
        }
    }
}
