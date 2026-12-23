using System;
using System.Linq;
using Luna.Campaign;
using Luna.Editor.Campaign;
using NUnit.Framework;
using UnityEngine;

namespace Luna.Tests.Campaign
{
    public sealed class CampaignTests
    {
        static QuestTrail Track(string key)
        {
            var data=CampaignData.Load();
            return new QuestTrail(data,data.quest_steps.Single(s=>s.id==key));
        }

        [Test] public void W29StartAndSkipOptionalTurns()
        {
            var route=Track("P01_KNOCK");
            Assert.AreEqual("R_36",route.Next(new Vector3(177,0,326)).id);
            Assert.AreEqual("R_01",route.Next(new Vector3(179,0,308)).id);
            Assert.AreEqual("R_37",route.Next(new Vector3(172,100,292)).id);
            Assert.AreEqual("R_38",route.Next(new Vector3(157,0,277)).id);
            Assert.AreEqual("KEEPER",route.Next(new Vector3(156,0,269)).id);
            Assert.AreEqual("WELL_ANVIL",route.Next(new Vector3(153,0,262)).id);
            Assert.AreEqual("WELL_ANVIL",route.Next(new Vector3(146,0,260)).id);
        }

        [Test] public void W29RouteFollowsCurrentObjective()
        {
            Assert.AreEqual("BIRD_STEP",Track("P01_FOLLOW").Next(new Vector3(148,0,260)).id);
            Assert.AreEqual("SLIME_LESSON",Track("P01_SLIME").Next(new Vector3(157,0,260)).id);
            var next=Track("P02_ARRIVE");
            Assert.AreEqual("R_02",next.Next(new Vector3(188,0,260)).id);
            Assert.AreEqual("GRAIN_CART",next.Next(new Vector3(209,0,251)).id);
            Assert.AreEqual("GRAIN_CART",Track("P02_BRIEF").Next(Vector3.zero).id);
            Assert.AreEqual("GRAIN_CART",Track("P02_DEFEND").Next(Vector3.zero).id);
            Assert.IsNull(new QuestTrail(CampaignData.Load(),null).Next(Vector3.zero));
        }

        [Test] public void V2RescueToOutpost()
        {
            var data=CampaignData.Load();
            Assert.AreEqual("P03",data.quests.Single(q=>q.id=="P02").next);
            CollectionAssert.AreEqual(new[]{"P03_WIND","P03_POST","P03_TRIAL","P03_LATCH"},
                data.quest_steps.Where(s=>s.quest=="P03").OrderBy(s=>s.order).Select(s=>s.id).ToArray());
            Assert.AreEqual("R_03",Track("P03_WIND").Next(new Vector3(212,0,252)).id);
            Assert.AreEqual("WIND_SLOPE",Track("P03_WIND").Next(new Vector3(236,0,220)).id);
            Assert.AreEqual("R_05",Track("P03_POST").Next(new Vector3(236,0,212)).id);
            Assert.AreEqual("OUTPOST",Track("P03_POST").Next(new Vector3(292,0,204)).id);
            Assert.AreEqual("OUTPOST",Track("P03_TRIAL").Next(Vector3.zero).id);
            Assert.AreEqual("R_07",Track("P03_LATCH").Next(new Vector3(316,0,204)).id);
            Assert.AreEqual("BACK_LATCH",Track("P03_LATCH").Next(new Vector3(300,0,220)).id);
            Assert.AreEqual("R_08",Track("P04_RETURN").Next(new Vector3(300,0,260)).id);
            Assert.AreEqual("WELL_ANVIL",Track("P04_FORGE").Next(Vector3.zero).id);
            Assert.AreEqual(1,data.RequiredLevel(1,115));
            Assert.AreEqual("0 / 140",data.Experience(3,220));
        }

        [Test] public void EmberCueRecoversCoalescedMoveWithoutRewinding()
        {
            var session=new Luna.Auth.GameSession();
            session.ApplyMap(2199,7,1,1);
            var world=new Luna.Aoi.AoiWorld();
            world.SetMapInstance(7);
            var combat=new Luna.Combat.CombatClient(session,world,null);
            world.ApplyDelta(new Luna.Aoi.AoiDeltaDto {
                Op=Luna.Aoi.AoiOp.Enter, MapInstanceId=7,
                Entity=new Luna.Aoi.EntitySnapshotDto {
                    EntityId=9,EntityType=1,TemplateId=1301,X=-6,Z=-1.25f,Hp=90,MaxHp=270
                }
            });
            void Cue(long tick,float x,float z) => combat.ApplyPush(new Luna.Protocol.GameResponse {
                CombatTelegraph=new Luna.Protocol.CombatTelegraphPush {
                    CasterId=9, SkillId=2412, ServerTimeMs=tick, CenterX=x, CenterZ=z
                }
            });
            Cue(150,1,-10.25f);
            Cue(100,-10,-1.25f);
            Assert.AreEqual(5f,world.Entities[9].X);
            Assert.AreEqual(-10.25f,world.Entities[9].Z);
            Assert.AreEqual(90f,world.Entities[9].Hp);
        }

        [Test] public void OpenGateStraddlesVillageTrail()
        {
            var d=CampaignData.Load();
            var start=d.anchors.Single(a=>a.id=="BACK_LATCH").Position;
            var intoVillage=Track("P04_RETURN").Next(start).Position;
            var doorway=StoryPlacement.Passage(start,intoVillage);
            Assert.Less(doorway.x,start.x-2);
            var t=(doorway.x-start.x)/(intoVillage.x-start.x);
            Assert.That(t,Is.InRange(.01f,.99f));
            Assert.That(Mathf.Abs(Vector3.Lerp(start,intoVillage,t).z-doorway.z),Is.LessThan(.15f));
        }

        [Test] public void ForgeIsLastStepAndLeadsOutside()
        {
            var d=CampaignData.Load();
            var s=d.quest_steps.Single(q=>q.id=="P04_FORGE");
            Assert.AreEqual("interact",s.action);
            Assert.AreEqual("REPAIR_WEAPON",s.target);
            Assert.AreEqual("WELL_ANVIL",d.interactions.Single(q=>q.id==s.target).anchor);
            Assert.AreEqual("C101",d.quests.Single(q=>q.id=="P04").next);
            Assert.AreEqual("ready",d.quests.Single(q=>q.id=="C101").status);
            Assert.AreEqual("当前目标   三处蹄印\n沿花瓣前往村东岔口", Luna.UI.FirstMapView.JournalLead("C101_TRAIL"));
            Assert.AreEqual("三处蹄印   ·   调查中\n查看足迹，借枯树挡住冲锋", Luna.UI.FirstMapView.JournalLead("C101_SEARCH"));
            var track=Track("C101_TRAIL");
            Assert.AreEqual("HOOF_FORK",track.Next(new Vector3(204,0,236)).id);
            Assert.AreEqual("0 / 160",d.Experience(4,360));
        }

        [Test] public void TrainingWeaponCountsOnlyItsOwnBase()
        {
            var d=CampaignData.Load();
            foreach(var g in d.growth) {
                Assert.AreEqual(0,g.WeaponBonus(0));
                Assert.AreEqual(1,g.WeaponBonus(1));
                Assert.AreEqual(g.profession==3?"法强":"攻击",g.Stat);
            }
            Assert.AreEqual(1,d.RequiredLevel(1,103));
            Assert.AreEqual(1,d.RequiredLevel(2,304));
            Assert.AreEqual(1,d.RequiredLevel(3,404));
        }

        [Test] public void SixSocketsNeverTreatDiscoveryAsOwnership()
        {
            Assert.AreEqual(6,Luna.UI.RelicChartArt.Sockets.Distinct().Count());
            for(int i=0;i<6;i++) {
                Assert.AreEqual(i==0?"已发现线索":"未发现",Luna.UI.FirstMapView.SlotState(i,0,0));
                Assert.AreEqual("已持有",Luna.UI.FirstMapView.SlotState(i,1u<<i,0));
                Assert.AreEqual("已镶入",Luna.UI.FirstMapView.SlotState(i,1u<<i,1u<<i));
            }
        }

        [Test] public void EmberTrialCheckpointAndSeal()
        {
            var d=CampaignData.Load();
            Assert.AreEqual("P04",d.quests.Single(q=>q.id=="P03").next);
            var trial=d.quest_steps.Single(s=>s.id=="P03_TRIAL");
            Assert.AreEqual("world_event",trial.action);
            Assert.AreEqual("OUTPOST",trial.anchor);
            Assert.AreEqual("OPEN_LATCH",d.quest_steps.Single(s=>s.id=="P03_LATCH").target);
            Assert.AreEqual("110 / 140",d.Experience(3,330));
            Assert.IsTrue(Resources.Load<GameObject>("Campaign/TrialSern"));
        }

        [Test] public void V2BaitDirectionClearsOccupiedCart()
        {
            var data=CampaignData.Load();
            Anchor Spot(string id) => data.anchors.Single(a=>a.id==id);
            var start=Spot("BOAR_START").Position;
            var ray=Spot("CART_LURE").Position-start;
            ray.y=0;
            var end=start+ray.normalized*21;
            var empty=Spot("CART_EMPTY");
            var loaded=Spot("CART_LOADED");
            Assert.Less(CampaignWorkspace.Distance(empty.Position,start,end),empty.radius);
            Assert.Greater(CampaignWorkspace.Distance(loaded.Position,start,end),loaded.radius);
        }

        [Test] public void W30PlacementUsesEditedAnchor()
        {
            var p=new Anchor{x=30,y=7,z=32,yaw=90,radius=5};
            var courier=StoryPlacement.Position("COURIER",p);
            Assert.AreEqual(29.05f,courier.x,.001f);
            Assert.AreEqual(33.4f,courier.z,.001f);
            p.yaw=180;
            Assert.AreEqual(31.4f,StoryPlacement.Position("COURIER",p).x,.001f);
            Assert.AreEqual(7.08f,StoryPlacement.Position("WELL_KEEPER",p).y,.001f);
            Assert.AreEqual(180,StoryPlacement.Rotation("WELL_KEEPER",p).eulerAngles.y,.1f);
        }

        [Test] public void W04GrowthAndSuccessor()
        {
            var d=CampaignData.Load();
            Assert.AreEqual(3,d.growth.Length);
            Assert.AreEqual(1,d.RequiredLevel(1,112));
            Assert.AreEqual(1,d.RequiredLevel(2,302));
            Assert.AreEqual(1,d.RequiredLevel(3,402));
            Assert.AreEqual(1,d.RequiredLevel(3,901));
            Assert.AreEqual(int.MaxValue,d.RequiredLevel(1,402));
            Assert.AreEqual("0 / 120",d.Experience(2,100));
            var grain=d.quest_steps.Where(s=>s.quest=="P02").OrderBy(s=>s.order).ToArray();
            CollectionAssert.AreEqual(new[]{"reach","dialogue","world_event"},grain.Select(s=>s.action).ToArray());
            Assert.AreEqual(3,d.dialogues.Count(line=>line.step==grain[1].id && line.npc=="COURIER"));
        }

        [Test] public void RuntimeProjectionContainsValidResourcesAndP01()
        {
            var doc=CampaignData.Load();
            CampaignWorkspace.CheckResources(doc);
            Assert.AreEqual(9, doc.quests.Length);
            Assert.AreEqual("P01",doc.quests.First().id);
            Assert.AreEqual("P02",doc.quests.First().next);
            Assert.AreEqual("WELL_ANVIL",doc.quest_steps.First().anchor);
            Assert.AreEqual(3,doc.quest_steps.Count(s=>s.quest=="P01"));
            Assert.AreEqual(18,doc.skill_unlocks.Length);
            Assert.AreEqual(900,doc.levels.Last().total_xp);
            Assert.IsFalse(Resources.Load<TextAsset>("Campaign/campaign").text.Contains("forge_material"));
        }

        [Test] public void TrailCanStartAtAnyPrintAndRecoversFromTwo() {
            var data=CampaignData.Load();
            var plan=new HoofPlan(data,0);
            var s=new Luna.Protocol.CampaignSnapshot { StepId="C101_SEARCH" };
            Vector3 Place(string key) => data.anchors.Single(x=>x.id==key).Position;
            plan.Point(s,Place("PRINT_BLOOM")); Assert.AreEqual("READ_BLOOM",plan.Action.id);
            s.Flags.Add("READ_BLOOM");s.StepCount=1;
            plan.Point(s,Place("PRINT_BARK"));Assert.AreEqual("READ_BARK",plan.Action.id);
            s.Flags.Add("READ_BARK");s.StepCount=2;
            var restored=new HoofPlan(data,0);
            restored.Point(s,Place("HOOF_FORK")); Assert.AreEqual("READ_MUD",restored.Action.id);
            restored.Point(s,Place("BOAR_CALL"));Assert.AreEqual("CALL_ECHO",restored.Action.id);
            s.Flags.Add("CALL_ECHO"); restored.Point(s,Place("TREE_HIDE"));Assert.AreEqual("LURE_TREE",restored.Action.id);
            s.Flags.Add("LURE_TREE"); restored.Point(s,Place("TREE_HIDE"));Assert.AreEqual("READ_MUD",restored.Action.id);
        }

        [Test] public void CartTakesPriorityOverOptionalScouting() {
            var data=CampaignData.Load();
            var plan=new HoofPlan(data,0);
            var s=new Luna.Protocol.CampaignSnapshot { StepId="C102_MEET" };
            plan.Point(s,data.anchors.Single(a=>a.id=="OLD_WATCH").Position);
            Assert.AreEqual("SCOUT_CART",plan.Action.id);
            plan.Point(s,data.anchors.Single(a=>a.id=="FLOWER_CART").Position);
            Assert.AreEqual("JOIN_CART",plan.Action.id);
            Assert.AreEqual("FLOWER_CART",plan.Turn.id);
            Assert.AreEqual("world_event",data.quest_steps.Single(x=>x.id=="C102_ROOTS").action);
        }

        [Test] public void MainAndBranchShareAValidMerge()
        {
            var doc=CampaignData.Load();
            var fork=doc.quests.Single(q=>q.id=="C101");
            var alt=fork.alt_route.Split('>');
            Assert.AreEqual(fork.anchor,alt.First());
            Assert.AreEqual(fork.route.Split('>').Last(),alt.Last());
            Assert.Contains("OLD_WATCH",alt);
            foreach (var q in doc.quests)
                foreach (var id in q.route.Split('>'))
                    Assert.AreEqual(1,doc.anchors.Count(a=>a.id==id));
        }

        [Test] public void MissingResourceStopsPreview()
        {
            var doc=CampaignData.Load();
            doc.resources[0].key="Campaign/Unassigned";
            Assert.Throws<System.IO.InvalidDataException>(()=>CampaignWorkspace.CheckResources(doc));
        }

        [Test] public void PathDistanceUsesSegmentsAndIgnoresHeight()
        {
            var p=new Vector3(4,36,0);
            Assert.AreEqual(0,CampaignWorkspace.Distance(p,Vector3.zero,Vector3.right*10));
            Assert.AreEqual(1,CampaignWorkspace.Distance(p,Vector3.zero,Vector3.right*3));
            Assert.AreEqual(4,CampaignWorkspace.Distance(p,Vector3.zero,Vector3.zero));
        }

        [Test] public void GridMatchesActiveServerCoordinatesAndBlocksIllegalCell()
        {
            var grid=new WorldGrid();
            var points=WorldAnchors.Open();
            foreach (var a in points.anchors)
                Assert.IsTrue(grid.Walkable(a.x,a.z,out _,out _),a.id);
            Assert.IsFalse(grid.Walkable(1992,0,out _,out _));
            Assert.IsTrue(grid.Walkable(148,260,out int x,out int z));
            Assert.AreEqual(267,x);
            Assert.AreEqual(281,z);
            var blocked=new Anchor{id="TEST",radius=2,y=0};
            for(int i=0;i<498*498;i++)
            {
                blocked.x=-1988+(i%498)*8;
                blocked.z=-1988+(i/498)*8;
                if(grid.Walkable(blocked.x,blocked.z,out _,out _)) continue;
                StringAssert.Contains("不可走",grid.Check(blocked));
                return;
            }
            Assert.Fail("没有阻挡单元格");
        }
    }
}
