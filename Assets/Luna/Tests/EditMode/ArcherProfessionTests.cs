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
        public void HeroCatalog_DefinitionsAndNormalization()
        {
            Assert.AreEqual(3, HeroCatalog.Count);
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
            Assert.IsTrue(archer.UsesArcherPresentation);
            Assert.AreEqual("LunaArcher/Archer", archer.ModelResourcePath);
        }

        [Test]
        public void HeroCatalog_SkillSlots_AreProfessionIsolated()
        {
            var warriorSlots = HeroCatalog.GetSkillSlots(ProfessionKind.Warrior);
            var archerSlots = HeroCatalog.GetSkillSlots(ProfessionKind.Archer);

            Assert.AreEqual(8, warriorSlots.Length);
            Assert.AreEqual(8, archerSlots.Length);

            for (var i = 0; i < warriorSlots.Length; i++)
            {
                Assert.IsFalse(HeroCatalog.IsArcherSkill(warriorSlots[i].SkillId),
                    $"Warrior slot {i} leaked archer skill {warriorSlots[i].SkillId}");
            }

            uint[] expectedArcherIds = { 301u, 301u, 302u, 303u, 304u, 305u, 306u, 307u };
            for (var i = 0; i < archerSlots.Length; i++)
            {
                Assert.AreEqual(expectedArcherIds[i], archerSlots[i].SkillId);
                Assert.IsTrue(HeroCatalog.IsArcherSkill(archerSlots[i].SkillId));
                Assert.IsFalse(string.IsNullOrEmpty(archerSlots[i].IconResourcePath),
                    $"Archer slot {i} missing BossRoom UI icon path");
            }

            Assert.IsTrue(archerSlots[4].IsGroundTargeted, "304 Volley must be ground-targeted");
            Assert.IsTrue(archerSlots[7].IsSelfBuff, "307 EagleEye must be self-buff");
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
