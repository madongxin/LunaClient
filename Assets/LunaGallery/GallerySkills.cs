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
                new Technique("破阵斩","挥剑横扫近身目标","NormalAttack01","NormalAttack02",.23f,.055f,.84f),
                new Technique("十字裂空","交叉剑气 · 两段斩击","Combo01","Combo02",.28f,.06f,1.19f,2,.245f),
                new Technique("坠星重斩","蓄力重击 · 剑气破地","JumpAttack","Combo04",.46f,.06f,1.36f),
                new Technique("旋风剑舞","环身剑刃 · 三次扫击","Combo03","Combo05",.29f,.07f,1.56f,3,.225f),
                new Technique("圣盾壁垒","架盾格挡 · 展开护壁","Defend","DefendHit",.22f,.04f,1.46f),
                new Technique("天穹剑阵","召唤圣剑 · 三轮落刃","Combo05","Combo03",.48f,.22f,2.12f,3,.23f)
            },{
                new Technique("疾风箭","快速射出一支羽箭","Attack01","Attack02",.29f,.18f,.92f),
                new Technique("贯星矢","蓄力贯穿 · 螺旋箭道","Attack02","Attack01",.50f,.21f,1.29f),
                new Technique("追影连射","锥形散射 · 三轮齐发","Attack01RepeatFire","Attack02RepeatFire",.26f,.21f,1.38f,3,.165f),
                new Technique("流星箭雨","三波箭雨 · 星阵落矢","JumpAttack","Attack02",.38f,.32f,1.81f,3,.17f),
                new Technique("鹰眼","侧步蓄势 · 强化射击","DashLeft","DashRight",.14f,.10f,1.12f),
                new Technique("七曜天弓","七箭齐发 · 灵翼俯冲","Attack02","JumpAttack",.56f,.44f,1.98f)
            },{
                new Technique("星火弹","单发魔弹 · 命中碎裂","Attack01","Attack02",.28f,.22f,.97f),
                new Technique("极光长矛","聚光成矛 · 直线贯穿","Attack02","Attack01",.47f,.14f,1.31f),
                new Technique("连锁星雷","雷弧在三处落点间跳跃","Attack01","Attack02",.30f,.13f,1.45f,3,.195f),
                new Technique("晶簇爆裂","法阵绽放 · 环形晶刺","JumpAttack","Attack01",.41f,.19f,1.69f),
                new Technique("星环结界","凝聚棱晶 · 环绕护体","Attack02","Attack02Maintain",.31f,.07f,1.57f),
                new Technique("星界降临","双层星盘 · 三重星陨","Attack02","JumpAttack",.57f,.26f,2.21f,3,.235f)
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
            901=>.520f, 101=>.430f, 112=>.740f, 113=>.740f, 103=>.960f, 115=>.320f, 116=>1.360f,
            301=>.570f, 302=>.840f, 303=>.920f, 304=>1.180f, 307=>.340f, 306=>1.180f,
            401=>.610f, 402=>.755f, 403=>.975f, 404=>.775f, 405=>.380f, 406=>1.510f,
            _=>0f
        };

        public static float SkillPhase(Technique s,int job,int cast,bool heroine,float elapsed)
        {
            float release=s.windup;
            float pose=job==1?.43f:.34f;
            if(cast==5)pose=.27f;
            if(job==0 && cast==3)pose=heroine?.39f:.54f;
            // 在动作局部时间轴停顿几帧，光效和镜头仍按真实帧时间推进。
            float hold=cast==6?.066f:cast==5?.016f:.038f;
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
