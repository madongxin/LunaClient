#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Threading;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Combat;
using Luna.Player;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    public sealed partial class SixHeroProbe
    {
        async Task CheckEmber(LunaClient c)
        {
            async Task Walk(float x,float z) => await V0Walk(c,new Vector3(x,0,z));
            void Face(float yaw) {
                var camera=Camera.main?Camera.main.GetComponent<FreeOrbitCamera>():null;
                if(camera) camera.Yaw=yaw;
            }
            await Wait(()=>c.CanEnterEmber,"T01 outpost eligibility");
            Debug.Log("[T01] v9 portal available");
            Face(90); await Task.Delay(850);
            Capture(0,70,true,true);
            await TestTransferButtons(c,false);
            await Wait(()=>c.InEmberTrial && c.CampaignState?.StepId=="P03_TRIAL","T01 active");
            var trial=FindAnyObjectByType<EmberTrialView>();
            await Wait(()=>trial && trial.Phase!=0,"T01 first cue");
            Face(90); await Task.Delay(650);
            Capture(0,71,true,true);
            Debug.Log("[T01] entered private vault; first cue "+trial.Phase);
            MonsterEntityView Nail() {
                var presenter=c.GetComponent<CombatWorldPresenter>();
                if (presenter) foreach(var m in presenter.Monsters.Values)
                    if(m && m.TemplateId==1301 && !m.IsDead) return m;
                return null;
            }
            // Miss the first shelter, then recover without a grant.
            var startHp=c.Session.Attributes.Hp;
            await Walk(-23.7f,-7.25f);
            await Wait(()=>trial.Phase==2414 && c.Session.Attributes.Hp<startHp,"T01 exposed player hit",13000);
            Require(c.CampaignState.Version==9 && c.CampaignState.ForgeMaterial==1,"spear failure cannot pay");
            Debug.Log("[T01] spear retry PASS hp="+c.Session.Attributes.Hp);
            for(int i=0;i<3;i++) {
                if(i==1) {
                    var instance=c.Session.MapInstanceId;
                    await V0Reconnect(c);
                    await Wait(()=>c.InEmberTrial && c.Session.MapInstanceId==instance &&
                        c.CampaignState?.StepId=="P03_TRIAL","T01 same instance");
                    trial=FindAnyObjectByType<EmberTrialView>();
                    await Wait(()=>trial && trial.Stage==1 && Nail() && Nail().Hp==180,"T01 seal after reconnect");
                    Debug.Log("[T01] same instance and first seal retained PASS");
                }
                await Wait(()=>trial.Stage==i && trial.Phase!=2415 && Nail(),"T01 stage "+i);
                var safe=trial.Shelter;
                var look=safe-Position(c); look.y=0;
                Face(look.sqrMagnitude>1?Quaternion.LookRotation(look).eulerAngles.y:90);
                await Walk(safe.x,safe.z);
                Face(90);
                await Wait(()=>trial.Phase==2412 || trial.Phase==2413,"T01 warning "+i);
                await Task.Delay(300);
                Capture(0,(uint)(72+i*2),true,true);
                await Wait(()=>trial.Phase==2413,"T01 open "+i,16000);
                var target=Nail();
                Require(target,"missing nail");
                Require(Mathf.Abs(target.transform.position.x-safe.x-4)<.2f &&
                    Mathf.Abs(target.transform.position.z-safe.z)<.2f, "nail aim lost on stage "+i);
                Debug.Log("[T01] shield "+(i+1)+" hp="+target.Hp+" at "+target.transform.position);
                await Walk(safe.x+2.6f,safe.z);
                Capture(0,(uint)(73+i*2),true,true);
                for(int k=0;k<8 && trial.Phase==2413 && target && !target.IsDead &&
                        target.Hp>(2-i)*90 && c.CampaignState?.StepId=="P03_TRIAL";k++) {
                    Vector3 aim=target.transform.position, delta=aim-Position(c);
                    delta.y=0;
                    c.Combat.State.SelectedTargetId=target.MonsterId;
                    var response=await c.Combat.CastSkillAsync(101,target.MonsterId,aim,
                        delta.sqrMagnitude>.001f?Quaternion.LookRotation(delta).eulerAngles.y:90,
                        CancellationToken.None);
                    Debug.Log("[T01] swing "+k+" ok="+response?.Ok+" hp="+target.Hp);
                    await Task.Delay(825);
                }
                if (i<2) await Wait(()=>trial.Stage==i+1,"next seal "+i,7000);
            }
            await Wait(()=>c.CampaignState?.StepId=="P03_LATCH","rescue result");
            Require(c.CampaignState.Version==10 && c.CampaignState.Xp==220 &&
                c.CampaignState.ForgeMaterial==1,"rescue checkpoint");
            Face(270);
            await Task.Delay(700);
            Capture(0,78,true,true);
            Debug.Log("[T01] rescue v10 no early reward PASS");
            await TestTransferButtons(c,true);
            await Wait(()=>c.IsOnSuzhou && c.CampaignState?.StepId=="P03_LATCH" &&
                c.NearbyDungeon?.PortalId=="outpost_trial","outpost return");
            Require(!c.CanEnterEmber,"no duplicate trial");
            Face(320); await Walk(300,220); Face(0); await Walk(300,254);
            await Walk(300,259);
            Face(244); await Task.Delay(600);
            Capture(0,79,true,true);
            await Wait(()=>c.CanInteractCampaign && GameObject.Find("CampaignAction"),"latch");
            StoryClick("CampaignAction");
            await Wait(()=>c.CampaignState?.StepId=="P04_RETURN" && !c.CampaignPending,"P04 accepted");
            void CheckReward() {
                var s=c.CampaignState;
                Require(s.Xp==330 && s.ForgeMaterial==2 && s.Level==3 &&
                    s.CompletedQuests.Count==3 && s.Flags.Contains("OPEN_LATCH") &&
                    s.Flags.Contains("FORGE_SEAL"),"seal + permanent latch + first clear");
            }
            CheckReward();
            Require(c.LastCampaignReceipt?.RewardId=="R_P03" && c.CampaignState.Version==11,"reward receipt");
            await Task.Delay(1300); Capture(0,80,true,true);
            await V0Reconnect(c);
            await Wait(()=>c.CampaignState?.StepId=="P04_RETURN","open latch restored");
            CheckReward();
            Debug.Log("[T01] v11 +110 XP +1 material, seal and shortcut restored PASS");
            Face(230); await Walk(276,236); Face(270); await Walk(244,236); await Walk(204,236);
            Face(315); await Walk(180,260); Face(270); await Walk(156,260); await Walk(148,261.32f);
            await Wait(()=>c.CampaignState?.StepId=="P04_FORGE","return to well");
            Require(c.CampaignState.Version==12 && await c.RefreshCampaignAsync(),"v12 refresh");
            CheckReward();
            await Wait(()=>GameObject.Find("Sern at the well"),"Sern at well");
            await Task.Delay(650); Capture(0,81,true,true);
            if(scope=="forgeV2" || HoofProbe) { await CheckFirstMap(c); return; }
            Require((await c.LogoutAsync()).AuthorityOk,"T01 logout");
            Debug.Log("[T01] PASS v12 P04_FORGE, back at the well");
        }
    }
}
#endif
