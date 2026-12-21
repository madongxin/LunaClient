using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;

namespace Luna.Gallery
{
    // 仅供月庭图鉴场景预览。所有选择都保存在内存里，不读取账号或存档。
    public sealed partial class MoonGallery : DressedHero
    {
        [Serializable]
        public class Entry
        {
            public string title, kind, caption, weapon, alt, first, second;
            public GameObject prefab, fx1, fx2;
            public AnimationClip idle, action, special;
            public float height;
        }
        public Entry[] roster;
        public Camera lens;
        public Transform sky;
        public Light rim;
        public Material glow;
        public GameObject[] missiles;
        readonly System.Collections.Generic.List<GameObject> shots = new System.Collections.Generic.List<GameObject>();
        public bool Welcome { get; private set; } = true;
        public bool Acting => cast != 0;
        public Transform Subject => pivot;
        public float MotionTime => clip.IsValid() ? (float)clip.GetTime() : -1;
        public const int Heroes = 6;
        Entry Current => roster[Selected];
        Transform pivot;
        PlayableGraph graph;
        AnimationClipPlayable clip;
        AnimationPlayableOutput output;
        GameObject burst;
        float yaw, zoom, elapsed, duration, flash;
        int cast;
        bool fired;
        Vector3 home;
        Vector3 eye;
        float baseFov;
        Transform[] motes;
        Vector3[] drift;
        Material[] dust;
        readonly Color amber = new Color(1,.64f,.23f);
        readonly Color ice = new Color(.32f,.76f,1);
        readonly Color leaf = new Color(.33f,1,.69f);

        public Shader fabric;

        void Start()
        {
            home = lens.transform.position;
            baseFov = lens.fieldOfView;
            sound=new GallerySound(lens,recordings);
            InitDecor();
            Select(0);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
        void OnDestroy()
        {
            ClearStyle();
            if (graph.IsValid()) graph.Destroy();
            CloseOpponent();
            sound?.Dispose();
            if (dust != null) foreach (var m in dust) Destroy(m);
            if (font != null) Destroy(font);
            if (panel != null) Destroy(panel);
        }
        internal static Bounds BoundsOf(Transform item)
        {
            Bounds b = default;
            foreach (var renderer in item.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                if (b.size == Vector3.zero) b = renderer.bounds;
                else b.Encapsulate(renderer.bounds);
            }
            return b;
        }
        public void Open(bool welcome)
        {
            Welcome = welcome;
            if (welcome) ChangeMode(false,0);
        }
        public void Select(int index)
        {
            if (index < 0 || index >= roster.Length) return;
            if(index>=Heroes && Trial){ChangeMode(false,index);return;}
            ClearStyle();
            if (graph.IsValid()) graph.Destroy();
            if (pivot) { pivot.gameObject.SetActive(false); Destroy(pivot.gameObject); }
            StopFx();
            Selected = index;
            Alternate = false;
            zoom = 0;
            yaw = Trial ? (index/2==1?105:111) : Hero ? 163 : 155;
            cast = 0;
            pivot = new GameObject("Turntable").transform;
            pivot.SetParent(transform,false);
            model = Instantiate(Current.prefab,pivot).transform;
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            if (Hero) { Dress(); Equip(); }
            var animator = model.GetComponentInChildren<Animator>();
            // 在动画驱动骨骼前绑定饰件，计算原有展示比例后再显示，避免马尾改变镜头构图。
            var finery=AddFinery(animator);
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
            graph = PlayableGraph.Create("Moon Gallery");
            output = AnimationPlayableOutput.Create(graph,"Pose",animator);
            Play(Current.idle);
            graph.Evaluate(0);
            var bounds = BoundsOf(model);
            model.localScale *= Current.height / Mathf.Max(.01f,bounds.size.y);
            graph.Evaluate(0);
            bounds = BoundsOf(model);
            model.localPosition -= new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            pivot.localRotation = Quaternion.Euler(0,yaw,0);
            eye = new Vector3(0,Current.height*.52f,0);
            finery?.Reveal();
            if (Hero)
            {
                Palette palette=styles[Selected];
                art=new GalleryLightArt(pivot,lens.transform,animator,radiance,Job,Heroine,palette.light,palette.trim.linear);
                art.LocateWeapon(model);
                if(Job==0 || Job==2) mantle=new GalleryMantle(animator,pivot,fabric,palette.dye,palette.trim);
            }
            if(Trial) LoadTarget(TargetIndex);
            rim.color = Job == 1 ? leaf : Job == 0 || !Hero ? amber : ice;
        }
        public void Swap()
        {
            if (!Hero) return;
            Alternate = !Alternate;
            Equip();
        }
        void Play(AnimationClip motion)
        {
            if(blend.IsValid()) graph.DestroyPlayable(blend);
            if(rest.IsValid()) graph.DestroyPlayable(rest);
            if (clip.IsValid()) graph.DestroyPlayable(clip);
            clip = AnimationClipPlayable.Create(graph,motion);
            clip.SetApplyFootIK(false);
            output.SetSourcePlayable(clip);
            graph.Play();
            duration = Mathf.Max(.1f,motion.length);
            elapsed = 0;
        }
        void StopFx(bool stopAudio=true)
        {
            if (burst) { burst.SetActive(false); Destroy(burst); }
            foreach (var shot in shots) if (shot) Destroy(shot);
            shots.Clear();
            flash = shake = kickTime = 0;
            HitCount=0;
            fired=false;
            if(stopAudio)sound?.Stop();
        }
        public void Act(int mode)
        {
            if (Trial && foe.Dead) return;
            if (Welcome || mode < 1 || mode > (Hero?SkillCount:2)) return;
            StopFx(false);
            cast = mode;
            pivot.localPosition=Vector3.zero;
            if(Hero) StartSkill();
            else Play(mode == 1 ? Current.action : Current.special);
        }
        void Impact()
        {
            fired = true;
            art?.Fire();
            if(!muted)
            {
                if(Hero)sound.Launch(Job,cast,Heroine);
                else sound.MonsterAction(Selected-Heroes,cast);
            }
            if(!Hero) flash = cast == 1 ? .5f : 1;
            var forward = pivot.forward;
            Vector3 pos = Hero && Job == 0 ? Vector3.up*.55f : Vector3.up*Current.height*.55f + forward*.75f;
            bool boss = Selected == roster.Length-1;
            if (Job==2) pos=art.Origin+forward*.35f+Vector3.up*.09f;
            if(Trial) pos=foe.Center;
            if (boss)
            {
                var jaw=System.Array.Find(model.GetComponentsInChildren<Transform>(),node=>node.name=="JawTip");
                if (jaw) pos=jaw.position+forward*.13f;
            }
            // 大型招式保留职业粒子爆发，普攻和防御由动态网格绘制，避免遮住主体。
            // 箭雨和绝技的爆发由弓箭命中帧绘制，避免松弦时目标提前爆闪。
            if(Hero && (Job==1 || (cast!=6 && cast!=4))) return;
            burst = Instantiate((Hero?cast==4:cast==1) ? Current.fx1 : Current.fx2,pos,Quaternion.identity);
            burst.transform.localScale *= Hero ? (Job == 0 ? .48f:.36f) : .49f;
            foreach (var ps in burst.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            foreach (var ps in burst.GetComponentsInChildren<ParticleSystem>())
                if (!ps.isPlaying) ps.Play(false);
            Destroy(burst,2.1f);
            if (boss && cast==2)
            {
                Vector3 direction=Quaternion.Euler(0,10,0)*forward;
                var shot=Instantiate(missiles[3],pos,Quaternion.identity);
                shot.transform.localScale*=.38f;
                foreach (var ps in shot.GetComponentsInChildren<ParticleSystem>())
                {
                    var module=ps.main;
                    module.scalingMode=ParticleSystemScalingMode.Hierarchy;
                    if (!ps.isPlaying) ps.Play(false);
                }
                shots.Add(shot);
                var trail=shot.AddComponent<TrailRenderer>();
                trail.sharedMaterial=dust[Selected%2==0?1:0];
                trail.time=.15f;
                trail.startWidth=.066f;
                trail.endWidth=0;
                StartCoroutine(Fly(shot,direction));
            }
        }
        System.Collections.IEnumerator Fly(GameObject shot,Vector3 dir)
        {
            float t=0;
            var origin=shot.transform.position;
            while(shot && t<.62f)
            {
                t+=Time.deltaTime;
                shot.transform.position=origin+dir*(t*5.2f)+Vector3.up*(.4f*t-t*t);
                yield return null;
            }
            if(shot) Destroy(shot);
            shots.Remove(shot);
        }
        void Update()
        {
            if (!pivot) return;
            sound.Tick();
            TickTarget();
            if (Input.GetKeyDown(KeyCode.Escape)) Open(true);
            if (Input.GetKeyDown(KeyCode.M)) ToggleAudio();
            if (Welcome)
            {
                if (Input.GetKeyDown(KeyCode.Return)) Open(false);
            }
            else
            {
                if (Trial && Input.GetKeyDown(KeyCode.R))LoadTarget(TargetIndex);
                if (Input.GetKeyDown(KeyCode.Q)) Swap();
                for(int n=1;n<=(Hero?SkillCount:2);n++)
                    if(Input.GetKeyDown(KeyCode.Alpha0+n) || Input.GetKeyDown(KeyCode.Keypad0+n)) Act(n);
                if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
                if (!Trial && Input.mousePosition.x < Screen.width*.68f)
                {
                    if (Input.GetMouseButton(0)) yaw -= Input.GetAxisRaw("Mouse X")*4;
                    zoom = Mathf.Clamp(zoom + Input.mouseScrollDelta.y*1.7f,-5,10);
                }
            }
            pivot.localRotation = Quaternion.Euler(0,yaw,0);
            elapsed += Time.deltaTime;
            kickTime+=Time.deltaTime;
            if (cast == 0)
            {
                if (clip.GetTime() >= duration) clip.SetTime(clip.GetTime()%duration);
            }
            else if(Hero)
            {
                AdvanceSkill();
                if(elapsed>=duration) FinishSkill();
            }
            else
            {
                if (!fired && elapsed >= duration*(Job==1 ? .39f:.32f)) Impact();
                if (elapsed >= duration) { cast=0; Play(Current.idle); }
            }
            flash = Mathf.MoveTowards(flash,0,Time.deltaTime*3.5f);
            rim.intensity = 1.05f+flash*1.25f;
            UpdateDecor();
            RefreshPanel();
        }
        void Step(int delta)
        {
            int start = Hero ? 0 : Heroes;
            int count = Hero ? Heroes : roster.Length-Heroes;
            Select(start+(Selected-start+count+delta)%count);
        }
        void LateUpdate()
        {
            if (!pivot) return;
            // 在骨骼求值完成后取武器位置，本帧的弹道和起手动作共用同一个出手点。
            if(Hero && cast!=0 && !fired && elapsed>=Skill.windup) Impact();
            mantle?.Draw(flash);
            float aspect = lens.aspect;
            float distance = Selected == roster.Length-1 ? 1.44f : 1;
            float bias = Trial ? Mathf.Min(.17f,220f/layout.x) : Welcome ? -.015f : .135f;
            float fov = (baseFov - zoom - flash*1.2f) * Mathf.Max(1,1.35f/aspect);
            // 大范围演示预留上下边距，收招时恢复用户选择的缩放。
            if(Hero && (cast==4 || cast==6))
            {
                float open=Mathf.SmoothStep(0,1,Mathf.Min(elapsed/.29f,(duration-elapsed)/.36f));
                fov+=open*((cast==6?4.1f:3.25f)+Mathf.Max(0,zoom)*.57f);
            }
            if(Trial) fov=(TargetIndex==5?43f:40f)+.52f*(fov-baseFov);
            lens.fieldOfView = Mathf.Clamp(fov,18,65);
            float h = 2*Mathf.Tan(lens.fieldOfView*Mathf.Deg2Rad*.5f);
            var pos = home * distance;
            if (Welcome) pos.z -= 1.48f;
            else if(Hero) pos.z -= .34f;
            var center = eye + Vector3.up*(zoom*.025f+(Welcome ? .21f:.02f));
            if(Trial)
            {
                float mid=TargetIndex==5?1.29f:1.17f;
                pos.x+=mid;pos.y+=.44f;
                center=new Vector3(mid,1.24f,0);
            }
            var offset = Vector3.right*(bias*h*aspect*Vector3.Distance(pos,center));
            float recoil=shake*Mathf.Clamp01(1-kickTime/.17f);
            var jolt=new Vector3(Mathf.Sin(kickTime*94)*.034f,Mathf.Cos(kickTime*76)*.029f,0)*recoil*recoil;
            lens.transform.position = pos+offset+jolt;
            lens.transform.LookAt(center+offset+jolt);
            if(Trial)art.Aim(foe.Center,foe.Ground,foe.DeathTime);
            art?.Draw(elapsed);
            PresentTrial();
            sky.localPosition = new Vector3(0,0,28);
            float size = h*28*1.01f;
            sky.localScale = new Vector3(size*Mathf.Max(2.4f,aspect),size,1);
        }
        void InitDecor()
        {
            motes = new Transform[55];
            drift = new Vector3[motes.Length];
            dust = new[]{new Material(glow),new Material(glow)};
            dust[0].color = amber*2; dust[1].color = ice*2;
            var rng = new System.Random(671);
            for (int i=0;i<motes.Length;i++)
            {
                var mote = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(mote.GetComponent<Collider>());
                mote.GetComponent<Renderer>().sharedMaterial = dust[i%2];
                motes[i] = mote.transform;
                motes[i].SetParent(transform,false);
                drift[i] = new Vector3((float)rng.NextDouble()*10-5,(float)rng.NextDouble()*5,(float)rng.NextDouble()*3+.3f);
            }
        }
        void UpdateDecor()
        {
            for (int i=0;i<motes.Length;i++)
            {
                float t = Time.time*.67f + i*1.18f;
                var p = drift[i];
                p.x += Mathf.Sin(t)*.22f;
                p.y = (p.y+Time.time*.12f)%5;
                motes[i].position = p;
                motes[i].localRotation = Quaternion.Euler(0,0,45);
                motes[i].localScale = Vector3.one*(.008f+.006f*Mathf.Sin(t*2));
            }
        }
    }
}
