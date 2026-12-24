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
        AnimationClipPlayable rest;
        AnimationMixerPlayable blend;
        Vector3 modelBase;
        GalleryFinery finery;
        float targetHeight;
        bool pendingFit;
        GallerySound sound;
        Camera lens;
        bool local, dead, released, rolling, camp;
        public bool Rolling => rolling;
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
            targetHeight = height;
            local = isLocal;
            camp = GetComponentInParent<Luna.LoginCamp.LoginCampHeroStage>() != null;
            Selected = SixHeroes.VisualIndex(id);
            HeroId = id;
            regalia = data.cloth;
            radiance = data.glow;
            model = Instantiate(data.models[Selected],transform,false).transform;
            model.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            Dress();
            Equip();
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            rig = model.GetComponentInChildren<Animator>();
            finery = AddFinery(rig);
            rig.runtimeAnimatorController = null;
            rig.applyRootMotion = false;
            rig.fireEvents = false;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Luna hero");
            output = AnimationPlayableOutput.Create(graph,"Motion",rig);
            Play(data.idle[Selected]);
            FitModel();
            last = transform.position;
        }

        void FitModel()
        {
            if (!model || !graph.IsValid())
                return;
            if (!gameObject.activeInHierarchy)
            {
                pendingFit = true;
                return;
            }
            graph.Evaluate(0);
            var bounds = MoonGallery.BoundsOf(model);
            if (bounds.size.y <= 0.05f)
            {
                pendingFit = true;
                return;
            }
            model.localScale *= targetHeight / bounds.size.y;
            graph.Evaluate(0);
            bounds = MoonGallery.BoundsOf(model);
            if (bounds.size.y > 0.05f)
                model.position -= Vector3.up * (bounds.min.y - transform.position.y);
            modelBase = model.localPosition;
            pendingFit = false;
            finery?.Reveal();
            last = transform.position;
        }

        void Play(AnimationClip clip)
        {
            if (blend.IsValid()) graph.DestroyPlayable(blend);
            if (rest.IsValid()) graph.DestroyPlayable(rest);
            if (track.IsValid()) graph.DestroyPlayable(track);
            model.localPosition=modelBase;
            playing = clip;
            track = AnimationClipPlayable.Create(graph,clip);
            output.SetSourcePlayable(track);
            graph.Play();
        }
        public void Preview() => Cast(HeroCatalog.Get(HeroId).SkillSlots[0].SkillId,transform.position+transform.forward*1.6f);

        bool backhand, reverseClip, hitStopped;
        internal bool ReversedStrike => reverseClip;
        float contactPause;
        public void Brace()
        {
            if(move!=3 || Job!=0) return;
            var s=MoonGallery.Book[0,2];
            technique=new MoonGallery.Technique(s.title,s.detail,s.firstClip,s.secondClip,.62f,0,s.duration+.3f);
            busy=technique.duration-elapsed;
            art?.Begin(move,data.missiles[0],technique);
        }

        public void Cast(uint id,Vector3 target)
        {
            if (dead || !isActiveAndEnabled) return;
            if(id==901)
            {
                StopEffects();
                LastSkill=id;
                Play(data.roll[Job]);
                rolling=true;
                busy=.52f;
                track.SetSpeed(playing.length/busy);
                return;
            }
            rolling=false;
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
            // 营地舞台悬在大世界上方；用大世界地形采样会把箭雨和星雷投到舞台下数百米。
            if (camp)
                aim.y = transform.position.y;
            else if (aim != transform.position)
                aim.y = Luna.Combat.CombatVfxFactory.SampleGroundHeight(aim,transform.position.y);
            // 同一套 Humanoid 骨架上交替使用两条原包剑盾动作。
            contactPause=0;
            hitStopped=false;
            reverseClip=id==101 && backhand;
            backhand=id==101 && !backhand;
            Play(data.motions[(reverseClip ? 1-Selected : Selected)*6+k]);
            track.SetSpeed(0);
            rest=AnimationClipPlayable.Create(graph,data.idle[Selected]);
            rest.SetSpeed(0);
            blend=AnimationMixerPlayable.Create(graph,2);
            graph.Connect(rest,0,blend,0);
            graph.Connect(track,0,blend,1);
            blend.SetInputWeight(0,1);
            output.SetSourcePlayable(blend);
            if(id==101 && local)
            {
                // 输入帧就采样起手姿势，不提前推进命中、音效和冷却计时。
                elapsed=.016f;
                Pose();
                graph.Evaluate(0);
                elapsed=0;
            }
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
                art.UseWorldAxes(local || camp);
                art.Showcase=camp;
            }
            art.Begin(move,data.missiles[BirchBow?0:1],technique);
            art.Aim(aim+Vector3.up,aim,-1);
            art.Reverse=reverseClip;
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
            if(Job==0 && !hitStopped && elapsed<=technique.LastHit+.18f &&
               (move!=6 || elapsed>=technique.LastHit-.04f))
            {
                contactPause=move==3 || move==6 ? .055f : .032f;
                hitStopped=true;
            }
            int beat=technique.hits>1 && elapsed<technique.LastHit-.04f ? 1 : technique.hits;
            sound.Strike(Job,move,Heroine,beat,crit,kill,-1,false);
            return true;
        }

        public void TraceBolt(Vector3 at) => art?.TraceBolt(at);
        public void Receive(Luna.Protocol.CombatBuffPush b)
        {
            if(art==null || !lens) return;
            var anchor=new Vector3(b.AnchorX,transform.position.y,b.AnchorZ);
            if(b.BuffId==1006 && b.Active)
                anchor.y=Luna.Combat.CombatVfxFactory.SampleGroundHeight(anchor,transform.position.y);
            art.Status(b.BuffId,b.Active ? Mathf.Max(0,(b.ExpireAtMs-b.ServerTimeMs)*.001f) : 0,anchor);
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
            if(dead) art?.ForgetStatuses();
            StopEffects();
            Play(dead ? data.death[Job] : data.idle[Selected]);
        }
        public void Interrupt()
        {
            if (dead || move==0) return;
            StopEffects();
            Play(data.idle[Selected]);
        }

        void Pose()
        {
            float weight=Mathf.SmoothStep(0,1,Mathf.Min(elapsed/(Job==0?.022f:.078f),busy/(Job==0?.105f:.165f)));
            blend.SetInputWeight(0,1-weight);
            blend.SetInputWeight(1,weight);
            track.SetTime(playing.length*MoonGallery.SkillPhase(technique,Job,move,Heroine ^ reverseClip,elapsed));
            // 跨步和腾空只偏移模型子节点，不改变碰撞体、瞄准和移动上报的位置。
            float offset=0, lift=0, slide=0;
            float release=technique.windup;
            float Ease(float from,float to) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,elapsed));
            if(Job==0 && move!=5)
                offset=(Ease(.035f,release+technique.flight)-Ease(technique.LastHit+.06f,technique.duration))*
                       (move==6?.18f:.34f);
            if(Job==1 && move==6)
                lift=(Ease(.07f,release)-Ease(technique.LastHit,technique.LastHit+.45f))*(Heroine?.34f:.21f);
            if(Job==1 && move==5)
                slide=(Ease(release,release+.18f)-Ease(technique.duration-.46f,technique.duration))*
                      (Heroine?1:-1)*.47f;
            model.localPosition=modelBase+new Vector3(slide,lift,offset);
        }

        void StopEffects()
        {
            busy=0;
            rolling=false;
            move=0;
            if(model) model.localPosition=modelBase;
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
                float pause=move!=0 ? Mathf.Min(contactPause,Time.deltaTime) : 0;
                contactPause-=pause;
                elapsed+=Time.deltaTime-pause;
                busy-=Time.deltaTime-pause;
                if(move!=0) Pose();
                if(move!=0 && lens)
                {
                    if(!released && elapsed>=technique.windup)
                    {
                        released=true;
                        art?.Fire();
                        sound?.Launch(Job,move,Heroine);
                    }
                    art?.DrawLive(elapsed);
                }
                if(busy>0) return;
                rolling=false;
                move=0;
                art?.ClearLive();
            }
            if(lens) art?.DrawIdle();
            var loop = delta.sqrMagnitude>.000001f ? data.run[Job] : data.idle[Selected];
            if(playing!=loop) Play(loop);
            else if (track.GetTime()>=playing.length) track.SetTime(track.GetTime()%playing.length);
        }
        void OnEnable()
        {
            if (!graph.IsValid() || !model)
                return;
            Play(dead ? data.death[Job] : data.idle[Selected]);
            if (pendingFit)
                FitModel();
            else
                last = transform.position;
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

