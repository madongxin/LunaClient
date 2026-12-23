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
        async Task CheckHooves(LunaClient c,Action<uint> frame,bool scout)
        {
            var route=scout?"watch":"ridge";
            Debug.Log("[Hoof] start "+route);
            async Task Walk(float x,float z) => await V0Walk(c,new Vector3(x,0,z));
            async Task Tap(string id) {
                await Wait(()=>c.CanInteractCampaign && c.ActiveInteraction==id && GameObject.Find("CampaignAction"),"prompt "+id);
                var old=c.CampaignState.Version;
                StoryClick("CampaignAction");
                await Wait(()=>c.CampaignState.Version==old+1 && !c.CampaignPending && c.CampaignState.Flags.Contains(id),
                    "saved "+id,16500);
                await Task.Delay(330);
                Debug.Log("[Hoof] "+id+" -> "+c.CampaignState.StepId+" v"+c.CampaignState.Version+" "+c.CampaignState.StepCount+"/3");
            }
            async Task<GameResponse> Try(string step,string target,string key="",ulong version=0) {
                var s=c.CampaignState;
                var request=new GameRequest { CampaignInteract=new CampaignInteractReq {
                    PlayerId=s.PlayerId,MapInstanceId=c.Session.MapInstanceId,ContentVersion=s.ContentVersion,
                    StepId=step,TargetId=target,KnownVersion=version==0?s.Version:version,
                    OperationId=key==""?Guid.NewGuid().ToString("N"):key
                }};
                GameResponse result=null;
                for(int i=0;i<3;i++) {
                    await Task.Delay(410);
                    result=await c.RequestAsync(request.Clone());
                    if(result.ErrorCode!="ERR_STALE_SEQ")break;
                }
                return result;
            }
            void CameraAt(float yaw,float pitch) {
                var cam=Camera.main?Camera.main.GetComponent<Luna.Player.FreeOrbitCamera>():null;
                if(cam) { cam.Yaw=yaw;cam.Pitch=pitch; }
            }
            const string search="C101_SEARCH";
            CameraAt(92,32);
            var far=await Try(search,"READ_BLOOM");
            Require(!far.Ok && far.ErrorCode=="ERR_CAMPAIGN_TOO_FAR","wrong clue site "+far.ErrorCode);
            if(scout) {
                await Walk(276,236);await Walk(292,252);await Walk(300,252);await Walk(332,284);
                var skip=await Try("C102_MEET","JOIN_CART");
                Require(!skip.Ok && skip.ErrorCode=="ERR_CAMPAIGN_STEP" && c.CampaignState.Version==14,"no early cart "+skip.ErrorCode);
                Debug.Log("[Hoof] early visit rejected PASS");
                await Walk(300,252);await Walk(292,252);await Walk(276,236);
                await Walk(252,228);
            }
            string first=scout?"READ_BLOOM":"READ_MUD";
            await Tap(first);
            var receipt=c.LastCampaignReceipt;
            var duplicate=await Try(search,first,receipt.OperationId,14);
            var again=await Try(search,first);
            Require(duplicate.Ok && duplicate.CampaignInteract.Replayed && again.Ok && again.CampaignInteract.Replayed &&
                again.CampaignInteract.Snapshot.StepCount==1 && again.CampaignInteract.Snapshot.Version==15,"same clue triple");
            Debug.Log("[Hoof] triple and far PASS");
            if(scout) await Walk(244,236); else await Walk(252,244);
            await Tap(scout?"READ_MUD":"READ_BARK");
            await V0Reconnect(c);
            await Wait(()=>c.ObjectiveReady && c.CampaignState?.Version==16,"restore search",17000);
            Require(c.CampaignState.StepCount==2 && c.CampaignState.Flags.Contains(first) && c.CampaignState.Flags.Contains("READ_MUD"),
                "two distinct clues after reconnect");
            CameraAt(121,36);await Task.Delay(650);frame(90);
            Debug.Log("[Hoof] 2/3 cross gateway PASS");
            if(scout) { await Walk(252,244); await Tap("READ_BARK"); }
            await Walk(260,244);
            var unarmed=await Try(search,"LURE_TREE");
            Require(!unarmed.Ok && unarmed.ErrorCode=="ERR_CAMPAIGN_STEP","cannot charge early "+unarmed.ErrorCode);
            await Walk(260,232);await Tap("CALL_ECHO");
            CameraAt(147,33);
            await Walk(264,238);await Walk(260,244);
            await Task.Delay(430);frame(91);
            await Tap("LURE_TREE");await Task.Delay(430);frame(97);await Task.Delay(490);frame(92);
            if(!scout) {
                Require(c.CampaignState.StepId==search && c.CampaignState.Xp==360,"tree alone grants nothing");
                await Walk(252,228); await Tap("READ_BLOOM");
            }
            var result=c.CampaignState;
            var firstClear=c.LastCampaignReceipt;
            Require(result.QuestId=="C102" && result.StepId=="C102_MEET" && result.Xp==460 && result.Level==4 &&
                result.WeaponRank==1 && result.ForgeMaterial==0 && result.FragmentMask==0 &&
                result.Version==19 && firstClear.RewardId=="R_C101" && firstClear.Xp==100 &&
                result.CompletedQuests.Count==5,"C101 reward");
            var replay=await Try(search,scout?"LURE_TREE":"READ_BLOOM",firstClear.OperationId,18);
            Require(replay.Ok && replay.CampaignInteract.Replayed && replay.CampaignInteract.Snapshot.Xp==460,"no double credit");
            await Wait(()=>GameObject.Find("ViaWatch"),"both routes");
            StoryClick("ViaWatch");await Task.Delay(410);frame(93);
            if(scout) {
                await Walk(260,236);await Walk(276,252);await Walk(276,292);
                CameraAt(101,24);await Tap("SCOUT_CART");await Task.Delay(550);frame(94);
                await V0Reconnect(c);
                await Wait(()=>c.ObjectiveReady && c.CampaignState?.StepId=="C102_MEET" && c.CampaignState.Flags.Contains("SCOUT_CART"),
                    "scout after resume",15000);
                Require(c.Investigation.Watch,"remember watch");
                await Walk(284,300); await Walk(308,300); await Walk(324,284);
            } else {
                StoryClick("ViaRidge");await Task.Delay(440);
                Require(!c.Investigation.Watch,"switch to ridge");
                await Walk(276,236);await Walk(292,252);await Walk(300,252);
                CameraAt(45,21);await Walk(321,273);frame(94);
            }
            CameraAt(scout?86:45,25);
            await Walk(332,284);await Task.Delay(750);frame(95);
            await Tap("JOIN_CART");
            await Task.Delay(870);frame(96);
            Require(await c.RefreshCampaignAsync(),"C102 persisted");
            var end=c.CampaignState;
            Require(end.StepId=="C102_ROOTS" && end.Xp==460 && end.Version==(scout?21ul:20ul) &&
                end.Flags.Contains("SCOUT_CART")==scout && !end.CompletedQuests.Contains("C102") &&
                end.Flags.Contains("JOIN_CART"),"both routes meet, no C102 payout");
            var forge=await Try("C102_ROOTS","FLOWER_CART");
            Require(!forge.Ok && forge.ErrorCode=="ERR_CAMPAIGN_SERVER_ONLY","escort not claimable by client");
            Require((await c.LogoutAsync()).AuthorityOk,"hoof logout");
            Debug.Log("[Hoof] PASS "+route+" -> C102_ROOTS XP=460, single reward, scout="+scout);
        }
    }
}
#endif
