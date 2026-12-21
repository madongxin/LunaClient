using UnityEngine;
using C = Luna.Gallery.GalleryCue;

namespace Luna.Gallery
{
    internal sealed partial class GallerySound
    {
        const int Dragon=5;
        static readonly C[] Contact={C.Pop,C.Shell,C.Armor,C.Spark,C.Claw,C.ShellBreak};
        static readonly C[] Death={C.Splash,C.ShellBreak,C.Fall,C.Wail,C.Howl,C.DragonDeath};

        void Voice(C cue,float gain,float pitch,float length,float cooldown)
        {
            Play(cue,gain,pitch,.18f,length,Vocal);
            nextVocal=Time.unscaledTime+cooldown;
        }
        public void Enter(int id,bool announce)
        {
            reaction=0;
            enraged=false;
            if(id==Dragon && announce)Voice(C.Arrival,.76f,.94f,2.25f,2.12f);
        }
        public void MonsterAction(int id,int slot)
        {
            if(id==Dragon)
            {
                Voice(slot==1?C.Beast:C.Enrage,.86f,.86f,1.92f,1.84f);
                Play(slot==1?C.Quake:C.Flame,.78f,.86f,0,1.65f);
                return;
            }
            Play(id==0?C.Splash:id==1?C.Shell:id==2?C.Blade:id==3?C.Spirit:C.Bite,
                .82f,slot==1?1.09f:.87f,0,1.21f);
            if(slot==2)Play(id==3?C.Curse:id==4?C.Beast:C.Crush,.63f,.96f,0,1.3f);
        }
        void React(int id,bool heavy,bool kill,bool halfHealth)
        {
            bool other=(++reaction&1)==0;
            C impact=Contact[id];
            if(other && id==0)impact=C.Bubble;
            if(other && id==1)impact=C.ShellAlt;
            Play(impact,id<=1?.61f:.45f,(other?1.07f:.95f)*(heavy?.88f:1),.22f);
            // 击杀高于半血提示，半血提示高于普通叫声。只观察试炼血量，不改变战斗状态。
            if(kill)
            {
                Play(id==Dragon?C.Quake:C.Finish,.78f,id==Dragon?.69f:.92f,0,1.38f,Finisher);
                Voice(Death[id],id==Dragon?.95f:.77f,id==Dragon?.89f:.95f,2.32f,2.45f);
                if(id==Dragon)Play(C.Flame,.52f,.8f,.04f,1.88f);
                else if(id==3 || id==1)Play(C.Death,.44f,.77f,.06f,1.26f);
                return;
            }
            if(id==Dragon && halfHealth && !enraged)
            {
                enraged=true;
                Voice(C.Enrage,.92f,.93f,1.97f,2.02f);
                Play(C.Flame,.48f,.92f,.13f,1.22f);
                return;
            }
            if(Time.unscaledTime<nextVocal)return;
            switch(id)
            {
                case 0: Voice(C.Splash,.36f,1.24f,.28f,.42f);break;
                case 1: Voice(C.Bite,.43f,.76f,.61f,.83f);break;
                case 2: Voice(other?C.Grunt:C.Hurt,.72f,heavy?.9f:1,.43f,.49f);break;
                case 3: Voice(other?C.Spirit:C.Curse,.53f,1.17f,.66f,.76f);break;
                case 4: Voice(other?C.Beast:C.Snarl,.62f,1.14f,.83f,1.1f);break;
                case Dragon: Voice(other?C.Growl:C.Snarl,.61f,enraged?.79f:.91f,1.02f,1.45f);break;
            }
        }
    }
}
