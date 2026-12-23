using System;
using Luna.Protocol;
using UnityEngine;

namespace Luna.Campaign
{
    // This selects a hint and an intent. Only the server's returned flags count.
    public sealed class HoofPlan
    {
        public static readonly string[] Keys={"READ_MUD","READ_BARK","READ_BLOOM","CALL_ECHO","LURE_TREE","SCOUT_CART","JOIN_CART"};
        readonly Interaction[] actions=new Interaction[7];
        readonly Anchor[] places=new Anchor[7];
        readonly QuestTrail direct, toWatch, afterWatch;
        public bool Watch {get; private set;}
        public Anchor Turn {get; private set;}
        public Anchor Goal {get; private set;}
        public Interaction Action {get; private set;}
        public string Hint {get; private set;}
        readonly string preference;
        public HoofPlan(CampaignData data,ulong player) {
            preference="Luna.1002.HoofWatch."+player;
            Watch=PlayerPrefs.GetInt(preference,0)==1;
            for(int i=0;i<Keys.Length;i++) {
                actions[i]=Array.Find(data.interactions,k=>k.id==Keys[i]);
                places[i]=Array.Find(data.anchors,p=>p.id==actions[i].anchor);
            }
            var q=Array.Find(data.quests,k=>k.id=="C101");
            var main=q.route.Split('>');
            var alt=q.alt_route.Split('>');
            int fork=Array.IndexOf(main,q.anchor), post=Array.IndexOf(alt,"OLD_WATCH");
            direct=new QuestTrail(data,main,fork,main.Length-1);
            toWatch=new QuestTrail(data,alt,0,post);
            afterWatch=new QuestTrail(data,alt,post,alt.Length-1);
        }
        public void Choose(bool watch) {
            Watch=watch;
            PlayerPrefs.SetInt(preference,watch?1:0);
            PlayerPrefs.Save();
        }
        public static float Distance(Vector3 a,Vector3 b) => QuestTrail.Flat(a-b).sqrMagnitude;
        public void Point(CampaignSnapshot s, Vector3 position) {
            int index=6;
            QuestTrail route=null;
            if(s.StepId=="C101_SEARCH") {
                float best=float.MaxValue;
                // At any site the nearby prompt takes precedence over a distant hint.
                // The two tree sites unlock in sequence after any one print.
                for(int i=0;i<5;i++) {
                    if(s.Flags.Contains(Keys[i]) || (i==3 && s.StepCount==0) ||
                       (i==4 && !s.Flags.Contains("CALL_ECHO"))) continue;
                    float dist=Distance(position,places[i].Position);
                    if(dist<best) { index=i; best=dist; }
                }
                switch(index) {
                    case 0: Hint="泥里嵌着一片逆风飞来的花瓣";break;
                    case 1: Hint="两道刮痕，一高一低，朝向枯树";break;
                    case 2: Hint="跟着落樱，看看花下压着什么";break;
                    case 3: Hint="果农说，敲空心树根能唤醒回声";break;
                    default: Hint="让树干挡在你和獠兽之间，再引它冲锋";break;
                }
            } else {
                bool scouted=s.Flags.Contains("SCOUT_CART");
                bool atCart=Distance(position,places[6].Position)<=16;
                bool atPost=Distance(position,places[5].Position)<=9;
                if(!scouted && !atCart && (Watch || atPost)) {
                    index=5; route=toWatch; Hint="去旧岗高处观察伏兵，也可以直接去花车";
                } else {
                    route=Watch && scouted?afterWatch:direct;
                    Hint=scouted?"花车右侧有伏兵，沿北侧下坡接应":"田埂更近，循着求救声去接应花车";
                }
            }
            Action=actions[index];
            Goal=places[index];
            Turn=route==null || Distance(position,Goal.Position)<=Goal.radius*Goal.radius ? Goal:route.Next(position);
        }
    }
}
