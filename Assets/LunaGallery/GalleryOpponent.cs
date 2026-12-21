using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Luna.Gallery
{
    // 只在离线舞台创建的目标。独立动画图让受击、倒地与主角的技能时间轴互不打断。
    internal sealed class GalleryOpponent
    {
        readonly Transform root,body;
        readonly PlayableGraph graph;
        readonly AnimationPlayableOutput output;
        AnimationClipPlayable motion;
        readonly AnimationClip rest,hurt,fall;
        readonly Renderer[] parts;
        readonly MaterialPropertyBlock tint=new MaterialPropertyBlock();
        readonly bool boss;
        readonly Vector3 home;
        readonly float height;
        public readonly int maximum;
        public int Health {get;private set;}
        public bool Dead=>Health==0;
        public float DeathTime=>Dead?clock:-1;
        public Vector3 Center=>root.position+new Vector3(idOffset,height*.56f,boss?-.45f:-.25f);
        public Vector3 Ground=>home+Vector3.up*.065f;
        readonly float idOffset;
        float clock;
        AnimationClip current;
        static readonly int[] health={540,960,820,1120,1360,3200};
        static readonly float[] sizes={1.25f,1.44f,1.92f,1.96f,1.62f,2.20f};

        public GalleryOpponent(MoonGallery.Entry entry,int id,AnimationClip hit,AnimationClip death)
        {
            boss=id==5;
            idOffset=boss?-.73f:id==4?-.55f:-.15f;
            maximum=health[id];
            height=sizes[id];
            home=new Vector3(boss?2.72f:id==4?2.50f:2.34f,0,.15f);
            rest=entry.idle;hurt=hit;fall=death;
            root=new GameObject("Trial opponent").transform;
            body=Object.Instantiate(entry.prefab,root).transform;
            body.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            var animator=body.GetComponentInChildren<Animator>();
            animator.applyRootMotion=false;
            animator.fireEvents=false;
            animator.runtimeAnimatorController=null;
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            parts=body.GetComponentsInChildren<Renderer>();
            foreach(var p in parts)if(p is SkinnedMeshRenderer sk)sk.updateWhenOffscreen=true;
            graph=PlayableGraph.Create("Gallery opponent");
            output=AnimationPlayableOutput.Create(graph,"Reaction",animator);
            Pose(rest);
            graph.Evaluate(0);
            // 不同资源的骨骼节点可能带有厘米单位缩放。与图鉴共用世界包围盒，缩放后重新求落脚点。
            var bounds=MoonGallery.BoundsOf(body);
            float scale=height/Mathf.Max(.01f,bounds.size.y);
            if(boss)scale=Mathf.Min(scale,3.63f/Mathf.Max(.01f,bounds.size.z));
            body.localScale*=scale;
            graph.Evaluate(0);
            bounds=MoonGallery.BoundsOf(body);
            height=bounds.size.y;
            body.localPosition=-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            root.rotation=Quaternion.Euler(0,boss?-137:-118,0);
            Reset();
        }
        void Pose(AnimationClip clip)
        {
            if(motion.IsValid())graph.DestroyPlayable(motion);
            current=clip;
            clock=0;
            motion=AnimationClipPlayable.Create(graph,clip);
            motion.SetApplyFootIK(false);
            motion.SetSpeed(0);
            output.SetSourcePlayable(motion);
            graph.Play();
        }
        public void Reset()
        {
            Health=maximum;
            root.position=home;
            root.localScale=Vector3.one;
            Flash(false);
            Pose(rest);
            graph.Evaluate(0);
        }
        void Flash(bool on)
        {
            if(on)
            {
                tint.SetColor("_BaseColor",new Color(3.8f,1.45f,1.16f));
                tint.SetColor("_EmissionColor",new Color(.92f,.21f,.04f));
            }
            foreach(var p in parts)p.SetPropertyBlock(on?tint:null);
        }
        public int Damage(int requested)
        {
            if(Dead || requested<=0)return 0;
            int amount=Mathf.Min(requested,Health);
            Health-=amount;
            Pose(Dead?fall:hurt);
            Flash(true);
            return amount;
        }
        public void Tick(float dt)
        {
            float before=clock;
            clock+=dt;
            if(current==rest)
            {
                motion.SetTime(clock%rest.length);
                return;
            }
            if(before<.085f && clock>=.085f)Flash(false);
            float span=Dead?1.36f:.42f;
            float phase=Mathf.Clamp01((clock-.034f)/span);
            motion.SetTime(phase*current.length*.997f);
            float kick=Mathf.Sin(Mathf.PI*Mathf.Clamp01(clock/.32f));
            root.position=home+Vector3.right*((boss?.076f:.18f)*kick);
            if(!Dead && phase>=1) Pose(rest);
            if(Dead)
            {
                float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.40f,1.92f,clock));
                root.localScale=Vector3.one*(1-.998f*fade);
                root.position+=Vector3.down*(fade*.33f);
            }
        }
        public void Dispose()
        {
            if(graph.IsValid())graph.Destroy();
            if(root){root.gameObject.SetActive(false);Object.Destroy(root.gameObject);}
        }
    }
}
