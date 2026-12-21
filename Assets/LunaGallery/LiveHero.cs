using Luna.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Luna.Gallery
{
    // 客户端只驱动骨骼和声光。伤害、死亡、Buff、冷却以服务器回包为准。
    public sealed class LiveHero : DressedHero
    {
        public uint HeroId { get; private set; }
        public uint LastSkill { get; private set; }
        SixHeroes data;
        Animator rig;
        AnimationPlayableOutput output;
        AnimationClipPlayable track;
        PlayableGraph graph;
        AnimationClip playing;
        GallerySound sound;
        Camera lens;
        bool local, dead, released;
        float elapsed, busy;
        Vector3 last, aim;
        int move;
        MoonGallery.Technique technique;
        public static LiveHero Attach(Transform parent,uint id,float height,bool isLocal=false)
        {
            if (!HeroCatalog.IsValidHeroId(id)) throw new System.ArgumentOutOfRangeException(nameof(id));
            var go = new GameObject("LunaHero_"+id);
            go.transform.SetParent(parent,false);
            var hero = go.AddComponent<LiveHero>();
            hero.Initialize(id,height,isLocal);
            return hero;
        }

        void Initialize(uint id,float height,bool isLocal)
        {
            data = Resources.Load<SixHeroes>("SixHeroes");
            local = isLocal;
            Selected = SixHeroes.VisualIndex(id);
            HeroId = id;
            regalia = data.cloth;
            radiance = data.glow;
            model = Instantiate(data.models[Selected],transform,false).transform;
            model.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            Dress();
            Equip();
            rig = model.GetComponentInChildren<Animator>();
            var detail = AddFinery(rig);
            rig.runtimeAnimatorController = null;
            rig.applyRootMotion = false;
            rig.fireEvents = false;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Luna hero");
            output = AnimationPlayableOutput.Create(graph,"Motion",rig);
            Play(data.idle[Selected]);
            graph.Evaluate(0);
            var bounds = MoonGallery.BoundsOf(model);
            model.localScale *= height/Mathf.Max(.01f,bounds.size.y);
            graph.Evaluate(0);
            bounds = MoonGallery.BoundsOf(model);
            model.position -= Vector3.up*(bounds.min.y-transform.position.y);
            detail?.Reveal();
            last = transform.position;
        }

        void Play(AnimationClip clip)
        {
            if (track.IsValid()) graph.DestroyPlayable(track);
            playing = clip;
            track = AnimationClipPlayable.Create(graph,clip);
            output.SetSourcePlayable(track);
            graph.Play();
        }
        public void Preview() => Cast(HeroCatalog.Get(HeroId).SkillSlots[0].SkillId,transform.position+transform.forward*1.6f);

        public void Cast(uint id,Vector3 target)
        {
            if (dead || !isActiveAndEnabled) return;
            var slots = HeroCatalog.Get(HeroId).SkillSlots;
            int k=0;
            while(k<slots.Length && slots[k].SkillId!=id) ++k;
            if(k==slots.Length) return;
            LastSkill = id;
            move = k+1;
            elapsed = 0;
            released = false;
            technique = MoonGallery.Book[Job,k];
            busy = technique.duration;
            aim = slots[k].IsSelfBuff || id==103 || id==404 ? transform.position : target;
            if (aim != transform.position)
                aim.y = Luna.Combat.CombatVfxFactory.SampleGroundHeight(aim,transform.position.y);
            Play(data.motions[Selected*6+k]);
            track.SetSpeed(playing.length/busy);
            var camera = Camera.main;
            if (camera != lens || !lens)
            {
                art?.Dispose();
                art=null;
                sound?.Dispose();
                sound=null;
                lens=camera;
            }
            if(!lens || (!local && (lens.transform.position-transform.position).sqrMagnitude>45*45))
            {
                art?.ClearLive();
                return;
            }
            if (art==null)
            {
                var palette=styles[Selected];
                art=new GalleryLightArt(transform,lens.transform,rig,radiance,Job,Heroine,palette.light,palette.trim.linear);
                art.LocateWeapon(model);
            }
            art.Begin(move,data.missiles[BirchBow?0:1],technique);
            art.Aim(aim+Vector3.up,aim,-1);
            if(local)
            {
                sound ??= new GallerySound(lens,data.sounds);
                sound.Charge(Job,move,technique.windup);
            }
        }

        // 仅收到本人正伤害时触发一次命中层。多目标及 DOT 沿用上层音效预算。
        public bool Contact(uint id,bool crit,bool kill)
        {
            if (!local || !lens || sound==null || id!=LastSkill || move==0 || move==5) return false;
            sound.Strike(Job,move,Heroine,technique.hits,crit,kill,-1,false);
            return true;
        }

        public void Hit()
        {
            if (dead || busy>0) return;
            Play(data.hit[Job]);
            busy=Mathf.Min(.32f,playing.length);
        }
        public void Dead(bool value)
        {
            if(dead==value) return;
            dead=value;
            StopEffects();
            Play(dead ? data.death[Job] : data.idle[Selected]);
        }
        void StopEffects()
        {
            busy=0;
            move=0;
            art?.ClearLive();
            sound?.Stop();
        }
        void LateUpdate()
        {
            if(!graph.IsValid()) return;
            if(dead)
            {
                if(track.GetTime()>=playing.length-.035f)
                {
                    track.SetTime(playing.length-.035f);
                    track.SetSpeed(0);
                }
                return;
            }
            var delta=transform.position-last;
            last=transform.position;
            if (lens) sound?.Tick();
            if(busy>0)
            {
                elapsed+=Time.deltaTime;
                busy-=Time.deltaTime;
                if(move!=0 && lens)
                {
                    if(!released && elapsed>=technique.windup)
                    {
                        released=true;
                        art?.Fire();
                        sound?.Launch(Job,move,Heroine);
                    }
                    art?.DrawLive(elapsed,aim);
                }
                if(busy>0) return;
                move=0;
                art?.ClearLive();
            }
            var loop = delta.sqrMagnitude>.000001f ? data.run[Job] : data.idle[Selected];
            if(playing!=loop) Play(loop);
            else if (track.GetTime()>=playing.length) track.SetTime(track.GetTime()%playing.length);
        }
        void OnDisable()
        {
            if (graph.IsValid()) StopEffects();
        }
        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            sound?.Dispose();
            ClearStyle();
        }
    }
}

