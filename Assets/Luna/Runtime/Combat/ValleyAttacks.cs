using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    // 仅负责表现。范围、落点、预警时间全部取自服务端，客户端不再次判定伤害。
    internal static class ValleyAttacks
    {
        public static string Name(uint id) => id switch
        {
            2001 => "焚地震击",
            2201 => "落地震波",
            2202 => "黏液喷溅",
            2203 => "弹跳连震",
            2204 => "胶质爆裂",
            2211 => "魂火烙印",
            2212 => "寒骨排斥",
            2213 => "双生灵柩",
            2214 => "亡魂追索",
            2231 => "盾锋截击",
            2232 => "横剑扫荡",
            2233 => "破阵重斩",
            2234 => "双翼夹击",
            2221 => "陨铁盾震",
            2222 => "裂地剑痕",
            2223 => "双刃封路",
            2224 => "追猎审判",
            2225 => "王冠焚城",
            2311 => "熔岩重拳",
            2312 => "熔岩冲锋",
            2313 => "环形震波",
            2314 => "日轮坠石",
            2315 => "熔核裂阵",
            2316 => "日轮陨爆",
            _ => null
        };

        public static bool Known(uint id) => Name(id) != null;

        public static void Impact(uint id, Vector3 point, List<ActiveTelegraphState> warnings, ulong caster)
        {
            float radius = 1f;
            foreach (var signal in warnings)
            {
                if (signal.CasterId != caster || signal.SkillId != id) continue;
                var delta = signal.Center - point;
                if (delta.x*delta.x + delta.z*delta.z > .04f) continue;
                radius = signal.Radius;
                break;
            }
            // 复用冲击环与命中粒子，只在结算时短暂亮起，保留后续预警的可读性。
            var color = (id / 10) switch
            {
                220 => new Color(1f,.30f,.12f),
                221 => new Color(.68f,.33f,1f),
                223 => new Color(.38f,.85f,1f),
                _ => new Color(1f,.64f,.14f)
            };
            var ground = point + Vector3.up*.13f;
            CombatVfxFactory.SpawnShockwaveRing(ground,.14f,radius,.25f,color);
            CombatVfxFactory.SpawnHitImpact(ground+Vector3.up*.34f,color,false,null);
            if (id / 10 == 222)
                CombatVfxFactory.SpawnShockwaveRing(ground+Vector3.up*.33f,.4f,radius*.8f,.35f,color);
        }
    }
}
