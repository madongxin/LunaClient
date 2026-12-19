using System.Collections.Generic;
using System.IO;
using Luna.Combat;
using UnityEditor;
using UnityEngine;

namespace Luna.Editor
{
    /// <summary>
    /// One-click Unity Editor tooling for creating, auto-binding, and validating
    /// Assets/Resources/CombatVisualCatalog.asset.
    /// Automatically prefers imported Asset Store packs (RPG Monster Duo / Mini Legion / Cartoon FX)
    /// and cleanly falls back to existing FPS URP prefabs, VFX, and SFX.
    /// </summary>
    [InitializeOnLoad]
    public static class CombatVisualCatalogEditor
    {
        public const string CatalogAssetPath = "Assets/Resources/CombatVisualCatalog.asset";

        static CombatVisualCatalogEditor()
        {
            EditorApplication.delayCall += AutoRefreshIfNewSkillsMissing;
        }

        static void AutoRefreshIfNewSkillsMissing()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            var catalog = AssetDatabase.LoadAssetAtPath<CombatVisualCatalog>(CatalogAssetPath);
            if (catalog == null)
                return;
            if (catalog.FindSkill(105u) != null && catalog.FindSkill(106u) != null && catalog.FindSkill(107u) != null)
                return;
            CreateOrRefreshInternal();
            Debug.Log("[LunaCombat] Auto-refreshed CombatVisualCatalog.asset with skills 105-107 CFXR VFX.");
        }

        [MenuItem("Tools/Luna/Combat/Create or Refresh Combat Visual Catalog", priority = 10)]
        public static void CreateOrRefreshCatalog()
        {
            var catalog = CreateOrRefreshInternal();
            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
            Debug.Log("[LunaCombat] CombatVisualCatalog ready at " + CatalogAssetPath);
        }

        [MenuItem("Tools/Luna/Combat/Validate Combat Catalog", priority = 11)]
        public static void ValidateCatalogMenu()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CombatVisualCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                Debug.LogWarning("[LunaCombat] CombatVisualCatalog.asset missing. Run 'Create or Refresh Combat Visual Catalog' first.");
                return;
            }

            var warnings = new List<string>();
            var ok = catalog.Validate(warnings);
            if (ok && warnings.Count == 0)
            {
                Debug.Log("[LunaCombat] CombatVisualCatalog validation PASSED (all prefabs & skills bound).");
            }
            else
            {
                Debug.LogWarning($"[LunaCombat] Validation ok={ok}, notes={warnings.Count}:\n - " +
                                 string.Join("\n - ", warnings));
            }
        }

        /// <summary>Batchmode entry point: -executeMethod Luna.Editor.CombatVisualCatalogEditor.BuildCatalogBatch</summary>
        public static void BuildCatalogBatch()
        {
            var catalog = CreateOrRefreshInternal();
            var warnings = new List<string>();
            var ok = catalog.Validate(warnings);
            Debug.Log($"[LunaCombat] BuildCatalogBatch ok={ok} monsters={catalog.Monsters.Count} skills={catalog.Skills.Count} notes={warnings.Count}");
            foreach (var w in warnings)
                Debug.Log("[LunaCombat] note: " + w);
        }

        static CombatVisualCatalog CreateOrRefreshInternal()
        {
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Luna/Content");
            EnsureFolder("Assets/Luna/Content/Combat");
            EnsureFolder("Assets/Luna/Content/Combat/Monsters");
            EnsureFolder("Assets/Luna/Content/Combat/Vfx");
            EnsureFolder("Assets/Luna/Content/Combat/Audio");

            var catalog = AssetDatabase.LoadAssetAtPath<CombatVisualCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CombatVisualCatalog>();
                catalog.PopulateDefaults();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }
            else if (catalog.Monsters.Count == 0 || catalog.Skills.Count == 0)
            {
                catalog.PopulateDefaults();
            }

            AutoBindAssets(catalog);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            CombatVisualCatalog.ClearCache();
            return catalog;
        }

        static void AutoBindAssets(CombatVisualCatalog catalog)
        {
            // Common fallback assets already present in FirstFPS
            var hoverBot = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FPS/Prefabs/Enemies/Enemy_HoverBot.prefab");
            var turret = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FPS/Prefabs/Enemies/Enemy_Turret.prefab");

            // Prefer newly generated fantasy monster prefabs (with custom URP + combat AnimatorControllers)
            var lunaSlime = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Luna/Content/Combat/Monsters/LunaSlime.prefab");
            var lunaLich = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Luna/Content/Combat/Monsters/LunaLich.prefab");
            var lunaBoss = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Luna/Content/Combat/Monsters/LunaBossFootman.prefab");

            // Cartoon FX Remaster Free (JMO Assets, native URP) exact prefabs with safe fallback
            const string cfxr = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/";
            var cfxrFireTrail = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Fire/CFXR4 Sword Trail FIRE (360 Spiral).prefab");
            var cfxrFireHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Fire/CFXR4 Sword Hit FIRE (Cross).prefab");
            var cfxrPlainTrail = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Plain/CFXR4 Sword Trail PLAIN (360 Thin Spiral).prefab");
            var cfxrPlainHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Plain/CFXR4 Sword Hit PLAIN (Cross).prefab");
            var cfxrIceTrail = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Ice/CFXR4 Sword Trail ICE (360 Spiral).prefab");
            var cfxrIceHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Sword Trails/Ice/CFXR4 Sword Hit ICE (Cross).prefab");
            var cfxrIceBurst = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Ice/CFXR3 Hit Ice B (Air).prefab");
            var cfxrMagicAura = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Magic Misc/CFXR3 Magic Aura A (Runic).prefab");
            var cfxrBlueImpact = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Impacts/CFXR Impact Glowing HDR (Blue).prefab");
            var cfxrGroundHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Impacts/CFXR2 Ground Hit.prefab");
            var cfxrElecHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Electric/CFXR3 Hit Electric C (Air).prefab");
            var cfxrRedHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Impacts/CFXR Hit A (Red).prefab");
            var cfxrYellowHit = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Impacts/CFXR Hit D 3D (Yellow).prefab");
            var cfxrFireExpl = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Explosions/CFXR3 Fire Explosion B.prefab");
            var cfxrEnemyDeath = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Eerie/CFXR2 WW Enemy Explosion.prefab");
            var cfxrSkull = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Eerie/CFXR2 Skull Head Alt.prefab");

            var vfxHit = cfxrYellowHit ?? FindFirstPrefab(new[] { "CFXR Hit", "CFXR_Hit", "HitSpark" },
                "Assets/FPS/Prefabs/VFX/VFX_HitSparks.prefab");
            var vfxExplosion = cfxrFireExpl ?? FindFirstPrefab(new[] { "CFXR Explosion", "CFXR_Explosion", "CFXR Fire" },
                "Assets/FPS/Prefabs/VFX/VFX_Explosion.prefab");
            var vfxDeath = cfxrEnemyDeath ?? FindFirstPrefab(new[] { "CFXR Smoke", "CFXR_Explosion" },
                "Assets/FPS/Prefabs/VFX/VFX_HoverBot_Explosion.prefab");
            var vfxWhirl = cfxrIceTrail ?? FindFirstPrefab(new[] { "CFXR Impact", "CFXR Magic", "CFXR Shockwave" },
                "Assets/FPS/Prefabs/VFX/VFX_DiskRange.prefab");
            var vfxSlash = cfxrFireTrail ?? FindFirstPrefab(new[] { "CFXR Slash", "CFXR Sword" },
                "Assets/FPS/Prefabs/VFX/VFX_LazerSparksBlue.prefab");

            var sfxHoverAtk = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Enemies/Hoverbot_Attack.wav");
            var sfxHoverDie = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Enemies/Hoverbot_Death.wav");
            var sfxTurretAtk = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Enemies/Turret_Attack.wav");
            var sfxTurretDie = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Enemies/Turret_Death.wav");
            var sfxHit1 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Player/Damage_Tick.mp3");
            var sfxHit2 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Player/Damage_Tick2.mp3");
            var sfxSlash = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Pickups/Pickup_Weapon_Small.wav");
            var sfxWhirl = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Pickups/Pickup_Weapon_Medium.wav");
            var sfxLoot = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/UI/Notification_Chime.wav");
            var sfxHurt = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Player/Land_Damage.wav");
            var sfxBossWarn = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/FPS/Audio/SFX/Enemies/Turret_Alert.mp3");

            // Bind Monsters (prefer our fantasy PBR prefabs over FPS robot fallbacks)
            var m1001 = EnsureMonster(catalog, 1001u, "Forest Slime");
            m1001.Prefab = lunaSlime ?? FindFirstPrefab(new[] { "SlimePBR", "TurtleShellPBR" }, null) ?? hoverBot;
            m1001.Scale = m1001.Prefab == hoverBot ? 2.2f : 1.9f;
            m1001.HpBarHeight = m1001.Prefab == hoverBot ? 3.4f : 2.9f;
            m1001.SpeedParam = m1001.Prefab == hoverBot ? "MoveSpeed" : "Speed";
            m1001.HitTrigger = m1001.Prefab == hoverBot ? "OnDamaged" : "Hit";
            m1001.AttackTrigger = "Attack";
            m1001.CastTrigger = "Cast";
            m1001.DeadBool = "Dead";
            m1001.HitVfxPrefab = vfxHit;
            m1001.DeathVfxPrefab = vfxDeath;
            m1001.AttackSfx = sfxHoverAtk;
            m1001.HitSfx = sfxHit1;
            m1001.DeathSfx = sfxHoverDie;

            var m1002 = EnsureMonster(catalog, 1002u, "Shadow Mage");
            m1002.Prefab = lunaLich ?? FindFirstPrefab(new[] { "FreeLichPBR", "LichPBR", "FreeLichHP" }, null) ?? turret;
            m1002.Scale = m1002.Prefab == turret ? 2.1f : 1.75f;
            m1002.HpBarHeight = m1002.Prefab == turret ? 3.8f : 4.2f;
            m1002.SpeedParam = "Speed";
            m1002.HitTrigger = m1002.Prefab == turret ? "OnDamaged" : "Hit";
            m1002.AttackTrigger = "Attack";
            m1002.CastTrigger = "Cast";
            m1002.DeadBool = "Dead";
            m1002.HitVfxPrefab = vfxHit;
            m1002.DeathVfxPrefab = vfxDeath;
            m1002.AttackSfx = sfxTurretAtk;
            m1002.HitSfx = sfxHit1;
            m1002.DeathSfx = sfxTurretDie;

            var m1101 = EnsureMonster(catalog, 1101u, "Elite Slime [精英]");
            m1101.Prefab = m1001.Prefab;
            m1101.Scale = m1101.Prefab == hoverBot ? 3.4f : 3.2f;
            m1101.HpBarHeight = m1101.Prefab == hoverBot ? 5.2f : 4.6f;
            m1101.TintColor = new Color(1.0f, 0.80f, 0.14f, 1f);
            m1101.SpeedParam = m1001.SpeedParam;
            m1101.HitTrigger = m1001.HitTrigger;
            m1101.AttackTrigger = "Attack";
            m1101.CastTrigger = "Cast";
            m1101.DeadBool = "Dead";
            m1101.HitVfxPrefab = vfxHit;
            m1101.DeathVfxPrefab = vfxExplosion;
            m1101.AttackSfx = sfxHoverAtk;
            m1101.HitSfx = sfxHit2;
            m1101.DeathSfx = sfxTurretDie;

            var m1102 = EnsureMonster(catalog, 1102u, "Elite Shadow Mage [精英]");
            m1102.Prefab = m1002.Prefab;
            m1102.Scale = m1102.Prefab == turret ? 3.2f : 2.85f;
            m1102.HpBarHeight = m1102.Prefab == turret ? 5.6f : 6.2f;
            m1102.TintColor = new Color(1.0f, 0.62f, 0.16f, 1f);
            m1102.SpeedParam = "Speed";
            m1102.HitTrigger = m1002.HitTrigger;
            m1102.AttackTrigger = "Attack";
            m1102.CastTrigger = "Cast";
            m1102.DeadBool = "Dead";
            m1102.HitVfxPrefab = vfxHit;
            m1102.DeathVfxPrefab = vfxExplosion;
            m1102.AttackSfx = sfxTurretAtk;
            m1102.HitSfx = sfxHit2;
            m1102.DeathSfx = sfxTurretDie;

            var m2001 = EnsureMonster(catalog, 2001u, "Ruin Guardian [BOSS]");
            m2001.Prefab = lunaBoss ?? FindFirstPrefab(new[] { "FootmanPBR", "FootmanHP", "GolemPBR" }, null) ?? hoverBot;
            m2001.Scale = m2001.Prefab == hoverBot ? 3.6f : 2.65f;
            m2001.HpBarHeight = m2001.Prefab == hoverBot ? 6.2f : 5.6f;
            m2001.SpeedParam = m2001.Prefab == hoverBot ? "MoveSpeed" : "Speed";
            m2001.HitTrigger = m2001.Prefab == hoverBot ? "OnDamaged" : "Hit";
            m2001.AttackTrigger = "Attack";
            m2001.CastTrigger = "Cast";
            m2001.DeadBool = "Dead";
            m2001.HitVfxPrefab = vfxHit;
            m2001.DeathVfxPrefab = vfxExplosion;
            m2001.AttackSfx = sfxHoverAtk;
            m2001.HitSfx = sfxHit2;
            m2001.DeathSfx = sfxTurretDie;

            // Bind Skills with native URP Cartoon FX Remaster prefabs
            var s101 = EnsureSkill(catalog, 101u, "Sword Wave");
            s101.DisplayName = "Sword Wave";
            s101.Range = 12.0f;
            s101.Radius = 12.0f;
            s101.ProjectileSpeed = 28.0f;
            s101.AccentColor = new Color(1f, 0.72f, 0.18f, 1f);
            s101.CastVfxPrefab = vfxSlash;
            s101.ImpactVfxPrefab = cfxrGroundHit;
            s101.HitVfxPrefab = cfxrFireHit ?? vfxHit;
            s101.QuickCastVfxPrefab = cfxrPlainTrail;
            s101.QuickHitVfxPrefab = cfxrPlainHit ?? vfxHit;
            s101.CastSfx = sfxSlash;
            s101.HitSfx = sfxHit1;

            var s102 = EnsureSkill(catalog, 102u, "Frost Nova Lance");
            s102.DisplayName = "Frost Nova Lance";
            s102.Range = 28.0f;
            s102.Radius = 6.0f;
            s102.ProjectileSpeed = 30.0f;
            s102.AccentColor = new Color(0.25f, 0.85f, 1.0f, 1f);
            s102.CastVfxPrefab = cfxrMagicAura;
            s102.ImpactVfxPrefab = cfxrIceBurst ?? cfxrBlueImpact ?? vfxSlash;
            s102.HitVfxPrefab = cfxrIceHit ?? vfxHit;
            s102.CastSfx = sfxTurretAtk;
            s102.HitSfx = sfxHit2;

            var s103 = EnsureSkill(catalog, 103u, "Whirlwind");
            s103.DisplayName = "Whirlwind";
            s103.CooldownSec = 4.5f;
            s103.Range = 6.5f;
            s103.Radius = 6.5f;
            s103.AccentColor = new Color(0.32f, 0.85f, 1f, 1f);
            s103.CastVfxPrefab = vfxWhirl;
            s103.ImpactVfxPrefab = cfxrBlueImpact;
            s103.HitVfxPrefab = cfxrElecHit ?? cfxrIceHit ?? vfxHit;
            s103.CastSfx = sfxWhirl;
            s103.HitSfx = sfxHit2;

            var cfxrSun = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Fire/CFXR4 Sun.prefab");
            var cfxrWwExpl = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Explosions/CFXR2 WW Explosion.prefab");
            var cfxrExplSmoke = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Explosions/CFXR Explosion Smoke 2 Solo (HDR).prefab");
            var cfxrFirewall = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Fire/CFXR2 Firewall A.prefab");

            var s104 = EnsureSkill(catalog, 104u, "Starfall Meteor");
            s104.DisplayName = "Starfall Meteor";
            s104.HotkeyLabel = "4";
            s104.CooldownSec = 3.0f;
            s104.MpCost = 15;
            s104.Range = 32.0f;
            s104.Radius = 6.5f;
            s104.ProjectileSpeed = 36.0f;
            s104.AccentColor = new Color(1.0f, 0.38f, 0.12f, 1f);
            s104.CastVfxPrefab = cfxrMagicAura;
            s104.ProjectilePrefab = cfxrSun;
            s104.ImpactVfxPrefab = cfxrFireExpl ?? vfxExplosion;
            s104.HitVfxPrefab = cfxrWwExpl ?? cfxrFireExpl;
            s104.QuickCastVfxPrefab = cfxrExplSmoke;
            s104.QuickHitVfxPrefab = cfxrFirewall;
            s104.CastSfx = sfxWhirl;
            s104.HitSfx = sfxTurretDie;

            // Skill 105: Thunder Nova (Blue Electric Burst Ring + Electrified Surge + Sparks Rain)
            var cfxrElectrified = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Electric/CFXR Electrified 3.prefab");
            var cfxrSparksRain = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Electric/CFXR2 Sparks Rain.prefab");
            var s105 = EnsureSkill(catalog, 105u, "Thunder Nova");
            s105.DisplayName = "Thunder Nova";
            s105.HotkeyLabel = "5";
            s105.CooldownSec = 4.0f;
            s105.MpCost = 18;
            s105.Range = 8.5f;
            s105.Radius = 8.5f;
            s105.ProjectileSpeed = 0f;
            s105.AccentColor = new Color(0.24f, 0.72f, 1.0f, 1f);
            s105.CastVfxPrefab = cfxrElecHit ?? cfxrBlueImpact;
            s105.ImpactVfxPrefab = cfxrElectrified ?? cfxrBlueImpact;
            s105.ProjectilePrefab = cfxrSparksRain;
            s105.HitVfxPrefab = cfxrBlueImpact ?? cfxrElecHit ?? vfxHit;
            s105.PlayerAnimTrigger = "Attack3";
            s105.CastSfx = sfxWhirl;
            s105.HitSfx = sfxHit2;

            // Skill 106: Soul Eruption (Souls Escape + Skull Head + Crimson Blood Splash)
            var cfxrSoulsEscape = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Eerie/CFXR2 Souls Escape.prefab");
            var cfxrPoisonCloud = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Misc/CFXR2 Poison Cloud.prefab");
            var cfxrBloodSplash = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Liquids/CFXR2 Blood Shape Splash.prefab");
            var cfxrBloodDir = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Liquids/CFXR2 Blood (Directional).prefab");
            var s106 = EnsureSkill(catalog, 106u, "Soul Eruption");
            s106.DisplayName = "Soul Eruption";
            s106.HotkeyLabel = "6";
            s106.CooldownSec = 5.0f;
            s106.MpCost = 20;
            s106.Range = 28.0f;
            s106.Radius = 6.5f;
            s106.ProjectileSpeed = 0f;
            s106.AccentColor = new Color(0.72f, 0.22f, 0.95f, 1f);
            s106.CastVfxPrefab = cfxrSoulsEscape ?? cfxrSkull;
            s106.ImpactVfxPrefab = cfxrSkull ?? cfxrSoulsEscape;
            s106.ProjectilePrefab = cfxrPoisonCloud;
            s106.HitVfxPrefab = cfxrBloodSplash ?? cfxrRedHit ?? vfxHit;
            s106.QuickCastVfxPrefab = cfxrBloodDir;
            s106.QuickHitVfxPrefab = cfxrRedHit ?? vfxHit;
            s106.PlayerAnimTrigger = "Attack2";
            s106.CastSfx = sfxTurretAtk;
            s106.HitSfx = sfxTurretDie;

            // Skill 107: Radiant Judgment (Golden Holy Starlight Ring + Falling Stars + Holy Shield)
            var cfxrHitLight = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Light/CFXR3 Hit Light B (Air).prefab");
            var cfxrLightGlow = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Light/CFXR3 LightGlow A (Loop).prefab");
            var cfxrFallingStars = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Magic Misc/CFXR4 Falling Stars.prefab");
            var cfxrFlash = AssetDatabase.LoadAssetAtPath<GameObject>(cfxr + "Misc/CFXR Flash.prefab");
            var s107 = EnsureSkill(catalog, 107u, "Radiant Judgment");
            s107.DisplayName = "Radiant Judgment";
            s107.HotkeyLabel = "7";
            s107.CooldownSec = 6.0f;
            s107.MpCost = 22;
            s107.Range = 30.0f;
            s107.Radius = 7.5f;
            s107.ProjectileSpeed = 0f;
            s107.AccentColor = new Color(1.0f, 0.86f, 0.22f, 1f);
            s107.CastVfxPrefab = cfxrHitLight ?? cfxrYellowHit;
            s107.ImpactVfxPrefab = cfxrLightGlow ?? cfxrHitLight;
            s107.ProjectilePrefab = cfxrFallingStars;
            s107.HitVfxPrefab = cfxrYellowHit ?? vfxHit;
            s107.QuickCastVfxPrefab = cfxrFlash;
            s107.PlayerAnimTrigger = "Attack2";
            s107.CastSfx = sfxWhirl;
            s107.HitSfx = sfxLoot;

            var s2001 = EnsureSkill(catalog, 2001u, "FlameShock");
            s2001.ImpactVfxPrefab = vfxExplosion;
            s2001.HitVfxPrefab = cfxrFireHit ?? vfxHit;
            s2001.CastSfx = sfxTurretDie;

            var s2101 = EnsureSkill(catalog, 2101u, "MonsterMelee");
            s2101.HitVfxPrefab = cfxrRedHit ?? vfxHit;

            var s2102 = EnsureSkill(catalog, 2102u, "MonsterBolt");
            s2102.ImpactVfxPrefab = cfxrSkull;
            s2102.HitVfxPrefab = cfxrRedHit ?? vfxHit;

            catalog.LootSfx = sfxLoot;
            catalog.PlayerHurtSfx = sfxHurt;
            catalog.BossWarningSfx = sfxBossWarn;
        }

        static MonsterVisualEntry EnsureMonster(CombatVisualCatalog catalog, uint id, string defaultName)
        {
            for (var i = 0; i < catalog.Monsters.Count; i++)
            {
                if (catalog.Monsters[i] != null && catalog.Monsters[i].TemplateId == id)
                    return catalog.Monsters[i];
            }
            var e = new MonsterVisualEntry { TemplateId = id, DisplayName = defaultName };
            catalog.Monsters.Add(e);
            return e;
        }

        static SkillVisualEntry EnsureSkill(CombatVisualCatalog catalog, uint id, string defaultName)
        {
            for (var i = 0; i < catalog.Skills.Count; i++)
            {
                if (catalog.Skills[i] != null && catalog.Skills[i].SkillId == id)
                    return catalog.Skills[i];
            }
            var e = new SkillVisualEntry { SkillId = id, DisplayName = defaultName };
            catalog.Skills.Add(e);
            return e;
        }

        static GameObject FindFirstPrefab(string[] searchTerms, string fallbackAssetPath)
        {
            if (searchTerms != null)
            {
                for (var i = 0; i < searchTerms.Length; i++)
                {
                    var guids = AssetDatabase.FindAssets($"{searchTerms[i]} t:Prefab");
                    for (var g = 0; g < guids.Length; g++)
                    {
                        var path = AssetDatabase.GUIDToAssetPath(guids[g]);
                        if (string.IsNullOrEmpty(path) || path.Contains("/FPS/"))
                            continue;
                        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        if (go != null)
                            return go;
                    }
                }
            }
            return string.IsNullOrEmpty(fallbackAssetPath)
                ? null
                : AssetDatabase.LoadAssetAtPath<GameObject>(fallbackAssetPath);
        }

        static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder))
                return;
            var parent = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
            var name = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
