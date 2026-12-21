using System;
using UnityEngine;

namespace Luna.Player
{
    /// <summary>
    /// 服务端/客户端统一职业编号（0=未指定/兼容旧数据，按 Warrior 处理）。
    /// 模板号和性别独立，不能按编号奇偶推断。
    /// </summary>
    public enum ProfessionKind : uint
    {
        Unknown = 0,
        Warrior = 1,
        Archer = 2,
        Mage = 3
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
        public float Cooldown;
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
        public const uint HeroArcher = 2,
        Mage = 3;

        static readonly HeroSkillSlot[] WarriorSlots =
        {
            new HeroSkillSlot
            {
                SkillId = 101u, HotkeyLabel = "Q/1", DisplayName = "破阵斩",
                Description = "扇面快斩。格挡成功后消耗反击，伤害提高 75%。", Cooldown = 0.8f,
                MpCost = 0, Range = 12.0f, Radius = 12.0f, IsQuick = true,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 112u, HotkeyLabel = "2", DisplayName = "十字裂空",
                Description = "两道剑光直穿三敌。接破阵斩可提前出手，第二击后接重斩。", Cooldown = 3.0f,
                MpCost = 8, Range = 8f, Radius = 1.4f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 113u, HotkeyLabel = "3", DisplayName = "坠星重斩",
                Description = "近身霸体劈落，单次削韧最高。也能消耗精准格挡的反击。", Cooldown = 5.0f,
                MpCost = 12, Range = 4.5f, Radius = 4.5f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 103u, HotkeyLabel = "4/R", DisplayName = "旋风剑舞",
                Description = "霸体旋转三次，减速身边敌人。被包围时用它打开退路。", Cooldown = 4.5f,
                MpCost = 20, Range = 6.5f, Radius = 6.5f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 115u, HotkeyLabel = "5/E", DisplayName = "圣盾壁垒",
                Description = "架盾后 0.32 秒内格挡直接攻击，获得 2 秒反击机会。", Cooldown = 8.5f,
                MpCost = 12, Range = 0f, Radius = 0f, IsSelfBuff = true,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 116u, HotkeyLabel = "6/F", DisplayName = "天穹剑阵",
                Description = "锁定地面，三轮剑阵压制六个目标。趁破防集中倾泻伤害。", Cooldown = 12.0f,
                MpCost = 22, Range = 12f, Radius = 4.5f, IsGroundTargeted = true,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
        };

        static readonly HeroSkillSlot[] ArcherSlots =
        {
            new HeroSkillSlot
            {
                SkillId = 301u, HotkeyLabel = "Q/1", DisplayName = "疾风箭",
                Description = "锁定单体快速射击。命中接追影连射，省下收弓时间。", Cooldown = 0.65f,
                MpCost = 0, Range = 22.0f, Radius = 1.2f, IsQuick = true,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
            new HeroSkillSlot
            {
                SkillId = 302u, HotkeyLabel = "2", DisplayName = "贯星矢",
                Description = "直线贯穿五敌，擅长破防。与目标相距 12–20 米时增伤 30%。", Cooldown = 3.0f,
                MpCost = 14, Range = 26.0f, Radius = 1.8f,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
            new HeroSkillSlot
            {
                SkillId = 303u, HotkeyLabel = "3", DisplayName = "追影连射",
                Description = "扇面连续齐射三轮。接疾风箭起手，再接贯星矢破防。", Cooldown = 4.0f,
                MpCost = 18, Range = 20.0f, Radius = 20.0f,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
            new HeroSkillSlot
            {
                SkillId = 304u, HotkeyLabel = "4/R", DisplayName = "流星箭雨",
                Description = "三波箭雨覆盖一片区域。落点中心 2 米内额外增伤 30%。", Cooldown = 5.0f,
                MpCost = 22, Range = 24.0f, Radius = 6.0f, IsGroundTargeted = true,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
            new HeroSkillSlot
            {
                SkillId = 307u, HotkeyLabel = "5/E", DisplayName = "鹰眼",
                Description = "起手 0.3 秒闪避直接攻击，同时强化攻击与暴击。", Cooldown = 12.0f,
                MpCost = 18, Range = 0.0f, Radius = 0.0f, IsSelfBuff = true,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
            new HeroSkillSlot
            {
                SkillId = 306u, HotkeyLabel = "6/F", DisplayName = "七曜天弓",
                Description = "远射贯穿三敌。12–20 米增伤 30%，血量不高于三分之一再增伤 45%。", Cooldown = 5.5f,
                MpCost = 20, Range = 28.0f, Radius = 1.6f,
                ReadyColor = new Color(.15f,.5f,.37f)
            },
        };

        static readonly HeroSkillSlot[] MageSlots =
        {
            new HeroSkillSlot
            {
                SkillId = 401u, HotkeyLabel = "Q/1", DisplayName = "星火弹",
                Description = "锁定单体的零消耗魔弹。命中后接极光长矛，抢先压制。", Cooldown = 0.85f,
                MpCost = 0, Range = 22f, Radius = 1f, IsQuick = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 402u, HotkeyLabel = "2", DisplayName = "极光长矛",
                Description = "冰矛贯穿三敌并减速。为自己的星雷或星陨布下寒缓。", Cooldown = 5.0f,
                MpCost = 10, Range = 18f, Radius = 1.2f,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 403u, HotkeyLabel = "3", DisplayName = "连锁星雷",
                Description = "小范围三轮落雷。对被自己施加寒缓的敌人增伤 35%。", Cooldown = 6.0f,
                MpCost = 12, Range = 18f, Radius = 3.5f, IsGroundTargeted = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 404u, HotkeyLabel = "4/R", DisplayName = "晶簇爆裂",
                Description = "在脚下引爆一圈冰晶，减速近敌并重创韧性。适合反包围。", Cooldown = 8.0f,
                MpCost = 15, Range = 4f, Radius = 4f,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 405u, HotkeyLabel = "5/E", DisplayName = "星环结界",
                Description = "立即展开吸收伤害的护盾。用它保护下一次施法的前摇。", Cooldown = 18.0f,
                MpCost = 16, Range = 0f, Radius = 0f, IsSelfBuff = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 406u, HotkeyLabel = "6/F", DisplayName = "星界降临",
                Description = "三重星陨持续灼烧落点。对被自己施加寒缓的敌人增伤 35%。", Cooldown = 12.0f,
                MpCost = 22, Range = 20f, Radius = 4.5f, IsGroundTargeted = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
        };

        static readonly HeroDefinition[] Definitions =
        {
            new HeroDefinition
            {
                HeroId = 0, Profession = ProfessionKind.Warrior, Gender = 0, SkillSetId = 1,
                DisplayName = "曙光剑士", ProfessionName = "剑士 · 男", RoleTag = "近战 · 精准格挡",
                WeaponName = "剑盾", AttackType = "近战 · 精准格挡", Intro = "在敌人出手前举盾，挡下直击后，用破阵斩或坠星重斩反击。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace0", SkillSlots = WarriorSlots
            },
            new HeroDefinition
            {
                HeroId = 1, Profession = ProfessionKind.Warrior, Gender = 1, SkillSetId = 1,
                DisplayName = "银月剑士", ProfessionName = "剑士 · 女", RoleTag = "近战 · 精准格挡",
                WeaponName = "剑盾", AttackType = "近战 · 精准格挡", Intro = "在敌人出手前举盾，挡下直击后，用破阵斩或坠星重斩反击。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace1", SkillSlots = WarriorSlots
            },
            new HeroDefinition
            {
                HeroId = 2, Profession = ProfessionKind.Archer, Gender = 1, SkillSetId = 2,
                DisplayName = "星林游侠", ProfessionName = "弓箭手 · 女", RoleTag = "远程 · 射距控制",
                WeaponName = "长弓", AttackType = "远程 · 射距控制", Intro = "保持 12 至 20 米射距，调整射线，用贯星矢和七曜天弓穿透敌阵。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace2", SkillSlots = ArcherSlots
            },
            new HeroDefinition
            {
                HeroId = 3, Profession = ProfessionKind.Archer, Gender = 0, SkillSetId = 2,
                DisplayName = "逐风游侠", ProfessionName = "弓箭手 · 男", RoleTag = "远程 · 射距控制",
                WeaponName = "长弓", AttackType = "远程 · 射距控制", Intro = "保持 12 至 20 米射距，调整射线，用贯星矢和七曜天弓穿透敌阵。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace3", SkillSlots = ArcherSlots
            },
            new HeroDefinition
            {
                HeroId = 4, Profession = ProfessionKind.Mage, Gender = 0, SkillSetId = 3,
                DisplayName = "霜塔法师", ProfessionName = "魔法师 · 男", RoleTag = "法术 · 冰雷联动",
                WeaponName = "法杖", AttackType = "法术 · 冰雷联动", Intro = "先用冰矛或晶簇减速，再接星雷或星陨。队友的减速无法触发加成。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace4", SkillSlots = MageSlots
            },
            new HeroDefinition
            {
                HeroId = 5, Profession = ProfessionKind.Mage, Gender = 1, SkillSetId = 3,
                DisplayName = "绯星法师", ProfessionName = "魔法师 · 女", RoleTag = "法术 · 冰雷联动",
                WeaponName = "法杖", AttackType = "法术 · 冰雷联动", Intro = "先用冰矛或晶簇减速，再接星雷或星陨。队友的减速无法触发加成。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace5", SkillSlots = MageSlots
            },
        };

        public static HeroDefinition[] All => Definitions;
        public static int Count => Definitions.Length;
        public static bool IsValidHeroId(uint id) => id < Count;
        public static uint NormalizeHeroId(int raw) => IsValidHeroId((uint)raw) ? (uint)raw : 0;
        public static HeroDefinition Get(uint id) => Definitions[IsValidHeroId(id) ? id : 0];
        public static HeroDefinition Get(int id) => Get(NormalizeHeroId(id));
        public static ProfessionKind ResolveProfession(uint heroId, uint serverProfessionId)
            => serverProfessionId >= 1 && serverProfessionId <= 3 ? (ProfessionKind)serverProfessionId : Get(heroId).Profession;
        public static HeroSkillSlot[] GetSkillSlots(ProfessionKind job)
            => job == ProfessionKind.Mage ? MageSlots : job == ProfessionKind.Archer ? ArcherSlots : WarriorSlots;
        public static HeroSkillSlot FindSkillSlot(uint id)
        {
            for (int j = 0; j < Definitions.Length; j += 2)
                foreach (var slot in Definitions[j].SkillSlots)
                    if (slot.SkillId == id) return slot;
            return null;
        }
        public static bool IsArcherSkill(uint id) => id >= 301 && id <= 307 && id != 305;
    }
}
