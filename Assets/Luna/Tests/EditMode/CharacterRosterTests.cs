using Google.Protobuf;
using Luna.Bootstrap;
using Luna.Protocol;
using NUnit.Framework;

namespace Luna.Tests.EditMode
{
    public sealed class CharacterRosterTests
    {
        [Test]
        public void OnlyOwnedDistinctSlotsWithKnownHeroesAreAccepted()
        {
            var list = new CharacterRoster { AccountId = 99, Ok = true, MaxSlots = 5 };
            Assert.IsTrue(LunaClient.ValidRoster(list,99));
            Assert.IsFalse(LunaClient.ValidRoster(list,98));
            for (uint i = 1; i <= 5; ++i)
                list.Characters.Add(new CharacterBrief { PlayerId = i, SlotNo = i, Name = "测试" + i,
                    HeroId = i % 3, ProfessionId = i % 3 == 2 ? 2u : 1u });
            Assert.IsTrue(LunaClient.ValidRoster(list,99));
            var last = list.Characters[4];
            last.SlotNo = 1;
            Assert.IsFalse(LunaClient.ValidRoster(list,99));
            last.SlotNo = 5;
            last.PlayerId = 1;
            Assert.IsFalse(LunaClient.ValidRoster(list,99));
            last.PlayerId = 5;
            last.HeroId = 3;
            Assert.IsTrue(LunaClient.ValidRoster(list,99));
            last.HeroId = 5;
            Assert.IsFalse(LunaClient.ValidRoster(list,99));
            last.ProfessionId = 3;
            Assert.IsTrue(LunaClient.ValidRoster(list,99));
            last.HeroId = 6;
            Assert.IsFalse(LunaClient.ValidRoster(list,99));
        }

        [Test]
        public void CharacterLoginKeepsPasswordFieldEmpty()
        {
            var req = new GameRequest { Login = new LoginReq { PlayerId = 21, AccountTicket = "sample" } };
            var parsed = GameRequest.Parser.ParseFrom(req.ToByteArray());
            Assert.AreEqual(21ul,parsed.Login.PlayerId);
            Assert.AreEqual("sample",parsed.Login.AccountTicket);
            Assert.IsEmpty(parsed.Login.Credential);
            Assert.IsEmpty(parsed.SessionToken);
        }
    }
}
