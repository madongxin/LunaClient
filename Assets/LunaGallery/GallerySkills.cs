using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;

namespace Luna.Gallery
{
    public sealed partial class MoonGallery
    {
        // 一个职业一套时间轴，男女共用发射时刻、命中次数和间隔。动作根据接触帧单独对齐。
        public const int SkillCount=6;
        public readonly struct Technique
        {
            public readonly string title,detail,firstClip,secondClip;
            public readonly float windup,flight,interval,duration;
            public readonly int hits;
            public Technique(string title,string detail,string a,string b,float windup,float flight,float duration,int hits=1,float interval=0)
            {
                this.title=title;this.detail=detail;firstClip=a;secondClip=b;
                this.windup=windup;this.flight=flight;this.duration=duration;
                this.hits=hits;this.interval=interval;
            }
            public float LastHit=>windup+flight+(hits-1)*interval;
        }
        static readonly string[] categories={"普攻","输出","输出","范围","生存","绝技"};
        public static readonly Technique[,] Book={
            {
                new Technique("掠月斩","左右交替快斩","NormalAttack01","NormalAttack02",.13f,0,.52f),
                new Technique("错身斩","贴身掠过目标，起点留影 2.5 秒","Combo01","Combo02",.24f,0,.65f),
                new Technique("断岳","点按削韧 60","JumpAttack","Combo04",.32f,0,.86f),
                new Technique("回风盾扫","盾撞接横扫","Combo03","Combo05",.16f,0,.82f,2,.23f),
                new Technique("镜返","举盾 1.2 秒","Defend","DefendHit",.08f,0,.74f),
                new Technique("双月断","先挑后劈，两击占 25% 和 75%","Combo05","Combo03",.18f,0,1.13f,2,.44f)
            },{
                new Technique("疾风箭","快速射出一支羽箭","Attack01","Attack02",.29f,.18f,.92f),
                new Technique("贯星矢","蓄力贯穿 · 螺旋箭道","Attack02","Attack01",.50f,.21f,1.29f),
                new Technique("追影连射","锥形散射 · 三轮齐发","Attack01RepeatFire","Attack02RepeatFire",.26f,.21f,1.38f,3,.165f),
                new Technique("流星箭雨","三波箭雨 · 星阵落矢","JumpAttack","Attack02",.38f,.32f,1.81f,3,.17f),
                new Technique("鹰眼","侧步蓄势 · 强化射击","DashLeft","DashRight",.14f,.10f,1.12f),
                new Technique("七曜天弓","七箭齐发 · 灵翼俯冲","Attack02","JumpAttack",.56f,.44f,1.98f)
            },{
                new Technique("掌心雷","掌心放电","Attack01","Attack02",.09f,0,.56f),
                new Technique("蚀骨咒","诅咒一敌 6 秒，自身直伤提高 20%","Attack02","Attack01",.24f,0,.92f),
                new Technique("奔雷链","闪电跳向 6 米内最近的新目标，最多四敌，各送一盏火","Attack01","Attack02",.21f,0,1.02f),
                new Technique("三灯鬼火","召出三团鬼火，保持 10 秒","JumpAttack","Attack01",.21f,0,1.17f),
                new Technique("代厄草人","替身持续 2.5 秒，抵挡一次直击，碎裂时减速周围小怪","Attack02","Attack02Maintain",.14f,0,1.14f),
                new Technique("焚天雷刑","0.8 秒后雷击落点，立即结清范围内自己的剩余灼烧","Attack02","JumpAttack",.8f,0,1.54f)
            }
        };
        public AnimationClip[] skillMotions;
        public int ActiveSkill=>cast;
        public int HitCount {get;private set;}
        Technique Skill=>Book[Job,cast-1];
        AnimationMixerPlayable blend;
        AnimationClipPlayable rest;
        float kickTime,shake;
        GallerySound sound;
        bool muted;

        void ToggleAudio()
        {
            muted=!muted;
            if(muted) sound?.Stop();
            state=-1;
        }
        void StartSkill()
        {
            if(!muted)sound.Charge(Job,cast,Skill.windup);
            var animation=skillMotions[Selected*SkillCount+cast-1];
            Play(animation);
            // 起手和收招各自与待机姿势短暂交叠，不改变伤害节拍或全局时间。
            clip.SetSpeed(0);
            rest=AnimationClipPlayable.Create(graph,Current.idle);
            rest.SetSpeed(0);
            blend=AnimationMixerPlayable.Create(graph,2);
            graph.Connect(rest,0,blend,0);
            graph.Connect(clip,0,blend,1);
            blend.SetInputWeight(0,1);
            output.SetSourcePlayable(blend);
            duration=Skill.duration;
            art.Begin(cast,missiles[BirchBow?0:1],Skill);
        }
        // 与权威服 ActionTiming.h 对齐，时间单位为秒。动画尾部可与下一次攻击衔接。
        public static float ActionLock(uint skillId) => skillId switch
        {
            901=>.520f, 101=>.290f, 112=>.375f, 113=>.540f, 103=>.555f, 115=>.320f, 116=>.950f,
            301=>.570f, 302=>.840f, 303=>.920f, 304=>1.180f, 307=>.340f, 306=>1.180f,
            401=>.225f, 402=>.385f, 403=>.375f, 404=>.330f, 405=>.380f, 406=>1.010f,
            _=>0f
        };

        public static float SkillPhase(Technique s,int job,int cast,bool heroine,float elapsed)
        {
            float release=s.windup;
            float pose=job==1?.43f:.34f;
            if(cast==5)pose=.27f;
            if(job==0 && cast==3)pose=heroine?.39f:.54f;
            // 在动作局部时间轴停顿几帧，光效和镜头仍按真实帧时间推进。
            // 挥空时不冻结。先带肩，再用最后 55ms 加速穿过命中面。
            if(job==0 && cast==1)
            {
                var contact=heroine?.41f:.37f;
                if(elapsed<.075f) return Mathf.Lerp(.055f,contact-.17f,elapsed/.075f);
                if(elapsed<release) return Mathf.Lerp(contact-.17f,contact,(elapsed-.075f)/.055f);
                if(elapsed<.21f) return Mathf.Lerp(contact,contact+.26f,(elapsed-release)/.08f);
                return Mathf.Lerp(contact+.26f,.997f,Mathf.InverseLerp(.21f,s.duration,elapsed));
            }
            float hold=job==0?0f:cast==6?.066f:cast==5?.016f:.038f;
            float phase=elapsed<release ? pose*elapsed/release :
                Mathf.Lerp(pose,.997f,Mathf.InverseLerp(release+hold,s.duration,elapsed));
            if(job==1 && cast==3)
                phase=Mathf.Min(.999f,elapsed/(release+s.interval*2+.11f))*3%1f;
            return phase;
        }

        void AdvanceSkill()
        {
            float weight=Mathf.SmoothStep(0,1,Mathf.Min(elapsed/.078f,(duration-elapsed)/.165f));
            blend.SetInputWeight(0,1-weight);
            blend.SetInputWeight(1,weight);
            var s=Skill;
            float release=s.windup;
            float phase=SkillPhase(s,Job,cast,Heroine,elapsed);
            clip.SetTime(skillMotions[Selected*SkillCount+cast-1].length*phase);
            if(Trial && Job==0 && cast!=5)
            {
                float into=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.035f,release+s.flight,elapsed));
                float back=Mathf.SmoothStep(0,1,Mathf.InverseLerp(s.LastHit+.06f,duration,elapsed));
                float range=TargetIndex>=4?.34f:.86f;
                pivot.localPosition=Vector3.right*((cast==6?range*.52f:range)*(into-back));
            }
            if(Job==1 && cast==6)
            {
                // 腾空仅作用于图鉴转台，命中和伤害依旧采用原技能时间轴。
                float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.07f,release,elapsed));
                float land=Mathf.SmoothStep(0,1,Mathf.InverseLerp(s.LastHit,s.LastHit+.45f,elapsed));
                pivot.localPosition=Vector3.up*((lift-land)*(Heroine?.34f:.21f));
            }
            if(Job==1 && cast==5)
            {
                float u=Mathf.InverseLerp(release,release+.18f,elapsed);
                float v=Mathf.InverseLerp(duration-.46f,duration,elapsed);
                float slide=Mathf.SmoothStep(0,1,u)-Mathf.SmoothStep(0,1,v);
                pivot.localPosition=Trial ? new Vector3(-.47f,0,Heroine?-.47f:.47f)*slide :
                    pivot.localRotation*Vector3.right*((Heroine?1:-1)*.70f*slide);
            }
            while(HitCount<s.hits && elapsed>=release+s.flight+HitCount*s.interval)
            {
                HitCount++;
                ResolveHit();
            }
        }
        void FinishSkill()
        {
            pivot.localPosition=Vector3.zero;
            art.Cancel();
            cast=0;
            Play(Current.idle);
        }
    }
}
