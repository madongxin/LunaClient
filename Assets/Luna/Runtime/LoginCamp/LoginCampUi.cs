using System;
using System.Collections.Generic;
using Luna.Player;
using Luna.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    public enum CampVisualState
    {
        Boot,
        Opening,
        LoginIdle,
        CharacterOverview,
        CharacterFocus,
        EnteringWorld,
        Loading,
        InGame
    }

    /// <summary>
    /// 《LUNA WORLD · 月光营地》正式登录与沉浸式三角色选择 UI（复用 FANTASTIC UI + LunaUiRoot）：
    /// - 开场跳过提示 + 电影感淡入淡出转场幕布
    /// - 登录态：顶部带缓慢金色扫光的 LUNA WORLD · 月光营地标题 + 右侧奇幻木框登录面板（隐藏技术端口）
    /// - 选角态：底部三角色金框卡片（与 3D 点击选角双向同步）+ 右侧羊皮纸背景故事与真实技能图标展示 + [开始冒险]
    /// </summary>
    public sealed partial class LoginCampUi : MonoBehaviour
    {
        public Action OnSkipOpening;

        public Action OnBackToLogin;
        public Action<int> OnSelectHero;
        public Action<int> OnSelectServerPort;
        public Action<string> OnNicknameChanged;
        public Action OnStartAdventure;

        GameObject _root;

        // 转场幕布与加载提示
        CanvasGroup _curtainGroup;
        Image _curtainImage;
        GameObject _loadingCard;
        Text _loadingCardText;

        // 开场跳过提示
        GameObject _skipHintObj;

        // 登录态面板
        CanvasGroup _loginGroup;
        Image _logoShimmer;
        InputField _loginNickInput;
        Button _srvBtn1;
        Button _srvBtn2;
        Image _srvSel1;
        Image _srvSel2;
        Button _toCharSelectBtn;
        Button _quickEnterBtn;
        Text _loginStatusText;

        // 选角态面板
        CanvasGroup _charGroup;
        InputField _charNickInput;
        RawImage _heroPortraitRaw;
        Image _heroPortraitIcon;
        Text _heroTitleText;
        Text _heroRoleText;
        Text _heroLoreText;
        readonly List<SkillPreviewIcon> _skillIcons = new List<SkillPreviewIcon>(4);
        readonly List<BottomHeroCard> _bottomCards = new List<BottomHeroCard>(3);
        Button _startAdventureBtn;
        Text _startAdventureLabel;
        Text _charStatusText;

        sealed class SkillPreviewIcon
        {
            public RawImage CustomRaw;
            public Image FantasyIcon;
            public Text Hotkey;
            public HeroSkillSlot Slot;
        }

        sealed class BottomHeroCard
        {
            public int HeroId;
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image SelectionBorder;
            public Image Glow;
            public Button Button;
        }

        CampVisualState _state = CampVisualState.Boot;
        float _curtainTargetAlpha = 1f;
        Color _curtainTargetColor = Color.black;
        bool _syncingNick;

        static readonly Dictionary<string, Texture2D> IconCache = new Dictionary<string, Texture2D>();

        public void Build()
        {
            if (_root != null)
                return;

            var uiRoot = LunaUiRoot.Ensure();
            _root = new GameObject("MoonlitCampUiRoot", typeof(RectTransform));
            _root.transform.SetParent(uiRoot.WindowLayer, false);
            LunaUiFactory.Stretch(_root.GetComponent<RectTransform>());

            BuildLoginStageUi(_root.transform);
            BuildCharacterSelectStageUi(_root.transform);
            BuildRoster(_root.transform);
            BuildSkipHint(_root.transform);
            BuildTransitionCurtain(uiRoot.PopupLayer);
        }

        void OnDestroy()
        {
            if (_root != null)
            {
                Destroy(_root);
                _root = null;
            }
            if (_curtainGroup != null)
            {
                Destroy(_curtainGroup.gameObject);
                _curtainGroup = null;
            }
        }

        void BuildLoginStageUi(Transform parent)
        {
            var go = new GameObject("LoginStage", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            _loginGroup = go.GetComponent<CanvasGroup>();

            // 顶部 LUNA WORLD · 月光营地 奇幻标题徽章（偏左上方，留出中上天空完整展示明月与城堡）
            var logoPanel = LunaUiFactory.CreatePanel(go.transform, "GameLogoBanner",
                LunaTheme.Part.LabelWood, new Vector2(520f, 88f), raycast: false);
            LunaUiFactory.SetAnchorTopLeft(logoPanel, 46f, -24f, 520f, 88f);

            _logoShimmer = LunaUiFactory.CreateSpriteImage(logoPanel, "LogoShimmer",
                LunaTheme.Skin?.glowGold, false);
            _logoShimmer.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _logoShimmer.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _logoShimmer.rectTransform.sizeDelta = new Vector2(220f, 88f);
            _logoShimmer.color = new Color(1f, 0.88f, 0.48f, 0.22f);

            var title = LunaUiFactory.CreateText(logoPanel, "LogoTitle", "L U N A   W O R L D",
                32, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(title.rectTransform, 14f, 28f, 14f, 6f);

            var sub = LunaUiFactory.CreateText(logoPanel, "LogoSubtitle", "月  光  营  地   ·   Moonlit Camp",
                15, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Ink);
            LunaUiFactory.SetAnchorBottomCenter(sub.rectTransform, 0f, 10f, 460f, 24f);

            if (LunaTheme.Skin != null && LunaTheme.Skin.ornamentHorizontal != null)
            {
                var orn = LunaUiFactory.CreateSpriteImage(go.transform, "LogoOrnament",
                    LunaTheme.Skin.ornamentHorizontal, false);
                LunaUiFactory.SetAnchorTopLeft(orn.rectTransform, 116f, -114f, 380f, 18f);
                orn.preserveAspect = true;
            }

            // 右侧奇幻木框登录面板（不遮挡左侧篝火与三名英雄）
            var panel = LunaUiFactory.CreatePanel(go.transform, "LoginPanel",
                LunaTheme.Part.Window, new Vector2(436f, 506f), raycast: true);
            panel.anchorMin = new Vector2(1f, 0.5f);
            panel.anchorMax = new Vector2(1f, 0.5f);
            panel.pivot = new Vector2(1f, 0.5f);
            panel.anchoredPosition = new Vector2(-56f, -10f);

            var hdr = LunaUiFactory.CreatePanel(panel, "Header", LunaTheme.Part.LabelWood,
                new Vector2(310f, 44f), false);
            LunaUiFactory.SetAnchorTopCenter(hdr, 0f, -18f, 310f, 44f);
            var hdrTxt = LunaUiFactory.CreateText(hdr, "Text", "冒 险 者 登 录",
                20, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(hdrTxt.rectTransform, 8f, 2f, 8f, 2f);

            var div = LunaUiFactory.CreateSpriteImage(panel, "Div", LunaTheme.Skin?.dividerGold, false);
            LunaUiFactory.SetAnchorTopCenter(div.rectTransform, 0f, -72f, 376f, 4f);

            var accLabel = LunaUiFactory.CreateText(panel, "AccLabel", "数字账号  ·  新用户填密码后点击注册", 14, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(accLabel.rectTransform, 30f, -88f, 376f, 24f);

            _loginNickInput = LunaUiFactory.CreateInputField(panel, "NickInput", "数字账号（注册时无需填写）",
                new Vector2(376f, 44f), false, 16);
            LunaUiFactory.SetAnchorTopCenter(_loginNickInput.GetComponent<RectTransform>(), 0f, -116f, 376f, 44f);
            _loginNickInput.characterLimit = 20;
            _loginNickInput.contentType = InputField.ContentType.IntegerNumber;
            _password = LunaUiFactory.CreateInputField(panel,"Password","密码（至少 6 位）",
                new Vector2(376,42),true,16);
            _password.characterLimit = 64;
            LunaUiFactory.SetAnchorTopCenter(_password.GetComponent<RectTransform>(),0,-168,376,42);
            ActionButton(panel,"注册并获取账号",30,345,182,() => OnAuthenticate?.Invoke(true,false));

            var srvLabel = LunaUiFactory.CreateText(panel, "SrvLabel", "冒险区服", 14, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(srvLabel.rectTransform, 30f, -211f, 240f, 24f);

            _srvBtn1 = LunaUiFactory.CreateButton(panel, "Srv1", "晨曦一区 · 流畅",
                LunaTheme.Part.ButtonDark, new Vector2(182f, 44f), () => OnSelectServerPort?.Invoke(8081), 14);
            LunaUiFactory.SetAnchorTopLeft(_srvBtn1.GetComponent<RectTransform>(), 30f, -235f, 182f, 44f);
            _srvSel1 = LunaUiFactory.CreateSpriteImage(_srvBtn1.transform, "Sel", LunaTheme.Skin?.selectionFrame, false);
            LunaUiFactory.Stretch(_srvSel1.rectTransform, -2f, -2f, -2f, -2f);

            _srvBtn2 = LunaUiFactory.CreateButton(panel, "Srv2", "星辉二区 · 流畅",
                LunaTheme.Part.ButtonDark, new Vector2(182f, 44f), () => OnSelectServerPort?.Invoke(8083), 14);
            LunaUiFactory.SetAnchorTopRight(_srvBtn2.GetComponent<RectTransform>(), -30f, -235f, 182f, 44f);
            _srvSel2 = LunaUiFactory.CreateSpriteImage(_srvBtn2.transform, "Sel", LunaTheme.Skin?.selectionFrame, false);
            LunaUiFactory.Stretch(_srvSel2.rectTransform, -2f, -2f, -2f, -2f);

            // 先验证账号，收到列表后才展示可用存档。
            _toCharSelectBtn = LunaUiFactory.CreateButton(panel, "SelectHeroBtn", "登 录 账 号",
                LunaTheme.Part.Primary, new Vector2(376f, 56f), SubmitLogin, 19);
            LunaUiFactory.SetAnchorTopCenter(_toCharSelectBtn.GetComponent<RectTransform>(), 0f, -284f, 376f, 56f);

            // 旧游客沿用设备身份；新游客使用本机凭证。
            _quickEnterBtn = LunaUiFactory.CreateButton(panel, "QuickEnterBtn", "游客登录",
                LunaTheme.Part.Button, new Vector2(182f, 44f), () => OnAuthenticate?.Invoke(true,true), 16);
            LunaUiFactory.SetAnchorTopCenter(_quickEnterBtn.GetComponent<RectTransform>(), 96f, -345f, 182f, 44f);

            _loginStatusText = LunaUiFactory.CreateText(panel, "StatusText", "点击营地中的英雄，也可直接聚焦查看",
                13, FontStyle.Normal, TextAnchor.MiddleCenter, LunaTheme.InkMuted);
            LunaUiFactory.SetAnchorTopCenter(_loginStatusText.rectTransform, 0f, -408f, 376f, 64f);

            // 左下角版本信息 & 营地提示
            var ver = LunaUiFactory.CreateText(go.transform, "VersionText",
                "LUNA WORLD · Moonlit Camp  |  点击 3D 英雄可直接聚焦  |  F2 开发者联调",
                12, FontStyle.Normal, TextAnchor.LowerLeft, new Color(0.82f, 0.86f, 0.94f, 0.72f));
            LunaUiFactory.SetAnchorBottomLeft(ver.rectTransform, 26f, 18f, 620f, 24f);
        }

        void BuildCharacterSelectStageUi(Transform parent)
        {
            var go = new GameObject("CharacterSelectStage", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            _charGroup = go.GetComponent<CanvasGroup>();

            // 左上 [返回登录] 按钮（加宽避免文字裁切）
            var backBtn = LunaUiFactory.CreateButton(go.transform, "BackToLoginBtn", "返回角色列表",
                LunaTheme.Part.Button, new Vector2(188f, 44f), () => OnBackToLogin?.Invoke(), 14);
            LunaUiFactory.SetAnchorTopLeft(backBtn.GetComponent<RectTransform>(), 28f, -22f, 188f, 44f);

            // 顶部居中标题牌（微偏左避开城堡主塔）
            var topTag = LunaUiFactory.CreatePanel(go.transform, "SelectHeaderTag",
                LunaTheme.Part.LabelWood, new Vector2(268f, 44f), false);
            LunaUiFactory.SetAnchorTopCenter(topTag, -140f, -20f, 268f, 44f);
            var topTxt = LunaUiFactory.CreateText(topTag, "Txt", "选 择 你 的 英 雄", 19, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(topTxt.rectTransform);

            // 右侧角色详情与技能展示木框（Panel_WoodFrame + Panel_Parchment）
            var rightPanel = LunaUiFactory.CreatePanel(go.transform, "HeroInfoPanel",
                LunaTheme.Part.Window, new Vector2(448f, 608f), raycast: true);
            rightPanel.anchorMin = new Vector2(1f, 0.5f);
            rightPanel.anchorMax = new Vector2(1f, 0.5f);
            rightPanel.pivot = new Vector2(1f, 0.5f);
            rightPanel.anchoredPosition = new Vector2(-46f, 18f);

            // 角色头像槽 + 标题
            var pSlot = LunaUiFactory.CreatePanel(rightPanel, "PortraitSlot", LunaTheme.Part.SlotBone,
                new Vector2(82f, 82f), false);
            LunaUiFactory.SetAnchorTopLeft(pSlot, 26f, -24f, 82f, 82f);

            var rawGo = new GameObject("PortraitRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(pSlot, false);
            LunaUiFactory.Stretch(rawGo.GetComponent<RectTransform>(), 7f, 7f, 7f, 7f);
            _heroPortraitRaw = rawGo.GetComponent<RawImage>();
            _heroPortraitRaw.raycastTarget = false;

            _heroPortraitIcon = LunaUiFactory.CreateSpriteImage(pSlot, "PortraitIcon", null, false);
            LunaUiFactory.Stretch(_heroPortraitIcon.rectTransform, 10f, 10f, 10f, 10f);
            _heroPortraitIcon.preserveAspect = true;

            _heroTitleText = LunaUiFactory.CreateText(rightPanel, "HeroTitle", "", 22, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(_heroTitleText.rectTransform, 122f, -26f, 300f, 32f);

            _heroRoleText = LunaUiFactory.CreateText(rightPanel, "HeroRole", "", 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Ink);
            LunaUiFactory.SetAnchorTopLeft(_heroRoleText.rectTransform, 122f, -60f, 300f, 42f);

            // 羊皮纸世界观与角色简介卡
            var parchment = LunaUiFactory.CreatePanel(rightPanel, "LoreParchment",
                LunaTheme.Part.PanelParchment, new Vector2(396f, 134f), false);
            LunaUiFactory.SetAnchorTopCenter(parchment, 0f, -120f, 396f, 134f);

            _heroLoreText = LunaUiFactory.CreateText(parchment, "LoreText", "", 14, FontStyle.Normal,
                TextAnchor.UpperLeft, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.Stretch(_heroLoreText.rectTransform, 20f, 14f, 20f, 14f);

            // 真实技能展示区（展示 HeroCatalog 前 4 个代表性实装技能，带悬停 Tooltip）
            var skillHdr = LunaUiFactory.CreateText(rightPanel, "SkillHdr", "核心实装技能（悬停查看详情）",
                14, FontStyle.Bold, TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(skillHdr.rectTransform, 28f, -268f, 340f, 22f);

            var skillRow = new GameObject("SkillPreviewRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            skillRow.transform.SetParent(rightPanel, false);
            LunaUiFactory.SetAnchorTopCenter(skillRow.GetComponent<RectTransform>(), 0f, -298f, 396f, 78f);
            var shlg = skillRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 12f;
            shlg.childControlWidth = true;
            shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true;
            shlg.childForceExpandHeight = true;

            _skillIcons.Clear();
            for (var i = 0; i < 4; i++)
            {
                var idx = i;
                var sRect = LunaUiFactory.CreatePanel(skillRow.transform, "SkillIcon_" + i,
                    LunaTheme.Part.Slot, new Vector2(78f, 78f), true);

                var sRawGo = new GameObject("Raw", typeof(RectTransform), typeof(RawImage));
                sRawGo.transform.SetParent(sRect, false);
                LunaUiFactory.Stretch(sRawGo.GetComponent<RectTransform>(), 8f, 16f, 8f, 8f);
                var sRaw = sRawGo.GetComponent<RawImage>();
                sRaw.raycastTarget = false;

                var sImg = LunaUiFactory.CreateSpriteImage(sRect, "Icon", null, false);
                LunaUiFactory.Stretch(sImg.rectTransform, 10f, 18f, 10f, 8f);
                sImg.preserveAspect = true;

                var hk = LunaUiFactory.CreateText(sRect, "Name", "", 11, FontStyle.Bold,
                    TextAnchor.LowerCenter, LunaTheme.Ink);
                LunaUiFactory.SetAnchorBottomCenter(hk.rectTransform, 0f, 4f, 82f, 16f);

                var item = new SkillPreviewIcon { CustomRaw = sRaw, FantasyIcon = sImg, Hotkey = hk };
                _skillIcons.Add(item);

                var trig = sRect.gameObject.AddComponent<LunaUiTooltipTrigger>();
                trig.ContentProvider = () =>
                {
                    var sl = _skillIcons[idx].Slot;
                    if (sl == null) return ("", "", "");
                    var cost = sl.MpCost > 0 ? $"消耗 {sl.MpCost} MP" : "无蓝耗";
                    var rng = sl.IsSelfBuff ? "自身增益" : $"射程 {sl.Range:0}m";
                    return ($"[{sl.HotkeyLabel}] {sl.DisplayName}", $"{cost}  |  {rng}", sl.Description);
                };
            }

            // 角色昵称输入
            var nickHdr = LunaUiFactory.CreateText(rightPanel, "CharNickHdr", "角色名称", 14, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(nickHdr.rectTransform, 28f, -390f, 200f, 22f);

            _charNickInput = LunaUiFactory.CreateInputField(rightPanel, "CharNickInput", "输入你的冒险者名称...",
                new Vector2(396f, 42f), false, 16);
            LunaUiFactory.SetAnchorTopCenter(_charNickInput.GetComponent<RectTransform>(), 0f, -418f, 396f, 42f);
            _charNickInput.characterLimit = 12;
            _charNickInput.onValueChanged.AddListener(v =>
            {
                if (!_syncingNick) OnNicknameChanged?.Invoke(v);
            });

            // 主按钮：[开 始 冒 险]
            _startAdventureBtn = LunaUiFactory.CreateButton(rightPanel, "StartAdventureBtn", "开  始  冒  险",
                LunaTheme.Part.Primary, new Vector2(396f, 58f), () => OnStartAdventure?.Invoke(), 21);
            LunaUiFactory.SetAnchorTopCenter(_startAdventureBtn.GetComponent<RectTransform>(), 0f, -478f, 396f, 58f);
            _startAdventureLabel = _startAdventureBtn.GetComponentInChildren<Text>();

            _charStatusText = LunaUiFactory.CreateText(rightPanel, "CharStatus", "", 13, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Emerald);
            LunaUiFactory.SetAnchorTopCenter(_charStatusText.rectTransform, 0f, -546f, 396f, 46f);

            // 底部居中三张角色选择卡片（男勇者 / 女勇者 / 森林游侠，紧凑高度不遮挡角色脚环）
            var bottomBar = LunaUiFactory.CreatePanel(go.transform, "BottomHeroCardsBar",
                LunaTheme.Part.LabelWood, new Vector2(548f, 102f), true);
            LunaUiFactory.SetAnchorBottomCenter(bottomBar, -120f, 16f, 548f, 102f);

            var bRow = new GameObject("CardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bRow.transform.SetParent(bottomBar, false);
            LunaUiFactory.Stretch(bRow.GetComponent<RectTransform>(), 14f, 10f, 14f, 10f);
            var bhlg = bRow.GetComponent<HorizontalLayoutGroup>();
            bhlg.spacing = 12f;
            bhlg.childControlWidth = true;
            bhlg.childControlHeight = true;
            bhlg.childForceExpandWidth = true;
            bhlg.childForceExpandHeight = true;

            _bottomCards.Clear();
            var defs = HeroCatalog.All;
            for (var i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                var hid = (int)def.HeroId;
                var cGo = new GameObject("BottomCard_" + hid, typeof(RectTransform), typeof(Image),
                    typeof(Button), typeof(CanvasGroup));
                cGo.transform.SetParent(bRow.transform, false);
                var btn = cGo.GetComponent<Button>();
                LunaTheme.ApplyButton(btn, LunaTheme.Part.ButtonLeather);
                cGo.AddComponent<LunaUiButtonFeedback>();

                var glow = LunaUiFactory.CreateSpriteImage(cGo.transform, "Glow", LunaTheme.Skin?.glowGold, false);
                LunaUiFactory.Stretch(glow.rectTransform, -8f, -8f, -8f, -8f);
                glow.color = new Color(1f, 0.86f, 0.40f, 0.72f);

                var sel = LunaUiFactory.CreateSpriteImage(cGo.transform, "Sel", LunaTheme.Skin?.selectionFrame, false);
                LunaUiFactory.Stretch(sel.rectTransform, -2f, -2f, -2f, -2f);

                var iconSlot = LunaUiFactory.CreatePanel(cGo.transform, "IcSlot", LunaTheme.Part.Slot,
                    new Vector2(54f, 54f), false);
                LunaUiFactory.SetAnchorTopLeft(iconSlot, 10f, -14f, 54f, 54f);
                var tex = CharacterSelectLoginFlow.LoadHeroPortrait(def);
                if (tex != null)
                {
                    var rGo = new GameObject("Raw", typeof(RectTransform), typeof(RawImage));
                    rGo.transform.SetParent(iconSlot, false);
                    LunaUiFactory.Stretch(rGo.GetComponent<RectTransform>(), 5f, 5f, 5f, 5f);
                    var rImg = rGo.GetComponent<RawImage>();
                    rImg.texture = tex;
                    rImg.raycastTarget = false;
                }
                else
                {
                    var sp = ResolveHeroFallbackIcon(def);
                    var ic = LunaUiFactory.CreateSpriteImage(iconSlot, "Ic", sp, false);
                    LunaUiFactory.Stretch(ic.rectTransform, 8f, 8f, 8f, 8f);
                    ic.preserveAspect = true;
                }

                var nTxt = LunaUiFactory.CreateText(cGo.transform, "Name", def.DisplayName, 16, FontStyle.Bold,
                    TextAnchor.MiddleLeft, LunaTheme.Gold);
                LunaUiFactory.SetAnchorTopLeft(nTxt.rectTransform, 72f, -16f, 92f, 24f);

                var pTxt = LunaUiFactory.CreateText(cGo.transform, "Prof", def.ProfessionName, 12, FontStyle.Normal,
                    TextAnchor.MiddleLeft, LunaTheme.Ink);
                LunaUiFactory.SetAnchorTopLeft(pTxt.rectTransform, 72f, -42f, 92f, 22f);

                btn.onClick.AddListener(() => OnSelectHero?.Invoke(hid));
                _bottomCards.Add(new BottomHeroCard
                {
                    HeroId = hid,
                    Rect = cGo.GetComponent<RectTransform>(),
                    Group = cGo.GetComponent<CanvasGroup>(),
                    SelectionBorder = sel,
                    Glow = glow,
                    Button = btn
                });
            }

            // 左下拖拽提示
            var dragPill = LunaUiFactory.CreatePanel(go.transform, "DragHintPill",
                LunaTheme.Part.LabelSlate, new Vector2(310f, 34f), false);
            LunaUiFactory.SetAnchorBottomLeft(dragPill, 24f, 20f, 310f, 34f);
            var dragTxt = LunaUiFactory.CreateText(dragPill, "Txt", "按住左键拖拽 360° 旋转 · 点击角色切换",
                12, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Ink);
            LunaUiFactory.Stretch(dragTxt.rectTransform, 10f, 2f, 10f, 2f);
        }

        void BuildSkipHint(Transform parent)
        {
            var pill = LunaUiFactory.CreatePanel(parent, "SkipOpeningHint",
                LunaTheme.Part.LabelSlate, new Vector2(320f, 38f), true);
            LunaUiFactory.SetAnchorBottomRight(pill, -28f, 26f, 320f, 38f);
            var btn = pill.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => OnSkipOpening?.Invoke());
            var txt = LunaUiFactory.CreateText(pill, "Txt", "点击屏幕 / Space / Enter 跳过开场",
                13, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(txt.rectTransform, 10f, 2f, 10f, 2f);
            _skipHintObj = pill.gameObject;
            _skipHintObj.SetActive(false);
        }

        void BuildTransitionCurtain(RectTransform popupLayer)
        {
            var go = new GameObject("MoonlitTransitionCurtain", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(popupLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            _curtainImage = go.GetComponent<Image>();
            _curtainImage.color = Color.black;
            _curtainGroup = go.GetComponent<CanvasGroup>();
            _curtainGroup.alpha = 1f;
            _curtainGroup.blocksRaycasts = false;

            var card = LunaUiFactory.CreatePanel(go.transform, "LoadingCard", LunaTheme.Part.Window,
                new Vector2(460f, 92f), false);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            _loadingCardText = LunaUiFactory.CreateText(card, "Text", "正在穿越月光迷雾，连接冒险世界...",
                17, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(_loadingCardText.rectTransform, 20f, 10f, 20f, 10f);
            _loadingCard = card.gameObject;
            _loadingCard.SetActive(false);
        }

        public void SetState(CampVisualState state)
        {
            _state = state;
            if (_root == null)
                return;

            var visible = state != CampVisualState.InGame;
            _root.SetActive(visible);

            if (_skipHintObj != null)
                _skipHintObj.SetActive(state == CampVisualState.Opening);

            if (_loginGroup != null)
            {
                var showLogin = state == CampVisualState.LoginIdle;
                _loginGroup.gameObject.SetActive(showLogin);
                _loginGroup.interactable = showLogin;
                _loginGroup.blocksRaycasts = showLogin;
            }

            _rosterPanel.gameObject.SetActive(state == CampVisualState.CharacterOverview);
            if (_charGroup != null)
            {
                var showChar = state == CampVisualState.CharacterFocus;
                _charGroup.gameObject.SetActive(showChar);
                _charGroup.interactable = showChar;
                _charGroup.blocksRaycasts = showChar;
            }

            if (_loadingCard != null)
                _loadingCard.SetActive(state == CampVisualState.Loading);

            if (state == CampVisualState.Opening)
            {
                _curtainTargetColor = new Color(0.03f, 0.05f, 0.11f, 1f);
                _curtainTargetAlpha = 0f;
            }
            else if (state == CampVisualState.Loading)
            {
                _curtainTargetColor = new Color(0.06f, 0.11f, 0.20f, 1f);
                _curtainTargetAlpha = 0.96f;
            }
            else if (state == CampVisualState.InGame)
            {
                _curtainTargetAlpha = 0f;
            }
            else
            {
                _curtainTargetAlpha = 0f;
            }
        }

        public void SetCurtainImmediate(float alpha, Color color)
        {
            if (_curtainImage != null) _curtainImage.color = color;
            if (_curtainGroup != null) _curtainGroup.alpha = alpha;
            _curtainTargetAlpha = alpha;
            _curtainTargetColor = color;
        }

        public void FadeCurtainTo(float alpha, Color color, string loadingMessage = null)
        {
            _curtainTargetAlpha = alpha;
            _curtainTargetColor = color;
            if (_loadingCard != null)
            {
                var showCard = !string.IsNullOrEmpty(loadingMessage);
                _loadingCard.SetActive(showCard);
                if (showCard && _loadingCardText != null)
                    _loadingCardText.text = loadingMessage;
            }
        }

        public void SyncData(int selectedHeroId, int selectedPort, string nickname, bool busy,
            string statusText, string errorText)
        {
            _syncingNick = true;

            if (_charNickInput != null && _charNickInput.text != nickname) _charNickInput.text = nickname ?? "";
            _syncingNick = false;

            if (_srvSel1 != null) _srvSel1.enabled = selectedPort == 8081;
            if (_srvSel2 != null) _srvSel2.enabled = selectedPort == 8083;
            if (_srvBtn1 != null)
            {
                LunaTheme.ApplyButton(_srvBtn1, selectedPort == 8081 ? LunaTheme.Part.Button : LunaTheme.Part.ButtonDark);
                _srvBtn1.interactable = !busy;
            }
            if (_srvBtn2 != null)
            {
                LunaTheme.ApplyButton(_srvBtn2, selectedPort == 8083 ? LunaTheme.Part.Button : LunaTheme.Part.ButtonDark);
                _srvBtn2.interactable = !busy;
            }

            if (_toCharSelectBtn != null) _toCharSelectBtn.interactable = !busy;
            if (_quickEnterBtn != null) _quickEnterBtn.interactable = !busy;
            if (_startAdventureBtn != null) _startAdventureBtn.interactable = !busy;
            if (_startAdventureLabel != null)
                _startAdventureLabel.text = busy ? "正在处理..." : "创 建 角 色";

            var hasErr = !string.IsNullOrEmpty(errorText);
            var msg = hasErr ? errorText : statusText;
            _rosterPanel.GetComponent<CanvasGroup>().interactable = !busy;
            _rosterMessage.text = _deleteError.text = busy ? "请稍候…" : msg;
            var msgCol = hasErr ? LunaTheme.Crimson : LunaTheme.Emerald;
            _rosterMessage.color = _deleteError.color = msgCol;
            if (_loginStatusText != null) { _loginStatusText.text = msg; _loginStatusText.color = msgCol; }
            if (_charStatusText != null) { _charStatusText.text = msg; _charStatusText.color = msgCol; }

            for (var i = 0; i < _bottomCards.Count; i++)
            {
                var c = _bottomCards[i];
                var sel = c.HeroId == selectedHeroId;
                c.SelectionBorder.enabled = sel;
                c.Glow.enabled = sel;
                c.Group.alpha = sel ? 1f : 0.72f;
                c.Rect.localScale = sel ? Vector3.one * 1.04f : Vector3.one;
                c.Button.interactable = !busy;
            }

            var def = HeroCatalog.Get(selectedHeroId);
            var tex = CharacterSelectLoginFlow.LoadHeroPortrait(def);
            if (_heroPortraitRaw != null) { _heroPortraitRaw.texture = tex; _heroPortraitRaw.enabled = tex != null; }
            if (_heroPortraitIcon != null)
            {
                var sp = tex == null ? ResolveHeroFallbackIcon(def) : null;
                _heroPortraitIcon.sprite = sp;
                _heroPortraitIcon.enabled = tex == null && sp != null;
                // 白色剪影图标在浅色骨质底槽上使用深青铜染色，确保高对比度清晰可辨
                _heroPortraitIcon.color = (LunaTheme.Skin != null && sp == LunaTheme.Skin.iconSilhouetteWarrior)
                    ? new Color(0.32f, 0.21f, 0.12f, 1f)
                    : Color.white;
            }
            if (_heroTitleText != null) _heroTitleText.text = $"{def.DisplayName}  ·  {def.ProfessionName}";
            if (_heroRoleText != null) _heroRoleText.text = $"定位：{def.RoleTag}\n武器：{def.WeaponName}";
            if (_heroLoreText != null)
            {
                var lore = selectedHeroId == 0
                    ? "剑与盾的守护者，迎着篝火与烈焰踏上未知征途。"
                    : (selectedHeroId == 1
                        ? "以坚定的意志守护同伴，在深邃夜色中举起希望之光。"
                        : "来自月光森林的游侠，敏捷而沉着，长弓所指无虚发。");
                _heroLoreText.text = $"{lore}\n\n【实装特点】{def.Intro}";
            }

            // 填充真实实装技能图标（跳过槽位0重复普攻，取槽位 1, 2, 3, 4 展示）
            var slots = def.SkillSlots;
            int[] pickIdx = { 1, 2, 3, 4 };
            for (var i = 0; i < _skillIcons.Count; i++)
            {
                var item = _skillIcons[i];
                var sl = slots != null && pickIdx[i] < slots.Length ? slots[pickIdx[i]] : null;
                item.Slot = sl;
                if (sl == null) continue;
                item.Hotkey.text = sl.DisplayName.Length > 4 ? sl.DisplayName.Substring(0, 4) : sl.DisplayName;
                var customTex = LoadSkillIcon(sl.IconResourcePath);
                if (customTex != null)
                {
                    item.CustomRaw.texture = customTex;
                    item.CustomRaw.enabled = true;
                    item.FantasyIcon.enabled = false;
                }
                else
                {
                    item.CustomRaw.enabled = false;
                    item.FantasyIcon.sprite = LunaTheme.GetWarriorSkillIcon(sl.SkillId);
                    item.FantasyIcon.enabled = item.FantasyIcon.sprite != null;
                }
            }
        }

        void Update()
        {
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Logo 缓慢金色扫光
            if (_logoShimmer != null && _state == CampVisualState.LoginIdle)
            {
                var phase = Mathf.PingPong(Time.unscaledTime * 0.28f, 1f);
                var x = Mathf.Lerp(-210f, 210f, phase);
                _logoShimmer.rectTransform.anchoredPosition = new Vector2(x, 0f);
            }

            // 平滑幕布淡入/淡出
            if (_curtainGroup != null)
            {
                var speed = _curtainTargetAlpha > _curtainGroup.alpha ? 2.4f : 1.7f;
                _curtainGroup.alpha = Mathf.MoveTowards(_curtainGroup.alpha, _curtainTargetAlpha, dt * speed);
                _curtainGroup.blocksRaycasts = _curtainGroup.alpha > 0.15f;
                if (_curtainImage != null)
                    _curtainImage.color = Color.Lerp(_curtainImage.color, _curtainTargetColor, dt * 4f);
                if (_curtainGroup.alpha <= 0.005f && _state == CampVisualState.InGame && _curtainGroup.gameObject.activeSelf)
                    _curtainGroup.gameObject.SetActive(false);
                else if (_curtainGroup.alpha > 0.005f && !_curtainGroup.gameObject.activeSelf)
                    _curtainGroup.gameObject.SetActive(true);
            }
        }

        static Sprite ResolveHeroFallbackIcon(HeroDefinition def)
        {
            var skin = LunaTheme.Skin;
            if (skin == null || def == null) return null;
            if (def.UsesArcherPresentation) return skin.iconArrow;
            return def.Gender == 1
                ? (skin.iconSilhouetteWarrior != null ? skin.iconSilhouetteWarrior : skin.iconSwords)
                : skin.iconSwords;
        }

        static Texture2D LoadSkillIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (IconCache.TryGetValue(path, out var tex)) return tex;
            tex = Resources.Load<Texture2D>(path);
            IconCache[path] = tex;
            return tex;
        }
    }
}
