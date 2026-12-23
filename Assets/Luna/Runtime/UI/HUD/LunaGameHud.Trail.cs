using Luna.Bootstrap;
using Luna.Campaign;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    public sealed partial class LunaGameHud
    {
        bool guiding=true, pinInView;
        RectTransform trailBadge;
        Text trailCaption, toggleLabel;
        Button trailToggle, lessonLock;
        QuestStep trailStep;
        QuestTrail trail;
        Anchor lastTurn;
        float nextTrailText;
        int lastDistance;
        bool lastLock, lastLive;
        string lastBearing, trailHint;
        ulong trailMap, trailPlayer;
        int trailEpoch;
        internal string ActiveWaypoint => lastTurn?.id;
        internal ulong TrailMap => trailMap;
        internal bool TrackingQuest => _radar && _radar.TrackingQuest;
        internal Vector3 WaypointPosition {get;private set;}

        void BuildTrail()
        {
            trailToggle=LunaUiFactory.CreateButton(_chapterPanel,"TrailToggle","隐藏指引",LunaTheme.Part.Button,
                new Vector2(94,28),ToggleTrail,14);
            LunaUiFactory.SetAnchorTopLeft(trailToggle.GetComponent<RectTransform>(),246,-87,94,28);
            toggleLabel=trailToggle.GetComponentInChildren<Text>();
            lessonLock=LunaUiFactory.CreateButton(_chapterPanel,"LessonLock","锁定史莱姆",LunaTheme.Part.Primary,
                new Vector2(118,34),LockLesson,15);
            LunaUiFactory.SetAnchorTopLeft(lessonLock.GetComponent<RectTransform>(),222,-10,118,34);
            lessonLock.gameObject.SetActive(false);
            trailBadge=LunaUiFactory.CreatePanel(_hudGroup.transform,"QuestWaypoint",LunaTheme.Part.PanelRunestone,
                new Vector2(192,40),false);
            trailBadge.anchorMin=trailBadge.anchorMax=Vector2.zero;
            trailBadge.pivot=new Vector2(.5f,.5f);
            trailCaption=LunaUiFactory.CreateText(trailBadge,"Destination","",17,FontStyle.Bold,
                TextAnchor.MiddleCenter,LunaTheme.Gold);
            trailCaption.raycastTarget=false;
            LunaUiFactory.Stretch(trailCaption.rectTransform);
            trailBadge.gameObject.SetActive(false);
        }

        void ToggleTrail()
        {
            guiding=!guiding;
            toggleLabel.text=guiding?"隐藏指引":"显示指引";
            ClearTrail();
        }

        void LockLesson()
        {
            var c=LunaClient.Instance;
            if (!c || !c.ObjectiveReady || storyBox.gameObject.activeSelf ||
                c.CurrentObjective?.id!="P01_SLIME" || c.Session.MapInstanceId!=trailMap) return;
            var victim=c.WristguardGuide ? c.WristguardGuide.Slime : null;
            if (victim && !victim.IsDead && c.TryLastAcceptedPose(out var p) &&
                QuestTrail.Flat(victim.transform.position-p).sqrMagnitude<=16*16)
                c.Combat.State.SelectedTargetId=victim.MonsterId;
        }

        void ClearTrail()
        {
            if (_radar) _radar.TrackQuest(false,Vector2.zero,Vector2.zero);
            if (trailBadge && trailBadge.gameObject.activeSelf) trailBadge.gameObject.SetActive(false);
            if (lessonLock && lessonLock.gameObject.activeSelf) lessonLock.gameObject.SetActive(false);
            trailMap=trailPlayer=0;
            trailStep=null;
            trail=null;
            lastTurn=null;
            WaypointPosition=Vector3.zero;
            nextTrailText=0;
        }

        static string Bearing(float angle) => Mathf.Abs(angle)>130 ? "身后" :
            angle>34 ? "右侧" : angle< -34 ? "左侧" : "前方";

        void UpdateTrail(LunaClient c,bool visible)
        {
            var step=c.CurrentObjective;
            bool returning=step?.id=="P02_DEFEND" && rescue && !rescue.InBattleArea;
            if (step?.id=="P03_TRIAL" && !c.CanEnterEmber) returning=true;
            var valid=visible && c.ObjectiveReady && step!=null && (step.action!="world_event" || returning);
            if (c.WristguardGuide) c.WristguardGuide.ShowBeacon=valid && guiding && !storyBox.gameObject.activeSelf;
            if (trailToggle.gameObject.activeSelf!=valid) trailToggle.gameObject.SetActive(valid);
            if (!valid || !c.TryLastAcceptedPose(out var self))
            {
                ClearTrail();
                return;
            }

            var map=c.Session.MapInstanceId;
            if (step!=trailStep || trailMap!=map || trailPlayer!=c.Session.PlayerId || trailEpoch!=c.ObjectiveEpoch)
            {
                ClearTrail();
                trailStep=step;
                trailMap=map;
                trailEpoch=c.ObjectiveEpoch;
                trailPlayer=c.Session.PlayerId;
                trail=new QuestTrail(c.Chapter,step);
            }
            var node=c.Investigation?.Turn ?? trail.Next(self);
            if (node==null) { ClearTrail(); return; }
            var slime=step.id=="P01_SLIME" && c.WristguardGuide ? c.WristguardGuide.Slime : null;
            bool live=slime && !slime.IsDead;
            var target=live ? slime.transform.position : node.Position;
            WaypointPosition=target;
            var delta=target-self;
            delta.y=0;
            float distance=delta.magnitude;
            bool locked=live && c.Combat.State.SelectedTargetId==slime.MonsterId;
            bool reading=storyBox.gameObject.activeSelf;
            bool canLock=live && distance<=16 && !locked && !reading && !talk.gameObject.activeSelf;
            if (lessonLock.gameObject.activeSelf!=canLock) lessonLock.gameObject.SetActive(canLock);
            var camera=Camera.main;
            var forward=camera ? camera.transform.forward : Vector3.forward;
            forward.y=0;
            bool near=c.CanInteractCampaign || c.CanConfirmDialogue;
            bool show=guiding && !reading && !near && !c.CampaignPending;
            _radar.TrackQuest(show,QuestTrail.Flat(delta),QuestTrail.Flat(forward));
            float angle=Vector3.SignedAngle(forward,delta,Vector3.up);
            bool pin=show && camera && distance>3.1f && !(locked && distance<9);
            if (trailBadge.gameObject.activeSelf!=pin) trailBadge.gameObject.SetActive(pin);
            bool inView=false;
            if (pin)
            {
                var view=camera.WorldToViewportPoint(target+Vector3.up*(live?4.4f:3.1f));
                var bounds=((RectTransform)trailBadge.parent).rect;
                float w=bounds.width, h=bounds.height;
                inView=view.z>0 && view.x>.08f && view.x<.92f && view.y>.22f && view.y<.82f;
                var x=inView ? view.x*w : angle>0 ? w-118 : 118;
                var y=inView ? view.y*h+25 : h*.52f;
                // Keep the destination clear of the party HUD and combat log.
                if (x<466 || x>w-466) y=Mathf.Min(y,h-305);
                if (levelBox.gameObject.activeSelf) y=Mathf.Min(y,h-262);
                trailBadge.anchoredPosition=new Vector2(Mathf.Clamp(x,108,w-108),Mathf.Clamp(y,226,h-168));
            }

            if (node!=lastTurn || locked!=lastLock || live!=lastLive || Time.unscaledTime>=nextTrailText ||
                near!=(lastDistance==0) || inView!=pinInView)
            {
                int meters=near ? 0 : Mathf.Max(1,Mathf.CeilToInt(distance));
                string bearing=Bearing(angle);
                if (node!=lastTurn || meters!=lastDistance || locked!=lastLock || live!=lastLive ||
                    bearing!=lastBearing || inView!=pinInView)
                {
                    string label=trail.Label(node);
                    string mark=near ? "就在身边" : bearing+" "+meters+" 米";
                    var prompt=step.id=="P01_SLIME" && !live && distance<16 ?
                        "等待教学史莱姆出现，普通怪物不计入" : c.Investigation?.Hint ?? trail.Prompt(node,distance,near,locked);
                    trailHint=label+"  ·  "+mark+"\n"+prompt;
                    lastLive=live;
                    var arrow=inView ? "◆" : angle>0 ? "▶" : "◀";
                    trailCaption.text=arrow+"  "+label+"   "+meters+" 米";
                    lastBearing=bearing;
                    lastTurn=node;
                    lastDistance=meters;
                    lastLock=locked;
                    pinInView=inView;
                }
                nextTrailText=Time.unscaledTime+.1f;
            }
            if (guiding && !c.CampaignPending && string.IsNullOrEmpty(c.CampaignError))
                _chapterHint.text=trailHint;
        }
    }
}
