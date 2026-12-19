using System;
using UnityEngine;

namespace Luna.Player
{
    /// <summary>
    /// 服务端/客户端统一职业编号（0=未指定/兼容旧数据，按 Warrior 处理）。
    /// 后续新增法师(3)、牧师(4)仅需追加枚举与 HeroCatalog 配置项。
    /// </summary>
    public enum ProfessionKind : uint
    {
        Unknown = 0,
        Warrior = 1,
        Archer = 2
    }

    /// <summary>
    /// 单个职业技能栏槽位配置（同时驱动按键输入与战斗 HUD 展示）。
    /// </summary>
    [Serializable]
    public sealed class HeroSkillSlot
    {
        public uint SkillId;
        public string HotkeyLabel;
        public string DisplayName;
        public string Description;
        public int MpCost;
        public float Range;
        public float Radius;
        public bool IsQuick;
        public bool IsGroundTargeted;
        public bool IsSelfBuff;
        public string IconResourcePath;
        public Color ReadyColor;
    }

    /// <summary>
    /// 数据驱动的角色外观与职业定义。
    /// 所有选角界面、本地玩家生成、远端 AOI 表现、技能输入与技能栏均查本目录，
    /// 避免在业务模块中散落 if (heroId == 2) 硬编码分支。
    /// </summary>
    [Serializable]
    public sealed class HeroDefinition
    {
        public uint HeroId;
        public ProfessionKind Profession;
        public uint Gender;       // 0 = Male, 1 = Female
        public uint SkillSetId;
        public string DisplayName;
        public string ProfessionName;
        public string RoleTag;
        public string WeaponName;
        public string AttackType;
        public string Intro;
        public string KeyHintSummary;
        public float PreviewYawOffset;
        public float BodyScale;
        public float PreviewScale;
        public float NameplateHeight;
        public bool UsesArcherPresentation;
        public string ModelResourcePath;
        public string PortraitResourcePath;
        public string ShowcaseAnimState;
        public HeroSkillSlot[] SkillSlots;
    }

    /// <summary>
    /// 客户端统一角色与职业配置目录（与服务端 config/tables/heroes.json 保持一致）。
    /// </summary>
    public static class HeroCatalog
    {
        public const uint HeroMaleWarrior = 0;
        public const uint HeroFemaleWarrior = 1;
        public const uint HeroArcher = 2;

        static readonly HeroSkillSlot[] WarriorSlots =
        {
            new HeroSkillSlot
            {
                SkillId = 101u, HotkeyLabel = "Q", DisplayName = "普攻",
                Description = "挥剑发出近中距离剑气斩击前方扇形目标",
                MpCost = 0, Range = 12f, Radius = 12f, IsQuick = true,
                ReadyColor = new Color(0.22f, 0.44f, 0.56f)
            },
            new HeroSkillSlot
            {
                SkillId = 101u, HotkeyLabel = "1", DisplayName = "剑气斩",
                Description = "向前方扇形劈出强化剑气波",
                MpCost = 0, Range = 12f, Radius = 12f,
                ReadyColor = new Color(0.62f, 0.36f, 0.14f)
            },
            new HeroSkillSlot
            {
                SkillId = 102u, HotkeyLabel = "2", DisplayName = "冰霜爆裂",
                Description = "掷出冰枪并对命中目标施加减速效果",
                MpCost = 15, Range = 28f, Radius = 6f,
                ReadyColor = new Color(0.14f, 0.46f, 0.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 103u, HotkeyLabel = "3", DisplayName = "暴风旋风",
                Description = "以自身为中心旋转斩击周围所有敌人",
                MpCost = 20, Range = 6.5f, Radius = 6.5f,
                ReadyColor = new Color(0.16f, 0.52f, 0.68f)
            },
            new HeroSkillSlot
            {
                SkillId = 104u, HotkeyLabel = "4/R", DisplayName = "陨星天火",
                Description = "召唤陨星轰击目标区域并附加灼烧",
                MpCost = 15, Range = 32f, Radius = 6.5f, IsGroundTargeted = true,
                ReadyColor = new Color(0.84f, 0.24f, 0.10f)
            },
            new HeroSkillSlot
            {
                SkillId = 105u, HotkeyLabel = "5/E", DisplayName = "雷霆爆环",
                Description = "释放自身范围雷霆震荡波并减速敌人",
                MpCost = 18, Range = 8.5f, Radius = 8.5f,
                ReadyColor = new Color(0.16f, 0.40f, 0.92f)
            },
            new HeroSkillSlot
            {
                SkillId = 106u, HotkeyLabel = "6/F", DisplayName = "幽魂收割",
                Description = "在指定区域引爆幽魂能量造成持续灼烧",
                MpCost = 20, Range = 28f, Radius = 6.5f, IsGroundTargeted = true,
                ReadyColor = new Color(0.56f, 0.14f, 0.68f)
            },
            new HeroSkillSlot
            {
                SkillId = 107u, HotkeyLabel = "7/G", DisplayName = "圣光星裁",
                Description = "降下圣光制裁并为自身施加圣光护盾",
                MpCost = 22, Range = 30f, Radius = 7.5f, IsGroundTargeted = true,
                ReadyColor = new Color(0.86f, 0.66f, 0.12f)
            }
        };

        static readonly HeroSkillSlot[] ArcherSlots =
        {
            new HeroSkillSlot
            {
                SkillId = 301u, HotkeyLabel = "Q", DisplayName = "普通射击",
                Description = "快速拉弓射出高精准单发箭矢",
                MpCost = 0, Range = 22f, Radius = 1.2f, IsQuick = true,
                IconResourcePath = "LunaArcher/UI/ui_archer_atk",
                ReadyColor = new Color(0.18f, 0.50f, 0.34f)
            },
            new HeroSkillSlot
            {
                SkillId = 301u, HotkeyLabel = "1", DisplayName = "普通射击",
                Description = "单体远程物理攻击，交替连射",
                MpCost = 0, Range = 22f, Radius = 1.2f,
                IconResourcePath = "LunaArcher/UI/ui_archer_atk",
                ReadyColor = new Color(0.22f, 0.56f, 0.36f)
            },
            new HeroSkillSlot
            {
                SkillId = 302u, HotkeyLabel = "2", DisplayName = "穿透箭",
                Description = "射出高速直线强弓箭矢，穿透路径上最多5名敌人",
                MpCost = 14, Range = 26f, Radius = 1.8f,
                IconResourcePath = "LunaArcher/UI/ui_archer_skill1",
                ReadyColor = new Color(0.20f, 0.60f, 0.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 303u, HotkeyLabel = "3", DisplayName = "多重箭",
                Description = "向前方55°扇形齐射多支箭矢打击群体目标",
                MpCost = 18, Range = 20f, Radius = 20f,
                IconResourcePath = "LunaArcher/UI/ui_archer_skill2",
                ReadyColor = new Color(0.32f, 0.58f, 0.24f)
            },
            new HeroSkillSlot
            {
                SkillId = 304u, HotkeyLabel = "4/R", DisplayName = "箭雨",
                Description = "朝指定地面区域倾泻密集箭雨覆盖打击",
                MpCost = 22, Range = 24f, Radius = 6.0f, IsGroundTargeted = true,
                IconResourcePath = "LunaArcher/UI/ui_archer_skill3",
                ReadyColor = new Color(0.76f, 0.42f, 0.14f)
            },
            new HeroSkillSlot
            {
                SkillId = 305u, HotkeyLabel = "5/E", DisplayName = "冰霜箭",
                Description = "射出寒冰附魔箭矢，命中使目标移速降低30%",
                MpCost = 15, Range = 24f, Radius = 1.4f,
                IconResourcePath = "LunaArcher/UI/ui_archer_skill2",
                ReadyColor = new Color(0.16f, 0.52f, 0.84f)
            },
            new HeroSkillSlot
            {
                SkillId = 306u, HotkeyLabel = "6/F", DisplayName = "蓄力重箭",
                Description = "凝聚弓弦力量释放高爆发穿透重箭",
                MpCost = 20, Range = 28f, Radius = 1.6f,
                IconResourcePath = "LunaArcher/UI/ui_archer_skill1",
                ReadyColor = new Color(0.84f, 0.30f, 0.16f)
            },
            new HeroSkillSlot
            {
                SkillId = 307u, HotkeyLabel = "7/G", DisplayName = "鹰眼",
                Description = "专注狙击8秒：暴击率+20%、物理攻击+20%",
                MpCost = 18, Range = 0f, Radius = 0f, IsSelfBuff = true,
                IconResourcePath = "LunaArcher/UI/ui_archer_symbol_active",
                ReadyColor = new Color(0.82f, 0.66f, 0.14f)
            }
        };

        static readonly HeroDefinition[] Definitions =
        {
            new HeroDefinition
            {
                HeroId = HeroMaleWarrior,
                Profession = ProfessionKind.Warrior,
                Gender = 0,
                SkillSetId = 1,
                DisplayName = "男勇者",
                ProfessionName = "圣剑勇者",
                RoleTag = "近战平衡 / 范围爆发",
                WeaponName = "单手剑与盾",
                AttackType = "近战物理 / 元素剑技",
                Intro = "均衡的剑盾勇者，擅长剑气连斩、范围旋风与圣光护盾。",
                KeyHintSummary = "Q/1 剑气斩 | 2 冰霜爆裂 | 3 暴风旋风 | 4/R 陨星天火",
                PreviewYawOffset = 0f,
                BodyScale = 1.0f,
                PreviewScale = 1.0f,
                NameplateHeight = 3.85f,
                UsesArcherPresentation = false,
                ShowcaseAnimState = "Attack1",
                SkillSlots = WarriorSlots
            },
            new HeroDefinition
            {
                HeroId = HeroFemaleWarrior,
                Profession = ProfessionKind.Warrior,
                Gender = 1,
                SkillSetId = 1,
                DisplayName = "女勇者",
                ProfessionName = "圣剑勇者",
                RoleTag = "近战平衡 / 范围爆发",
                WeaponName = "光辉长剑与盾",
                AttackType = "近战物理 / 元素剑技",
                Intro = "迅捷灵动的女剑士，精通近身爆发、冰霜控制与范围收割。",
                KeyHintSummary = "Q/1 剑气斩 | 2 冰霜爆裂 | 3 暴风旋风 | 4/R 陨星天火",
                PreviewYawOffset = 0f,
                BodyScale = 1.0f,
                PreviewScale = 1.0f,
                NameplateHeight = 3.85f,
                UsesArcherPresentation = false,
                ShowcaseAnimState = "Attack1",
                SkillSlots = WarriorSlots
            },
            new HeroDefinition
            {
                HeroId = HeroArcher,
                Profession = ProfessionKind.Archer,
                Gender = 1,
                SkillSetId = 2,
                DisplayName = "森林游侠",
                ProfessionName = "弓箭手",
                RoleTag = "远程物理输出",
                WeaponName = "长弓",
                AttackType = "远程物理 / 穿透与箭雨",
                Intro = "远距离攻击、穿透射击、区域箭雨、减速控制与鹰眼爆发。",
                KeyHintSummary = "Q/1 普攻 | 2 穿透箭 | 3 多重箭 | 4/R 箭雨 | 5 冰霜箭 | 6 蓄力重箭 | 7 鹰眼",
                PreviewYawOffset = 165f,
                BodyScale = 0.75f,
                PreviewScale = 0.92f,
                NameplateHeight = 3.65f,
                UsesArcherPresentation = true,
                ModelResourcePath = "LunaArcher/Archer",
                PortraitResourcePath = "LunaArcher/UI/ui_portrait_archerF_active",
                ShowcaseAnimState = "volley",
                SkillSlots = ArcherSlots
            }
        };

        public static HeroDefinition[] All => Definitions;

        public static int Count => Definitions.Length;

        public static bool IsValidHeroId(uint heroId)
        {
            for (var i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].HeroId == heroId)
                    return true;
            }
            return false;
        }

        public static uint NormalizeHeroId(int raw)
        {
            if (raw < 0)
                return HeroMaleWarrior;
            var id = (uint)raw;
            return IsValidHeroId(id) ? id : HeroMaleWarrior;
        }

        public static HeroDefinition Get(uint heroId)
        {
            for (var i = 0; i < Definitions.Length; i++)
            {
                if (Definitions[i].HeroId == heroId)
                    return Definitions[i];
            }
            return Definitions[0];
        }

        public static HeroDefinition Get(int heroId) => Get(NormalizeHeroId(heroId));

        public static ProfessionKind ResolveProfession(uint heroId, uint serverProfessionId)
        {
            if (serverProfessionId == (uint)ProfessionKind.Archer)
                return ProfessionKind.Archer;
            if (serverProfessionId == (uint)ProfessionKind.Warrior)
                return ProfessionKind.Warrior;
            return Get(heroId).Profession;
        }

        public static HeroSkillSlot[] GetSkillSlots(ProfessionKind profession)
        {
            return profession == ProfessionKind.Archer ? ArcherSlots : WarriorSlots;
        }

        public static HeroSkillSlot FindSkillSlot(uint skillId)
        {
            for (var i = 0; i < WarriorSlots.Length; i++)
            {
                if (WarriorSlots[i].SkillId == skillId && !WarriorSlots[i].IsQuick)
                    return WarriorSlots[i];
            }
            for (var i = 0; i < ArcherSlots.Length; i++)
            {
                if (ArcherSlots[i].SkillId == skillId && !ArcherSlots[i].IsQuick)
                    return ArcherSlots[i];
            }
            return null;
        }

        public static bool IsArcherSkill(uint skillId)
        {
            return skillId >= 301u && skillId <= 307u;
        }
    }
}
