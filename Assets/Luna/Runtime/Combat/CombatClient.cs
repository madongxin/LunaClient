using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Luna.Aoi;
using Luna.Auth;
using Luna.Bootstrap;
using Luna.Network;
using Luna.Protocol;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// Handles authoritative combat RPCs (ReleaseSkillReq) and server pushes
    /// (CombatSkillCastPush / CombatDamagePush / CombatTelegraphPush / CombatBuffPush / CombatLootPush).
    /// </summary>
    public sealed class CombatClient
    {
        readonly GameSession _session;
        readonly AoiWorld _aoi;
        readonly Func<GameRequest, CancellationToken, Task<GameResponse>> _request;

        public CombatStateStore State { get; } = new CombatStateStore();

        public event Action<CombatSkillCastPush> SkillCastReceived;
        public event Action<CombatDamagePush> DamageReceived;
        public event Action<CombatTelegraphPush> TelegraphReceived;
        public event Action<CombatBuffPush> BuffReceived;
        public event Action<CombatLootPush> LootReceived;

        static readonly Dictionary<ulong, string> ItemNames = new Dictionary<ulong, string>
        {
            { 1001UL, "Gold Coin" },
            { 1002UL, "Diamond" },
            { 2001UL, "Health Potion" },
            { 2002UL, "Mana Potion" },
            { 3001UL, "Iron Sword" }
        };

        static readonly Dictionary<uint, string> BuffNames = new Dictionary<uint, string>
        {
            { 1100u, "翻滚取消" }, { 1102u, "二连 · 增伤 10%" }, { 1103u, "三连 · 增伤 20%" },
            { 1111u, "削韧 一阶" }, { 1112u, "削韧 二阶" }, { 1113u, "韧性将破" },
            { 1114u, "破防！易伤 35%" }, { 1122u, "二阶段 · 侧翼封锁" }, { 1123u, "三阶段 · 双翼封锁" },
            { 1001u, "冰霜减速" },
            { 1002u, "灼烧" },
            { 1003u, "圣光护盾" },
            { 1004u, "鹰眼(+20%暴击/攻强)" },
            { 1005u, "镜返" }, { 1006u, "剑影 · Q 或 3 夹击" },
            { 1201u, "盾击 · 缓速" }, { 1202u, "咒缚 · 缓速" }, { 1203u, "草缚" },
            { 1204u, "三灯鬼火" }, { 1205u, "代厄草人" }, { 1206u, "蚀骨 · 易伤" },
            { 1208u, "眩晕" }, { 1207u, "替身碎裂" }, { 1210u, "燃烧" }, { 1211u, "燃烧" }, { 1212u, "燃烧" },
            { 1220u, "鬼火耗尽" }, { 1221u, "余火 · 一" }, { 1222u, "余火 · 二" }
        };

        public CombatClient(GameSession session, AoiWorld aoi,
            Func<GameRequest, CancellationToken, Task<GameResponse>> request)
        {
            _session = session;
            _aoi = aoi;
            _request = request;
        }

        public static string FormatItemName(ulong itemId)
        {
            return ItemNames.TryGetValue(itemId, out var name) ? name : $"Item#{itemId}";
        }

        public static string FormatBuffName(uint buffId)
        {
            return BuffNames.TryGetValue(buffId, out var name) ? name : $"Buff#{buffId}";
        }

        long latestEmberCue;
        public void ResetForMapChange()
        {
            latestEmberCue=0;
            State.ClearScene();
        }

        public bool ApplyPush(GameResponse inner)
        {
            if (inner == null)
                return false;

            switch (inner.BodyCase)
            {
                case GameResponse.BodyOneofCase.CombatSkillCast:
                    HandleSkillCastPush(inner.CombatSkillCast);
                    return true;
                case GameResponse.BodyOneofCase.CombatDamage:
                    HandleDamagePush(inner.CombatDamage);
                    return true;
                case GameResponse.BodyOneofCase.CombatTelegraph:
                    HandleTelegraphPush(inner.CombatTelegraph);
                    return true;
                case GameResponse.BodyOneofCase.CombatBuff:
                    HandleBuffPush(inner.CombatBuff);
                    return true;
                case GameResponse.BodyOneofCase.CombatLoot:
                    HandleLootPush(inner.CombatLoot);
                    return true;
                default:
                    return false;
            }
        }

        // 保留原委托签名，独立客户端的预热路径也通过这个重载绑定。
        public Task<ReleaseSkillRsp> CastSkillAsync(uint skillId, ulong targetEntityId,
            Vector3 targetPos, float castYaw, CancellationToken ct)
            => CastSkillAsync(skillId,targetEntityId,targetPos,castYaw,ct,false);

        public async Task<ReleaseSkillRsp> CastSkillAsync(uint skillId, ulong targetEntityId,
            Vector3 targetPos, float castYaw, CancellationToken ct, bool brace)
        {
            if (_session == null || !_session.HasIdentity || _session.MapInstanceId == 0)
                return null;
            if (_session.IsDead)
            {
                State.SetCastError("Cannot cast while dead");
                return null;
            }

            if (State.RemainingCooldown(skillId) > 0.05f)
                return null;

            var mapAtCast = _session.MapInstanceId;
            var playerAtCast = _session.PlayerId;
            var req = new GameRequest
            {
                ReleaseSkill = new ReleaseSkillReq
                {
                    PlayerId = _session.PlayerId,
                    SkillId = skillId,
                    TargetEntityId = targetEntityId,
                    TargetX = targetPos.x,
                    TargetY = targetPos.z,
                    TargetZ = targetPos.z,
                    CastYaw = castYaw,
                    Brace = skillId == 113 && brace,
                    MapInstanceId = _session.MapInstanceId
                }
            };

            try
            {
                var rsp = await _request(req, ct);
                var body = rsp?.ReleaseSkill;
                if (body == null)
                    return null;

                if (_session.MapInstanceId != mapAtCast || _session.PlayerId != playerAtCast)
                    return null;
                if (body.Ok && skillId == 112 && body.Stepped)
                {
                    var client = LunaClient.Instance;
                    if(client && client.Combat==this && client.IsOnMap)
                        client.GetComponent<Luna.Player.LunaWorldBinder>()?.BeginStep(body);
                }
                if (body.RemainMp >= 0)
                    _session.Attributes.Mp = body.RemainMp;

                if (body.Ok)
                {
                    if (body.CooldownMs > 0)
                        State.SetCooldown(skillId, body.CooldownMs / 1000f);
                }
                else
                {
                    if (body.CooldownMs > 0)
                        State.SetCooldown(skillId, body.CooldownMs / 1000f);
                    var code = !string.IsNullOrEmpty(body.ErrorCode) ? body.ErrorCode : body.Message;
                    State.SetCastError(code);
                }

                return body;
            }
            catch (Exception ex)
            {
                LunaLog.Warn("CastSkillAsync failed skill=" + skillId + " " + ex.Message);
                return null;
            }
        }

        void HandleSkillCastPush(CombatSkillCastPush push)
        {
            if (push == null)
                return;
            SkillCastReceived?.Invoke(push);
        }

        void HandleDamagePush(CombatDamagePush push)
        {
            if (push == null)
                return;

            // Update authoritative HP in client state store / AOI
            if (push.TargetType == 0 && _session != null && push.TargetId == _session.PlayerId)
            {
                _session.Attributes.Hp = push.TargetHp;
                if (push.TargetMaxHp > 0)
                    _session.Attributes.MaxHp = push.TargetMaxHp;
                if (push.TargetKilled || push.TargetHp <= 0)
                {
                    _session.Attributes.LifeState = "DEAD";
                    State.AddFeed("You were defeated!");
                }
            }
            else if (_aoi != null && _aoi.Entities.TryGetValue(push.TargetId, out var ent))
            {
                ent.Hp = push.TargetHp;
                if (push.TargetMaxHp > 0)
                    ent.MaxHp = push.TargetMaxHp;
                if (push.TargetKilled || push.TargetHp <= 0)
                {
                    ent.LifeState = "DEAD";
                    if (State.SelectedTargetId == push.TargetId)
                        State.SelectedTargetId = 0;
                    State.AddFeed($"Defeated {ent.Name}!");
                }
            }

            if (push.TargetKilled && push.TargetType == 1)
                State.Telegraphs.RemoveAll(t => t.CasterId == push.TargetId);
            DamageReceived?.Invoke(push);
        }

        public event Action<CombatTelegraphPush> EmberSignal;
        public event Action<CombatTelegraphPush> RescueSignal;
        void HandleTelegraphPush(CombatTelegraphPush push)
        {
            if (push == null)
                return;
            if (push.SkillId>=2411 && push.SkillId<=2416)
            {
                if (_session.MapTemplateId!=2199 || push.ServerTimeMs<latestEmberCue) return;
                latestEmberCue=push.ServerTimeMs;
                // A warp MOVE can be coalesced. The trial cue also identifies
                // this stationary caster exactly, four metres ahead of cover.
                // Repair the shared pose used by targeting, radar and visuals.
                if (_aoi!=null && _aoi.MapInstanceId==_session.MapInstanceId &&
                    _aoi.Entities.TryGetValue(push.CasterId,out var nail) &&
                    nail.IsMonster && nail.TemplateId==1301 && nail.ServerTimeMs<=push.ServerTimeMs)
                {
                    nail.X=push.CenterX+4f;
                    nail.Z=push.CenterZ;
                    nail.Vx=nail.Vz=0f;
                    if (push.SkillId==2416) nail.Hp=nail.MaxHp;
                }
                EmberSignal?.Invoke(push);
                return;
            }
            if (push.SkillId>=2301 && push.SkillId<=2307)
            {
                RescueSignal?.Invoke(push);
                return; // Lane cues do not use the ordinary circular telegraph.
            }
            var durationSec = push.TriggerAtMs > push.ServerTimeMs
                ? Mathf.Clamp((push.TriggerAtMs - push.ServerTimeMs) / 1000f, 0.25f, 10f)
                : 1.5f;
            State.Telegraphs.Add(new ActiveTelegraphState
            {
                TelegraphId = push.TelegraphId,
                CasterId = push.CasterId,
                SkillId = push.SkillId,
                Center = new Vector3(push.CenterX, 0f, push.CenterZ),
                Radius = push.Radius > 0f ? push.Radius : 4.5f,
                StartAt = Time.unscaledTime,
                TriggerAt = Time.unscaledTime + durationSec
            });
            TelegraphReceived?.Invoke(push);
        }

        void HandleBuffPush(CombatBuffPush push)
        {
            if (push == null)
                return;
            var remainSec = push.ExpireAtMs > push.ServerTimeMs
                ? (push.ExpireAtMs - push.ServerTimeMs) / 1000f
                : 3.0f;
            if ((push.BuffId == 1114 || push.BuffId == 1208) && push.Active && push.TargetType == 1)
                State.Telegraphs.RemoveAll(t => t.CasterId == push.TargetId);
            if (push.BuffId>=1220 && push.BuffId<=1222 &&
                State.EntityBuffs.TryGetValue(push.TargetId,out var buffs))
            {
                foreach (var buff in buffs)
                    if(buff.BuffId==1204) buff.Charges=(int)push.BuffId-1220;
            }
            // 即时战斗通知不进入持续增益列表。
            if ((push.BuffId < 1100 || push.BuffId > 1123 || push.BuffId == 1114) && push.BuffId < 1220)
                State.ApplyBuff(push.TargetId, push.BuffId, push.Active, remainSec, push.CasterPlayer);
            BuffReceived?.Invoke(push);
        }

        void HandleLootPush(CombatLootPush push)
        {
            if (push == null || push.Items == null || push.Items.Count == 0)
                return;
            var parts = new List<string>(push.Items.Count);
            for (var i = 0; i < push.Items.Count; i++)
            {
                var item = push.Items[i];
                parts.Add($"+{item.Count} {FormatItemName(item.ItemId)}");
            }
            var summary = "Loot: " + string.Join(", ", parts);
            State.AddFeed(summary);
            LootReceived?.Invoke(push);
        }
    }
}
