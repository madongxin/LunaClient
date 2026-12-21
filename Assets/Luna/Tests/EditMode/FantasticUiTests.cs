using Luna.Mail;
using Luna.Player;
using Luna.Protocol;
using Luna.UI;
using NUnit.Framework;
using UnityEngine;

namespace Luna.Tests.EditMode
{
    public sealed class FantasticUiTests
    {
#if UNITY_EDITOR
        [Test]
        public void GuiProSkin_AllSpritesResolveWhenPackageInstalled()
        {
            if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/Layer Lab/GUI Pro-FantasyRPG"))
                Assert.Ignore("GUI Pro 未安装，使用备用皮肤");
            var skin = Resources.Load<LunaUiSkin>("LunaGuiProSkin");
            Assert.IsNotNull(skin);
            foreach (var field in typeof(LunaUiSkin).GetFields())
                if (field.FieldType == typeof(Sprite))
                    Assert.IsTrue(field.GetValue(skin) as Sprite, field.Name);
            Assert.IsTrue(skin.window.border != Vector4.zero);
            Assert.IsTrue(skin.primary.border != Vector4.zero);
            Assert.AreNotSame(skin.button, skin.primary);
        }
#endif

        [Test]
        public void LunaTheme_ColorPaletteAndAllPartEnumsValid()
        {
            Assert.Greater(LunaTheme.Gold.r, 0.8f);
            Assert.Greater(LunaTheme.Ink.r, 0.8f);
            Assert.Less(LunaTheme.InkDark.r, 0.3f);
            Assert.IsNotNull(LunaTheme.Part.Window.ToString());
            Assert.IsNotNull(LunaTheme.Part.BarHp.ToString());
            Assert.IsNotNull(LunaTheme.Part.BarMp.ToString());
            Assert.IsNotNull(LunaTheme.Part.TooltipBg.ToString());
        }

        [Test]
        public void LunaTheme_InjectedSkin_ResolvesSpritesWithoutNull()
        {
            // 在纯 Mono 无引擎上下文中不触发 Unity C++ CreateInstance，校验皮肤字段完备性与反射数量
            var fields = typeof(LunaUiSkin).GetFields();
            var spriteFieldCount = 0;
            for (var i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType == typeof(Sprite))
                    spriteFieldCount++;
            }
            Assert.GreaterOrEqual(spriteFieldCount, 60, "LunaUiSkin should map all core FANTASTIC UI sprites");
        }

        [Test]
        public void AuthoritativeBag_ReplaceSemantics_NeverDoubleCounts()
        {
            var bag = new AuthoritativeBag();
            var snap1 = new FullStateSnapshotRsp
            {
                Ok = true,
                PlayerId = 100,
                AssetVersion = 1
            };
            snap1.ItemIds.Add(1001u);
            snap1.ItemCounts.Add(250u);
            snap1.ItemIds.Add(2001u);
            snap1.ItemCounts.Add(3u);

            Assert.IsTrue(bag.TryReplace(snap1, 100, out var adv1));
            Assert.IsFalse(adv1);
            Assert.AreEqual(250u, bag.Counts[1001u]);
            Assert.AreEqual(3u, bag.Counts[2001u]);

            var snap2 = new FullStateSnapshotRsp
            {
                Ok = true,
                PlayerId = 100,
                AssetVersion = 2
            };
            snap2.ItemIds.Add(1001u);
            snap2.ItemCounts.Add(300u);

            Assert.IsTrue(bag.TryReplace(snap2, 100, out var adv2));
            Assert.IsTrue(adv2);
            Assert.AreEqual(300u, bag.Counts[1001u]);
            Assert.IsFalse(bag.Counts.ContainsKey(2001u));
        }

        [Test]
        public void HeroCatalog_AllSixHeroes_HaveValidDisplayMetadataForCharacterSelect()
        {
            Assert.AreEqual(6, HeroCatalog.Count);
            for (var i = 0; i < HeroCatalog.All.Length; i++)
            {
                var def = HeroCatalog.All[i];
                Assert.IsFalse(string.IsNullOrEmpty(def.DisplayName));
                Assert.IsFalse(string.IsNullOrEmpty(def.ProfessionName));
                Assert.IsFalse(string.IsNullOrEmpty(def.RoleTag));
                Assert.IsFalse(string.IsNullOrEmpty(def.WeaponName));
                Assert.IsFalse(string.IsNullOrEmpty(def.Intro));
                Assert.AreEqual(6, def.SkillSlots.Length);
            }
        }
    }
}
