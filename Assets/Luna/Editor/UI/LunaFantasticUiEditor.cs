using System;
using System.Collections.Generic;
using System.IO;
using Luna.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.Editor.UI
{
    /// <summary>
    /// FANTASTIC UI 自动化接入与校验菜单（幂等可重复执行，绝不修改第三方资源包原文件）。
    /// </summary>
    public static class LunaFantasticUiEditor
    {
        const string FantasticSpritesRoot = "Assets/MyIndie.Games/FantasticUI/Sprites";
        const string SkinAssetPath = "Assets/Luna/Resources/LunaUiSkin.asset";
        const string PrefabOutputDir = "Assets/Luna/Prefabs/UI/Common";

        [MenuItem("Luna/UI/Scan Fantastic Assets", false, 10)]
        public static void ScanFantasticAssets()
        {
            if (!AssetDatabase.IsValidFolder(FantasticSpritesRoot))
            {
                Debug.LogError("[LunaUI] 未找到 FANTASTIC UI 目录: " + FantasticSpritesRoot);
                return;
            }

            var guids = AssetDatabase.FindAssets("t:Sprite", new[] { FantasticSpritesRoot });
            var slicedCount = 0;
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null && sp.border != Vector4.zero)
                    slicedCount++;
            }

            Debug.Log($"[LunaUI] 扫描完成：共发现 {guids.Length} 个 FANTASTIC UI Sprite，其中 {slicedCount} 个包含九宫格切片边框。");
        }

        [MenuItem("Luna/UI/Legacy/Build Fantastic Theme", false, 20)]
        public static void BuildTheme()
        {
            EnsureFolder("Assets/Luna/Resources");
            var skin = AssetDatabase.LoadAssetAtPath<LunaUiSkin>(SkinAssetPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<LunaUiSkin>();
                AssetDatabase.CreateAsset(skin, SkinAssetPath);
            }

            var map = BuildSpriteNameLookup();
            Sprite Pick(string name) => map.TryGetValue(name, out var sp) ? sp : null;

            skin.window = Pick("Panel_WoodFrame");
            skin.button = Pick("Button_Wood");
            skin.primary = Pick("Button_Olive_Gilded");
            skin.danger = Pick("Button_Crimson_Gilded");
            skin.slot = Pick("Slot_Obsidian_Framed");
            skin.input = Pick("Tile_Leather");

            skin.panelParchment = Pick("Panel_Parchment");
            skin.panelEmerald = Pick("Panel_Emerald");
            skin.panelEmeraldSmall = Pick("Panel_Emerald_Small");
            skin.panelRunestone = Pick("Panel_Runestone");
            skin.tileWood = Pick("Tile_Wood");
            skin.tileLeather = Pick("Tile_Leather");
            skin.tileParchment = Pick("Tile_Parchment");

            skin.buttonDark = Pick("Button_Wood_Dark");
            skin.buttonLeather = Pick("Button_Leather");
            skin.buttonParchment = Pick("Button_Parchment");
            skin.buttonClose = Pick("Button_Crimson");
            skin.buttonOlive = Pick("Button_Olive");
            skin.buttonCrimson = Pick("Button_Crimson");

            skin.slotDeep = Pick("Slot_Obsidian_Deep");
            skin.slotGold = Pick("Slot_Emerald_Glow");
            skin.slotBone = Pick("Slot_Bone_Framed");
            skin.slotCrimson = Pick("Slot_Crimson_Inset");

            skin.barTrack = Pick("Track_Dark");
            skin.barHp = Pick("Bar_Fill_Red");
            skin.barMp = Pick("Bar_Fill_Blue");
            skin.barXp = Pick("Bar_Fill_Green");
            skin.barBoss = Pick("Bar_Ember");
            skin.barFrameThin = Pick("Bar_Gold_Thin");

            skin.labelWood = Pick("Label_Wood");
            skin.labelGold = Pick("Label_Gold");
            skin.labelParchment = Pick("Label_Parchment");
            skin.labelSlate = Pick("Label_Slate");
            skin.labelCrimson = Pick("Label_Crimson");
            skin.labelLeather = Pick("Label_Leather");

            skin.tooltipBg = Pick("Tooltip_Ink");
            skin.selectionFrame = Pick("Selection_Frame");
            skin.glowGold = Pick("Glow_Gold");
            skin.dividerGold = Pick("Divider_Gold");
            skin.ornamentHorizontal = Pick("Ornament_Horizontal");
            skin.shadowSoft = Pick("Shadow_Soft");
            skin.crossIcon = Pick("Cross");
            skin.checkmarkIcon = Pick("Checkmark");
            skin.diamondIcon = Pick("Diamond");
            skin.radialSoft = Pick("Radial_Soft");
            skin.roundedWhite = Pick("Rounded_White");
            skin.chevronLeftGold = Pick("Chevron_Left_Gold");
            skin.chevronRightGold = Pick("Chevron_Right_Gold");
            skin.toggleGold = Pick("Toggle_Gold");
            skin.toggleWood = Pick("Toggle_Wood");
            skin.handleBronze = Pick("Handle_Bronze");

            skin.iconBackpack = Pick("Backpack");
            skin.iconScroll = Pick("Scroll_Color");
            skin.iconRuneScroll = Pick("RuneScroll_Color");
            skin.iconCompass = Pick("Compass");
            skin.iconMap = Pick("TreasureMap_Color");
            skin.iconSwords = Pick("CrossedSwords_Color");
            skin.iconArrow = Pick("Arrow_Color");
            skin.iconHeart = Pick("Heart_Red");
            skin.iconCoins = Pick("Coins");
            skin.iconCoinPouch = Pick("CoinPouch_Color");
            skin.iconPortrait = Pick("Portrait_Hooded");
            skin.iconQuill = Pick("Quill_Color");
            skin.iconMedallion = Pick("Medallion_Color");
            skin.iconFeather = Pick("Feather_Magic");
            skin.iconDagger = Pick("Dagger_Color");
            skin.iconAxe = Pick("Axe_Color");
            skin.iconSpear = Pick("Spear_Color");
            skin.iconWarhammer = Pick("Warhammer");
            skin.iconSilhouetteWarrior = Pick("Silhouette_Warrior");
            skin.iconSilhouetteHuman = Pick("Silhouette_Human");

            EditorUtility.SetDirty(skin);
            AssetDatabase.SaveAssets();
            LunaTheme.ResetCache();
            Debug.Log("[LunaUI] 已自动更新皮肤配置: " + SkinAssetPath);
        }

        [MenuItem("Luna/UI/Build Prefabs", false, 30)]
        public static void BuildCommonPrefabs()
        {
            LunaTheme.ResetCache();
            var skin = LunaTheme.Skin;
            if (skin == null)
            {
                BuildTheme();
                skin = AssetDatabase.LoadAssetAtPath<LunaUiSkin>(SkinAssetPath);
            }
            LunaTheme.SetSkinForTest(skin);
            EnsureFolder(PrefabOutputDir);

            SaveTempPrefab("LunaWindowFrame", root =>
            {
                LunaUiFactory.CreateWindowFrame(root, "Window", "窗口标题", new Vector2(540f, 420f), null, out _);
            });
            SaveTempPrefab("LunaPrimaryButton", root =>
            {
                LunaUiFactory.CreateButton(root, "PrimaryButton", "确  定", LunaTheme.Part.Primary,
                    new Vector2(200f, 48f), null, 18);
            });
            SaveTempPrefab("LunaWoodButton", root =>
            {
                LunaUiFactory.CreateButton(root, "WoodButton", "按  钮", LunaTheme.Part.Button,
                    new Vector2(160f, 42f), null, 16);
            });
            SaveTempPrefab("LunaSkillSlot", root =>
            {
                LunaUiFactory.CreatePanel(root, "SkillSlot", LunaTheme.Part.Slot, new Vector2(76f, 76f), true);
            });
            SaveTempPrefab("LunaHpBar", root =>
            {
                LunaUiFactory.CreateBar(root, "HpBar", LunaTheme.Part.BarHp, new Vector2(240f, 24f), out _, out _, 13);
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[LunaUI] 通用 FANTASTIC UI Prefab 已幂等生成至: " + PrefabOutputDir);
        }

        [MenuItem("Luna/UI/Validate References", false, 40)]
        public static bool ValidateReferences()
        {
            var ok = true;
            LunaTheme.ResetCache();
            var skin = LunaTheme.Skin;
            if (skin == null)
            {
                Debug.LogError("[LunaUI] 缺失 LunaUiSkin.asset: " + SkinAssetPath);
                return false;
            }

            var fields = typeof(LunaUiSkin).GetFields();
            var nullCount = 0;
            foreach (var f in fields)
            {
                if (f.FieldType != typeof(Sprite))
                    continue;
                var val = f.GetValue(skin) as Sprite;
                if (val == null && !(f.Name == nameof(LunaUiSkin.passwordIcon) && skin.name == "LunaUiSkin"))
                {
                    Debug.LogError($"[LunaUI] LunaUiSkin 字段缺失引用: {f.Name}");
                    nullCount++;
                    ok = false;
                }
            }

            var eventSystems = UnityEngine.Object.FindObjectsOfType<EventSystem>(true);
            if (eventSystems.Length > 1)
            {
                Debug.LogWarning($"[LunaUI] 当前场景存在 {eventSystems.Length} 个 EventSystem，建议保留唯一实例。");
            }

            if (ok)
                Debug.Log($"[LunaUI] 校验通过：{fields.Length} 个 Sprite 字段引用完整，无缺失资源。");
            else
                Debug.LogError($"[LunaUI] 校验发现 {nullCount} 个空引用，请检查当前皮肤和对应的商店资源。");
            return ok;
        }

        [MenuItem("Luna/UI/Validate All", false, 50)]
        public static void ValidateAll()
        {
            ValidateReferences();
        }

        static Dictionary<string, Sprite> BuildSpriteNameLookup()
        {
            var dict = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            var guids = AssetDatabase.FindAssets("t:Sprite", new[] { FantasticSpritesRoot });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null)
                    dict[sp.name] = sp;
            }
            return dict;
        }

        static void SaveTempPrefab(string prefabName, Action<Transform> buildChild)
        {
            var holder = new GameObject(prefabName + "_Holder");
            try
            {
                buildChild(holder.transform);
                var target = holder.transform.childCount > 0 ? holder.transform.GetChild(0).gameObject : holder;
                var path = Path.Combine(PrefabOutputDir, prefabName + ".prefab").Replace('\\', '/');
                PrefabUtility.SaveAsPrefabAsset(target, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;
            var parts = assetFolderPath.Split('/');
            var cur = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
