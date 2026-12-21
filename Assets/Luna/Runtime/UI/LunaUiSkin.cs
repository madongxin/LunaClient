using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 统一 GUI Pro 美术资源皮肤配置（ScriptableObject）。
    /// 仅保存只读 Sprite 引用，优先加载 LunaGuiProSkin，保留 LunaUiSkin 供回退。
    /// 不修改第三方原始包文件。
    /// </summary>
    [CreateAssetMenu(menuName = "Luna/UI Skin", fileName = "LunaUiSkin")]
    public sealed class LunaUiSkin : ScriptableObject
    {
        [Header("Core Legacy Slots (Backward Compatible)")]
        public Sprite window;
        public Sprite button;
        public Sprite primary;
        public Sprite danger;
        public Sprite slot;
        public Sprite input;

        [Header("Panels & Tiles")]
        public Sprite panelParchment;
        public Sprite panelEmerald;
        public Sprite panelEmeraldSmall;
        public Sprite panelRunestone;
        public Sprite tileWood;
        public Sprite tileLeather;
        public Sprite tileParchment;

        [Header("Buttons")]
        public Sprite buttonDark;
        public Sprite buttonLeather;
        public Sprite buttonParchment;
        public Sprite buttonClose;
        public Sprite buttonOlive;
        public Sprite buttonCrimson;

        [Header("Slots")]
        public Sprite slotDeep;
        public Sprite slotGold;
        public Sprite slotBone;
        public Sprite slotCrimson;

        [Header("Bars")]
        public Sprite barTrack;
        public Sprite barHp;
        public Sprite barMp;
        public Sprite barXp;
        public Sprite barBoss;
        public Sprite barFrameThin;

        [Header("Labels & Headers")]
        public Sprite labelWood;
        public Sprite labelGold;
        public Sprite labelParchment;
        public Sprite labelSlate;
        public Sprite labelCrimson;
        public Sprite labelLeather;

        [Header("Widgets & Decorations")]
        public Sprite tooltipBg;
        public Sprite selectionFrame;
        public Sprite glowGold;
        public Sprite dividerGold;
        public Sprite ornamentHorizontal;
        public Sprite shadowSoft;
        public Sprite crossIcon;
        public Sprite checkmarkIcon;
        public Sprite diamondIcon;
        public Sprite radialSoft;
        public Sprite roundedWhite;
        public Sprite chevronLeftGold;
        public Sprite chevronRightGold;
        public Sprite toggleGold;
        public Sprite toggleWood;
        public Sprite handleBronze;

        [Header("Icons")]
        public Sprite iconBackpack;
        public Sprite iconScroll;
        public Sprite iconRuneScroll;
        public Sprite iconCompass;
        public Sprite iconMap;
        public Sprite iconSwords;
        public Sprite iconArrow;
        public Sprite iconHeart;
        public Sprite iconCoins;
        public Sprite iconCoinPouch;
        public Sprite iconPortrait;
        public Sprite iconQuill;
        public Sprite iconMedallion;
        public Sprite iconFeather;
        public Sprite iconDagger;
        public Sprite iconAxe;
        public Sprite iconSpear;
        public Sprite iconWarhammer;
        public Sprite iconSilhouetteWarrior;
        public Sprite iconSilhouetteHuman;
        public Sprite passwordIcon;
    }

    /// <summary>
    /// 全局皮肤访问与 uGUI / IMGUI 双栈适配中心。
    /// - uGUI 直接使用 主题九宫格 Sprite（完整兼容 SpriteAtlas / packed Sprite）。
    /// - IMGUI（仅保留给开发者 F2 调试面板）保留安全纹理回退。
    /// </summary>
    public static class LunaTheme
    {
        public enum Part
        {
            Window,
            Button,
            Primary,
            Danger,
            Slot,
            Input,
            PanelParchment,
            PanelEmerald,
            PanelEmeraldSmall,
            PanelRunestone,
            TileWood,
            TileLeather,
            TileParchment,
            ButtonDark,
            ButtonLeather,
            ButtonParchment,
            ButtonClose,
            SlotDeep,
            SlotGold,
            SlotBone,
            SlotCrimson,
            BarTrack,
            BarHp,
            BarMp,
            BarXp,
            BarBoss,
            LabelWood,
            LabelGold,
            LabelParchment,
            LabelSlate,
            LabelCrimson,
            LabelLeather,
            TooltipBg,
            SelectionFrame,
            GlowGold,
            DividerGold,
            OrnamentHorizontal,
            ShadowSoft,
            RoundedWhite
        }

        static readonly Sprite[] ImguiFallbacks = new Sprite[6];
        static readonly GUIStyle[] ImguiFrames = new GUIStyle[6];
        static readonly Color32[] FallbackTones =
        {
            new Color32(40, 31, 28, 249),
            new Color32(100, 64, 39, 255),
            new Color32(28, 99, 84, 255),
            new Color32(130, 47, 36, 255),
            new Color32(58, 49, 44, 255),
            new Color32(31, 24, 22, 255)
        };

        // 月光营地：靛蓝底、象牙白正文、金色主操作
        public static readonly Color Ink = new Color32(248, 249, 255, 255);
        public static readonly Color InkDark = new Color32(56, 31, 22, 255);
        public static readonly Color InkMuted = new Color32(191, 199, 230, 255);
        public static readonly Color Gold = new Color32(255, 214, 122, 255);
        public static readonly Color GoldSoft = new Color32(255, 223, 158, 255);
        public static readonly Color Emerald = new Color32(118, 226, 156, 255);
        public static readonly Color Crimson = new Color32(255, 125, 145, 255);
        public static readonly Color Azure = new Color32(118, 198, 255, 255);
        public static readonly Color ShadowColor = new Color(0.03f, 0.02f, 0.12f, 0.72f);

        static LunaUiSkin _skin;
        static bool _loaded;
        static Font _uiFont;

        public static LunaUiSkin Skin
        {
            get
            {
                if (!_loaded)
                {
                    // 商店资源独立安装。缺少核心精灵时整套回退，避免空白窗口。
                    _skin = Resources.Load<LunaUiSkin>("LunaGuiProSkin");
                    if (_skin == null || !_skin.window || !_skin.button || !_skin.primary || !_skin.input)
                        _skin = Resources.Load<LunaUiSkin>("LunaUiSkin");
                    _loaded = true;
                }
                return _skin;
            }
        }

        /// <summary>测试或热重载皮肤时允许注入外部 Skin 实例。</summary>
        public static void SetSkinForTest(LunaUiSkin skin)
        {
            _skin = skin;
            _loaded = true;
        }

        /// <summary>重置皮肤缓存（仅用于 Editor 重新生成后刷新）。</summary>
        public static void ResetCache()
        {
            _skin = null;
            _loaded = false;
        }

        /// <summary>
        /// 返回带完整中文动态字形支持的字体（LegacyRuntime.ttf / Arial.ttf，自动命中 Windows 中文字库）。
        /// </summary>
        public static Font UiFont
        {
            get
            {
                if (_uiFont != null)
                    return _uiFont;
                // 优先选用本机中文 UI 字体，避免打包系统字体文件。
                _uiFont = Font.CreateDynamicFontFromOSFont(new[]
                {
                    "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Arial"
                }, 18);
                if (_uiFont == null)
                    _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_uiFont == null)
                    _uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
                return _uiFont;
            }
        }

        /// <summary>
        /// 获取用于 uGUI 的主题 Sprite（不做 packed 过滤，完整支持图集与九宫格）。
        /// </summary>
        public static Sprite GetSprite(Part part)
        {
            var s = Skin;
            if (s != null)
            {
                var found = part switch
                {
                    Part.Window => s.window,
                    Part.Button => s.button,
                    Part.Primary => s.primary,
                    Part.Danger => s.danger,
                    Part.Slot => s.slot,
                    Part.Input => s.input,
                    Part.PanelParchment => s.panelParchment,
                    Part.PanelEmerald => s.panelEmerald,
                    Part.PanelEmeraldSmall => s.panelEmeraldSmall,
                    Part.PanelRunestone => s.panelRunestone,
                    Part.TileWood => s.tileWood,
                    Part.TileLeather => s.tileLeather,
                    Part.TileParchment => s.tileParchment,
                    Part.ButtonDark => s.buttonDark,
                    Part.ButtonLeather => s.buttonLeather,
                    Part.ButtonParchment => s.buttonParchment,
                    Part.ButtonClose => s.buttonClose,
                    Part.SlotDeep => s.slotDeep,
                    Part.SlotGold => s.slotGold,
                    Part.SlotBone => s.slotBone,
                    Part.SlotCrimson => s.slotCrimson,
                    Part.BarTrack => s.barTrack,
                    Part.BarHp => s.barHp,
                    Part.BarMp => s.barMp,
                    Part.BarXp => s.barXp,
                    Part.BarBoss => s.barBoss,
                    Part.LabelWood => s.labelWood,
                    Part.LabelGold => s.labelGold,
                    Part.LabelParchment => s.labelParchment,
                    Part.LabelSlate => s.labelSlate,
                    Part.LabelCrimson => s.labelCrimson,
                    Part.LabelLeather => s.labelLeather,
                    Part.TooltipBg => s.tooltipBg,
                    Part.SelectionFrame => s.selectionFrame,
                    Part.GlowGold => s.glowGold,
                    Part.DividerGold => s.dividerGold,
                    Part.OrnamentHorizontal => s.ornamentHorizontal,
                    Part.ShadowSoft => s.shadowSoft,
                    Part.RoundedWhite => s.roundedWhite,
                    _ => s.window
                };
                if (found != null)
                    return found;
            }

            // 仅在 Skin 尚未构建或单张缺失时降级
            var idx = (int)part;
            if (idx >= 0 && idx < 6)
                return GetFallbackSprite(idx);
            return GetFallbackSprite(0);
        }

        public static void Apply(Image image, Part part, Image.Type imageType = Image.Type.Sliced)
        {
            if (image == null)
                return;
            var sprite = GetSprite(part);
            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? imageType : Image.Type.Simple;
            // GUI Pro 的进度填充和底板共用中性九宫格，按用途着色。
            image.color = part switch
            {
                Part.BarTrack => new Color32(45, 40, 66, 255),
                Part.BarHp => new Color32(255, 74, 100, 255),
                Part.BarMp => new Color32(49, 187, 255, 255),
                Part.BarXp => Gold,
                Part.BarBoss => new Color32(231, 79, 203, 255),
                Part.LabelLeather or Part.ButtonLeather => new Color32(131, 142, 190, 255),
                Part.TileWood => new Color32(59, 59, 93, 255),
                Part.TileLeather => new Color32(42, 43, 71, 255),
                Part.TileParchment or Part.PanelParchment or Part.LabelParchment => new Color32(243, 235, 216, 255),
                Part.DividerGold => Gold,
                _ => Color.white
            };
            image.pixelsPerUnitMultiplier = part == Part.Window ? 1.35f : 2.25f;
        }

        public static void ApplyButton(Button button, Part part)
        {
            if (button == null)
                return;
            var img = button.GetComponent<Image>();
            if (img != null)
                Apply(img, part);
            // 动态切换页签或危险操作时同步前景色，避免金底白字。
            if (part == Part.Primary || part == Part.ButtonDark || part == Part.Danger)
            {
                var label = button.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.color = part == Part.Primary ? InkDark : Ink;
                    if (label.TryGetComponent<Shadow>(out var shadow))
                        shadow.enabled = part != Part.Primary;
                }
            }
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.12f, 1.08f, 0.96f, 1f),
                pressedColor = new Color(0.78f, 0.72f, 0.64f, 1f),
                selectedColor = new Color(1.06f, 1.02f, 0.92f, 1f),
                disabledColor = new Color(0.48f, 0.46f, 0.44f, 0.72f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
        }

        /// <summary>按物品 ID 映射到最贴合语义的 主题图标。</summary>
        public static Sprite GetItemIcon(ulong itemId)
        {
            var s = Skin;
            if (s == null)
                return null;
            return itemId switch
            {
                1001UL => s.iconCoins != null ? s.iconCoins : s.iconCoinPouch,
                1002UL => s.diamondIcon != null ? s.diamondIcon : s.iconMedallion,
                2001UL => s.iconHeart != null ? s.iconHeart : s.iconScroll,
                2002UL => s.iconFeather != null ? s.iconFeather : s.iconRuneScroll,
                3001UL => s.iconSwords != null ? s.iconSwords : s.iconDagger,
                _ => s.iconCoinPouch != null ? s.iconCoinPouch : s.iconBackpack
            };
        }

        /// <summary>为剑士技能 101-107 匹配奇幻武器/符文图标（弓箭手 301-307 使用 BossRoom 专属图标）。</summary>
        public static Sprite GetWarriorSkillIcon(uint skillId)
        {
            var s = Skin;
            if (s == null)
                return null;
            return skillId switch
            {
                101u => s.iconSwords,
                102u => s.iconSpear,
                103u => s.iconAxe,
                104u => s.iconRuneScroll,
                105u => s.iconFeather,
                106u => s.iconDagger,
                107u => s.iconMedallion,
                _ => s.iconSwords
            };
        }

        // ---- IMGUI 兼容层（仅给开发者 F2 调试工具使用）----
        static Sprite GetFallbackSprite(int i)
        {
            if (ImguiFallbacks[i] != null)
                return ImguiFallbacks[i];
            return ImguiFallbacks[i] = CreateFallback(FallbackTones[i]);
        }

        static Sprite ResolveImgui(Part part)
        {
            var idx = Mathf.Clamp((int)part, 0, 5);
            var source = GetSprite(part);
            if (source != null && !source.packed && source.texture != null &&
                Mathf.Approximately(source.rect.width, source.texture.width) &&
                Mathf.Approximately(source.rect.height, source.texture.height))
                return source;
            return GetFallbackSprite(idx);
        }

        static Sprite CreateFallback(Color tone)
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[n * n];
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var a = Mathf.Min(x, n - 1 - x);
                var b = Mathf.Min(y, n - 1 - y);
                var d = Mathf.Min(a, b);
                var c = Color.Lerp(tone, Ink, y / 310f);
                if (d == 0 || d == 2) c = new Color32(51, 30, 17, 255);
                if (d == 1 || a + b == 8) c = Color.Lerp(new Color32(144, 90, 44, 255), Gold, y / 31f);
                if (a + b < 4) c = Color.clear;
                pixels[y * n + x] = c;
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100f,
                0, SpriteMeshType.FullRect, Vector4.one * 9f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        public static GUIStyle Style(GUIStyle style, Part part)
        {
            var sprite = ResolveImgui(part);
            var b = sprite.border;
            style.border = new RectOffset((int)b.x, (int)b.z, (int)b.w, (int)b.y);
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused })
            {
                state.background = sprite.texture;
                state.textColor = part == Part.Primary ? InkDark : Ink;
            }
            style.hover.textColor = part == Part.Primary ? InkDark : Gold;
            style.active.textColor = part == Part.Primary ? InkDark : Color.white;
            return style;
        }

        public static GUIStyle Frame(Part part)
        {
            var i = Mathf.Clamp((int)part, 0, 5);
            if (ImguiFrames[i] != null)
                return ImguiFrames[i];
            var style = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
            return ImguiFrames[i] = Style(style, part);
        }

        public static void Window(Rect rect)
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
                Frame(Part.Window).Draw(rect, GUIContent.none, false, false, false, false);
        }
    }
}
