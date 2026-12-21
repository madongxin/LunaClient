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
        readonly List<SkillPreviewIcon> _skillIcons = new List<SkillPreviewIcon>(6);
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

            // 标题独立于表单，保留营火、角色和月亮之间的视线。
            var title = LunaUiFactory.CreateText(go.transform, "LogoTitle", "L U N A   W O R L D",
                44, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Ink);
            LunaUiFactory.SetAnchorTopLeft(title.rectTransform, 40, -46, 510, 64);
            var sub = LunaUiFactory.CreateText(go.transform, "LogoSubtitle", "✦     月   光   营   地     ✦",
                22, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(sub.rectTransform, 40, -111, 510, 38);

            var panel = LunaUiFactory.CreatePanel(go.transform, "LoginPanel",
                LunaTheme.Part.Window, new Vector2(484, 584), true);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, .5f);
            panel.anchoredPosition = new Vector2(-62, -12);
            panel.gameObject.AddComponent<LunaWindowReveal>();
            var hdr = LunaUiFactory.CreatePanel(panel, "Header", LunaTheme.Part.OrnamentHorizontal,
                new Vector2(406, 92), false);
            LunaUiFactory.SetAnchorTopCenter(hdr, 0, 34, 406, 92);
            var heading = LunaUiFactory.CreateText(hdr, "Text", "冒 险 者 登 录", 26, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Ink);
            LunaUiFactory.Stretch(heading.rectTransform, 0, 18, 0, 4);

            void Section(string key, string label, int y)
            {
                var caption = LunaUiFactory.CreateText(panel, key, label, 18, FontStyle.Bold,
                    TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
                LunaUiFactory.SetAnchorTopLeft(caption.rectTransform, 42, -y, 400, 30);
            }

            Section("AccLabel", "账号登录", 74);
            _loginNickInput = LunaUiFactory.CreateInputField(panel, "NickInput", "数字账号（新用户直接输入密码注册）",
                new Vector2(404, 56), false, 19);
            LunaUiFactory.SetAnchorTopCenter(_loginNickInput.GetComponent<RectTransform>(), 0, -111, 404, 56);
            _loginNickInput.characterLimit = 20;
            _loginNickInput.text = Luna.Auth.LocalIdentityStore.LastAccount();
            _loginNickInput.contentType = InputField.ContentType.IntegerNumber;
            _password = LunaUiFactory.CreateInputField(panel, "Password", "密码（至少 6 位）",
                new Vector2(404, 56), true, 19);
            _password.characterLimit = 64;
            LunaUiFactory.SetAnchorTopCenter(_password.GetComponent<RectTransform>(), 0, -178, 404, 56);

            void FieldIcon(InputField field, Sprite sprite)
            {
                if (sprite == null) return;
                var icon = LunaUiFactory.CreateSpriteImage(field.transform, "Icon", sprite, false);
                LunaUiFactory.SetAnchorTopLeft(icon.rectTransform, 16, -14, 28, 28);
                icon.preserveAspect = true;
                LunaUiFactory.Stretch(field.textComponent.rectTransform, 56, 4, 16, 4);
                LunaUiFactory.Stretch(field.placeholder.rectTransform, 56, 4, 16, 4);
            }
            FieldIcon(_loginNickInput, LunaTheme.Skin?.iconSilhouetteHuman);
            FieldIcon(_password, LunaTheme.Skin?.passwordIcon);
            Section("SrvLabel", "选择区服", 251);
            Button Server(string key, string label, int port, int x, out Image marker)
            {
                var button = LunaUiFactory.CreateButton(panel, key, label, LunaTheme.Part.ButtonDark,
                    new Vector2(196, 54), () => OnSelectServerPort?.Invoke(port), 19);
                LunaUiFactory.SetAnchorTopCenter(button.GetComponent<RectTransform>(), x, -288, 196, 54);
                marker = LunaUiFactory.CreateSpriteImage(button.transform, "Sel", LunaTheme.Skin?.checkmarkIcon, false);
                LunaUiFactory.SetAnchorTopRight(marker.rectTransform, -14, -13, 26, 26);
                marker.preserveAspect = true;
                return button;
            }
            _srvBtn1 = Server("Srv1", "晨曦一区", 8081, -104, out _srvSel1);
            _srvBtn2 = Server("Srv2", "星辉二区", 8083, 104, out _srvSel2);
            _toCharSelectBtn = LunaUiFactory.CreateButton(panel, "SelectHeroBtn", "登 录 账 号",
                LunaTheme.Part.Primary, new Vector2(404, 72), SubmitLogin, 25);
            LunaUiFactory.SetAnchorTopCenter(_toCharSelectBtn.GetComponent<RectTransform>(), 0, -368, 404, 72);
            var register = LunaUiFactory.CreateButton(panel, "Register", "注册并获取账号",
                LunaTheme.Part.ButtonLeather, new Vector2(196, 52), () => OnAuthenticate?.Invoke(true, false), 18);
            LunaUiFactory.SetAnchorTopCenter(register.GetComponent<RectTransform>(), -104, -454, 196, 52);
            _quickEnterBtn = LunaUiFactory.CreateButton(panel, "QuickEnterBtn", "游客登录",
                LunaTheme.Part.ButtonLeather, new Vector2(196, 52), () => OnAuthenticate?.Invoke(true, true), 18);
            LunaUiFactory.SetAnchorTopCenter(_quickEnterBtn.GetComponent<RectTransform>(), 104, -454, 196, 52);
            _loginStatusText = LunaUiFactory.CreateText(panel, "StatusText", "", 16, FontStyle.Normal,
                TextAnchor.MiddleCenter, LunaTheme.InkMuted);
            LunaUiFactory.SetAnchorTopCenter(_loginStatusText.rectTransform, 0, -512, 408, 54);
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
                LunaTheme.Part.OrnamentHorizontal, new Vector2(346f, 72f), false);
            LunaUiFactory.SetAnchorTopCenter(topTag, -140f, -20f, 346f, 72f);
            var topTxt = LunaUiFactory.CreateText(topTag, "Txt", "选 择 你 的 英 雄", 19, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(topTxt.rectTransform, 0, 12, 0, 0);

            // 右侧角色详情与技能展示木框（Panel_WoodFrame + Panel_Parchment）
            var rightPanel = LunaUiFactory.CreatePanel(go.transform, "HeroInfoPanel",
                LunaTheme.Part.Window, new Vector2(448f, 690f), raycast: true);
            rightPanel.gameObject.AddComponent<LunaWindowReveal>();
            rightPanel.anchorMin = new Vector2(1f, 0.5f);
            rightPanel.anchorMax = new Vector2(1f, 0.5f);
            rightPanel.pivot = new Vector2(1f, 0.5f);
            rightPanel.anchoredPosition = new Vector2(-46f, 18f);

            // 角色头像槽 + 标题
            var pSlot = LunaUiFactory.CreatePanel(rightPanel, "PortraitSlot", LunaTheme.Part.SlotBone,
                new Vector2(158f, 158f), false);
            LunaUiFactory.SetAnchorTopLeft(pSlot, 26f, -24f, 158f, 158f);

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
            LunaUiFactory.SetAnchorTopLeft(_heroTitleText.rectTransform, 198f, -49f, 228f, 38f);

            _heroRoleText = LunaUiFactory.CreateText(rightPanel, "HeroRole", "", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Ink);
            LunaUiFactory.SetAnchorTopLeft(_heroRoleText.rectTransform, 198f, -94f, 228f, 74f);

            // 羊皮纸世界观与角色简介卡
            var parchment = LunaUiFactory.CreatePanel(rightPanel, "LoreParchment",
                LunaTheme.Part.PanelParchment, new Vector2(396f, 134f), false);
            LunaUiFactory.SetAnchorTopCenter(parchment, 0f, -200f, 396f, 134f);

            _heroLoreText = LunaUiFactory.CreateText(parchment, "LoreText", "", 16, FontStyle.Normal,
                TextAnchor.UpperLeft, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.Stretch(_heroLoreText.rectTransform, 20f, 14f, 20f, 14f);

            // 真实技能展示区（展示 HeroCatalog 前 4 个代表性实装技能，带悬停 Tooltip）
            var skillHdr = LunaUiFactory.CreateText(rightPanel, "SkillHdr", "职业技能  ·  悬停查看详情",
                14, FontStyle.Bold, TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(skillHdr.rectTransform, 28f, -348f, 340f, 22f);

            var skillRow = new GameObject("SkillPreviewRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            skillRow.transform.SetParent(rightPanel, false);
            LunaUiFactory.SetAnchorTopCenter(skillRow.GetComponent<RectTransform>(), 0f, -378f, 396f, 78f);
            var shlg = skillRow.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 12f;
            shlg.childControlWidth = true;
            shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true;
            shlg.childForceExpandHeight = true;

            _skillIcons.Clear();
            for (var i = 0; i < 6; i++)
            {
                var idx = i;
                var sRect = LunaUiFactory.CreatePanel(skillRow.transform, "SkillIcon_" + i,
                    LunaTheme.Part.Slot, new Vector2(54f, 64f), true);

                var sRawGo = new GameObject("Raw", typeof(RectTransform), typeof(RawImage));
                sRawGo.transform.SetParent(sRect, false);
                LunaUiFactory.Stretch(sRawGo.GetComponent<RectTransform>(), 14f, 20f, 14f, 5f);
                var sRaw = sRawGo.GetComponent<RawImage>();
                sRaw.raycastTarget = false;

                var sImg = LunaUiFactory.CreateSpriteImage(sRect, "Icon", null, false);
                LunaUiFactory.Stretch(sImg.rectTransform, 10f, 18f, 10f, 8f);
                sImg.preserveAspect = true;

                var hk = LunaUiFactory.CreateText(sRect, "Name", "", 13, FontStyle.Bold,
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
                    var rng = sl.IsSelfBuff ? "自身增益" : $"射程 {sl.Range:0.#}m";
                    return ($"[{sl.HotkeyLabel}] {sl.DisplayName}", $"{cost}  |  {rng}  |  冷却 {sl.Cooldown:0.##}s", sl.Description);
                };
            }

            // 角色昵称输入
            var nickHdr = LunaUiFactory.CreateText(rightPanel, "CharNickHdr", "角色名称", 14, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(nickHdr.rectTransform, 28f, -470f, 200f, 22f);

            _charNickInput = LunaUiFactory.CreateInputField(rightPanel, "CharNickInput", "输入你的冒险者名称...",
                new Vector2(396f, 42f), false, 16);
            LunaUiFactory.SetAnchorTopCenter(_charNickInput.GetComponent<RectTransform>(), 0f, -498f, 396f, 42f);
            _charNickInput.characterLimit = 12;
            _charNickInput.onValueChanged.AddListener(v =>
            {
                if (!_syncingNick) OnNicknameChanged?.Invoke(v);
            });

            // 主按钮：[开 始 冒 险]
            _startAdventureBtn = LunaUiFactory.CreateButton(rightPanel, "StartAdventureBtn", "开  始  冒  险",
                LunaTheme.Part.Primary, new Vector2(396f, 58f), () => OnStartAdventure?.Invoke(), 21);
            LunaUiFactory.SetAnchorTopCenter(_startAdventureBtn.GetComponent<RectTransform>(), 0f, -558f, 396f, 58f);
            _startAdventureLabel = _startAdventureBtn.GetComponentInChildren<Text>();

            _charStatusText = LunaUiFactory.CreateText(rightPanel, "CharStatus", "", 13, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Emerald);
            LunaUiFactory.SetAnchorTopCenter(_charStatusText.rectTransform, 0f, -626f, 396f, 46f);

            // 底部居中三张角色选择卡片（男勇者 / 女勇者 / 森林游侠，紧凑高度不遮挡角色脚环）
            var bottomBar = LunaUiFactory.CreatePanel(go.transform, "BottomHeroCardsBar",
                LunaTheme.Part.LabelWood, new Vector2(730f, 102f), true);
            LunaUiFactory.SetAnchorBottomCenter(bottomBar, -200f, 16f, 730f, 102f);

            var bRow = new GameObject("CardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bRow.transform.SetParent(bottomBar, false);
            LunaUiFactory.Stretch(bRow.GetComponent<RectTransform>(), 14f, 10f, 14f, 10f);
            var bhlg = bRow.GetComponent<HorizontalLayoutGroup>();
            bhlg.spacing = 6f;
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
                LunaUiFactory.SetAnchorTopLeft(iconSlot, 3f, -21f, 41f, 41f);
                var tex = LunaIllustrations.Portrait(def, out var faceUv);
                if (tex != null)
                {
                    var rGo = new GameObject("Raw", typeof(RectTransform), typeof(RawImage));
                    rGo.transform.SetParent(iconSlot, false);
                    LunaUiFactory.Stretch(rGo.GetComponent<RectTransform>(), 5f, 5f, 5f, 5f);
                    var rImg = rGo.GetComponent<RawImage>();
                    rImg.texture = tex;
                    rImg.uvRect = faceUv;
                    rImg.raycastTarget = false;
                }
                else
                {
                    var sp = ResolveHeroFallbackIcon(def);
                    var ic = LunaUiFactory.CreateSpriteImage(iconSlot, "Ic", sp, false);
                    LunaUiFactory.Stretch(ic.rectTransform, 8f, 8f, 8f, 8f);
                    ic.preserveAspect = true;
                }

                var nTxt = LunaUiFactory.CreateText(cGo.transform, "Name", def.DisplayName, 13, FontStyle.Bold,
                    TextAnchor.MiddleLeft, LunaTheme.Gold);
                LunaUiFactory.SetAnchorTopLeft(nTxt.rectTransform, 46f, -16f, 64f, 24f);

                var pTxt = LunaUiFactory.CreateText(cGo.transform, "Prof", def.ProfessionName, 12, FontStyle.Normal,
                    TextAnchor.MiddleLeft, LunaTheme.Ink);
                LunaUiFactory.SetAnchorTopLeft(pTxt.rectTransform, 43f, -42f, 68f, 22f);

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
            var tex = LunaIllustrations.Portrait(def, out var faceUv);
            if (_heroPortraitRaw != null) { _heroPortraitRaw.texture = tex; _heroPortraitRaw.uvRect = faceUv; _heroPortraitRaw.enabled = tex != null; }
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
            if (_heroTitleText != null) _heroTitleText.text = def.DisplayName;
            if (_heroRoleText != null) _heroRoleText.text = $"{def.ProfessionName}  ·  {def.WeaponName}\n{def.RoleTag}";
            if (_heroLoreText != null)
            {
                var lore = def.Intro;
                _heroLoreText.text = lore;
            }

            // 填充真实实装技能图标（与战斗栏顺序一致）
            var slots = def.SkillSlots;
            int[] pickIdx = { 0, 1, 2, 3, 4, 5 };
            for (var i = 0; i < _skillIcons.Count; i++)
            {
                var item = _skillIcons[i];
                var sl = slots != null && pickIdx[i] < slots.Length ? slots[pickIdx[i]] : null;
                item.Slot = sl;
                if (sl == null) continue;
                item.Hotkey.text = sl.DisplayName.Length > 4 ? sl.DisplayName.Substring(0, 4) : sl.DisplayName;
                var customTex = LunaIllustrations.Skill(sl, pickIdx[i], out var uv) ?? LoadSkillIcon(sl.IconResourcePath);
                item.CustomRaw.uvRect = uv;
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
