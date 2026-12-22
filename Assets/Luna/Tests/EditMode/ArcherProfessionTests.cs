using Luna.Aoi;
using Luna.Combat;
using Luna.Player;
using Luna.Protocol;
using NUnit.Framework;

namespace Luna.Tests.EditMode
{
    public sealed class ArcherProfessionTests
    {
        [Test]
        public void MapChange_PreservesSkillDeadlineUntilCharacterChange()
        {
            var state = new CombatStateStore {SelectedTargetId = 19};
            state.SetCooldown(405,18);
            var deadline = state.CooldownUntil[405];
            state.AddFeed("map one");
            state.ClearScene();
            Assert.AreEqual(deadline,state.CooldownUntil[405]);
            Assert.AreEqual(0UL,state.SelectedTargetId);
            Assert.IsEmpty(state.RecentFeed);
            state.Clear();
            Assert.IsEmpty(state.CooldownUntil);
        }

        [Test]
        public void EntryReconcile_OnlyForMissingNearbyActorsInWorld()
        {
            Assert.IsTrue(Luna.Bootstrap.LunaClient.NearMissingCaster(1, true, false, 64));
            Assert.IsFalse(Luna.Bootstrap.LunaClient.NearMissingCaster(0, true, false, 1));
            Assert.IsFalse(Luna.Bootstrap.LunaClient.NearMissingCaster(1, false, false, 1));
            Assert.IsFalse(Luna.Bootstrap.LunaClient.NearMissingCaster(1, true, true, 1));
            Assert.IsFalse(Luna.Bootstrap.LunaClient.NearMissingCaster(1, true, false, 65));
        }

        [Test]
        public void VerdantTargets_AreIndependentPerCaster()
        {
            var state=new CombatStateStore();
            state.ApplyBuff(10,1210,true,4,21);
            state.ApplyBuff(10,1210,true,4,22);
            state.ApplyBuff(10,1210,false,0,21);
            Assert.AreEqual(1,state.EntityBuffs[10].Count);
            Assert.AreEqual(22UL,state.EntityBuffs[10][0].Owner);
            Assert.IsTrue(HeroCatalog.FindSkillSlot(404).IsSelfBuff);
            Assert.IsFalse(HeroCatalog.FindSkillSlot(403).IsGroundTargeted);
            Assert.IsTrue(HeroCatalog.FindSkillSlot(406).IsGroundTargeted);
            Assert.IsFalse(HeroCatalog.FindSkillSlot(116).IsGroundTargeted);
            Assert.AreEqual(.13f,Luna.Gallery.MoonGallery.Book[0,0].LastHit,.001f);
            Assert.AreEqual(.62f,Luna.Gallery.MoonGallery.Book[0,5].LastHit,.001f);
            Assert.AreEqual(.8f,Luna.Gallery.MoonGallery.Book[2,5].LastHit,.001f);
        }

        [Test]
        public void SkillAtlasAndGallery_MatchAllSixHeroes()
        {
            var seen = new System.Collections.Generic.HashSet<UnityEngine.Rect>();
            for (uint hero = 0; hero < 6; ++hero)
            {
                var def = HeroCatalog.Get(hero);
                int row = (int)def.Profession - 1;
                for (int i = 0; i < 6; ++i)
                {
                    var slot = def.SkillSlots[i];
                    var atlas = Luna.UI.LunaIllustrations.Skill(slot, i, out var uv);
                    Assert.IsNotNull(atlas);
                    Assert.AreEqual("LunaCombatSkills", atlas.name);
                    Assert.AreEqual(i, (int)(uv.center.x * 6));
                    Assert.AreEqual(row, 2 - (int)(uv.center.y * 3));
                    seen.Add(uv);
                    var tech = Luna.Gallery.MoonGallery.Book[row,i];
                    Assert.AreEqual(slot.DisplayName, tech.title);
                    float duration = Luna.Gallery.MoonGallery.ActionLock(slot.SkillId);
                    Assert.Greater(duration, 0f);
                    if (!slot.IsSelfBuff) Assert.Greater(duration, tech.LastHit);
                    Assert.Less(duration, tech.duration);
                    for (int k = 0; k < 60; ++k)
                    {
                        float phase = Luna.Gallery.MoonGallery.SkillPhase(tech, row, i+1,
                            def.Gender == 1, tech.duration * k / 60f);
                        Assert.That(phase, Is.InRange(0f, 1f));
                    }
                }
            }
            Assert.AreEqual(18, seen.Count);
        }

        [Test]
        public void HeroCatalog_DefinitionsAndNormalization()
        {
            Assert.AreEqual(6, HeroCatalog.Count);
            Assert.IsTrue(HeroCatalog.IsValidHeroId(HeroCatalog.HeroMaleWarrior));
            Assert.IsTrue(HeroCatalog.IsValidHeroId(HeroCatalog.HeroFemaleWarrior));
            Assert.IsTrue(HeroCatalog.IsValidHeroId(HeroCatalog.HeroArcher));
            Assert.IsFalse(HeroCatalog.IsValidHeroId(99u));

            Assert.AreEqual(HeroCatalog.HeroMaleWarrior, HeroCatalog.NormalizeHeroId(-1));
            Assert.AreEqual(HeroCatalog.HeroMaleWarrior, HeroCatalog.NormalizeHeroId(99));
            Assert.AreEqual(HeroCatalog.HeroArcher, HeroCatalog.NormalizeHeroId(2));

            var male = HeroCatalog.Get(0u);
            var female = HeroCatalog.Get(1u);
            var archer = HeroCatalog.Get(2u);

            Assert.AreEqual(ProfessionKind.Warrior, male.Profession);
            Assert.AreEqual(0u, male.Gender);
            Assert.IsFalse(male.UsesArcherPresentation);

            Assert.AreEqual(ProfessionKind.Warrior, female.Profession);
            Assert.AreEqual(1u, female.Gender);
            Assert.IsFalse(female.UsesArcherPresentation);

            Assert.AreEqual(ProfessionKind.Archer, archer.Profession);
            Assert.AreEqual(1u, archer.Gender);
            Assert.IsFalse(archer.UsesArcherPresentation);
            var data = UnityEngine.Resources.Load<Luna.Gallery.SixHeroes>("SixHeroes");
            Assert.NotNull(data);
            Assert.AreEqual(36, data.motions.Length);
            Assert.AreEqual(3, data.roll.Length);
            foreach (var roll in data.roll) Assert.IsTrue(roll && roll.length > 0);
            Assert.AreEqual(.52f, Luna.Gallery.MoonGallery.ActionLock(901));
            foreach (var first in new uint[] {101, 301, 401})
            {
                var second = PlayerCombatController.Next(first);
                var third = PlayerCombatController.Next(second);
                Assert.AreNotEqual(0u, third);
                Assert.AreEqual(0u, PlayerCombatController.Next(third));
                Assert.AreEqual(first/100, second/100);
                Assert.AreEqual(first/100, third/100);
            }
            uint[] gender = {0,1,1,0,0,1};
            for (uint id=0; id<6; ++id)
            {
                int index = Luna.Gallery.SixHeroes.VisualIndex(id);
                Assert.NotNull(data.models[index]);
                Assert.AreEqual(gender[id], HeroCatalog.Get(id).Gender);
                Assert.AreEqual(gender[id],index%2);
                Assert.AreEqual(id/2+1,(uint)HeroCatalog.Get(id).Profession);
                Assert.AreEqual(id/2+1,(uint)HeroCatalog.ResolveProfession(id,0));
                Assert.AreSame(HeroCatalog.Get(id^1u).SkillSlots, HeroCatalog.Get(id).SkillSlots);
                for(int k=0;k<6;++k)
                {
                    var motion=data.motions[index*6+k];
                    Assert.NotNull(motion);
                    Assert.AreNotSame(motion,data.motions[(index^1)*6+k]);
                }
            }
        }

        [Test]
        public void HeroCatalog_SkillSlots_AreProfessionIsolated()
        {
            var warriorSlots = HeroCatalog.GetSkillSlots(ProfessionKind.Warrior);
            var archerSlots = HeroCatalog.GetSkillSlots(ProfessionKind.Archer);

            var mageSlots = HeroCatalog.GetSkillSlots(ProfessionKind.Mage);
            uint[][] ids = {
                new uint[]{101,112,113,103,115,116},
                new uint[]{301,302,303,304,307,306},
                new uint[]{401,402,403,404,405,406}
            };
            var groups = new[] { warriorSlots, archerSlots, mageSlots };
            var seen = new System.Collections.Generic.HashSet<uint>();
            for (int j=0;j<3;++j)
            {
                Assert.AreEqual(6,groups[j].Length);
                for (int k=0;k<6;++k)
                {
                    var slot=groups[j][k];
                    Assert.AreEqual(ids[j][k],slot.SkillId);
                    Assert.IsTrue(seen.Add(slot.SkillId));
                    Assert.AreSame(slot,HeroCatalog.FindSkillSlot(slot.SkillId));
                    Assert.AreEqual(k==0,slot.IsQuick);
                    Assert.AreEqual(j==1,HeroCatalog.IsArcherSkill(slot.SkillId));
                    Assert.IsTrue(slot.Cooldown>0 && slot.MpCost>=0);
                }
                Assert.IsTrue(groups[j][4].IsSelfBuff);
            }
            Assert.IsTrue(archerSlots[3].IsGroundTargeted);
            Assert.IsNull(HeroCatalog.FindSkillSlot(305));
        }

        [Test]
        public void ProtocolMapper_PlayerAttributes_OldServerDefaultAndArcher()
        {
            var oldServerProfile = new PlayerAttributes
            {
                PlayerId = 1001,
                PlayerName = "LegacyHero",
                Hp = 100,
                MaxHp = 100
            };
            var mappedLegacy = ProtocolMapper.ToAttributes(oldServerProfile);
            Assert.AreEqual(0u, mappedLegacy.HeroId);
            Assert.AreEqual(ProfessionKind.Warrior,
                HeroCatalog.ResolveProfession(mappedLegacy.HeroId, mappedLegacy.ProfessionId));

            var archerProfile = new PlayerAttributes
            {
                PlayerId = 1002,
                PlayerName = "Ranger",
                Hp = 120,
                MaxHp = 120,
                HeroId = 2,
                ProfessionId = 2,
                Gender = 1
            };
            var mappedArcher = ProtocolMapper.ToAttributes(archerProfile);
            Assert.AreEqual(2u, mappedArcher.HeroId);
            Assert.AreEqual(2u, mappedArcher.ProfessionId);
            Assert.AreEqual(1u, mappedArcher.Gender);
            Assert.AreEqual(ProfessionKind.Archer,
                HeroCatalog.ResolveProfession(mappedArcher.HeroId, mappedArcher.ProfessionId));

            var rsp = new GameResponse
            {
                SelectHero = new SelectHeroRsp { Ok = false, ErrorCode = "ERR_IN_COMBAT" }
            };
            Assert.AreEqual("ERR_IN_COMBAT", ProtocolMapper.ExtractErrorCode(rsp));
        }

        [Test]
        public void ProtocolMapper_EntitySnapshot_MapsHeroIdentity()
        {
            var snap = new EntitySnapshot
            {
                PlayerId = 888,
                PlayerName = "ForestRanger",
                Position = new Vec3 { X = 12f, Y = 0f, Z = 24f },
                HeroId = 2,
                ProfessionId = 2,
                StateSeq = 1
            };
            var dto = ProtocolMapper.ToEntityDto(snap, 10);
            Assert.AreEqual(2u, dto.HeroId);
            Assert.AreEqual(2u, dto.ProfessionId);
            Assert.AreEqual("ForestRanger", dto.Name);
        }

        [Test]
        public void AoiWorld_ZeroByteMovePreservesHero_AndEnterSwitchUpdates()
        {
            var world = new AoiWorld { LocalPlayerId = 1 };
            world.SetMapInstance(10);

            // 1. Remote Archer enters AOI
            Assert.IsTrue(world.ApplyDelta(new AoiDeltaDto
            {
                Op = AoiOp.Enter,
                MapInstanceId = 10,
                ServerTimeMs = 1000,
                Entity = new EntitySnapshotDto
                {
                    EntityId = 200,
                    PlayerId = 200,
                    Name = "RemoteArcher",
                    HeroId = 2,
                    ProfessionId = 2,
                    X = 10f,
                    Z = 10f,
                    StateSeq = 1
                }
            }));
            Assert.AreEqual(2u, world.Entities[200].HeroId);
            Assert.AreEqual(2u, world.Entities[200].ProfessionId);

            // 2. Subsequent op=2 MOVE carries 0/0 (0 extra bytes on wire) -> MUST preserve Archer identity
            Assert.IsTrue(world.ApplyDelta(new AoiDeltaDto
            {
                Op = AoiOp.Move,
                MapInstanceId = 10,
                ServerTimeMs = 1200,
                Entity = new EntitySnapshotDto
                {
                    EntityId = 200,
                    PlayerId = 200,
                    HeroId = 0,
                    ProfessionId = 0,
                    X = 13f,
                    Z = 14f,
                    StateSeq = 2
                }
            }));
            Assert.AreEqual(2u, world.Entities[200].HeroId);
            Assert.AreEqual(2u, world.Entities[200].ProfessionId);

            // 3. Live SelectHero triggers op=1 ENTER with new hero (0 = Male Warrior) -> updates identity
            Assert.IsTrue(world.ApplyDelta(new AoiDeltaDto
            {
                Op = AoiOp.Enter,
                MapInstanceId = 10,
                ServerTimeMs = 2000,
                Entity = new EntitySnapshotDto
                {
                    EntityId = 200,
                    PlayerId = 200,
                    Name = "RemoteArcher",
                    HeroId = 0,
                    ProfessionId = 1,
                    X = 13f,
                    Z = 14f,
                    StateSeq = 3
                }
            }));
            Assert.AreEqual(0u, world.Entities[200].HeroId);
            Assert.AreEqual(1u, world.Entities[200].ProfessionId);

            // 4. LEAVE removes remote player; stale MOVE after LEAVE must NOT resurrect
            Assert.IsTrue(world.ApplyDelta(new AoiDeltaDto
            {
                Op = AoiOp.Leave,
                MapInstanceId = 10,
                Entity = new EntitySnapshotDto { EntityId = 200, PlayerId = 200 }
            }));
            Assert.IsFalse(world.Entities.ContainsKey(200));

            Assert.IsFalse(world.ApplyDelta(new AoiDeltaDto
            {
                Op = AoiOp.Move,
                MapInstanceId = 10,
                ServerTimeMs = 2100,
                Entity = new EntitySnapshotDto { EntityId = 200, PlayerId = 200, X = 15f, Z = 15f, StateSeq = 4 }
            }));
            Assert.IsFalse(world.Entities.ContainsKey(200));
        }

        [Test]
        public void CombatClient_FormatBuffName_CoversEagleEye()
        {
            StringAssert.Contains("鹰眼", CombatClient.FormatBuffName(1004u));
            StringAssert.Contains("圣光", CombatClient.FormatBuffName(1003u));
        }
    }
}
