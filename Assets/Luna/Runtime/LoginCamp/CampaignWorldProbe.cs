#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Protocol;
using Luna.Combat;
using Luna.Player;
using System.Threading;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampDirector
    {
        internal uint SelectedStoryLevel => _selected.Level;
    }

    public sealed partial class SixHeroProbe
    {
        bool HoofProbe => scope=="hoofRidge" || scope=="hoofWatch";
        bool FormalCampaignProbe => scope=="cartV2" || scope=="emberV2" || (scope=="forgeV2" || HoofProbe);
        bool FifthStage => FormalCampaignProbe || scope=="w29" || scope=="w29free" || scope=="w29line";

        async Task TravelByMarker(LunaClient c,string expected)
        {
            var hud=LunaGameHud.Instance;
            await Wait(()=>hud && hud.ActiveWaypoint==expected && hud.TrailMap==c.Session.MapInstanceId,
                "missing "+expected+" waypoint");
            var goal=hud.WaypointPosition;
            Debug.Log($"[W29] walk to {expected} at {goal}");
            // Walk to the reachable side of solid props instead of their pivot.
            if (expected=="GRAIN_CART" || expected=="WELL_ANVIL")
            {
                var offset=Position(c)-goal;
                offset.y=0;
                goal+=offset.normalized*(expected=="GRAIN_CART" ? 2 : 1.15f);
            }
            await V0Walk(c,goal);
        }

        async Task NorthGate(LunaClient c)
        {
            var hud=LunaGameHud.Instance;
            await Wait(()=>hud && hud.ActiveWaypoint=="R_36" && hud.TrackingQuest &&
                GameObject.Find("QuestWaypoint"),"spawn radar and waypoint");
            var hp=c.Session.Attributes.Hp;
            await Task.Delay(scope=="w29line" ? 5700 : 2600);
            Capture(0,50,true,true);
            if (scope=="w29line")
            {
                var original=c.Lines.LineNo;
                var instance=c.Session.MapInstanceId;
                var epoch=c.ObjectiveEpoch;
                await c.SwitchLineAsync(original==1?2u:1u);
                Require(c.Session.MapInstanceId!=instance,"line unavailable "+c.LastErrorCode);
                await Wait(()=>c.ObjectiveEpoch!=epoch && hud.TrailMap==c.Session.MapInstanceId &&
                    hud.ActiveWaypoint=="R_36" && hud.TrackingQuest,"line target rebound");
                Debug.Log($"[W29] line {instance} -> {hud.TrailMap}, fresh tracking PASS");
                await c.SwitchLineAsync(original);
                await Wait(()=>hud.TrailMap==instance && hud.TrackingQuest,"return to first line");
            }
            StoryClick("TrailToggle");
            await Task.Delay(300);
            Require(!hud.TrackingQuest && !GameObject.Find("QuestWaypoint") &&
                !GameObject.Find("TaskBeacon") && GameObject.Find("WellAnvil"),"hide markers, preserve anvil");
            if (scope=="w29free")
            {
                await V0Walk(c,new Vector3(179,0,307));
                await V0Walk(c,new Vector3(172,0,292));
                await V0Walk(c,new Vector3(157,0,277));
                await V0Walk(c,new Vector3(156,0,269));
                await V0Walk(c,new Vector3(153.28f,0,261.62f));
                Capture(0,51,true,true);
            }
            else
            {
                StoryClick("TrailToggle");
                await TravelByMarker(c,"R_36");
                await TravelByMarker(c,"R_01");
                await Task.Delay(380);
                Capture(0,51,true,true);
                await TravelByMarker(c,"R_37");
                await TravelByMarker(c,"R_38");
                await TravelByMarker(c,"KEEPER");
            }
            await Wait(()=>c.WristguardGuide && c.WristguardGuide.KnockCount>=2,"both anvil sounds");
            Require(c.Session.Attributes.Hp==hp && c.CampaignState.Version==1,"safe arrival");
            Debug.Log($"[W30] {scope} north to well hp={hp}, double knock, no credit PASS");
        }

        async Task FinishWristguard(LunaClient c)
        {
            await Wait(()=>c.WristguardGuide && c.WristguardGuide.Slime,"server encounter");
            var victim=c.WristguardGuide.Slime;
            var monster=victim.MonsterId;
            var binder=c.GetComponent<LunaWorldBinder>();
            var orbit=Camera.main.GetComponent<FreeOrbitCamera>();
            if (orbit) orbit.Yaw=90;
            var pushes=c.CampaignPushCount;
            await Task.Delay(500);
            Debug.Log($"[W25] encounter template={victim.TemplateId} hp={victim.Hp} pos={victim.transform.position}");
            Require(victim.TemplateId==1001 && victim.Hp>0,"live slime");
            await V0Walk(c,new Vector3(177,0,260));
            if (FifthStage)
            {
                await Wait(()=>LunaGameHud.Instance.ActiveWaypoint=="SLIME_LESSON" &&
                    GameObject.Find("LessonLock"),"live target button");
                Capture(0,54,true,true);
                StoryClick("LessonLock");
                Require(c.Combat.State.SelectedTargetId==monster,"lesson target mismatch");
                Debug.Log("[W29] correct live monster selected PASS");
            }
            Capture(0,3);
            float end = Time.realtimeSinceStartup+45;
            int accepted=0;
            try
            {
                Driving=true;
                while (Time.realtimeSinceStartup<end && victim && !victim.IsDead && !c.Session.IsDead &&
                       c.CampaignState?.Version==3)
                {
                    var aim=victim.transform.position;
                    var delta=aim-binder.LocalPawn.position;
                    delta.y=0;
                    if (delta.magnitude>2.8f)
                    {
                        Approach=delta.normalized;
                        await Task.Delay(55);
                        continue;
                    }
                    Approach=Vector3.zero;
                    var yaw=delta.sqrMagnitude>.001f ? Quaternion.LookRotation(delta).eulerAngles.y : 90;
                    c.Combat.State.SelectedTargetId=monster;
                    var rsp=await c.Combat.CastSkillAsync(101,monster,aim,yaw,CancellationToken.None);
                    if (rsp?.Ok==true) accepted++;
                    await Task.Delay(790);
                    if (accepted==1) Capture(0,4);
                }
            }
            finally { Approach=Vector3.zero; Driving=false; }
            Debug.Log($"[W25] skill 101 accepted={accepted} playerHP={c.Session.Attributes.Hp} v={c.CampaignState?.Version}");
            await Wait(()=>c.CampaignState?.QuestId=="P02","kill settlement",15000);
            Require(accepted>0 && c.CampaignPushCount>pushes && c.CampaignState.Version==4 &&
                c.CampaignState.Xp==100 && c.CampaignState.Level==2 && c.LastCampaignReceipt?.RewardId=="R_P01" &&
                c.LastCampaignReceipt.OperationId.StartsWith("kill:"),"combat receipt");
            var result=await c.RequestAsync(new GameRequest { CampaignQuery=new CampaignQueryReq {
                PlayerId=c.Session.PlayerId, OperationId=c.LastCampaignReceipt.OperationId } });
            Require(result.CampaignQuery?.Receipt?.Xp==100 && result.CampaignQuery.Snapshot.Xp==100,"receipt replay");
            Capture(0,5);
            Debug.Log("[W25] real kill + progress push + R_P01 + query PASS");
        }

        void StoryClick(string name)
        {
            var go=GameObject.Find(name);
            Require(go,"missing "+name);
            var b=go.GetComponent<UnityEngine.UI.Button>();
            Require(b && b.interactable,"disabled "+name);
            b.onClick.Invoke();
        }

        async Task CheckSkillGate(LunaClient c,uint locked)
        {
            Require(c.LockedUntil(locked)==2 && c.LockedUntil(901)==0,"locked slot/roll");
            var mana=c.Session.Attributes.Mp;
            var result=await c.Combat.CastSkillAsync(locked,0,Position(c),0,CancellationToken.None);
            Require(result!=null && !result.Ok && result.ErrorCode=="ERR_SKILL_LOCKED" &&
                c.Session.Attributes.Mp==mana && c.Combat.State.RemainingCooldown(locked)<=0,"server level gate");
            Debug.Log($"[W04] locked {locked} no MP/CD PASS");
        }

        async Task GrainCart(LunaClient c)
        {
            await Wait(()=>c.Session.Attributes.Attack==31 && c.LockedUntil(112)==0,"level stats");
            Require(c.CampaignState.StepId=="P02_ARRIVE" && c.LockedUntil(115)==3 &&
                c.GrowthSummary.Contains("0 / 120") && c.LevelNotice.Contains("错身斩"),"unlock summary");
            Debug.Log("[W04] level 2, attack 28 -> 31, skill 112 enabled, 115 locked PASS");
            await Task.Delay(1150);
            Capture(0,41,true,true);
            var cast=await c.Combat.CastSkillAsync(112,0,Position(c)+Vector3.right*2,90,CancellationToken.None);
            Require(cast?.Ok==true && c.Combat.State.RemainingCooldown(112)>0,"server unlock cast "+cast?.ErrorCode);
            Debug.Log("[W04] 112 accepted after unlock, cooldown active PASS");
            await Task.Delay(650);
            var fake=new CampaignInteractReq { PlayerId=c.Session.PlayerId, MapInstanceId=c.Session.MapInstanceId,
                OperationId=Guid.NewGuid().ToString("N"), KnownVersion=4, ContentVersion=c.CampaignState.ContentVersion,
                StepId="P02_BRIEF", TargetId="CART_BRIEF" };
            var blocked=await c.RequestAsync(new GameRequest { CampaignInteract=fake });
            Require(!blocked.Ok && blocked.ErrorCode=="ERR_CAMPAIGN_TOO_FAR","distant dialogue");
            var hp=c.Session.Attributes.Hp;
            if (FifthStage)
            {
                await TravelByMarker(c,"R_02");
                await Task.Delay(300);
                Capture(0,55,true,true);
                await TravelByMarker(c,"GRAIN_CART");
            }
            else
            {
                await V0Walk(c,new Vector3(196,0,252));
                await V0Walk(c,new Vector3(210,0,252));
            }
            await Wait(()=>c.CampaignState?.StepId=="P02_BRIEF" && c.CanConfirmDialogue &&
                GameObject.Find("StoryTalk"),"courier arrival");
            Require(c.CampaignState.Version==5 && GameObject.Find("Grain courier"),"courier model and save");
            StoryClick("StoryTalk");
            await Task.Delay(400);
            Require(!GameObject.Find("StoryConfirm"),"no early delivery");
            Capture(0,42,true,true);
            await Task.Delay(5500);
            Require(c.Session.Attributes.Hp==hp,"unexpected damage during brief");
            Debug.Log($"[W27] cart approach and 5.5s reading hp={hp} PASS");
            StoryClick("StorySkip");
            await Task.Delay(350);
            Require(c.CampaignState.Version==5 && c.CampaignState.Xp==100,"skip without credit");
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.StepId=="P02_BRIEF" && c.CanConfirmDialogue &&
                GameObject.Find("StoryTalk"),"restore courier after reconnect");
            Debug.Log("[W28] gateway switch, restored P02_BRIEF v5 PASS");
            StoryClick("StoryTalk");
            StoryClick("StoryNext");
            StoryClick("StoryNext");
            StoryClick("StoryConfirm");
            await Wait(()=>c.CampaignState?.StepId=="P02_DEFEND" && !c.CampaignPending,"rescue checkpoint");
            Require(c.CampaignState.Version==6 && c.CampaignState.Xp==100 && c.CampaignState.ForgeMaterial==0 &&
                c.CampaignState.Flags.Contains("CART_BRIEF") && c.CampaignState.CompletedQuests.Count==1,
                "P02 must not auto-clear");
            fake.StepId="P02_DEFEND";
            fake.TargetId="GRAIN_CART";
            fake.KnownVersion=6;
            fake.OperationId=Guid.NewGuid().ToString("N");
            blocked=await c.RequestAsync(new GameRequest { CampaignInteract=fake });
            Require(!blocked.Ok && blocked.ErrorCode=="ERR_CAMPAIGN_SERVER_ONLY","event not client grantable");
            Debug.Log("[W27/W28] P02 v4 -> v5 -> v6, dialogue skip/reopen/confirm, event gate PASS");
        }

        // Normal gameplay inputs only. This route uses a new account, never a player's saved slot.
        async Task CheckCartRescue(LunaClient c)
        {
            var password="Qa"+Guid.NewGuid().ToString("N");
            await LoginCampDirector.Instance.ProbeEnter(0,0,password);
            await Task.Delay(1200);
            Debug.Log("[T01] campaign available="+c.CampaignAvailable+" paused="+c.AppPaused+
                " frozen="+c.MovesFrozen+" step="+c.CampaignState?.StepId+" hint="+c.CampaignError);
            await Wait(()=>c.CampaignState?.StepId=="P01_KNOCK","north gate");
            Debug.Log("[V2] first spawn, walking from gate");
            async Task Walk(float x,float z) => await V0Walk(c,new Vector3(x,0,z));
            await Walk(179,307); await Walk(172,292); await Walk(157,277);
            await Walk(156,269); await Walk(153.28f,261.62f); await Walk(148,261.32f);
            await Wait(()=>c.CanInteractCampaign,"anvil ready");
            StoryClick("CampaignAction");
            await Wait(()=>c.CampaignState?.StepId=="P01_FOLLOW" && !c.CampaignPending,"anvil");
            await Walk(156,260);
            await Wait(()=>c.CampaignState?.StepId=="P01_SLIME","bird");
            await FinishWristguard(c);
            await Walk(196,252); await Walk(210,252);
            await Wait(()=>c.CampaignState?.StepId=="P02_BRIEF" && c.CanConfirmDialogue &&
                GameObject.Find("StoryTalk"),"courier");
            StoryClick("StoryTalk"); StoryClick("StoryNext"); StoryClick("StoryNext"); StoryClick("StoryConfirm");
            await Wait(()=>c.CampaignState?.StepId=="P02_DEFEND" && !c.CampaignPending,"rescue checkpoint");
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.StepId=="P02_DEFEND" && GameObject.Find("Lure"),"restored rescue");
            Require(c.CampaignState.Version==6 && c.CampaignState.Xp==100 &&
                c.CampaignState.Level==2 && c.CampaignState.ForgeMaterial==0,"checkpoint");
            Debug.Log("[V2] v6 rescue restored PASS");
            var orbit=Camera.main.GetComponent<FreeOrbitCamera>();
            if (orbit) orbit.Yaw=90;
            bool locked=false;
            void Notice(CombatTelegraphPush p)
            {
                Debug.Log("[V2] cue "+p.SkillId);
                if (p.SkillId==2302) locked=true;
            }
            c.Combat.RescueSignal+=Notice;
            try
            {
                await Task.Delay(350);
                Capture(0,60,true,true);
                await Walk(210.4f,247.2f);
                await Wait(()=>locked || c.CampaignState?.StepId=="P03_WIND","charge",35000);
                await Task.Delay(115);
                Capture(0,61,true,true);
                // Move at right angles after the cue. The server must keep the locked heading.
                if (c.CampaignState?.StepId=="P02_DEFEND") await Walk(209,250.6f);
                await Task.Delay(700);
                Capture(0,65,true,true);
                await Wait(()=>c.CampaignState?.StepId=="P03_WIND","cart settlement",41000);
            }
            finally { c.Combat.RescueSignal-=Notice; }
            void VerifyGrowth()
            {
                Require(c.CampaignState.Xp==220 && c.CampaignState.Level==3 && c.CampaignState.ForgeMaterial==1 &&
                    c.CampaignState.CompletedQuests.Count==2,"P02 growth once");
            }
            VerifyGrowth();
            Require(c.CampaignState.Version==7 && c.LastCampaignReceipt?.RewardId=="R_P02","rescue receipt");
            await Task.Delay(400);
            Capture(0,62,true,true);
            Require(await c.RefreshCampaignAsync(),"receipt refresh");
            VerifyGrowth();
            Debug.Log("[V2] P02 -> P03 v7 220 xp, Lv3 +1 PASS");
            Require(c.LockedUntil(115)==0,"sword counter unlock");
            await Walk(212,244); await Walk(236,220);
            if (orbit) orbit.Yaw=180;
            await Task.Delay(450);
            Capture(0,64,true,true);
            await Walk(236,212);
            await Wait(()=>c.CampaignState?.StepId=="P03_POST","wind slope");
            Debug.Log("[V2] wind slope PASS");
            if (orbit) orbit.Yaw=90;
            await Walk(284,212); await Walk(292,204); await Walk(316,204);
            await Wait(()=>c.CampaignState?.StepId=="P03_TRIAL","outpost");
            await Task.Delay(500);
            Capture(0,63,true,true);
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.StepId=="P03_TRIAL" && c.CampaignState.Version==9,"saved outpost");
            VerifyGrowth();
            if (scope=="emberV2" || (scope=="forgeV2" || HoofProbe)) { await CheckEmber(c); return; }
            Require((await c.LogoutAsync()).AuthorityOk,"final logout");
            Debug.Log("[V2] PASS outpost v9 reconnect, no duplicate reward");
        }

        internal static bool EmberProbeActive { get; private set; }

        async Task CampaignRun(LunaClient c)
        {
            if (FormalCampaignProbe) {
                // The headless QA window loses focus both during scene loads and
                // while waiting for the first quest. Keep automated input active
                // between walks. Ordinary launches retain background freeze.
                EmberProbeActive=(scope=="emberV2" || (scope=="forgeV2" || HoofProbe));
                try { await CheckCartRescue(c); }
                finally { EmberProbeActive=false; }
                return;
            }
            c.Config.host = "127.0.0.1";
            c.Config.port = 29081;
            c.Config.portB = 29083;
            var password = "Qa" + Guid.NewGuid().ToString("N");
            var account = await LoginCampDirector.Instance.ProbeEnter(0, 0, password);
            var player = c.Session.PlayerId;
            await Task.Delay(1200);
            V0Trace(c,"campaign");
            if (scope == "campaignLegacy")
            {
                Require(!c.CampaignAvailable && c.IsOnMap, "legacy handshake");
                Require((await c.LogoutAsync()).AuthorityOk,"logout");
                Debug.Log("[W03] legacy PASS");
                return;
            }
            Require(c.CampaignAvailable,"campaign capability");
            await Wait(()=>c.CampaignState?.StepId=="P01_KNOCK","query: "+c.CampaignError);
            bool stage4=FifthStage || scope=="w04";
            bool play=stage4 || scope=="p01";
            if (stage4)
            {
                Require(c.Session.Attributes.Attack==28 && c.LockedUntil(101)==0,"fresh sword");
                await CheckSkillGate(c,112);
            }
            var start = c.CampaignState.Clone();
            Require(start.PlayerId == player && start.Version == 1,"new character");
            var req = new CampaignInteractReq { PlayerId=player, MapInstanceId=c.Session.MapInstanceId,
                OperationId=Guid.NewGuid().ToString("N"), KnownVersion=1, ContentVersion=start.ContentVersion,
                StepId=start.StepId, TargetId="ANSWER_ANVIL" };
            async Task<GameResponse> Send(CampaignInteractReq cmd) =>
                await c.RequestAsync(new GameRequest { CampaignInteract=cmd.Clone() });
            async Task Denied(CampaignInteractReq cmd, string expected)
            {
                var rsp = await Send(cmd);
                Debug.Log("[W03] rejected " + rsp.ErrorCode + " / " + rsp.CampaignInteract?.ErrorCode);
                Require(!rsp.Ok && (rsp.ErrorCode == expected || rsp.CampaignInteract?.ErrorCode == expected), expected);
            }
            await Denied(req,"ERR_CAMPAIGN_TOO_FAR");
            var wrong = req.Clone();
            wrong.MapInstanceId++;
            await Denied(wrong,"ERR_MAP_MISMATCH");
            if (stage4)
            {
                if (FifthStage) await NorthGate(c);
                else await V0Walk(c,new Vector3(153.28f,0,261.62f));
                await Wait(()=>GameObject.Find("StoryTalk"),"keeper interaction");
                var keeperCamera=Camera.main.GetComponent<FreeOrbitCamera>();
                if(keeperCamera) keeperCamera.Yaw=85;
                await Task.Delay(500);
                StoryClick("StoryTalk");
                await Task.Delay(400);
                Capture(0,40,true,true);
                StoryClick("StoryNext");
                StoryClick("StorySkip");
                Require(c.CampaignState.Version==1,"talk does not answer anvil");
                Debug.Log("[W27] keeper no side effects PASS");
            }
            if (FifthStage && scope!="w29free") await TravelByMarker(c,"WELL_ANVIL");
            else await V0Walk(c,new Vector3(148,0,play ? 261.32f : 260));
            await Wait(()=>c.CanInteractCampaign,"button");
            var button = GameObject.Find("CampaignAction").GetComponent<UnityEngine.UI.Button>();
            Require(button.interactable,"action enabled");
            c.ProbeLoseAnvilReply = true;
            if (play)
            {
                Require(c.WristguardGuide && GameObject.Find("WellAnvil"),"anvil model");
                var orbit = Camera.main.GetComponent<FreeOrbitCamera>();
                if (orbit) orbit.Yaw=105;
                await Task.Delay(420);
                Capture(0,1);
            }
            if (FifthStage)
            {
                var solid=GameObject.Find("WellAnvil").GetComponent<BoxCollider>();
                var edge=Position(c)-solid.transform.position;
                edge.y=0;
                Require(solid.enabled && edge.magnitude>.65f && edge.magnitude<=2.5f,"anvil clearance");
                Capture(0,52,true,true);
                Require(c.Session.Attributes.Hp==580,"damage before anvil");
                Debug.Log("[W30] at anvil 580/580, action ready PASS");
            }
            button.onClick.Invoke();
            await Wait(()=>c.CampaignState?.StepId=="P01_FOLLOW" && !c.CampaignPending,"anvil");
            await Wait(()=>c.CampaignPushCount>=1,"progress push");
            c.ProbeLoseAnvilReply = false;
            Require(c.LastCampaignReceipt?.CommittedVersion == 2,"lost ack recovery");
            Debug.Log("[W03] dropped response + suppressed first push, reconciled via query PASS");
            req.OperationId = c.LastCampaignReceipt.OperationId;
            var duplicate = (await Send(req)).CampaignInteract;
            Require(duplicate != null && duplicate.Ok && duplicate.Replayed && duplicate.Snapshot.Version==2,"replay");
            req.OperationId = Guid.NewGuid().ToString("N");
            await Denied(req,"ERR_CAMPAIGN_VERSION");
            var recovered = await c.RequestAsync(new GameRequest { CampaignQuery = new CampaignQueryReq {
                PlayerId=player, OperationId=c.LastCampaignReceipt.OperationId } });
            Require(recovered.CampaignQuery?.Receipt?.CommittedVersion==2,"lost ack receipt");
            c.ApplyInnerPush(new GameResponse { CampaignProgress = new CampaignProgressPush { Snapshot=start } });
            Require(c.CampaignState.Version==2,"old push");
            Debug.Log("[W03] interaction, replay, receipt and ordering PASS");
            if (play)
            {
                await Wait(()=>c.WristguardGuide && c.WristguardGuide.BirdFlying &&
                    c.WristguardGuide.GuidePosition.x>151,"guide takes off");
                await Task.Delay(600);
                Require(c.WristguardGuide.GuidePosition.x<154,"guide waits for hero");
                Capture(0,2);
                Debug.Log("[W25] anvil, bird takeoff and wait PASS");
            }
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.Version==2,"resume step");
            var beforeReach = c.CampaignPushCount;
            if (FifthStage)
            {
                var hud=LunaGameHud.Instance;
                if (scope=="w29free")
                {
                    // The snapshot resolves on the networking continuation before the HUD's next Update.
                    await Wait(()=>c.ObjectiveReady && hud.TrailMap==c.Session.MapInstanceId &&
                        hud.ActiveWaypoint=="BIRD_STEP" && GameObject.Find("TrailToggle"),"restored hidden HUD");
                    Require(!hud.TrackingQuest && !GameObject.Find("QuestWaypoint") &&
                        !GameObject.Find("TaskBeacon"),"hidden after reconnect");
                    Debug.Log("[W29] restored disabled tracking on new gateway PASS");
                    StoryClick("TrailToggle");
                }
                await Wait(()=>hud.TrackingQuest && hud.ActiveWaypoint=="BIRD_STEP","follow after reconnect");
                Capture(0,53,true,true);
                await TravelByMarker(c,"BIRD_STEP");
            }
            else await V0Walk(c,new Vector3(156,0,260));
            await Wait(()=>c.CampaignState?.StepId=="P01_SLIME","reach");
            await Wait(()=>c.CampaignPushCount>beforeReach,"second push");
            Require(c.LastCampaignReceipt?.CommittedVersion==3,"reach receipt");
            req.KnownVersion=3;
            req.StepId="P01_SLIME";
            req.TargetId="LESSON_SLIME";
            req.MapInstanceId=c.Session.MapInstanceId;
            await Denied(req,"ERR_CAMPAIGN_SERVER_ONLY");
            Require(c.CampaignState.Xp==0 && c.CampaignState.Flags.Contains("ANSWER_ANVIL"),"no client xp");
            if (play) await FinishWristguard(c);
            if (stage4) await GrainCart(c);
            async Task Camp()
            {
                Require((await c.LogoutAsync()).AuthorityOk,"logout");
                CharacterSelectLoginFlow.Instance.ReturnToCampFromLogout();
                await Task.Delay(2200);
                Require(c.CampaignState==null,"clear on logout");
            }
            await Camp();
            if (stage4)
            {
                await LoginCampDirector.Instance.ProbeEnter(2,account,password);
                await Wait(()=>c.CampaignState?.Version==1,"bow character");
                await CheckSkillGate(c,302);
                await Camp();
            }
            await LoginCampDirector.Instance.ProbeEnter(4,account,password);
            await Wait(()=>c.CampaignState?.Version==1,"second character");
            Require(c.CampaignState.PlayerId!=player && c.CampaignState.StepId=="P01_KNOCK","separate save");
            if (stage4) await CheckSkillGate(c,402);
            await Camp();
            await LoginCampDirector.Instance.ProbeReenter(0,account,password);
            if (play)
            {
                await Wait(()=>c.CampaignState?.Version==(stage4 ? 6UL : 4UL),"completed save");
                if (stage4)
                {
                    Require(c.CampaignState.StepId=="P02_DEFEND" && c.Session.Attributes.Attack==31 &&
                        c.LockedUntil(112)==0 && c.CampaignState.ForgeMaterial==0,"saved level after switching");
                    Require(LoginCampDirector.Instance.SelectedStoryLevel==2,"roster level");
                    Debug.Log("[W04] relogin P02_DEFEND v6 xp=100 attack=31 level=2 roster=2 PASS");
                    await Task.Delay(900);
                    Capture(0,43,true,true);
                    if (FifthStage)
                    {
                        Require(!LunaGameHud.Instance.TrackingQuest && LunaGameHud.Instance.TrailMap==0 &&
                            !GameObject.Find("QuestWaypoint") && !GameObject.Find("LessonLock"),"stale trail");
                        Debug.Log("[W29] v6 no stale tracking after relogin PASS");
                    }
                }
                Require(c.CampaignState.PlayerId==player && c.CampaignState.Xp==100 &&
                    c.CampaignState.Level==2 && c.CampaignState.QuestId=="P02" &&
                    c.CampaignState.CompletedQuests.Count==1 && !c.WristguardGuide,"permanent clear");
                if (!stage4) Debug.Log("[W25] relogin PASS P02 v4 xp=100 level=2");
            }
            else
            {
                await Wait(()=>c.CampaignState?.Version==3,"reload");
                Require(c.CampaignState.PlayerId==player && c.CampaignState.StepId=="P01_SLIME","restored");
            }
            Require((await c.LogoutAsync()).AuthorityOk,"logout final");
            Debug.Log("[W03] cross-gateway reconnect, reach, isolation and relogin PASS");
        }
    }
}
#endif
