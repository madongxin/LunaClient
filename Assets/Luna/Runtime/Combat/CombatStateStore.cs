using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    public sealed class ClientBuffState
    {
        public uint BuffId;
        public ulong Owner;
        public int Charges;
        public float ExpireUnscaledTime;
        public float Duration = 1;
    }

    public sealed class FloatingCombatText
    {
        public Vector3 WorldPosition;
        public string Text;
        public Color Color;
        public bool Large;
        public float CreatedAt;
        public float Duration;
    }

    public sealed class ActiveTelegraphState
    {
        public ulong TelegraphId;
        public ulong CasterId;
        public uint SkillId;
        public Vector3 Center;
        public float Radius;
        public float StartAt;
        public float TriggerAt;
    }

    /// <summary>
    /// Client-side read-only cache of authoritative combat state:
    /// selected target, skill cooldowns, active buffs, floating combat numbers, telegraphs, and feed.
    /// </summary>
    public sealed class CombatStateStore
    {
        public ulong SelectedTargetId;
        public readonly Dictionary<uint, float> CooldownUntil = new Dictionary<uint, float>();
        public readonly Dictionary<ulong, List<ClientBuffState>> EntityBuffs =
            new Dictionary<ulong, List<ClientBuffState>>();
        public readonly List<FloatingCombatText> FloatingTexts = new List<FloatingCombatText>();
        public readonly List<ActiveTelegraphState> Telegraphs = new List<ActiveTelegraphState>();
        public readonly List<string> RecentFeed = new List<string>();
        public string LastCastError = "";
        public float LastCastErrorUntil;

        const int MaxFeedLines = 6;

        public void Clear()
        {
            CooldownUntil.Clear();
            ClearScene();
        }

        // 目标、预警、浮字属于地图。服务端签发的冷却属于角色，不能随场景释放。
        public void ClearScene()
        {
            SelectedTargetId = 0;
            EntityBuffs.Clear();
            FloatingTexts.Clear();
            Telegraphs.Clear();
            RecentFeed.Clear();
            LastCastError = "";
            LastCastErrorUntil = 0f;
        }

        public void SetCooldown(uint skillId, float cooldownSec)
        {
            if (cooldownSec <= 0f)
                return;
            CooldownUntil[skillId] = Time.unscaledTime + cooldownSec;
        }

        public float RemainingCooldown(uint skillId)
        {
            if (!CooldownUntil.TryGetValue(skillId, out var until))
                return 0f;
            var rem = until - Time.unscaledTime;
            return rem > 0f ? rem : 0f;
        }

        public void SetCastError(string message)
        {
            LastCastError = message ?? "";
            LastCastErrorUntil = Time.unscaledTime + 2.0f;
        }

        public void AddFeed(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;
            RecentFeed.Add(line);
            while (RecentFeed.Count > MaxFeedLines)
                RecentFeed.RemoveAt(0);
        }

        public void AddFloatingText(Vector3 worldPos, string text, Color color, bool large = false,
            float duration = 1.15f)
        {
            FloatingTexts.Add(new FloatingCombatText
            {
                WorldPosition = worldPos,
                Text = text,
                Color = color,
                Large = large,
                CreatedAt = Time.unscaledTime,
                Duration = duration
            });
            if (FloatingTexts.Count > 64)
                FloatingTexts.RemoveAt(0);
        }

        public void ApplyBuff(ulong targetId, uint buffId, bool active, float remainSec, ulong owner = 0)
        {
            if (targetId == 0 || buffId == 0)
                return;
            if (!EntityBuffs.TryGetValue(targetId, out var list))
            {
                if (!active)
                    return;
                list = new List<ClientBuffState>();
                EntityBuffs[targetId] = list;
            }

            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].BuffId == buffId && (buffId < 1201 || buffId == 1208 || list[i].Owner == owner))
                    list.RemoveAt(i);
            }

            if (active && remainSec > 0.05f)
            {
                list.Add(new ClientBuffState
                {
                    BuffId = buffId,
                    Owner = owner,
                    Charges = buffId==1204 ? 3 : 0,
                    Duration = remainSec,
                    ExpireUnscaledTime = Time.unscaledTime + remainSec
                });
            }
        }

        public void PruneExpired()
        {
            var now = Time.unscaledTime;
            for (var i = FloatingTexts.Count - 1; i >= 0; i--)
            {
                if (now - FloatingTexts[i].CreatedAt >= FloatingTexts[i].Duration)
                    FloatingTexts.RemoveAt(i);
            }

            for (var i = Telegraphs.Count - 1; i >= 0; i--)
            {
                if (now >= Telegraphs[i].TriggerAt + 0.35f)
                    Telegraphs.RemoveAt(i);
            }

            foreach (var kv in EntityBuffs)
            {
                var list = kv.Value;
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (now >= list[i].ExpireUnscaledTime)
                        list.RemoveAt(i);
                }
            }
        }
    }
}
