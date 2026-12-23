using System;
using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Campaign;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    public sealed partial class LunaGameHud
    {
        Text storyGrowth, storyNotice, storyPin, speaker, sentence;
        RectTransform storyBox, levelBox;
        Button talk, next, skip, confirm;
        RawImage portrait;
        RenderTexture face;
        ulong storyPlayer, readingVersion;
        string storyStep;
        int page;
        int speakerEpoch;
        Vector3 keeperHome;
        Transform keeper, courier, activeModel;
        Quaternion rest, keeperIdle;
        readonly List<Dialogue> speech=new List<Dialogue>();
        readonly List<(Npc npc,Anchor anchor)> speakers=new List<(Npc,Anchor)>();
        Npc selected;
        Anchor cart;

        void BuildStoryUI()
        {
            Text Label(Transform root,string name,int size,Color color,TextAnchor anchor=TextAnchor.MiddleLeft)
            {
                var t=LunaUiFactory.CreateText(root,name,"",size,FontStyle.Normal,anchor,color);
                t.raycastTarget=false;
                return t;
            }
            Button ActionAt(Transform root,string name,string label,float x,float y,Action action,bool primary=false)
            {
                var b=LunaUiFactory.CreateButton(root,name,label,primary?LunaTheme.Part.Primary:LunaTheme.Part.Button,
                    new Vector2(118,34),action,15);
                LunaUiFactory.SetAnchorTopLeft(b.GetComponent<RectTransform>(),x,y,118,34);
                return b;
            }
            storyGrowth=Label(_chapterPanel,"ChapterGrowth",14,LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(storyGrowth.rectTransform,16,-90,326,24);
            talk=ActionAt(_chapterPanel,"StoryTalk","交谈",222,-10,BeginDialogue,true);
            talk.gameObject.SetActive(false);
            levelBox=LunaUiFactory.CreatePanel(_hudGroup.transform,"GrowthBanner",LunaTheme.Part.PanelRunestone,
                new Vector2(648,78),false);
            LunaUiFactory.SetAnchorTopCenter(levelBox,0,-154,648,78);
            storyNotice=Label(levelBox,"LevelUp",19,LunaTheme.Gold,TextAnchor.MiddleCenter);
            LunaUiFactory.Stretch(storyNotice.rectTransform);
            levelBox.gameObject.SetActive(false);
            storyPin=Label(_hudGroup.transform,"StoryName",17,LunaTheme.Gold,TextAnchor.MiddleCenter);
            storyPin.rectTransform.sizeDelta=new Vector2(212,32);
            storyBox=LunaUiFactory.CreatePanel(_hudGroup.transform,"StoryDialogue",LunaTheme.Part.Window,
                new Vector2(624,178));
            LunaUiFactory.SetAnchorBottomCenter(storyBox,0,144,624,178);
            var photo=new GameObject("Portrait",typeof(RectTransform),typeof(RawImage));
            photo.transform.SetParent(storyBox,false);
            portrait=photo.GetComponent<RawImage>();
            portrait.raycastTarget=false;
            LunaUiFactory.SetAnchorTopLeft(portrait.rectTransform,19,-28,116,116);
            speaker=Label(storyBox,"Speaker",19,LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(speaker.rectTransform,149,-14,440,32);
            sentence=Label(storyBox,"Line",18,Color.white);
            LunaUiFactory.SetAnchorTopLeft(sentence.rectTransform,149,-44,452,73);
            sentence.horizontalOverflow=HorizontalWrapMode.Wrap;
            skip=ActionAt(storyBox,"StorySkip","跳过对白",152,-124,CloseDialogue);
            next=ActionAt(storyBox,"StoryNext","下一句",478,-124,()=>{page++; ShowPage();},true);
            confirm=ActionAt(storyBox,"StoryConfirm","我来救人",478,-124,ConfirmDialogue,true);
            storyBox.gameObject.SetActive(false);
        }

        CartRescueView rescue;
        void ClearStory()
        {
            CloseDialogue();
            if (rescue) Destroy(rescue.gameObject);
            rescue=null;
            if (keeper) keeper.SetPositionAndRotation(keeperHome,rest);
            if (courier) Destroy(courier.gameObject);
            keeper=courier=activeModel=null;
            selected=null;
            storyStep=null;
            storyPlayer=0;
            if (storyPin) storyPin.text="";
            if (storyNotice) storyNotice.text="";
            if (levelBox) levelBox.gameObject.SetActive(false);
            if (talk) talk.gameObject.SetActive(false);
        }

        void CloseDialogue()
        {
            if (storyBox) storyBox.gameObject.SetActive(false);
            if (portrait) portrait.texture=null;
            if (face) { face.Release(); Destroy(face); face=null; }
            speech.Clear();
        }

        void BeginDialogue()
        {
            var c=LunaClient.Instance;
            if (!c || selected==null || c.CampaignState?.StepId!=storyStep) return;
            CloseDialogue();
            foreach (var line in c.Chapter.dialogues)
                if (line.npc==selected.id && line.step==storyStep) speech.Add(line);
            if (speech.Count==0) return;
            readingVersion=c.CampaignState.Version;
            page=0;
            storyBox.gameObject.SetActive(true);
            storyBox.SetAsLastSibling();
            TakePortrait(activeModel);
            ShowPage();
        }

        void ShowPage()
        {
            if (page>=speech.Count) { CloseDialogue(); return; }
            var objective=LunaClient.Instance.CurrentObjective;
            var deliver=page+1==speech.Count && objective?.action=="dialogue" &&
                objective.target==speech[0].id;
            speaker.text=selected.name+"     "+(page+1)+" / "+speech.Count;
            sentence.text=speech[page].text;
            next.gameObject.SetActive(!deliver);
            confirm.gameObject.SetActive(deliver);
            next.GetComponentInChildren<Text>().text=page+1==speech.Count?"知道了":"下一句";
            skip.GetComponentInChildren<Text>().text=page+1==speech.Count?"稍后再说":"跳过对白";
        }

        void ConfirmDialogue()
        {
            var c=LunaClient.Instance;
            if (!c || speech.Count==0 || page+1!=speech.Count || !c.CanConfirmDialogue) return;
            var id=speech[0].id;
            CloseDialogue();
            _=c.ConfirmDialogueAsync(id,readingVersion);
        }

        // Single still of the exact local resident. Do not move or edit the world actor.
        void TakePortrait(Transform actor)
        {
            portrait.enabled=false;
            if (!actor) return;
            var clone=Instantiate(actor.gameObject,new Vector3(0,-3000,0),Quaternion.identity);
            var rig=new GameObject("DialogueCamera");
            try
            {
                foreach (var child in clone.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=31;
                foreach (var col in clone.GetComponentsInChildren<Collider>(true)) col.enabled=false;
                var bounds=new Bounds();
                bool found=false;
                foreach (var r in clone.GetComponentsInChildren<Renderer>())
                    if (r.enabled && (r is SkinnedMeshRenderer || r is MeshRenderer))
                    {
                        if (!found) bounds=r.bounds;
                        else bounds.Encapsulate(r.bounds);
                        found=true;
                    }
                if (!found || bounds.size.y<.01f) return;
                var bird=selected.id=="XIAOWANG";
                var cam=rig.AddComponent<Camera>();
                cam.enabled=false;
                cam.cullingMask=1<<31;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=new Color(.12f,.19f,.23f);
                cam.orthographic=true;
                cam.orthographicSize=bounds.size.y*(bird ? .66f : .32f);
                var pivot=bounds.center+Vector3.up*(bird?0:bounds.size.y*.23f);
                cam.transform.position=pivot+new Vector3(.85f,.24f,3.5f);
                cam.transform.LookAt(pivot);
                face=new RenderTexture(192,192,24);
                cam.targetTexture=face;
                cam.Render();
                cam.targetTexture=null;
                portrait.texture=face;
                portrait.enabled=true;
            }
            finally { Destroy(rig); Destroy(clone); }
        }

        void BindSpeakers(LunaClient c)
        {
            CloseDialogue();
            selected=null;
            storyStep=c.CampaignState.StepId;
            speakers.Clear();
            speakerEpoch=c.ObjectiveEpoch;
            foreach (var n in c.Chapter.npcs)
            {
                if (!Array.Exists(c.Chapter.dialogues,d=>d.step==storyStep && d.npc==n.id)) continue;
                var spot=Array.Find(c.Chapter.anchors,a=>a.id==n.anchor);
                if (spot!=null) speakers.Add((n,spot));
            }
            cart=Array.Find(c.Chapter.anchors,a=>a.id=="GRAIN_CART");
            if (!keeper)
            {
                keeper=GameObject.Find(StoryPlacement.KeeperModel)?.transform;
                if (keeper)
                {
                    rest=keeper.rotation;
                    keeperHome=keeper.position;
                    var spot=Array.Find(c.Chapter.anchors,a=>a.id=="KEEPER");
                    if (spot!=null) keeper.SetPositionAndRotation(StoryPlacement.Position("WELL_KEEPER",spot),
                        StoryPlacement.Rotation("WELL_KEEPER",spot));
                    keeperIdle=keeper.rotation;
                }
            }
            if (c.CampaignState.QuestId=="P02" && !courier && cart!=null)
            {
                var resident=GameObject.Find(StoryPlacement.CourierModel) ?? GameObject.Find("Miller");
                if (resident)
                {
                    var npc=Instantiate(resident,StoryPlacement.Position("COURIER",cart),
                        StoryPlacement.Rotation("COURIER",cart));
                    npc.name="Grain courier";
                    courier=npc.transform;
                }
            }
        }

        void UpdateStory(LunaClient c,bool visible)
        {
            var state=c.CampaignState;
            if (!visible || state==null || c.Session.IsDead || state.PlayerId!=c.Session.PlayerId)
            {
                if (storyPlayer!=0) ClearStory();
                return;
            }
            if (storyPlayer!=state.PlayerId || speakerEpoch!=c.ObjectiveEpoch) { ClearStory(); storyPlayer=state.PlayerId; }
            if (storyStep!=state.StepId) BindSpeakers(c);
            if (state.QuestId=="P02" || state.QuestId=="P03" || state.Flags.Contains("OPEN_LATCH"))
            {
                if (!rescue) {
                    rescue=new GameObject("Grain rescue").AddComponent<CartRescueView>();
                    rescue.Open(c,_hudGroup.transform);
                }
                var hint=rescue.Present(state.StepId);
                if (!string.IsNullOrEmpty(hint) && string.IsNullOrEmpty(c.CampaignError)) _chapterHint.text=hint;
            }
            storyGrowth.text=c.GrowthSummary;
            storyNotice.text=Time.unscaledTime<c.NoticeEnds ? c.LevelNotice : "";
            var showingNotice=!string.IsNullOrEmpty(storyNotice.text);
            if (levelBox.gameObject.activeSelf!=showingNotice) levelBox.gameObject.SetActive(showingNotice);
            if (!c.TryLastAcceptedPose(out var player))
            {
                CloseDialogue();
                talk.gameObject.SetActive(false);
                storyPin.text="";
                return;
            }
            var bird=c.WristguardGuide;
            var camera=Camera.main;
            Npc nearest=null;
            Transform actor=null;
            float best=999;
            foreach (var item in speakers)
            {
                bool flying=item.npc.id=="XIAOWANG";
                var point=flying && bird ? bird.GuidePosition : item.anchor.Position;
                var dist=(new Vector2(player.x-point.x,player.z-point.z)).magnitude;
                if (dist>=best || dist>(flying?5.8f:item.anchor.radius)) continue;
                best=dist;
                nearest=item.npc;
                actor=flying && bird ? bird.transform.Find("Xiaowang") : item.npc.id=="COURIER"?courier:keeper;
            }
            var newSpeaker=selected!=nearest;
            if (newSpeaker || (storyBox.gameObject.activeSelf && state.Version!=readingVersion)) CloseDialogue();
            selected=nearest;
            activeModel=actor;
            var lesson=storyStep=="P01_SLIME" && bird ? bird.Slime : null;
            bool offerLock=lesson && !lesson.IsDead && c.Combat.State.SelectedTargetId!=lesson.MonsterId &&
                QuestTrail.Flat(lesson.transform.position-player).sqrMagnitude<=16*16;
            var showTalk=storyStep!="P02_DEFEND" && nearest!=null && !offerLock && !c.CanInteractCampaign && !c.CampaignPending &&
                !storyBox.gameObject.activeSelf && (c.CurrentObjective?.action!="dialogue" || c.CanConfirmDialogue);
            if (showTalk && (newSpeaker || !talk.gameObject.activeSelf))
                talk.GetComponentInChildren<Text>().text="与"+nearest.name+"交谈";
            if (talk.gameObject.activeSelf!=showTalk) talk.gameObject.SetActive(showTalk);
            if (actor && nearest.id!="XIAOWANG") {
                var dir=player-actor.position;
                dir.y=0;
                if (dir.sqrMagnitude>.05f) actor.rotation=Quaternion.Slerp(actor.rotation,
                    Quaternion.LookRotation(dir),8*Time.deltaTime);
            }
            if (keeper && actor!=keeper) keeper.rotation=Quaternion.Slerp(keeper.rotation,keeperIdle,Time.deltaTime*5);
            bool atCart=state.QuestId=="P02" && cart!=null;
            var marker=actor ? actor : atCart ? courier : keeper;
            string tag=nearest!=null?nearest.name:atCart?"粮车 · 送货人":"守井人";
            if (storyStep!="P02_DEFEND" && camera && marker && Vector3.Distance(marker.position,player)<(guiding ? 6 : 14))
            {
                var world=marker.position+Vector3.up*(nearest?.id=="XIAOWANG"?1.85f:2.7f);
                var screen=camera.WorldToViewportPoint(world);
                var rect=storyPin.rectTransform;
                rect.anchorMin=rect.anchorMax=new Vector2(screen.x,screen.y);
                rect.anchoredPosition=Vector2.zero;
                storyPin.text=screen.z>0 ? tag : "";
            }
            else storyPin.text="";
        }
    }
}
