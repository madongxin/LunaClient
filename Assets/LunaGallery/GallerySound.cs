using UnityEngine;
using C = Luna.Gallery.GalleryCue;

namespace Luna.Gallery
{
    // 图鉴独占的声部。前摇、敌人语音和击杀各占一路，连续命中不能抢走它们。
    internal sealed partial class GallerySound
    {
        const int Prepare=0, Vocal=1, Finisher=2, FirstEffect=3;
        const int Channels=17;
        readonly AudioSource[] voices=new AudioSource[Channels];
        readonly float[] stopAt=new float[Channels], level=new float[Channels];
        readonly GalleryRecording[] bank;
        int next=FirstEffect, sequence, reaction;
        float nextVocal;
        bool enraged;
        public GallerySound(Camera camera,GalleryRecording[] recordings)
        {
            bank=new GalleryRecording[System.Enum.GetValues(typeof(C)).Length];
            foreach(var item in recordings)
            {
                bank[(int)item.cue]=item;
                if(item.clip && item.clip.loadState==AudioDataLoadState.Unloaded)item.clip.LoadAudioData();
            }
            if(!Object.FindAnyObjectByType<AudioListener>()) camera.gameObject.AddComponent<AudioListener>();
            for(int i=0;i<Channels;i++)
            {
                var source=camera.gameObject.AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.spatialBlend=0;
                source.priority=i<FirstEffect?72:112;
                voices[i]=source;
            }
        }
        void Play(C id,float weight,float pitch=1,float pan=.12f,float limit=0,int channel=-1)
        {
            var sample=bank[(int)id];
            if(!sample.clip)return;
            if(channel<0)
            {
                channel=next++;
                if(next==Channels)next=FirstEffect;
            }
            var source=voices[channel];
            source.Stop();
            source.clip=sample.clip;
            source.pitch=pitch;
            source.panStereo=pan;
            source.volume=level[channel]=Mathf.Min(1,sample.gain*weight);
            stopAt[channel]=limit>0?Time.unscaledTime+limit:0;
            source.timeSamples=Mathf.Min(sample.clip.samples-1,Mathf.RoundToInt(sample.offset*sample.clip.frequency));
            source.Play();
        }
        // 长录音只取需要的片段，末尾淡出。短撞击自然衰减，不在连招换招时一刀切断。
        public void Tick()
        {
            for(int i=0;i<Channels;i++)
            {
                if(stopAt[i]<=0)continue;
                float left=stopAt[i]-Time.unscaledTime;
                if(left<=0){voices[i].Stop();stopAt[i]=0;}
                else if(left<.09f)voices[i].volume=level[i]*(left/.09f);
            }
        }
        public void Stop()
        {
            for(int i=0;i<Channels;i++)
            {
                if(voices[i])voices[i].Stop();
                stopAt[i]=0;
            }
            nextVocal=0;
        }
        public void Dispose()
        {
            Stop();
            foreach(var source in voices)if(source)Object.Destroy(source);
        }

        static readonly C[,] Release={
            {C.Blade,C.Whip,C.Greatsword,C.Sweep,C.Shield,C.Gust},
            {C.Loose,C.Pierce,C.Snap,C.Gust,C.Dash,C.Blaze},
            {C.Spark,C.Gather,C.Bolt,C.Fire,C.Ward,C.Thunder}
        };

        public void Charge(int job,int slot,float windup)
        {
            ++sequence;
            C cue=job==0 ? (slot==3?C.Wind:slot==5?C.Shield:C.Draw) :
                job==1 ? (slot==5?C.Evade:windup>.36f?C.Aim:C.Pull) :
                (slot==4?C.Burn:slot==5?C.Gather:slot==3?C.Spark:C.Gather);
            Play(cue,job==1?.86f:.51f,slot==6?.9f:1.04f,-.18f,windup+.025f,Prepare);
            if(slot==6)Play(job==2?C.Star:C.Bless,.43f,job==0?.84f:1.1f,-.08f,windup+.16f);
        }
        public void Launch(int job,int slot,bool heroine)
        {
            float tone=(heroine?1.055f:.965f)+((sequence%3)-1)*.022f;
            C cue=Release[job,slot-1];
            if(slot==1 && sequence%2==0 && job!=2)cue=job==0?C.Whip:C.Snap;
            Play(cue,slot==5?.76f:.69f,tone,-.13f,slot==6?1.16f:.78f);
            if(job==0 && slot==1)Play(C.Sweep,.36f,.91f,-.05f,.19f);
            if(job==0 && slot==3)Play(C.Sweep,.58f,.83f,-.06f);
            if(job==0 && slot==6)Play(C.Blade,.64f,.86f,-.08f);
            if(job==1 && (slot==4 || slot==6))Play(C.Loose,.75f,.88f,-.06f);
            if(job==2 && slot==2)Play(C.Spark,.52f,1.21f,-.1f);
        }
        public void Strike(int job,int slot,bool heroine,int beat,bool critical,bool kill,int target,bool halfHealth)
        {
            float pitch=(heroine?1.035f:.97f)+((sequence+beat)%3-1)*.034f;
            if(slot==5)
            {
                Play(job==0?C.Block:job==1?C.Gale:C.Bless,.76f,pitch,0);
                return;
            }
            bool last=beat==MoonGallery.Book[job,slot-1].hits;
            bool heavy=kill || (last && (slot==6 || (job==0 && slot==3)));
            if(job==0)
            {
                Play(heavy?C.Shatter:(sequence+beat)%2==0?C.Slice:C.Cut,.82f,pitch);
                if(!last)Play(slot==4?C.Sweep:slot==6?C.Blade:C.Wind,.48f,pitch+.08f*beat,-.07f);
                if(heavy)Play(C.Quake,.65f,.84f,0);
                if(slot==6)Play(C.Block,.37f,.87f+.13f*beat,.07f);
            }
            else if(job==1)
            {
                Play((sequence+beat)%2==0?C.Arrow:C.Shaft,.78f,slot==2?1.18f:pitch);
                if(slot==2)Play(C.Gale,.55f,.84f);
                if(!last)Play(slot==3?C.Snap:C.Pierce,.44f,pitch+.09f*beat,-.1f);
                if(slot==6)Play(C.Burn,.91f,.91f,0);
            }
            else
            {
                C hit=slot==1?C.Shock:slot==2?C.Ward:slot==3?C.Shock:slot==4?C.Burn:heavy?C.Nova:C.Quake;
                Play(hit,slot==1?.67f:.85f,pitch+(last?0:.07f*beat),.10f,heavy?1.55f:.71f);
                if(slot==1)Play(C.Gale,.61f,1.12f);
                if(slot==2 || slot==4)Play(slot==2?C.Gather:C.Fire,.52f,slot==2?1.19f:.85f);
                if(slot==3 && last)Play(C.Thunder,.57f,1.13f,.05f,.85f);
                if(slot==6)Play(C.Shock,.52f,.76f+.12f*beat);
            }
            // 短促的低频落点跟随飘字。元素长尾与武器声单独控制。
            Play(heavy?C.Crush:beat%2==0?C.Knock:C.Thud,heavy?.84f:.57f,heavy?.82f:pitch,0);
            if(critical)Play(C.Break,.65f,1.12f,.16f);
            if(target>=0)React(target,heavy,kill,halfHealth);
        }
    }
}
