#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Protocol;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    public sealed partial class SixHeroProbe
    {
        async Task CheckFirstMap(LunaClient c)
        {
            async Task Walk(float x,float z) => await V0Walk(c,new Vector3(x,0,z));
            // A hidden player's swap chain can be black. Include windows in
            // the same offscreen render request as the game camera and HUD.
            void Frame(uint id)
            {
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-luna-cast-frames")<0) return;
                var canvas=LunaUiRoot.Instance.WindowCanvas;
                var mode=canvas.renderMode;
                var lens=canvas.worldCamera;
                var depth=canvas.planeDistance;
                try {
                    canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=Camera.main;
                    canvas.planeDistance=.315f;
                    Capture(0,id,true,true);
                }
                finally {
                    canvas.renderMode=mode;
                    canvas.worldCamera=lens;
                    canvas.planeDistance=depth;
                    Canvas.ForceUpdateCanvases();
                }
            }
            const string step="P04_FORGE";
            var old=c.CampaignState;
            var mid=c.Session.MapInstanceId;
            async Task<GameResponse> Request(string id)
            {
                // Wait for pending walk frames before testing an explicit denial.
                await Task.Delay(330);
                return await c.RequestAsync(new GameRequest {
                CampaignInteract=new CampaignInteractReq { PlayerId=old.PlayerId, KnownVersion=old.Version,
                    ContentVersion=old.ContentVersion, OperationId=id,MapInstanceId=mid, StepId=step,TargetId="REPAIR_WEAPON"}
                });
            }
            void Verify()
            {
                var s=c.CampaignState;
                Require(s.WeaponRank==1 && s.ForgeMaterial==0 && s.Level==4 && s.Xp==360 &&
                    s.FragmentMask==0 && s.InlaidMask==0 && s.CompletedQuests.Count==4 &&
                    s.Flags.Contains("REPAIR_WEAPON") && s.Flags.Contains("FORGE_SEAL") &&
                    s.Flags.Contains("OPEN_LATCH") && s.QuestId=="C101" && c.LockedUntil(103)==0,
                    "rank, flags, 4th skill and empty sockets");
            }
            Debug.Log("[W11] at well v12, materials="+old.ForgeMaterial);
            await Wait(()=>c.CanInteractCampaign && GameObject.Find("CampaignAction"),"forge ready");
            await Wait(()=>c.Session.Attributes.Attack==34,"lv3 sword baseline");
            StoryClick("CampaignAction");
            await Task.Delay(650);
            Frame(82);
            StoryClick("ForgeCancel");
            Require(c.CampaignState==old && !c.CampaignPending,"cancel changed progress");
            await Walk(156,260);
            var far=await Request(Guid.NewGuid().ToString("N"));
            Require(!far.Ok && far.ErrorCode=="ERR_CAMPAIGN_TOO_FAR","must reject a distant forge "+far.ErrorCode);
            await Walk(148,261.32f);
            await Wait(()=>c.CanInteractCampaign && GameObject.Find("CampaignAction"),"back at the anvil");
            Require(c.CampaignState.Version==12 && c.CampaignState.ForgeMaterial==2,"cancel and distant attempt");
            Debug.Log("[W11] cancel / distance check PASS");
            StoryClick("CampaignAction");
            c.ProbeLoseRepairReply=true;
            StoryClick("ForgeConfirm");
            Require(!await c.ConfirmRepairAsync(12),"parallel click should be disabled");
            await Wait(()=>c.CampaignState?.StepId=="C101_TRAIL" && !c.CampaignPending,"repair query recovery",17000);
            c.ProbeLoseRepairReply=false;
            Verify();
            Require(c.CampaignState.Version==13 && c.LastCampaignReceipt?.RewardId=="R_P04","repair receipt");
            var key=c.LastCampaignReceipt.OperationId;
            await Wait(()=>c.Session.Attributes.Attack==38 && GameObject.Find("WristEcho"),"actual attack and wrist echo");
            Debug.Log("[W11] dropped reply recovered, sword attack 34 -> 38, skill 103 PASS");
            await Task.Delay(2320);
            Frame(83);
            var replay=await Request(key);
            Require(replay.Ok && replay.CampaignInteract.Replayed && replay.CampaignInteract.Snapshot.Version==13 &&
                replay.CampaignInteract.Snapshot.ForgeMaterial==0,"repeat receipt");
            var stale=await Request(Guid.NewGuid().ToString("N"));
            Require(!stale.Ok && stale.ErrorCode=="ERR_CAMPAIGN_VERSION","must reject a second operation "+stale.ErrorCode);
            await Wait(()=>GameObject.Find("ArtifactMap"),"automatic map",10000);
            await Task.Delay(900);
            Frame(84);
            for(int i=0;i<6;i++) {
                StoryClick("Shard"+i);
                Require(GameObject.Find("Etching").GetComponent<RelicChartArt>().selected==i,"select shard "+i);
            }
            StoryClick("Shard0");
            StoryClick("EchoReplay");
            await Task.Delay(600);
            StoryClick("EchoSkip");
            StoryClick("FollowSpring");
            await Task.Delay(500);
            LunaBagWindow.Toggle();
            await Wait(()=>GameObject.Find("TrainingWeapon") &&
                GameObject.Find("TrainingWeapon").GetComponent<UnityEngine.UI.Text>().text.Contains("+1"),"bag after repair");
            await Task.Delay(350);
            Frame(85);
            LunaBagWindow.Toggle();
            Debug.Log("[W11] same receipt, stale operation, chart and bag PASS");
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.StepId=="C101_TRAIL" && c.Session.Attributes.Attack==38,"rejoin after forge");
            Verify();
            if(GameObject.Find("EchoSkip")) StoryClick("EchoSkip");
            if(GameObject.Find("ArtifactMap")) StoryClick("FollowSpring");
            await Wait(()=>GameObject.Find("ArtifactJournal"),"map journal");
            StoryClick("ArtifactJournal");
            await Task.Delay(700);
            StoryClick("FollowSpring");
            await Wait(()=>LunaGameHud.Instance.ActiveWaypoint!=null && LunaGameHud.Instance.ActiveWaypoint!="","tracking chapter one");
            await Walk(156,260); await Walk(180,260); await Walk(204,236);
            await Wait(()=>LunaGameHud.Instance.ActiveWaypoint=="HOOF_FORK","hoof fork guide");
            var cam=Camera.main?Camera.main.GetComponent<Luna.Player.FreeOrbitCamera>():null;
            if(cam) cam.Yaw=90;
            await Walk(237,236);
            Frame(86);
            await Walk(244,236);
            await Wait(()=>c.CampaignState?.StepId=="C101_SEARCH","first chapter");
            Require(c.CampaignState.Version==14 && await c.RefreshCampaignAsync(),"refresh chapter");
            Verify();
            await Task.Delay(780); Frame(87);
            if(cam) {
                cam.Yaw=32; cam.Pitch=43;
                await Task.Delay(650); Frame(88);
            }
            StoryClick("ArtifactJournal");
            await Task.Delay(800); Frame(89);
            StoryClick("FollowSpring");
            if(HoofProbe) { await CheckHooves(c,Frame,scope=="hoofWatch");return; }
            Require((await c.LogoutAsync()).AuthorityOk,"W11 logout");
            Debug.Log("[W11] PASS v14 C101_SEARCH, rank 1, xp 360, material 0, shards 0/6");
        }
    }
}
#endif
