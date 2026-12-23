using System;
using UnityEngine;

namespace Luna.Campaign
{
    [Serializable] public sealed class Anchor
    {
        public string id, label, area;
        public float x, y, z, yaw, radius;
        public Vector3 Position => new Vector3(x, y, z);
        public void Move(Vector3 p)
        {
            x = (float)Math.Round(p.x, 3);
            y = (float)Math.Round(p.y, 3);
            z = (float)Math.Round(p.z, 3);
        }
    }

    [Serializable] public sealed class Quest
    {
        public string id, title, previous, next, status, anchor, route, alt_route, icon;
        public int map_id;
    }

    [Serializable] public sealed class QuestStep
    {
        public string id, quest, text, anchor, action, target;
        public int order, count;
    }

    [Serializable] public sealed class Npc { public string id, name, anchor, portrait; }
    [Serializable] public sealed class Dialogue { public string id, npc, step, text; }
    [Serializable] public sealed class Interaction { public string id, anchor, prompt, sound, marker; }
    [Serializable] public sealed class Level { public int level, total_xp; }
    [Serializable] public sealed class Unlock { public int profession, level, skill_id; }
    [Serializable] public sealed class Cue { public string id, kind, key; }

    [Serializable] public sealed class Growth
    {
        public int profession, attack, spell_power, defense, magic_resistance, weapon_base;
        public bool Magic => profession==3;
        public string Weapon => Magic?"训练法杖":profession==2?"训练长弓":"训练长剑";
        public string Stat => Magic?"法强":"攻击";
        public int WeaponBonus(uint rank) => (weapon_base*4*(int)rank+50)/100;
    }

    // Presentation only. Quest state, validation and awards are owned by GameLogic.
    [Serializable]
    public sealed class CampaignData
    {
        public int schema, map_id;
        public string content_version, grid_sha256;
        public Anchor[] anchors;
        public Quest[] quests;
        public QuestStep[] quest_steps;
        public Npc[] npcs;
        public Interaction[] interactions;
        public Dialogue[] dialogues;
        public Level[] levels;
        public Unlock[] skill_unlocks;
        public Growth[] growth;
        public Growth Job(uint profession) => Array.Find(growth,row=>row.profession==profession);

        public int RequiredLevel(uint profession, uint skill)
        {
            if (skill == 901) return 1;
            foreach (var row in skill_unlocks)
                if (row.profession == profession && row.skill_id == skill) return row.level;
            return int.MaxValue;
        }

        public string Experience(uint level, ulong xp)
        {
            int n = (int)level-1;
            if (n<0 || n>=levels.Length) return "";
            if (n+1==levels.Length) return "本章满级";
            return ((long)xp-levels[n].total_xp)+" / "+(levels[n+1].total_xp-levels[n].total_xp);
        }
        public Cue[] resources;

        public static CampaignData Load()
        {
            var asset = Resources.Load<TextAsset>("Campaign/campaign");
            if (!asset) throw new InvalidOperationException("缺少 Campaign/campaign.json");
            var data = JsonUtility.FromJson<CampaignData>(asset.text);
            if (data == null || data.schema != 1 || data.map_id != 1002 ||
                data.grid_sha256 != Luna.Map.HelloMapCatalog.LineHash ||
                string.IsNullOrEmpty(data.content_version) || data.quests == null || data.anchors == null)
                throw new InvalidOperationException("战役配置与场景版本不符");
            return data;
        }
    }
}
