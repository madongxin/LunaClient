using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

namespace Luna.Editor.Windmill
{
    public sealed partial class WindmillValleyBuilder
    {
        static AnimationClip Action(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(Human+"Animations/"+path+".fbx")
                .OfType<AnimationClip>().First(c=>c.isHumanMotion&&!c.name.StartsWith("__preview__"));
        }

        static RuntimeAnimatorController Routine(string role,bool female)
        {
            var file=Dir+role+".controller";
            var ac=AssetDatabase.LoadAssetAtPath<AnimatorController>(file);
            if(!ac)ac=AnimatorController.CreateAnimatorControllerAtPath(file);
            var graph=ac.layers[0].stateMachine;
            AnimatorState Step(string key,AnimationClip clip,float speed)
            {
                var s=graph.states.Select(x=>x.state).FirstOrDefault(x=>x.name==key);
                if(!s)s=graph.AddState(key,new Vector3(210,65+82*graph.states.Length));
                s.motion=clip;
                s.speed=speed;
                s.writeDefaultValues=true;
                EditorUtility.SetDirty(s);
                return s;
            }
            void Then(AnimatorState from,AnimatorState to,float exit)
            {
                var edge=from.transitions.FirstOrDefault(t=>t.destinationState==to);
                if(!edge)edge=from.AddTransition(to);
                edge.hasExitTime=true;
                edge.exitTime=exit;
                edge.hasFixedDuration=true;
                edge.duration=.32f;
                EditorUtility.SetDirty(edge);
            }
            var sex=female?"Female/":"Male/";
            var tag=female?"HumanF@":"HumanM@";
            var rest=Step("Rest",Action(sex+"Idles/"+tag+"Idle01"),.87f);
            if(role=="Farmhand")
            {
                var work=Step("Tend crop",Action("Male/Work/Farming/HumanM@FarmingWithPlow01_R - Loop"),.72f);
                graph.defaultState=work;
            }
            else if(role=="Miller")
            {
                var lift=Step("Sort sacks",Action("Male/Work/Gathering/HumanM@Gathering01"),.64f);
                Then(lift,rest,4);Then(rest,lift,1);
                graph.defaultState=lift;
            }
            else
            {
                var talk=Step("Conversation",Action(sex+"Social/Conversation/"+tag+"Talk01"),female?.86f:.76f);
                Then(rest,talk,female?1:2);
                Then(talk,rest,.92f);
                graph.defaultState=female?talk:rest;
            }
            EditorUtility.SetDirty(graph);
            EditorUtility.SetDirty(ac);
            return ac;
        }

        static Material Fabric(Material src,string id,Color tint)
        {
            var path=Dir+id+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(src); AssetDatabase.CreateAsset(mat,path);}
            if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",tint);
            if(mat.HasProperty("_Tint"))mat.SetColor("_Tint",tint);
            if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",.28f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        void Dress(Transform holder,GameObject npc,string role)
        {
            var actor=npc.GetComponentInChildren<Animator>();
            actor.runtimeAnimatorController=Routine(role,role=="Produce vendor");
            if(role=="Well keeper")Hat(npc,actor,false);
            var cloth=role=="Produce vendor"?new Color(1,.78f,.52f):
                      role=="Well keeper"?new Color(.74f,.83f,.74f):
                      role=="Farmhand"?new Color(.58f,.79f,.45f):new Color(.65f,.52f,.43f);
            foreach(var sk in npc.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if(sk.name.StartsWith("Hair"))
                    sk.sharedMaterial=Fabric(sk.sharedMaterial,"Chestnut",new Color(.48f,.38f,.31f));
                if(sk.name.StartsWith("Cloth"))
                    sk.sharedMaterial=Fabric(sk.sharedMaterial,role+" linen",cloth);
            }
            if(role=="Farmhand")
            {
                actor.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                Hat(npc,actor,true);
                var plow=(GameObject)PrefabUtility.InstantiatePrefab(Asset(ToolsPath+"Plow"),holder);
                plow.transform.localScale=Vector3.one*1.17f;
                var grip=holder.gameObject.AddComponent<Luna.Player.HarvestHands>();
                grip.actor=actor;
                grip.implement=plow.transform;
            }
        }

        GameObject Prop(Transform group,string path,float x,float z,float yaw,float size=1,float lift=0)
        {
            var o=(GameObject)PrefabUtility.InstantiatePrefab(Asset(path),group);
            o.transform.SetPositionAndRotation(At(x,z),Quaternion.Euler(0,yaw,0));
            o.transform.localScale=Vector3.one*size;
            foreach(var renderer in o.GetComponentsInChildren<MeshRenderer>())renderer.sharedMaterials=renderer.sharedMaterials.Select(Surface).ToArray();
            var b=Extent(o);
            var groundPoint=At(x,z,.054f+lift);
            o.transform.position+=groundPoint-new Vector3(b.center.x,b.min.y,b.center.z);
            return o;
        }

        void Chimney(GameObject house,bool timber)
        {
            var pos=house.transform.TransformPoint(timber?new Vector3(3.95f,11.13f,-.30f):new Vector3(-3.88f,6.70f,-.35f));
            var o=(GameObject)PrefabUtility.InstantiatePrefab(Asset(Heath+"1"),house.transform.parent);
            o.transform.SetPositionAndRotation(pos,Quaternion.identity);
            o.transform.localScale=Vector3.one;
            o.name="Hearth "+house.transform.position.x.ToString("F0");
            var p=o.GetComponent<ParticleSystem>();
            p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=p.main;
            main.duration=7; main.loop=true; main.prewarm=true; main.playOnAwake=true;
            main.stopAction=ParticleSystemStopAction.None;
            main.startLifetime=new ParticleSystem.MinMaxCurve(4.1f,5.75f);
            main.startSpeed=0; main.simulationSpeed=1; main.startDelay=0;main.gravityModifier=0;
            main.startRotation=new ParticleSystem.MinMaxCurve(0,6.28f);
            main.startSize3D=false;
            main.startSize=new ParticleSystem.MinMaxCurve(timber?2.7f:1.9f,timber?4.55f:3.3f);
            main.startColor=Color.white;main.maxParticles=50;
            var shape=p.shape; shape.enabled=false;
            var emission=p.emission;emission.enabled=true;emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
            emission.rateOverTime=4.6f;
            var color=p.colorOverLifetime;color.enabled=true;
            var grad=new Gradient();
            grad.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(.29f,0),new GradientAlphaKey(.26f,.16f),new GradientAlphaKey(.095f,.53f),new GradientAlphaKey(0,1)});
            color.color=grad;
            var size=p.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.24f,1,1));
            var drift=p.velocityOverLifetime;drift.enabled=true;drift.space=ParticleSystemSimulationSpace.World;
            drift.x=new ParticleSystem.MinMaxCurve(.22f,.39f);drift.y=new ParticleSystem.MinMaxCurve(1.05f,1.44f);drift.z=new ParticleSystem.MinMaxCurve(.48f,.82f);
            var noise=p.noise;noise.enabled=true;noise.frequency=.27f;noise.strength=.17f;noise.scrollSpeed=.22f;
            var rot=p.rotationOverLifetime;rot.enabled=false;
            var flip=p.textureSheetAnimation;flip.enabled=true;
            flip.frameOverTime=new ParticleSystem.MinMaxCurve(0);
            flip.startFrame=new ParticleSystem.MinMaxCurve(0,.99f);
            var r=o.GetComponent<ParticleSystemRenderer>();
            var m=Mat("Hearth");
            m.SetTexture("_MainTex",r.sharedMaterial.GetTexture("_MainTex"));
            r.sharedMaterial=m;
            r.maxParticleSize=.6f;
            r.minParticleSize=0;
        }

        void DetailPass()
        {
            var bazaar=Group(village,"Grain and dry goods");
            Prop(bazaar,Market+"Barrel",148.95f,266.9f,15,1.21f);
            Prop(bazaar,Market+"Bag.002",149.07f,266.91f,18,1.04f,.982f);
            Prop(bazaar,Hamlet+"Crate",145.34f,267.59f,-11,.84f);
            Prop(bazaar,Market+"Box1",145.33f,267.6f,22,1.23f,.66f);
            Prop(bazaar,Market+"Bag.003",145.31f,267.6f,32,.89f,.85f);
            Prop(bazaar,Hamlet+"Sack",145.83f,267,73,.83f);
            Prop(bazaar,Market+"Box2",145.16f,266.93f,-14,1.15f);
            Prop(bazaar,Market+"Bag.002",145.94f,266.32f,48,1.06f);
            Prop(bazaar,ToolsPath+"Basket",148.74f,266.12f,15,1.58f);
            Prop(bazaar,Hamlet+"Bench_Wood",141.2f,270.8f,204,1.35f);
            Prop(bazaar,Market+"Barrel",139.69f,270.2f,48,1.1f);
            Prop(bazaar,Hamlet+"Bucket",151.62f,262.5f,268,1.3f);
            Prop(bazaar,Hamlet+"Bucket",151.14f,262.98f,53,.91f);
            Prop(bazaar,Hamlet+"Bucket",153.8f,264.43f,300,1.15f);
            Prop(bazaar,Hamlet+"Bench_Wood",159.67f,266.4f,210,1.34f);
            Prop(bazaar,Market+"Barrel",161.25f,265.33f,55,1.09f);
            Prop(bazaar,Hamlet+"Crate",161.93f,265.17f,22,.83f);
            Prop(bazaar,Market+"Bag.002",161.92f,265.17f,104,1.11f,.66f);
            var west=Group(village,"West lane catch");
            Prop(west,Market+"Table",112,246.93f,160,1.32f);
            Prop(west,Market+"Bucket_with_Fish2",112.72f,247.19f,32,1.56f,.807f);
            Prop(west,Market+"Box1",111.47f,246.73f,154,1.48f,.8f);
            Prop(west,Market+"Barrel",113.99f,247.59f,20,1.32f);
            var harvest=Group(fields,"Harvest by the field gate");
            Straw(harvest,168.84f,246.74f,8);
            Straw(harvest,195.35f,235.67f,91);
            Straw(harvest,179.4f,269.73f,13);
            Prop(harvest,ToolsPath+"Basket",169.83f,247.58f,53,1.45f);
            Prop(harvest,Market+"Bag.003",169.19f,247.85f,249,1.29f);
            Prop(harvest,Hamlet+"Sack",179.76f,240.52f,69,1.2f);
            Prop(harvest,Hamlet+"Sack",179.06f,240.87f,20,1.34f);
            Prop(harvest,ToolsPath+"Basket",179.44f,241.57f,58,1.35f);
            Borders();
            Prop(harvest,Hamlet+"Crate",193.6f,236.3f,14,.88f);
            Prop(harvest,Hamlet+"Sack",193.0f,236.9f,9,1.25f);
            Resident(fields,"Farmhand",false,177.1f,241.78f,206);
            var yard=Group(mill,"Mill yard");
            Straw(yard,213.91f,207.72f,38);
            Straw(yard,234.63f,208.97f,17);
            Prop(yard,Market+"Barrel",219.14f,206.61f,126,1.4f);
            Prop(yard,Hamlet+"Crate",218.12f,207.1f,35,1.17f);
            Prop(yard,Market+"Bag.003",218.11f,207.12f,154,1.37f,.92f);
            Prop(yard,Hamlet+"Sack",218.31f,208.1f,221,1.3f);
            Prop(yard,Hamlet+"Sack",219.09f,207.84f,90,1.19f);
            Prop(yard,Hamlet+"Sack",217.61f,207.84f,120,1.06f);
            Prop(yard,Hamlet+"Sack",225.43f,208.33f,35,1.17f);
            Prop(yard,Hamlet+"Sack",224.77f,208.14f,8,.96f);
            Prop(yard,Market+"Box1",225.19f,209,55,1.04f);
            Prop(yard,Market+"Barrel",231.43f,206.77f,236,1.24f);
            Prop(yard,Hamlet+"Crate",231.24f,207.83f,49,1.05f);
            Prop(yard,Market+"Bag.002",231.24f,207.83f,63,1.29f,.83f);
        }

        void Straw(Transform parent,float x,float z,float yaw)
        {
            float rad=yaw*Mathf.Deg2Rad;
            for(int i=-1;i<=1;i+=2)
                Prop(parent,Hamlet+"Hay_Bale",x+i*Mathf.Cos(rad)*.73f,z-i*Mathf.Sin(rad)*.73f,yaw+i*3,1.29f);
            Prop(parent,Hamlet+"Hay_Bale",x,z,yaw+7,1.26f,.656f);
        }
    }
}
