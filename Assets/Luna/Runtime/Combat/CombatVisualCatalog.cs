using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luna.Combat
{
    [Serializable]
    public sealed class MonsterVisualEntry
    {
        public uint TemplateId;
        public string DisplayName = "";
        public GameObject Prefab;
        public float Scale = 1.0f;
        public float HpBarHeight = 2.2f;
        public Color TintColor = new Color(0.25f, 0.78f, 0.35f, 1f);
        public string HpBarAnchorName = "HpBarAnchor";
        public string HitAnchorName = "HitAnchor";
        public string SpeedParam = "Speed";
        public string AttackTrigger = "Attack";
        public string CastTrigger = "Cast";
        public string HitTrigger = "Hit";
        public string DeadBool = "Dead";
        public GameObject HitVfxPrefab;
        public GameObject DeathVfxPrefab;
        public AudioClip AttackSfx;
        public AudioClip HitSfx;
        public AudioClip DeathSfx;
    }

    [Serializable]
    public sealed class SkillVisualEntry
    {
        public uint SkillId;
        public string DisplayName = "";
        public string HotkeyLabel = "1";
        public float CooldownSec = 0.8f;
        public int MpCost;
        public float Range = 3.5f;
        public float Radius = 3.5f;
        public float ProjectileSpeed = 24.0f;
        public GameObject CastVfxPrefab;
        public GameObject HitVfxPrefab;
        public GameObject ImpactVfxPrefab;
        public GameObject ProjectilePrefab;
        public GameObject QuickCastVfxPrefab;
        public GameObject QuickHitVfxPrefab;
        public AudioClip CastSfx;
        public AudioClip HitSfx;
        public string PlayerAnimTrigger = "Attack1";
        public Color AccentColor = new Color(1f, 0.78f, 0.25f, 1f);
    }

    /// <summary>
    /// Decoupled visual & audio catalog mapping server monster template_id and skill_id
    /// to Prefabs, VFX, Animator parameters, and SFX.
    /// Place an asset at Assets/Resources/CombatVisualCatalog.asset (auto-generated via
    /// Tools/Luna/Combat/Create or Refresh Combat Visual Catalog) for zero-code art replacement.
    /// </summary>
    [CreateAssetMenu(fileName = "CombatVisualCatalog", menuName = "Luna/Combat Visual Catalog")]
    public sealed class CombatVisualCatalog : ScriptableObject
    {
        public List<MonsterVisualEntry> Monsters = new List<MonsterVisualEntry>();
        public List<SkillVisualEntry> Skills = new List<SkillVisualEntry>();
        public AudioClip LootSfx;
        public AudioClip PlayerHurtSfx;
        public AudioClip BossWarningSfx;

        static CombatVisualCatalog _cached;

        public static void ClearCache()
        {
            _cached = null;
        }

        public static CombatVisualCatalog LoadOrDefault()
        {
            if (_cached != null)
                return _cached;
            _cached = Resources.Load<CombatVisualCatalog>("CombatVisualCatalog");
            if (_cached != null)
                return _cached;

            _cached = CreateInstance<CombatVisualCatalog>();
            _cached.hideFlags = HideFlags.HideAndDontSave;
            _cached.PopulateDefaults();
            return _cached;
        }

        public void PopulateDefaults()
        {
            Monsters.Clear();
            Monsters.Add(new MonsterVisualEntry
            {
                TemplateId = 1001,
                DisplayName = "Forest Slime",
                Scale = 2.2f,
                HpBarHeight = 3.4f,
                TintColor = new Color(0.22f, 0.85f, 0.35f, 1f)
            });
            Monsters.Add(new MonsterVisualEntry
            {
                TemplateId = 1002,
                DisplayName = "Shadow Mage",
                Scale = 2.1f,
                HpBarHeight = 3.8f,
                TintColor = new Color(0.62f, 0.28f, 0.95f, 1f)
            });
            Monsters.Add(new MonsterVisualEntry
            {
                TemplateId = 1101,
                DisplayName = "Elite Slime [精英]",
                Scale = 3.2f,
                HpBarHeight = 4.6f,
                TintColor = new Color(1.0f, 0.80f, 0.14f, 1f)
            });
            Monsters.Add(new MonsterVisualEntry
            {
                TemplateId = 1102,
                DisplayName = "Elite Shadow Mage [精英]",
                Scale = 2.85f,
                HpBarHeight = 6.2f,
                TintColor = new Color(1.0f, 0.62f, 0.16f, 1f)
            });
            Monsters.Add(new MonsterVisualEntry
            {
                TemplateId = 2001,
                DisplayName = "Ruin Guardian [BOSS]",
                Scale = 3.6f,
                HpBarHeight = 6.2f,
                TintColor = new Color(0.95f, 0.22f, 0.14f, 1f)
            });

            Skills.Clear();
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 101,
                DisplayName = "Sword Wave",
                HotkeyLabel = "1",
                CooldownSec = 0.8f,
                MpCost = 0,
                Range = 12.0f,
                Radius = 12.0f,
                ProjectileSpeed = 28.0f,
                PlayerAnimTrigger = "Attack1",
                AccentColor = new Color(1f, 0.78f, 0.22f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 102,
                DisplayName = "Frost Nova Lance",
                HotkeyLabel = "2",
                CooldownSec = 2.5f,
                MpCost = 15,
                Range = 28.0f,
                Radius = 6.0f,
                ProjectileSpeed = 30.0f,
                PlayerAnimTrigger = "Attack2",
                AccentColor = new Color(0.25f, 0.85f, 1.0f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 103,
                DisplayName = "Whirlwind",
                HotkeyLabel = "3",
                CooldownSec = 4.5f,
                MpCost = 20,
                Range = 6.5f,
                Radius = 6.5f,
                PlayerAnimTrigger = "Attack3",
                AccentColor = new Color(0.32f, 0.78f, 1f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 104,
                DisplayName = "Starfall Meteor",
                HotkeyLabel = "4",
                CooldownSec = 3.0f,
                MpCost = 15,
                Range = 32.0f,
                Radius = 6.5f,
                ProjectileSpeed = 36.0f,
                PlayerAnimTrigger = "Attack2",
                AccentColor = new Color(1.0f, 0.38f, 0.12f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 105,
                DisplayName = "Thunder Nova",
                HotkeyLabel = "5",
                CooldownSec = 4.0f,
                MpCost = 18,
                Range = 8.5f,
                Radius = 8.5f,
                PlayerAnimTrigger = "Attack3",
                AccentColor = new Color(0.24f, 0.72f, 1.0f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 106,
                DisplayName = "Soul Eruption",
                HotkeyLabel = "6",
                CooldownSec = 5.0f,
                MpCost = 20,
                Range = 28.0f,
                Radius = 6.5f,
                PlayerAnimTrigger = "Attack2",
                AccentColor = new Color(0.72f, 0.22f, 0.95f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 107,
                DisplayName = "Radiant Judgment",
                HotkeyLabel = "7",
                CooldownSec = 6.0f,
                MpCost = 22,
                Range = 30.0f,
                Radius = 7.5f,
                PlayerAnimTrigger = "Attack2",
                AccentColor = new Color(1.0f, 0.86f, 0.22f, 1f)
            });
            // 弓箭手专属技能 301~307
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 301, DisplayName = "普通射击", HotkeyLabel = "1",
                CooldownSec = 0.65f, MpCost = 0, Range = 22.0f, Radius = 1.2f, ProjectileSpeed = 42.0f,
                PlayerAnimTrigger = "attack1", AccentColor = new Color(0.28f, 0.88f, 0.56f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 302, DisplayName = "穿透箭", HotkeyLabel = "2",
                CooldownSec = 3.0f, MpCost = 14, Range = 26.0f, Radius = 1.8f, ProjectileSpeed = 46.0f,
                PlayerAnimTrigger = "powershot end", AccentColor = new Color(0.25f, 0.86f, 1.0f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 303, DisplayName = "多重箭", HotkeyLabel = "3",
                CooldownSec = 4.0f, MpCost = 18, Range = 20.0f, Radius = 20.0f, ProjectileSpeed = 40.0f,
                PlayerAnimTrigger = "attack2", AccentColor = new Color(0.45f, 0.92f, 0.38f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 304, DisplayName = "箭雨", HotkeyLabel = "4",
                CooldownSec = 5.0f, MpCost = 22, Range = 24.0f, Radius = 6.0f, ProjectileSpeed = 36.0f,
                PlayerAnimTrigger = "volley", AccentColor = new Color(1.0f, 0.66f, 0.20f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 305, DisplayName = "冰霜箭", HotkeyLabel = "5",
                CooldownSec = 3.5f, MpCost = 15, Range = 24.0f, Radius = 1.4f, ProjectileSpeed = 40.0f,
                PlayerAnimTrigger = "slowing shot", AccentColor = new Color(0.32f, 0.78f, 1.0f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 306, DisplayName = "蓄力重箭", HotkeyLabel = "6",
                CooldownSec = 5.5f, MpCost = 20, Range = 28.0f, Radius = 1.6f, ProjectileSpeed = 52.0f,
                PlayerAnimTrigger = "powershot start", AccentColor = new Color(1.0f, 0.42f, 0.18f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 307, DisplayName = "鹰眼", HotkeyLabel = "7",
                CooldownSec = 12.0f, MpCost = 18, Range = 0.0f, Radius = 0.0f, ProjectileSpeed = 0.0f,
                PlayerAnimTrigger = "buff", AccentColor = new Color(1.0f, 0.88f, 0.24f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 2001,
                DisplayName = "FlameShock",
                HotkeyLabel = "",
                CooldownSec = 10.0f,
                MpCost = 0,
                Range = 12.0f,
                Radius = 4.5f,
                AccentColor = new Color(1f, 0.2f, 0.15f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 2101,
                DisplayName = "MonsterMelee",
                HotkeyLabel = "",
                CooldownSec = 1.6f,
                MpCost = 0,
                Range = 3.2f,
                Radius = 1.2f,
                AccentColor = new Color(1f, 0.35f, 0.25f, 1f)
            });
            Skills.Add(new SkillVisualEntry
            {
                SkillId = 2102,
                DisplayName = "MonsterBolt",
                HotkeyLabel = "",
                CooldownSec = 2.2f,
                MpCost = 0,
                Range = 11.0f,
                Radius = 0.8f,
                ProjectileSpeed = 20.0f,
                AccentColor = new Color(0.75f, 0.3f, 1f, 1f)
            });
        }

        [NonSerialized] MonsterVisualEntry springPuglin, springImp;

        public MonsterVisualEntry FindMonster(uint templateId)
        {
            if (templateId == SpringMonsterPose.Puglin) return springPuglin ??= SpringMonsterPose.Entry(templateId);
            if (templateId == SpringMonsterPose.Imp) return springImp ??= SpringMonsterPose.Entry(templateId);
            // 风车谷盾兵共用重甲卫士的骨架、动作和音效。体型只改实例，不能写回共享资源。
            if (templateId == 1003 || templateId == 1103 || templateId == 2002) templateId = 2001;
            for (var i = 0; i < Monsters.Count; i++)
            {
                if (Monsters[i] != null && Monsters[i].TemplateId == templateId)
                    return Monsters[i];
            }
            return Monsters.Count > 0 ? Monsters[0] : new MonsterVisualEntry { TemplateId = templateId };
        }

        public SkillVisualEntry FindSkill(uint skillId)
        {
            for (var i = 0; i < Skills.Count; i++)
            {
                if (Skills[i] != null && Skills[i].SkillId == skillId)
                    return Skills[i];
            }
            return null;
        }

        public bool Validate(List<string> warnings)
        {
            var ok = true;
            uint[] requiredMonsters = { 1001u, 1002u, 2001u };
            for (var i = 0; i < requiredMonsters.Length; i++)
            {
                var id = requiredMonsters[i];
                var found = false;
                for (var j = 0; j < Monsters.Count; j++)
                {
                    if (Monsters[j] != null && Monsters[j].TemplateId == id)
                    {
                        found = true;
                        if (Monsters[j].Prefab == null)
                            warnings?.Add($"Monster {id} ({Monsters[j].DisplayName}) uses greybox fallback (Prefab unassigned).");
                        break;
                    }
                }
                if (!found)
                {
                    ok = false;
                    warnings?.Add($"Missing required monster template_id={id}.");
                }
            }

            uint[] requiredSkills = { 101u, 102u, 103u, 2001u };
            for (var i = 0; i < requiredSkills.Length; i++)
            {
                var sid = requiredSkills[i];
                if (FindSkill(sid) == null)
                {
                    ok = false;
                    warnings?.Add($"Missing required skill_id={sid}.");
                }
            }
            return ok;
        }
    }
}
