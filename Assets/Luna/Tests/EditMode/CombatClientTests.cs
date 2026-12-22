using System.Threading;
using System.Threading.Tasks;
using Luna.Aoi;
using Luna.Auth;
using Luna.Combat;
using Luna.Protocol;
using NUnit.Framework;
using UnityEngine;

namespace Luna.Tests.EditMode
{
    public sealed class CombatClientTests
    {
        [Test]
        public void AoiMapper_PreservesMonsterMetadata()
        {
            var world = new AoiWorld { LocalPlayerId = 100 };
            var snap = new EntitySnapshot
            {
                PlayerId = 1000000001UL,
                PlayerName = "Forest Slime",
                Position = new Vec3 { X = 10f, Y = 0f, Z = 20f },
                Yaw = 90f,
                Hp = 100,
                MaxHp = 100,
                StateSeq = 1,
                EntityType = 1,
                TemplateId = 1001,
                LifeState = "ALIVE"
            };

            ProtocolMapper.ApplySnapshot(world, new[] { snap }, 555UL, replace: true);
            Assert.IsTrue(world.Entities.TryGetValue(1000000001UL, out var ent));
            Assert.IsTrue(ent.IsMonster);
            Assert.AreEqual(1001u, ent.TemplateId);
            Assert.AreEqual("Forest Slime", ent.Name);
            Assert.AreEqual(100f, ent.Hp);
            Assert.AreEqual("ALIVE", ent.LifeState);

            // Stationary monsters must never be pruned by PruneSilent
            Assert.AreEqual(0, world.PruneSilent(AoiWorld.LocalNowMs + 999999, 1000));
            Assert.IsTrue(world.Entities.ContainsKey(1000000001UL));
        }

        [Test]
        public void Stun_CancelsOnlyTheAffectedCasterAndKeepsItsActualDuration()
        {
            var c=new CombatClient(new GameSession(),new AoiWorld(),(req,ct)=>Task.FromResult(new GameResponse()));
            foreach(ulong caster in new[]{1000000001UL,1000000002UL})
                c.ApplyPush(new GameResponse { Ok=true, CombatTelegraph=new CombatTelegraphPush {
                    CasterId=caster, TelegraphId=caster, SkillId=2225, TriggerAtMs=2500, ServerTimeMs=1000 } });
            var b=new CombatBuffPush { BuffId=1208, TargetId=1000000001UL, TargetType=1, Active=true,
                ServerTimeMs=1000, ExpireAtMs=1450, CasterPlayer=7 };
            c.ApplyPush(new GameResponse { Ok=true, CombatBuff=b });
            Assert.AreEqual(1,c.State.Telegraphs.Count);
            Assert.AreEqual(1000000002UL,c.State.Telegraphs[0].CasterId);
            Assert.AreEqual(.45f,c.State.EntityBuffs[b.TargetId][0].Duration,.001f);
            b.Active=false;
            c.ApplyPush(new GameResponse { Ok=true, CombatBuff=b });
            Assert.IsEmpty(c.State.EntityBuffs[b.TargetId]);
        }

        [Test]
        public void CombatClient_AppliesDamageBuffTelegraphAndLootPushes()
        {
            var session = new GameSession();
            session.ApplyLogin(42UL, "sid-1", "tok-1", 1UL, "Hero");
            session.ApplyMap(1002UL, 777UL, 1UL, 1UL);
            session.Attributes.Hp = 100f;
            session.Attributes.MaxHp = 100f;
            session.Attributes.Mp = 100f;
            session.Attributes.MaxMp = 100f;

            var aoi = new AoiWorld { LocalPlayerId = 42UL };
            ProtocolMapper.ApplySnapshot(aoi, new[]
            {
                new EntitySnapshot
                {
                    PlayerId = 1000000001UL,
                    PlayerName = "Forest Slime",
                    Hp = 100,
                    MaxHp = 100,
                    EntityType = 1,
                    TemplateId = 1001,
                    LifeState = "ALIVE"
                }
            }, 777UL, replace: true);

            var combat = new CombatClient(session, aoi,
                (req, ct) => Task.FromResult(new GameResponse
                {
                    Ok = true,
                    ReleaseSkill = new ReleaseSkillRsp
                    {
                        Ok = true,
                        ErrorCode = "OK",
                        CooldownMs = 800,
                        RemainMp = 85
                    }
                }));

            combat.State.SelectedTargetId = 1000000001UL;

            // Cast skill updates MP and cooldown
            var rsp = combat.CastSkillAsync(101u, 1000000001UL, Vector3.forward * 2f, 0f,
                CancellationToken.None).GetAwaiter().GetResult();
            Assert.IsNotNull(rsp);
            Assert.IsTrue(rsp.Ok);
            Assert.AreEqual(85f, session.Attributes.Mp);
            Assert.Greater(combat.State.RemainingCooldown(101u), 0f);

            // Buff push adds FrostSlow to monster
            Assert.IsTrue(combat.ApplyPush(new GameResponse
            {
                Ok = true,
                CombatBuff = new CombatBuffPush
                {
                    TargetId = 1000000001UL,
                    TargetType = 1,
                    BuffId = 1001u,
                    Active = true,
                    ExpireAtMs = 5000,
                    ServerTimeMs = 2000
                }
            }));
            Assert.IsTrue(combat.State.EntityBuffs.ContainsKey(1000000001UL));
            Assert.AreEqual(1, combat.State.EntityBuffs[1000000001UL].Count);

            // Telegraph push registers warning circle
            Assert.IsTrue(combat.ApplyPush(new GameResponse
            {
                Ok = true,
                CombatTelegraph = new CombatTelegraphPush
                {
                    TelegraphId = 99UL,
                    CasterId = 1000000002UL,
                    SkillId = 2001u,
                    CenterX = 5f,
                    CenterZ = 6f,
                    Radius = 4.5f,
                    TriggerAtMs = 3500,
                    ServerTimeMs = 2000
                }
            }));
            Assert.AreEqual(1, combat.State.Telegraphs.Count);
            combat.State.Telegraphs.Add(new ActiveTelegraphState { TelegraphId=100, CasterId=1000000002UL });
            combat.State.Telegraphs.Add(new ActiveTelegraphState { TelegraphId=101, CasterId=1000000003UL });
            Assert.IsTrue(combat.ApplyPush(new GameResponse
            {
                Ok = true,
                CombatBuff = new CombatBuffPush
                {
                    TargetId = 1000000002UL, TargetType = 1, BuffId = 1114, Active = true,
                    ExpireAtMs = 4600, ServerTimeMs = 2200
                }
            }));
            Assert.AreEqual(1, combat.State.Telegraphs.Count);
            Assert.AreEqual(101UL, combat.State.Telegraphs[0].TelegraphId);

            // Fatal damage push updates monster HP -> 0, LifeState -> DEAD, clears target selection
            Assert.IsTrue(combat.ApplyPush(new GameResponse
            {
                Ok = true,
                CombatDamage = new CombatDamagePush
                {
                    AttackerId = 42UL,
                    AttackerType = 0,
                    TargetId = 1000000001UL,
                    TargetType = 1,
                    SkillId = 101u,
                    Damage = 100,
                    IsCrit = true,
                    TargetHp = 0,
                    TargetMaxHp = 100,
                    TargetKilled = true,
                    ServerTimeMs = 2500
                }
            }));
            Assert.AreEqual(0f, aoi.Entities[1000000001UL].Hp);
            Assert.AreEqual("DEAD", aoi.Entities[1000000001UL].LifeState);
            Assert.AreEqual(0UL, combat.State.SelectedTargetId);

            // Loot push appends feed summary
            Assert.IsTrue(combat.ApplyPush(new GameResponse
            {
                Ok = true,
                CombatLoot = new CombatLootPush
                {
                    MonsterId = 1000000001UL,
                    TemplateId = 1001u,
                    PlayerId = 42UL,
                    AssetVersion = 2,
                    Items = { new CombatLootItem { ItemId = 1001UL, Count = 10 } }
                }
            }));
            Assert.IsTrue(combat.State.RecentFeed.Exists(s => s.Contains("+10 Gold Coin")));
        }

        [Test]
        public void CombatVisualCatalog_AssetLoadsValidEntriesAndStripsOfflineScripts()
        {
            CombatVisualCatalog.ClearCache();
            var catalog = CombatVisualCatalog.LoadOrDefault();
            Assert.IsNotNull(catalog);

            var warnings = new System.Collections.Generic.List<string>();
            Assert.IsTrue(catalog.Validate(warnings), string.Join("; ", warnings));
            Assert.IsNotNull(catalog.FindMonster(1001u));
            Assert.IsNotNull(catalog.FindMonster(1002u));
            Assert.IsNotNull(catalog.FindMonster(2001u));
            Assert.IsNotNull(catalog.FindSkill(101u));
            Assert.IsNotNull(catalog.FindSkill(102u));
            Assert.IsNotNull(catalog.FindSkill(103u));
            Assert.IsNotNull(catalog.FindSkill(2001u));

            var state = new RemoteEntityState
            {
                EntityId = 1000000099UL,
                PlayerId = 1000000099UL,
                Name = "Forest Slime",
                EntityType = 1,
                TemplateId = 1001,
                Hp = 100,
                MaxHp = 100,
                LifeState = "ALIVE"
            };
            var view = MonsterEntityView.Spawn(state, catalog, Vector3.zero);
            try
            {
                Assert.IsNotNull(view);
                Assert.AreEqual(1001u, view.TemplateId);
                Assert.Greater(view.HpBarWorldPosition.y, 0.5f);
                // Verify offline Unity.FPS gameplay behaviours were stripped cleanly
                var behaviours = view.GetComponentsInChildren<MonoBehaviour>(true);
                for (var i = 0; i < behaviours.Length; i++)
                {
                    if (behaviours[i] == null)
                        continue;
                    var ns = behaviours[i].GetType().Namespace ?? "";
                    Assert.IsFalse(ns.StartsWith("Unity.FPS"), "Offline FPS script leaked: " + behaviours[i].GetType().FullName);
                }

                view.TriggerCast();
                view.TriggerHitFlash();
                view.TriggerDeath();
                Assert.IsTrue(view.IsDead);
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
            }
        }
    }
}
