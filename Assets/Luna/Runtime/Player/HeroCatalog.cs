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
                SkillId = 101u, HotkeyLabel = "Q/1", DisplayName = "掠月斩",
                Description = "左右交替快斩。剑影沿直线回切，夹击额外削韧。", Cooldown = 0.6f,
                MpCost = 0, Range = 7.0f, Radius = 7.0f, IsQuick = true,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 112u, HotkeyLabel = "2", DisplayName = "错身斩",
                Description = "贴身掠过目标，起点留影 2.5 秒。遇阻侧步，无无敌。", Cooldown = 4f,
                MpCost = 8, Range = 8.5f, Radius = 0f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 113u, HotkeyLabel = "3", DisplayName = "断岳",
                Description = "点按削韧 60。有影时长按 3 压盾削韧 80，夹击再加 20。", Cooldown = 5f,
                MpCost = 12, Range = 7.5f, Radius = 7.5f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 103u, HotkeyLabel = "4/R", DisplayName = "回风盾扫",
                Description = "盾撞接横扫。普通敌人减速 35%，持续 1.5 秒，保留剑影。", Cooldown = 6f,
                MpCost = 16, Range = 6.5f, Radius = 6.5f,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 115u, HotkeyLabel = "5/E", DisplayName = "镜返",
                Description = "举盾 1.2 秒。前 0.32 秒挡住直击，在敌后留影。", Cooldown = 4.5f,
                MpCost = 6, Range = 0f, Radius = 0f, IsSelfBuff = true,
                ReadyColor = new Color(.68f,.36f,.15f)
            },
            new HeroSkillSlot
            {
                SkillId = 116u, HotkeyLabel = "6/F", DisplayName = "双月断",
                Description = "先挑后劈，两击占 25% 和 75%。不会消耗已有剑影。", Cooldown = 12f,
                MpCost = 22, Range = 8.5f, Radius = 0f,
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
                SkillId = 401u, HotkeyLabel = "Q/1", DisplayName = "掌心雷",
                Description = "掌心放电。命中时送出一盏鬼火，灼烧 4 秒。", Cooldown = 0.75f,
                MpCost = 0, Range = 20f, Radius = 0f, IsQuick = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 402u, HotkeyLabel = "2", DisplayName = "蚀骨咒",
                Description = "诅咒一敌 6 秒，自身直伤提高 20%。普通怪减速 3 秒。", Cooldown = 7f,
                MpCost = 10, Range = 18f, Radius = 0f,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 403u, HotkeyLabel = "3", DisplayName = "奔雷链",
                Description = "闪电跳向 6 米内最近的新目标，最多四敌，各送一盏火。", Cooldown = 5f,
                MpCost = 12, Range = 18f, Radius = 0f,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 404u, HotkeyLabel = "4/R", DisplayName = "三灯鬼火",
                Description = "召出三团鬼火，保持 10 秒。用掌心雷或奔雷链分火。", Cooldown = 10f,
                MpCost = 15, Range = 0f, Radius = 0f, IsSelfBuff = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 405u, HotkeyLabel = "5/E", DisplayName = "代厄草人",
                Description = "替身持续 2.5 秒，抵挡一次直击，碎裂时减速周围小怪。", Cooldown = 14f,
                MpCost = 16, Range = 0f, Radius = 0f, IsSelfBuff = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
            new HeroSkillSlot
            {
                SkillId = 406u, HotkeyLabel = "6/F", DisplayName = "焚天雷刑",
                Description = "0.8 秒后雷击落点，立即结清范围内自己的剩余灼烧。", Cooldown = 12f,
                MpCost = 22, Range = 20f, Radius = 4f, IsGroundTargeted = true,
                ReadyColor = new Color(.38f,.29f,.72f)
            },
        };

        static readonly HeroDefinition[] Definitions =
        {
            new HeroDefinition
            {
                HeroId = 0, Profession = ProfessionKind.Warrior, Gender = 0, SkillSetId = 1,
                DisplayName = "月影剑士", ProfessionName = "剑士 · 男", RoleTag = "近战 · 剑影夹击",
                WeaponName = "剑盾", AttackType = "近战 · 剑影夹击", Intro = "错身或精准举盾留下剑影。站到敌人另一侧，用掠月斩或断岳夹击。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace0", SkillSlots = WarriorSlots
            },
            new HeroDefinition
            {
                HeroId = 1, Profession = ProfessionKind.Warrior, Gender = 1, SkillSetId = 1,
                DisplayName = "银月剑士", ProfessionName = "剑士 · 女", RoleTag = "近战 · 剑影夹击",
                WeaponName = "剑盾", AttackType = "近战 · 剑影夹击", Intro = "错身或精准举盾留下剑影。站到敌人另一侧，用掠月斩或断岳夹击。",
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
                DisplayName = "苍雷巫师", ProfessionName = "魔法师 · 男", RoleTag = "雷火 · 巫术引爆",
                WeaponName = "法杖", AttackType = "雷火 · 巫术引爆", Intro = "诅咒敌人，以闪电送出鬼火。等怪物靠拢再用焚天雷刑收尾。",
                KeyHintSummary = "Q / 1 普攻  ·  2–6 技能", BodyScale = 1, PreviewScale = 1,
                NameplateHeight = 2.6f, PortraitResourcePath = "HeroFace4", SkillSlots = MageSlots
            },
            new HeroDefinition
            {
                HeroId = 5, Profession = ProfessionKind.Mage, Gender = 1, SkillSetId = 3,
                DisplayName = "绯焰巫师", ProfessionName = "魔法师 · 女", RoleTag = "雷火 · 巫术引爆",
                WeaponName = "法杖", AttackType = "雷火 · 巫术引爆", Intro = "诅咒敌人，以闪电送出鬼火。等怪物靠拢再用焚天雷刑收尾。",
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
