using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Combat;
using Luna.Network;
using Luna.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 正式 MMORPG 游戏常驻主 HUD（基于 FANTASTIC UI 真实素材与 uGUI）：
    /// - 左上：主角头像 / 职业 / 平滑 HP 与 MP 条 / 真实 Buff 倒计时
    /// - 正上：普通/精英/首领分级怪物目标血条 + Boss 预警提示
    /// - 右上：真实地图名与分线人数小面板 + 功能入口（好友 / 邮件 / 背包 / 分线）含真实红点
    /// - 左下：有界战斗与系统日志流
    /// - 底部居中：HeroCatalog 驱动的 8 槽位职业技能栏（径向冷却、蓝耗提示、Tooltip、地面范围预览圈）
    /// - 阵亡复活奇幻弹窗 + 断线重连横幅 + 边缘受击红闪
    /// 全程零每帧对象创建，数值变化才刷新文本，适配 200 人同屏压测。
    /// </summary>
    public sealed partial class LunaGameHud : MonoBehaviour
    {
        public static LunaGameHud Instance { get; private set; }

        static readonly Dictionary<string, Texture2D> IconCache = new Dictionary<string, Texture2D>();

        EmberTrialView ember;
        GameObject _hudGroup;
        Image _hurtFlashImage;

        // 左上主角状态区
        RawImage _playerPortraitRaw;
        Image _playerPortraitIcon;
        Text _playerNameText;
        Image _hpFill;
        Text _hpText;
        Image _mpFill;
        Text _mpText;
        Image _lowHpBorder;
        float _displayHpPct = 1f;
        float _displayMpPct = 1f;
        int _lastHpInt = -1;
        int _lastMaxHpInt = -1;
        int _lastMpInt = -1;
        int _lastMaxMpInt = -1;
        uint _lastHeroId = uint.MaxValue;
        string _lastPlayerName = "";
        CombatBadges _selfBadges;

        // 正上目标/首领区
        RectTransform _targetFrame;
        Image _targetFrameBg;
        Image _targetOrnament;
        Text _targetNameText;
        Image _targetHpFill;
        Image _targetTrail;
        Text _targetHpText;
        CombatBadges _targetBadges;
        GameObject _telegraphBanner;
        Text _telegraphText;
        Image _castProgress;
        Text _bossNotice;
        float _noticeUntil;
        int _bossQuarter;
        ulong _lastTargetId;
        int _lastTargetHp = -1;
        int _lastTargetMaxHp = -1;
        bool _lastTargetIsBoss;
        bool _lastTargetIsElite;

        // 右上地图/分线与功能栏
        Text _mapTitleText;
        Text _mapLineText;
        Button _vaultButton;
        RectTransform _chapterPanel;
        Text _chapterTitle, _chapterHint, _chapterLabel;
        Button _chapterAction;
        FirstMapView firstMap;
        HoofWorld hoof;
        void ShowInvestigation(LunaClient c,bool active) {
            var s=c?c.CampaignState:null;
            bool visible=active && c.ObjectiveReady && s!=null && (s.StepId=="C101_SEARCH" ||
                s.StepId=="C102_MEET" || s.StepId=="C102_ROOTS");
            if(hoof && (!visible || hoof.Owner!=s.PlayerId)) {
                Destroy(hoof.gameObject);hoof=null;
            }
            if(!visible || !c.TryLastAcceptedPose(out var pos)) return;
            if(!hoof) {
                hoof=new GameObject("Spring · Hoofprints").AddComponent<HoofWorld>();
                hoof.Bind(c,_hudGroup.transform);
            }
            hoof.Present(s,pos);
        }
        Text _vaultLabel;
        Text _friendBadgeText;
        GameObject _friendBadgeObj;
        Text _mailBadgeText;
        GameObject _mailBadgeObj;
        int _lastFriendBadge = -1;
        int _lastMailBadge = -1;

        // 左下战斗/系统日志
        Text _feedText;
        string _lastFeedSnapshot = "";

        // 底部居中 8 槽位技能栏
        sealed class SkillSlotWidgets
        {
            public Button Button;
            public RawImage CustomIconRaw;
            public Image FallbackIcon;
            public Image CooldownRadial;
            public Image LackMpOverlay;
            public Image HoverFrame;
            public Text HotkeyText;
            public Text NameText;
            public Text MpText;
            public Text CdText;
            public LunaUiTooltipTrigger TooltipTrigger;
            public HeroSkillSlot BoundSlot;
            public int LastCdTenths = -1;
            public bool LastLackMp;
            public bool LastDead;
        }
        readonly SkillSlotWidgets[] _skillSlots = new SkillSlotWidgets[6];
        ProfessionKind _boundProfession = ProfessionKind.Unknown;
        HeroSkillSlot _hoveredSkillSlot;
        Text _castErrorText;
        string _lastCastError = "";

        // 3D 地面范围预览圈（悬停 304 箭雨 / 104 / 106 / 107 时显示）
        LineRenderer _rangeIndicator;

        // 阵亡复活弹窗（PopupLayer）
        GameObject _deathOverlay;
        Text _deathCountdownText;
        Button _respawnBtn;
        float _deadSinceAt = -1f;
        bool _autoRespawnSent;

        public static LunaGameHud Ensure()
        {
            if (Instance != null)
                return Instance;
            var root = LunaUiRoot.Ensure();
            var go = new GameObject("LunaGameHud", typeof(RectTransform));
            go.transform.SetParent(root.HudLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            Instance = go.AddComponent<LunaGameHud>();
            Instance.Build(root);
            return Instance;
        }

        void OnDestroy()
        {
            ClearStory();
            if (_rangeIndicator != null)
            {
                Destroy(_rangeIndicator.gameObject);
                _rangeIndicator = null;
            }
            if (_deathOverlay != null)
            {
                Destroy(_deathOverlay);
                _deathOverlay = null;
            }
            if (Instance == this)
                Instance = null;
        }

        void Build(LunaUiRoot root)
        {
            _hudGroup = new GameObject("HudRoot", typeof(RectTransform));
            _hudGroup.transform.SetParent(transform, false);
            LunaUiFactory.Stretch(_hudGroup.GetComponent<RectTransform>());

            // 全屏受击红闪（极低透明度纯表现，禁用 raycast）
            var hurtGo = new GameObject("HurtVignette", typeof(RectTransform), typeof(Image));
            hurtGo.transform.SetParent(_hudGroup.transform, false);
            LunaUiFactory.Stretch(hurtGo.GetComponent<RectTransform>());
            _hurtFlashImage = hurtGo.GetComponent<Image>();
            _hurtFlashImage.color = new Color(0.85f, 0.08f, 0.08f, 0f);
            _hurtFlashImage.raycastTarget = false;

            BuildPlayerUnitFrame(_hudGroup.transform);
            _chapterPanel = LunaUiFactory.CreatePanel(_hudGroup.transform, "Campaign", LunaTheme.Part.PanelRunestone,
                new Vector2(356, 126), false);
            LunaUiFactory.SetAnchorTopLeft(_chapterPanel,18,-148,356,126);
            _chapterTitle = LunaUiFactory.CreateText(_chapterPanel,"Title","",16,FontStyle.Bold,TextAnchor.MiddleLeft,LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(_chapterTitle.rectTransform,16,-10,205,32);
            _chapterHint = LunaUiFactory.CreateText(_chapterPanel,"Hint","",15,FontStyle.Normal,TextAnchor.MiddleLeft,Color.white);
            LunaUiFactory.SetAnchorTopLeft(_chapterHint.rectTransform,16,-42,324,50);
            _chapterAction = LunaUiFactory.CreateButton(_chapterPanel,"CampaignAction","交互",
                LunaTheme.Part.Primary,new Vector2(118,34),()=> {
                    var c=LunaClient.Instance;
                    if(c.CampaignState?.StepId=="P04_FORGE") firstMap.Preview(c);
                    else _=c.InteractCampaignAsync();
                },16);
            LunaUiFactory.SetAnchorTopLeft(_chapterAction.GetComponent<RectTransform>(),222,-10,118,34);
            _chapterLabel = _chapterAction.GetComponentInChildren<Text>();
            firstMap=gameObject.AddComponent<FirstMapView>();
            firstMap.Bind(_hudGroup.transform);
            BuildStoryUI();
            BuildTrail();
            BuildTargetFrame(_hudGroup.transform);
            BuildTopRightMapAndMenu(_hudGroup.transform);
            BuildBottomLeftFeed(_hudGroup.transform);
            BuildBottomSkillBar(_hudGroup.transform);
            BuildDeathOverlay(root.PopupLayer);

            _hudGroup.SetActive(false);
        }

        void BuildPlayerUnitFrame(Transform parent)
        {
            var frame = LunaUiFactory.CreatePanel(parent, "PlayerUnitFrame", LunaTheme.Part.Window,
                new Vector2(342f, 102f), raycast: false);
            LunaUiFactory.SetAnchorTopLeft(frame, 18f, -16f, 342f, 102f);

            // 低血量警示红框
            _lowHpBorder = LunaUiFactory.CreateSpriteImage(frame, "LowHpWarn", LunaTheme.Skin?.selectionFrame, false);
            LunaUiFactory.Stretch(_lowHpBorder.rectTransform, -3f, -3f, -3f, -3f);
            _lowHpBorder.color = new Color(1f, 0.2f, 0.2f, 0f);

            // 头像槽
            var pSlot = LunaUiFactory.CreatePanel(frame, "PortraitSlot", LunaTheme.Part.Slot,
                new Vector2(72f, 72f), false);
            LunaUiFactory.SetAnchorTopLeft(pSlot, 15f, -15f, 72f, 72f);

            var rawGo = new GameObject("PortraitRaw", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(pSlot, false);
            LunaUiFactory.Stretch(rawGo.GetComponent<RectTransform>(), 6f, 6f, 6f, 6f);
            _playerPortraitRaw = rawGo.GetComponent<RawImage>();
            _playerPortraitRaw.raycastTarget = false;

            _playerPortraitIcon = LunaUiFactory.CreateSpriteImage(pSlot, "PortraitIcon", LunaTheme.Skin?.iconSwords, false);
            LunaUiFactory.Stretch(_playerPortraitIcon.rectTransform, 10f, 10f, 10f, 10f);
            _playerPortraitIcon.preserveAspect = true;

            _playerNameText = LunaUiFactory.CreateText(frame, "PlayerName", "冒险者", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(_playerNameText.rectTransform, 96f, -12f, 232f, 22f);

            var hpBar = LunaUiFactory.CreateBar(frame, "HpBar", LunaTheme.Part.BarHp,
                new Vector2(230f, 22f), out _hpFill, out _hpText, 12);
            LunaUiFactory.SetAnchorTopLeft(hpBar, 96f, -38f, 230f, 22f);

            var mpBar = LunaUiFactory.CreateBar(frame, "MpBar", LunaTheme.Part.BarMp,
                new Vector2(230f, 18f), out _mpFill, out _mpText, 11);
            LunaUiFactory.SetAnchorTopLeft(mpBar, 96f, -66f, 230f, 18f);

            // 自身 Buff / Debuff 状态栏（位于头像框正下方）
            var effects=new GameObject("SelfBuffs",typeof(RectTransform)).GetComponent<RectTransform>();
            effects.SetParent(parent,false);
            LunaUiFactory.SetAnchorTopLeft(effects,22,-119,356,23);
            _selfBadges=new CombatBadges(effects,4,alignLeft:true);
        }

        void BuildTargetFrame(Transform parent)
        {
            _targetFrame = LunaUiFactory.CreatePanel(parent, "TargetFrame", LunaTheme.Part.PanelRunestone,
                new Vector2(390f, 80f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(_targetFrame, 0f, -16f, 390f, 80f);
            _targetFrameBg = _targetFrame.GetComponent<Image>();

            _targetOrnament = LunaUiFactory.CreateSpriteImage(_targetFrame, "BossOrnament",
                LunaTheme.Skin?.iconMedallion, false);
            LunaUiFactory.SetAnchorTopLeft(_targetOrnament.rectTransform, 16, -4, 36, 36);
            _targetOrnament.preserveAspect = true;
            _targetOrnament.enabled = false;

            _targetNameText = LunaUiFactory.CreateText(_targetFrame, "TargetName", "", 16, FontStyle.Bold,
                TextAnchor.MiddleCenter, Color.white);
            LunaUiFactory.SetAnchorTopCenter(_targetNameText.rectTransform, 0f, -10f, 360f, 24f);

            var bar = LunaUiFactory.CreateBar(_targetFrame, "TargetHpBar", LunaTheme.Part.BarHp,
                new Vector2(348f, 22f), out _targetHpFill, out _targetHpText, 12);
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(0.5f, 1f);
            bar.anchoredPosition = new Vector2(0f, -38f);
            bar.sizeDelta = new Vector2(-36f, 22f);

            // 金色残影位于实时血量下方，切换目标或回血时立即对齐。
            _targetTrail = LunaUiFactory.CreateSpriteImage(bar, "DamageTrail", _targetHpFill.sprite, false);
            _targetTrail.rectTransform.SetAsFirstSibling();
            LunaUiFactory.Stretch(_targetTrail.rectTransform, 3, 3, 3, 3);
            _targetTrail.type = Image.Type.Filled;
            _targetTrail.fillMethod = Image.FillMethod.Horizontal;
            _targetTrail.color = LunaTheme.Gold;
            var effects=new GameObject("TargetBuffs",typeof(RectTransform)).GetComponent<RectTransform>();
            effects.SetParent(_targetFrame,false);
            LunaUiFactory.SetAnchorBottomCenter(effects,0,-23,356,23);
            _targetBadges=new CombatBadges(effects,4);

            _targetFrame.gameObject.SetActive(false);

            // Boss 技能预警条
            var teleRect = LunaUiFactory.CreatePanel(parent, "TelegraphBanner", LunaTheme.Part.LabelCrimson,
                new Vector2(360f, 34f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(teleRect, 0f, -118f, 360f, 34f);
            _castProgress = new GameObject("CastProgress", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _castProgress.transform.SetParent(teleRect, false);
            _castProgress.sprite = _targetHpFill.sprite;
            _castProgress.type = Image.Type.Filled;
            _castProgress.fillMethod = Image.FillMethod.Horizontal;
            _castProgress.color = new Color(1f,.82f,.26f);
            _castProgress.raycastTarget = false;
            LunaUiFactory.SetAnchorTopCenter(_castProgress.rectTransform, 0, -28, 322, 3);
            _bossNotice = LunaUiFactory.CreateText(parent, "BossFocus", "", 18, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            _bossNotice.raycastTarget = false;
            _bossNotice.gameObject.AddComponent<Outline>().effectColor = new Color(.12f,.06f,.11f,.95f);
            LunaUiFactory.SetAnchorTopCenter(_bossNotice.rectTransform, 0,-120,370,32);
            _bossNotice.gameObject.SetActive(false);
            _telegraphBanner = teleRect.gameObject;
            _telegraphText = LunaUiFactory.CreateText(teleRect, "TeleText", "", 14, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(_telegraphText.rectTransform, 10f, 2f, 10f, 2f);
            _telegraphBanner.SetActive(false);
        }

        void BuildTopRightMapAndMenu(Transform parent)
        {
            // 右上地图与分线面板（点击打开分线/副本/小地图窗口）
            var mapPanel = LunaUiFactory.CreatePanel(parent, "MapSummaryPanel", LunaTheme.Part.Window,
                new Vector2(320, 206), true);
            LunaUiFactory.SetAnchorTopRight(mapPanel, -18, -16, 320, 206);
            var mapBtn = mapPanel.gameObject.AddComponent<Button>();
            mapBtn.onClick.AddListener(FieldMap.Toggle);
            var feedback = mapPanel.gameObject.AddComponent<LunaUiButtonFeedback>();
            feedback.HoverScale = 1.01f;

            var radar = new GameObject("AoiRadar", typeof(RectTransform), typeof(CanvasRenderer));
            radar.transform.SetParent(mapPanel, false);
            _radar = radar.AddComponent<LunaRadar>();
            _radar.raycastTarget = false;
            LunaUiFactory.SetAnchorTopLeft(_radar.rectTransform, 12, -43, 144, 144);
            _mapTitleText = LunaUiFactory.CreateText(mapPanel, "MapTitle", "地图同步中", 17,
                FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopCenter(_mapTitleText.rectTransform, 0, -13, 292, 26);
            Text Info(string name, int y, Color color)
            {
                var txt = LunaUiFactory.CreateText(mapPanel,name,"",14,FontStyle.Bold,TextAnchor.MiddleLeft,color);
                LunaUiFactory.SetAnchorTopLeft(txt.rectTransform,164,-y,146,24);
                return txt;
            }
            _mapLineText = Info("LineInfo", 44, LunaTheme.Ink);
            _nearPlayers = Info("Players", 72, LunaTheme.Azure);
            _nearMonsters = Info("Monsters", 97, LunaTheme.Crimson);
            _tracking = Info("Tracking", 125, LunaTheme.Gold);
            Info("MapAction", 158, LunaTheme.InkMuted).text = "大地图  [M]  ›";

            // 独立于地图面板，防止点击快捷入口时同时打开分线窗口。
            _vaultButton = LunaUiFactory.CreateButton(parent, "MoonVaultGate", "月轮圣殿 · 2102",
                LunaTheme.Part.Primary, new Vector2(250,54), () => LunaMapLineWindow.ConfirmDungeon(LunaClient.Instance?.NearbyDungeon), 20);
            LunaUiFactory.SetAnchorTopRight(_vaultButton.GetComponent<RectTransform>(),-53,-228,250,54);
            _vaultLabel = _vaultButton.GetComponentInChildren<Text>();

            // 右侧系统快捷菜单栏（全部接入真实业务窗口，无假按钮）
            var menuBar = LunaUiFactory.CreatePanel(parent, "SystemMenuBar", LunaTheme.Part.LabelWood,
                new Vector2(580f, 64f), raycast: true);
            LunaUiFactory.SetAnchorBottomRight(menuBar, -18f, 18f, 580f, 64f);

            var hlg = menuBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 6, 6);
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            CreateMenuButton(menuBar, "大地图", LunaTheme.Skin?.iconMap, () => FieldMap.Toggle(),
                out _, out _);
            CreateMenuButton(menuBar, "好友", LunaTheme.Skin?.iconPortrait, () => FriendScreen.ToggleFromHud(),
                out _friendBadgeObj, out _friendBadgeText);
            CreateMenuButton(menuBar, "邮件", LunaTheme.Skin?.iconScroll, () => MailScreen.ToggleFromHud(),
                out _mailBadgeObj, out _mailBadgeText);
            CreateMenuButton(menuBar, "背包", LunaTheme.Skin?.iconBackpack, () => LunaBagWindow.Toggle(),
                out _, out _);
            CreateMenuButton(menuBar, "分线", LunaTheme.Skin?.iconMap, () => LunaMapLineWindow.Toggle(),
                out _, out _);
            CreateMenuButton(menuBar, "换角色", LunaTheme.Skin?.iconSilhouetteHuman, () =>
                LunaUiPopup.ShowConfirm("切换角色", "退出当前角色并返回营地？需要重新验证账号。",
                    ReturnToCamp, "返回营地"), out _, out _);
        }

        bool _leavingDungeon;

        async void ReturnToCamp()
        {
            if (CharacterSelectLoginFlow.Instance != null)
            {
                CharacterSelectLoginFlow.Instance.RequestReturnToCamp();
                return;
            }

            // FPS 副本没有营地控制器。只在正式登出获确认后加载营地所在场景。
            var client = LunaClient.Instance;
            if (_leavingDungeon || client == null || !client.IsDungeon || client.IsBusy) return;
            _leavingDungeon = true;
            try
            {
                var result = await client.LogoutAsync();
                if (result.AuthorityOk)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Luna.Map.HelloMapCatalog.LineScene);
                else
                    LunaUiPopup.ShowError("退出未确认", "服务器尚未确认登出，请检查连接后重新登录。");
            }
            catch (System.Exception ex)
            {
                LunaUiPopup.ShowError("退出失败", ex.Message);
            }
            finally { _leavingDungeon = false; }
        }

        Button CreateMenuButton(Transform parent, string label, Sprite iconSprite, System.Action onClick,
            out GameObject badgeObj, out Text badgeText)
        {
            var btn = LunaUiFactory.CreateButton(parent, "Menu_" + label, "", LunaTheme.Part.ButtonLeather,
                new Vector2(64f, 42f), onClick, 13);

            if (iconSprite != null)
            {
                var ic = LunaUiFactory.CreateSpriteImage(btn.transform, "Icon", iconSprite, false);
                LunaUiFactory.SetAnchorTopLeft(ic.rectTransform, 7f, -12f, 28f, 28f);
                ic.preserveAspect = true;
            }
            var txt = btn.GetComponentInChildren<Text>();
            if (txt != null)
            {
                txt.text = label;
                txt.fontSize = 15;
                txt.alignment = iconSprite != null ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
                LunaUiFactory.Stretch(txt.rectTransform, 6f, 2f, 10f, 2f);
            }

            // 未读/待处理小红点角标
            var bRect = LunaUiFactory.CreatePanel(btn.transform, "Badge", LunaTheme.Part.LabelCrimson,
                new Vector2(20f, 18f), raycast: false);
            LunaUiFactory.SetAnchorTopRight(bRect, 4f, 4f, 20f, 18f);
            badgeText = LunaUiFactory.CreateText(bRect, "Num", "0", 11, FontStyle.Bold,
                TextAnchor.MiddleCenter, Color.white, addShadow: false);
            LunaUiFactory.Stretch(badgeText.rectTransform);
            badgeObj = bRect.gameObject;
            badgeObj.SetActive(false);

            return btn;
        }

        void BuildBottomLeftFeed(Transform parent)
        {
            var feedPanel = LunaUiFactory.CreatePanel(parent, "CombatFeedPanel", LunaTheme.Part.PanelRunestone,
                new Vector2(346f, 138f), raycast: false);
            LunaUiFactory.SetAnchorBottomLeft(feedPanel, 18f, 18f, 346f, 138f);
            feedPanel.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.86f);

            var hdr = LunaUiFactory.CreateText(feedPanel, "FeedHeader", "战斗与系统动态", 12, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            LunaUiFactory.SetAnchorTopLeft(hdr.rectTransform, 14f, -8f, 200f, 18f);

            _feedText = LunaUiFactory.CreateText(feedPanel, "FeedBody", "", 12, FontStyle.Normal,
                TextAnchor.LowerLeft, LunaTheme.Ink, addShadow: true);
            LunaUiFactory.Stretch(_feedText.rectTransform, 14f, 10f, 14f, 28f);
        }

        Button _rollButton;
        Text _rollText, _chainText;
        uint _shownLink;
        int _rollTenths = -1;

        void BuildBottomSkillBar(Transform parent)
        {
            var barPanel = LunaUiFactory.CreatePanel(parent, "SkillBarPanel", LunaTheme.Part.Window,
                new Vector2(578f, 104f), raycast: true);
            LunaUiFactory.SetAnchorBottomCenter(barPanel, 0f, 14f, 578f, 104f);

            _rollButton = LunaUiFactory.CreateButton(barPanel, "CombatRoll", "X   翻滚",
                LunaTheme.Part.Button, new Vector2(108, 58), () =>
                {
                    if (!LunaUiRoot.BlocksCombatInput) PlayerCombatController.Instance?.TryCastSkill(901);
                }, 16);
            LunaUiFactory.SetAnchorBottomCenter(_rollButton.GetComponent<RectTransform>(), 352, 22, 108, 58);
            _rollText = _rollButton.GetComponentInChildren<Text>();
            _chainText = LunaUiFactory.CreateText(barPanel, "ChainHint", "", 18, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.SetAnchorBottomCenter(_chainText.rectTransform, 0, 138, 490, 30);

            // 施法失败/状态提示条（技能栏正上方）
            _castErrorText = LunaUiFactory.CreateText(parent, "CastErrorText", "", 15, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Crimson);
            LunaUiFactory.SetAnchorBottomCenter(_castErrorText.rectTransform, 0f, 126f, 620f, 26f);

            var row = new GameObject("SkillRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(barPanel, false);
            LunaUiFactory.Stretch(row.GetComponent<RectTransform>(), 18f, 14f, 18f, 14f);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (var i = 0; i < _skillSlots.Length; i++)
            {
                var idx = i;
                var slotGo = new GameObject("SkillSlot_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                slotGo.transform.SetParent(row.transform, false);
                var btn = slotGo.GetComponent<Button>();
                LunaTheme.ApplyButton(btn, LunaTheme.Part.Slot);
                slotGo.AddComponent<LunaUiButtonFeedback>();

                // 弓箭手 BossRoom 官方图标（RawImage）
                var rawGo = new GameObject("CustomIcon", typeof(RectTransform), typeof(RawImage));
                rawGo.transform.SetParent(slotGo.transform, false);
                LunaUiFactory.Stretch(rawGo.GetComponent<RectTransform>(), 7f, 16f, 7f, 7f);
                var rawImg = rawGo.GetComponent<RawImage>();
                rawImg.raycastTarget = false;

                rawImg.enabled = false;

                // 等角色技能绑定后再显示对应纹理，避免首帧白块。
                var fallbackImg = LunaUiFactory.CreateSpriteImage(slotGo.transform, "FantasyIcon", null, false);
                LunaUiFactory.Stretch(fallbackImg.rectTransform, 10f, 18f, 10f, 8f);
                fallbackImg.preserveAspect = true;
                fallbackImg.enabled = false;

                // 蓝量不足蓝暗遮罩
                var mpOverlay = new GameObject("LackMp", typeof(RectTransform), typeof(Image));
                mpOverlay.transform.SetParent(slotGo.transform, false);
                LunaUiFactory.Stretch(mpOverlay.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
                var mpImg = mpOverlay.GetComponent<Image>();
                mpImg.color = new Color(0.08f, 0.22f, 0.55f, 0.54f);
                mpImg.raycastTarget = false;
                mpImg.enabled = false;

                // 360° 径向冷却遮罩
                var cdGo = new GameObject("CooldownMask", typeof(RectTransform), typeof(Image));
                cdGo.transform.SetParent(slotGo.transform, false);
                LunaUiFactory.Stretch(cdGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
                var cdImg = cdGo.GetComponent<Image>();
                cdImg.sprite = LunaTheme.GetSprite(LunaTheme.Part.RoundedWhite);
                cdImg.type = Image.Type.Filled;
                cdImg.fillMethod = Image.FillMethod.Radial360;
                cdImg.fillOrigin = (int)Image.Origin360.Top;
                cdImg.fillClockwise = false;
                cdImg.color = new Color(0.03f, 0.04f, 0.08f, 0.72f);
                cdImg.raycastTarget = false;
                cdImg.enabled = false;

                // 悬停金色高亮边框
                var hoverImg = LunaUiFactory.CreateSpriteImage(slotGo.transform, "HoverFrame",
                    LunaTheme.Skin?.selectionFrame, false);
                LunaUiFactory.Stretch(hoverImg.rectTransform, -2f, -2f, -2f, -2f);
                hoverImg.enabled = false;

                // 左上角快捷键角标
                var hkText = LunaUiFactory.CreateText(slotGo.transform, "Hotkey", "", 11, FontStyle.Bold,
                    TextAnchor.UpperLeft, LunaTheme.Gold);
                LunaUiFactory.SetAnchorTopLeft(hkText.rectTransform, 6f, -4f, 44f, 18f);

                // 右上角蓝耗角标
                var mpText = LunaUiFactory.CreateText(slotGo.transform, "MpCost", "", 10, FontStyle.Bold,
                    TextAnchor.UpperRight, LunaTheme.Azure);
                LunaUiFactory.SetAnchorTopRight(mpText.rectTransform, -5f, -4f, 44f, 16f);

                // 底部技能名称
                var nameText = LunaUiFactory.CreateText(slotGo.transform, "SkillName", "", 11, FontStyle.Bold,
                    TextAnchor.LowerCenter, LunaTheme.Ink);
                LunaUiFactory.SetAnchorBottomCenter(nameText.rectTransform, 0f, 3f, 74f, 16f);

                // 正中冷却倒计时数字
                var cdText = LunaUiFactory.CreateText(slotGo.transform, "CdText", "", 16, FontStyle.Bold,
                    TextAnchor.MiddleCenter, LunaTheme.Gold);
                LunaUiFactory.Stretch(cdText.rectTransform);

                var slotWidget = new SkillSlotWidgets
                {
                    Button = btn,
                    CustomIconRaw = rawImg,
                    FallbackIcon = fallbackImg,
                    CooldownRadial = cdImg,
                    LackMpOverlay = mpImg,
                    HoverFrame = hoverImg,
                    HotkeyText = hkText,
                    NameText = nameText,
                    MpText = mpText,
                    CdText = cdText
                };

                var trigger = slotGo.AddComponent<LunaUiTooltipTrigger>();
                trigger.ContentProvider = () => BuildSkillTooltip(slotWidget.BoundSlot);
                trigger.HoverChanged = hovered =>
                {
                    slotWidget.HoverFrame.enabled = hovered;
                    if (hovered)
                        _hoveredSkillSlot = slotWidget.BoundSlot;
                    else if (_hoveredSkillSlot == slotWidget.BoundSlot)
                        _hoveredSkillSlot = null;
                };
                slotWidget.TooltipTrigger = trigger;

                btn.onClick.AddListener(() =>
                {
                    var s = _skillSlots[idx].BoundSlot;
                    if (s != null)
                        PlayerCombatController.Instance?.TryCastSkill(s.SkillId, s.IsQuick);
                });

                _skillSlots[i] = slotWidget;
            }
        }

        void BuildDeathOverlay(RectTransform popupLayer)
        {
            _deathOverlay = new GameObject("DeathReviveOverlay", typeof(RectTransform), typeof(Image));
            _deathOverlay.transform.SetParent(popupLayer, false);
            LunaUiFactory.Stretch(_deathOverlay.GetComponent<RectTransform>());
            _deathOverlay.GetComponent<Image>().color = new Color(0.10f, 0.01f, 0.01f, 0.62f);

            var win = LunaUiFactory.CreateWindowFrame(_deathOverlay.transform, "DeathWindow", "你 已 阵 亡",
                new Vector2(430f, 350f), onClose: null, out var title);
            title.color = LunaTheme.Crimson;

            var body = LunaUiFactory.CreatePanel(win, "DeathBody", LunaTheme.Part.PanelParchment,
                new Vector2(376f, 134f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(body, 0f, -94f, 376f, 134f);

            _deathCountdownText = LunaUiFactory.CreateText(body, "Countdown", "3.0 秒后自动复活...",
                16, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.Stretch(_deathCountdownText.rectTransform, 14f, 8f, 14f, 8f);

            _respawnBtn = LunaUiFactory.CreateButton(win, "RespawnBtn", "立  即  复  活",
                LunaTheme.Part.Primary, new Vector2(200f, 44f), OnManualRespawnClicked, 17);
            LunaUiFactory.SetAnchorBottomCenter(_respawnBtn.GetComponent<RectTransform>(), 0f, 20f, 200f, 44f);

            _deathOverlay.SetActive(false);
        }

        void OnManualRespawnClicked()
        {
            var client = LunaClient.Instance;
            if (client == null || _autoRespawnSent)
                return;
            _autoRespawnSent = true;
            if (_respawnBtn != null)
                _respawnBtn.interactable = false;
            _ = client.RespawnAsync();
        }

        (string title, string subtitle, string body) BuildSkillTooltip(HeroSkillSlot slot)
        {
            if (slot == null)
                return ("", "", "");
            var rangeTxt = slot.IsSelfBuff ? "自身增益" : $"射程 {slot.Range:0.#}m";
            var costTxt = slot.MpCost > 0 ? $"消耗 {slot.MpCost} MP" : "无蓝耗";
            var cdTxt = $"  |  冷却 {slot.Cooldown:0.##}s";
            var client = LunaClient.Instance;
            if (client?.Combat != null)
            {
                var rem = client.Combat.State.RemainingCooldown(slot.SkillId);
                var locked=client.LockedUntil(slot.SkillId);
                if (locked>0) cdTxt="  |  等级 "+locked+" 解锁";
                else if (rem > 0.05f)
                    cdTxt = $"  |  冷却 {rem:0.0}s";
            }
            return ($"[{slot.HotkeyLabel}] {slot.DisplayName}", $"{costTxt}  |  {rangeTxt}{cdTxt}", slot.Description);
        }

        void Update()
        {
            var client = LunaClient.Instance;
            var shouldShow = client != null && client.IsOnMap && client.Combat != null && !CharacterSelectLoginFlow.IsOpen;
            if (shouldShow && Input.GetKeyDown(KeyCode.M) && !LunaUiRoot.IsTypingInInput()) FieldMap.Toggle();
            if (!shouldShow) FieldPath.Stop();
            if (!shouldShow)
            {
                ShowInvestigation(client,false);
                if (storyPlayer!=0) ClearStory();
                ClearTrail();
            }
            if (_hudGroup.activeSelf != shouldShow)
                _hudGroup.SetActive(shouldShow);

            UpdateNetworkBanner(client);

            if (!shouldShow)
            {
                if (_deathOverlay.activeSelf)
                    _deathOverlay.SetActive(false);
                UpdateRangeIndicator(null, null);
                return;
            }

            UpdateHurtFlash();
            UpdatePlayerUnit(client);
            bool inTrial=client.InEmberTrial;
            if (inTrial && !ember) {
                ember=new GameObject("T01 Ember Trial").AddComponent<EmberTrialView>();
                ember.Bind(client,_hudGroup.transform);
            }
            if (!inTrial && ember) { Destroy(ember.gameObject); ember=null; }
            var chapter = client.CampaignAvailable && (client.IsOnSuzhou || inTrial);
            if (_chapterPanel.gameObject.activeSelf != chapter) _chapterPanel.gameObject.SetActive(chapter);
            if (chapter)
            {
                _chapterTitle.text = client.CampaignState == null ? "主线任务" : client.CampaignTitle;
                _chapterHint.text = !string.IsNullOrEmpty(client.CampaignError) ? client.CampaignError :
                    client.CampaignPending ? "等待服务器确认…" :
                    client.CampaignState == null ? "正在同步角色进度…" : client.CampaignHint;
                var canAct = client.CanInteractCampaign;
                if (_chapterAction.gameObject.activeSelf != canAct) _chapterAction.gameObject.SetActive(canAct);
                if (canAct) _chapterLabel.text = client.CampaignPrompt;
            }
            UpdateStory(client,chapter && client.ObjectiveReady);
            UpdateTrail(client,chapter && !inTrial);
            ShowInvestigation(client,chapter && !inTrial);
            if(inTrial && ember && chapter) {
                _chapterTitle.text="余烬试炼    "+ember.Counter;
                _chapterHint.text=ember.Hint;
            }
            UpdateTargetUnit(client);
            UpdateMapAndBadges(client);
            UpdateFeed(client);
            UpdateSkillBar(client);
            if (client?.Combat != null && _rollButton)
            {
                int tenths = Mathf.CeilToInt(client.Combat.State.RemainingCooldown(901) * 10);
                _rollButton.interactable = tenths <= 0 && !client.Session.IsDead;
                if (_rollText && _rollTenths != tenths)
                {
                    _rollTenths = tenths;
                    _rollText.text = tenths > 0 ? $"X   {tenths*.1f:0.0}s" : "X   翻滚";
                }
                uint link = client.Session.IsDead ? 0u : PlayerCombatController.Instance?.ComboHint ?? 0u;
                if (_shownLink != link)
                {
                    _shownLink = link;
                    var next = HeroCatalog.FindSkillSlot(link);
                    _chainText.text = next == null ? "" : $"连携    [ {next.HotkeyLabel} ]   {next.DisplayName}";
                }
            }
            UpdateRangeIndicator(client, _hoveredSkillSlot);
            UpdateDeathOverlay(client);
        }

        void UpdateNetworkBanner(LunaClient client)
        {
            if (client == null || CharacterSelectLoginFlow.IsOpen)
            {
                LunaUiPopup.SetNetworkBanner(false);
                return;
            }
            if (client.ReconnectGaveUp)
            {
                LunaUiPopup.SetNetworkBanner(true, "与服务器连接已断开，请点击重试重新连接", showRetry: true,
                    onRetry: () => client.RequestManualReconnect());
            }
            else if (!string.IsNullOrEmpty(client.ReconnectStatus))
            {
                LunaUiPopup.SetNetworkBanner(true, "网络波动：" + client.ReconnectStatus, showRetry: false);
            }
            else
            {
                LunaUiPopup.SetNetworkBanner(false);
            }
        }

        void UpdateHurtFlash()
        {
            var presenter = CombatWorldPresenter.Instance;
            if (presenter == null)
            {
                if (_hurtFlashImage.color.a > 0f)
                    _hurtFlashImage.color = new Color(0.85f, 0.08f, 0.08f, 0f);
                return;
            }
            var rem = presenter.PlayerHurtFlashUntil - Time.unscaledTime;
            var alpha = rem > 0f ? Mathf.Clamp01(rem / 0.34f) * 0.24f : 0f;
            var c = _hurtFlashImage.color;
            if (Mathf.Abs(c.a - alpha) > 0.005f)
                _hurtFlashImage.color = new Color(0.85f, 0.08f, 0.08f, alpha);
        }


        void UpdatePlayerUnit(LunaClient client)
        {
            var attrs = client.Session.Attributes;
            var hp = Mathf.Max(0f, attrs.Hp);
            var maxHp = attrs.MaxHp > 0f ? attrs.MaxHp : 100f;
            var mp = Mathf.Max(0f, attrs.Mp);
            var maxMp = attrs.MaxMp > 0f ? attrs.MaxMp : 100f;

            var targetHpPct = Mathf.Clamp01(hp / maxHp);
            var targetMpPct = Mathf.Clamp01(mp / maxMp);
            var k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
            _displayHpPct = Mathf.Lerp(_displayHpPct, targetHpPct, k);
            _displayMpPct = Mathf.Lerp(_displayMpPct, targetMpPct, k);
            _hpFill.fillAmount = _displayHpPct;
            _mpFill.fillAmount = _displayMpPct;

            // 低血量警示脉动
            var lowHp = targetHpPct > 0f && targetHpPct < 0.30f;
            _lowHpBorder.color = lowHp
                ? new Color(1f, 0.22f, 0.18f, 0.45f + 0.40f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)))
                : new Color(1f, 0.22f, 0.18f, 0f);

            var hpInt = Mathf.CeilToInt(hp);
            var maxHpInt = Mathf.CeilToInt(maxHp);
            if (hpInt != _lastHpInt || maxHpInt != _lastMaxHpInt)
            {
                _lastHpInt = hpInt;
                _lastMaxHpInt = maxHpInt;
                _hpText.text = $"HP  {hpInt} / {maxHpInt}";
            }

            var mpInt = Mathf.CeilToInt(mp);
            var maxMpInt = Mathf.CeilToInt(maxMp);
            if (mpInt != _lastMpInt || maxMpInt != _lastMaxMpInt)
            {
                _lastMpInt = mpInt;
                _lastMaxMpInt = maxMpInt;
                _mpText.text = $"MP  {mpInt} / {maxMpInt}";
            }

            var heroId = HeroCatalog.NormalizeHeroId((int)attrs.HeroId);
            var pname = string.IsNullOrEmpty(attrs.Name) ? "冒险者" : attrs.Name;
            if (heroId != _lastHeroId || pname != _lastPlayerName)
            {
                _lastHeroId = heroId;
                _lastPlayerName = pname;
                var def = HeroCatalog.Get(heroId);
                _playerNameText.text = $"{pname}  ·  {def.ProfessionName}";
                var portraitTex = LunaIllustrations.Portrait(def, out var faceUv);
                _playerPortraitRaw.uvRect = faceUv;
                _playerPortraitRaw.texture = portraitTex;
                _playerPortraitRaw.enabled = portraitTex != null;
                _playerPortraitIcon.enabled = portraitTex == null;
                if (portraitTex == null && LunaTheme.Skin != null)
                    _playerPortraitIcon.sprite = def.Gender == 1 ? LunaTheme.Skin.iconMedallion : LunaTheme.Skin.iconSwords;
            }

            // 自身 Buff / Debuff
            _selfBadges.Show(client.Combat.State,client.Session.PlayerId,client.Session.PlayerId);
        }

        void StyleTarget(bool boss, bool elite, string displayName)
        {
            _bossQuarter = -1;
            _noticeUntil = boss ? Time.unscaledTime + 2f : 0f;
            if (boss) _bossNotice.text = $"◆   锁定首领   ·   {displayName}   ◆";
            // 普通 / 精英 / 首领三级视觉分化
            if (boss)
            {
                _targetFrame.sizeDelta = new Vector2(574f, 82f);
                LunaTheme.Apply(_targetFrameBg, LunaTheme.Part.Window);
                LunaTheme.Apply(_targetHpFill, LunaTheme.Part.BarBoss, Image.Type.Filled);
                _targetOrnament.enabled = true;
                _targetNameText.color = new Color(1f, 0.72f, 0.24f);
                _targetNameText.text = $"[首领] {displayName}";
            }
            else if (elite)
            {
                _targetFrame.sizeDelta = new Vector2(410f, 82f);
                LunaTheme.Apply(_targetFrameBg, LunaTheme.Part.Window);
                LunaTheme.Apply(_targetHpFill, LunaTheme.Part.BarBoss, Image.Type.Filled);
                _targetOrnament.enabled = false;
                _targetNameText.color = LunaTheme.Gold;
                _targetNameText.text = $"[精英] {displayName}";
            }
            else
            {
                _targetFrame.sizeDelta = new Vector2(360f, 76f);
                LunaTheme.Apply(_targetFrameBg, LunaTheme.Part.PanelRunestone);
                LunaTheme.Apply(_targetHpFill, LunaTheme.Part.BarHp, Image.Type.Filled);
                _targetOrnament.enabled = false;
                _targetNameText.color = LunaTheme.Ink;
                _targetNameText.text = displayName;
            }
            _targetNameText.fontSize = boss ? 20 : 16;
            if (boss) _targetHpFill.color = new Color32(234, 53, 80, 255);
            _targetHpFill.type = Image.Type.Filled;
            _targetHpFill.fillMethod = Image.FillMethod.Horizontal;
        }

        void ShowTargetHealth(float fraction)
        {
            // 仅描述已观测血量，不推断转阶段、狂暴或任务进度。
            if (_lastTargetIsBoss)
            {
                var quarter = Mathf.CeilToInt(fraction * 4f);
                if (_bossQuarter > quarter && quarter > 0)
                {
                    _bossNotice.text = $"◆   首领生命值降至 {quarter * 25}% 以下   ◆";
                    _noticeUntil = Time.unscaledTime + 1.6f;
                }
                if (quarter <= 0) _noticeUntil = 0;
                if (_bossQuarter < 0 || quarter < _bossQuarter) _bossQuarter = quarter;
            }
            _targetHpFill.fillAmount = fraction;
            _targetTrail.fillAmount = Mathf.Max(fraction, _targetTrail.fillAmount - Mathf.Min(.05f, Time.unscaledDeltaTime) * .65f);
        }

        void UpdateTargetUnit(LunaClient client)
        {
            var presenter = CombatWorldPresenter.Instance;
            var tid = client.Combat.State.SelectedTargetId;
            if (presenter == null || tid == 0 || !presenter.TryGetMonster(tid, out var mv) || mv.IsDead)
            {
                if (_targetFrame.gameObject.activeSelf)
                    _targetFrame.gameObject.SetActive(false);
                _lastTargetId = 0;
            }
            else
            {
                if (!_targetFrame.gameObject.activeSelf)
                    _targetFrame.gameObject.SetActive(true);

                if (tid != _lastTargetId || mv.IsBoss != _lastTargetIsBoss || mv.IsElite != _lastTargetIsElite)
                {
                    _lastTargetId = tid;
                    _lastTargetIsBoss = mv.IsBoss;
                    _lastTargetIsElite = mv.IsElite;

                    StyleTarget(mv.IsBoss, mv.IsElite, mv.DisplayName);
                    _targetTrail.fillAmount = 0;
                }

                var curHp = Mathf.CeilToInt(Mathf.Max(0f, mv.Hp));
                var maxHp = Mathf.CeilToInt(Mathf.Max(1f, mv.MaxHp));
                ShowTargetHealth(Mathf.Clamp01(mv.Hp / Mathf.Max(1f, mv.MaxHp)));
                if (curHp != _lastTargetHp || maxHp != _lastTargetMaxHp)
                {
                    _lastTargetHp = curHp;
                    _lastTargetMaxHp = maxHp;
                    _targetHpText.text = $"{curHp} / {maxHp}";
                }

                _targetBadges.Show(client.Combat.State,tid,client.Session.PlayerId);
            }

            // 横幅只报本人附近的落点。先显示脚下危险，再显示附近即将爆发的圆。
            var list = client.Combat.State.Telegraphs;
            float duration=0, soonest=float.MaxValue;
            uint skill=0;
            bool inside=false;
            if (list.Count>0)
            {
                var world=client.GetComponent<LunaWorldBinder>();
                if (world && world.TryLocalPosition(out var pos))
                {
                    foreach (var t in list)
                    {
                        float remain=t.TriggerAt-Time.unscaledTime;
                        var delta=t.Center-pos;
                        float d2=delta.x*delta.x+delta.z*delta.z;
                        bool danger=d2<=t.Radius*t.Radius;
                        if (remain<=0 || d2>(t.Radius+4)*(t.Radius+4) || (inside && !danger)) continue;
                        if (danger==inside && remain>=soonest) continue;
                        inside=danger;
                        soonest=remain;
                        duration=t.TriggerAt-t.StartAt;
                        skill=t.SkillId;
                    }
                }
            }
            ShowCastWarning(soonest,duration,skill,inside);
        }

        void ShowCastWarning(float soonest,float duration,uint skill,bool inside)
        {
            var casting = soonest < float.MaxValue;
            var left = _noticeUntil - Time.unscaledTime;
            var show = !casting && left > 0 && _targetFrame.gameObject.activeSelf;
            if (_bossNotice.gameObject.activeSelf != show) _bossNotice.gameObject.SetActive(show);
            if (show) _bossNotice.canvasRenderer.SetAlpha(Mathf.Clamp01(left * 4f));
            if (casting)
            {
                _castProgress.fillAmount = 1f - Mathf.Clamp01(soonest / Mathf.Max(duration,.01f));
                _telegraphText.color = soonest < .8f ? Color.white : LunaTheme.Gold;
                if (!_telegraphBanner.activeSelf)
                    _telegraphBanner.SetActive(true);
                var title=ValleyAttacks.Name(skill) ?? "范围攻击";
                var hint=inside ? "立即离开" : "避开红圈";
                _telegraphText.text=$"{title}   ·   {soonest:0.0} 秒   ·   {hint}";
            }
            else if (_telegraphBanner.activeSelf)
            {
                _telegraphBanner.SetActive(false);
            }
        }

        LunaRadar _radar;
        Text _nearPlayers, _nearMonsters, _tracking;
        float _nextRadar;

        void UpdateTracking(bool located, uint queuePosition, bool ready)
        {
            _nearPlayers.text = located ? $"◆  玩家   {_radar.Players}" : "等待坐标同步";
            _nearMonsters.text = located ? $"◆  怪物   {_radar.Monsters}" : "";
            _tracking.text = queuePosition > 0 ?
                (ready ? "分线已就绪" : $"分线排队  #{queuePosition}") :
                _radar.TargetMeters >= 0 ? $"锁定目标  {_radar.TargetMeters} m" :
                _radar.TrackingQuest ? $"◆ 主线  {_radar.QuestMeters} m" : "未锁定目标";
        }

        void UpdateMapAndBadges(LunaClient client)
        {
            // 和战斗渲染解耦，10 Hz 更新雷达，不发送额外查询。
            if (Time.unscaledTime >= _nextRadar)
            {
                _nextRadar = Time.unscaledTime + .1f;
                var binder = client.GetComponent<LunaWorldBinder>();
                var self = Vector3.zero;
                bool located = binder && binder.TryLocalPosition(out self);
                _radar.Refresh(client.Aoi, located, self, _lastTargetId);
                _vaultLabel.text = client.InEmberTrial ? "返回旧哨所" : client.IsDungeon ? "返回大世界" :
                    client.CanEnterEmber ? "进入余烬试炼" : client.NearbyDungeon!=null ? "旧哨所 · 试炼入口" : "月轮圣殿 · 2102";
                _mapTitleText.text = (client.InEmberTrial ? "余烬试炼" : client.IsDungeon ? "月轮圣殿" : "野外地图") +
                    $"  {client.Session.MapTemplateId}   ·   60 m";
                _mapLineText.text = client.IsDungeon ? "副本独立空间" :
                    $"分线 {Mathf.Max(1, (int)client.Lines.LineNo)}  ·  {client.Lines.Occupancy} 人";
                UpdateTracking(located, client.Lines.QueuePosition, client.Lines.QueueReady);
                var goal=FieldPath.Target;
                if(goal!=null && located)_tracking.text=$"{goal.title}{goal.team} {Vector2.Distance(goal.Center,new Vector2(self.x,self.z)):F0}m";
            }

            var friendPending = client.Friends != null ? client.Friends.RequestBadge : 0;
            if (friendPending != _lastFriendBadge)
            {
                _lastFriendBadge = friendPending;
                _friendBadgeObj.SetActive(friendPending > 0);
                if (friendPending > 0)
                    _friendBadgeText.text = friendPending > 9 ? "9+" : friendPending.ToString();
            }

            var mailBadge = client.Mail != null ? (client.Mail.Page.UnreadTotal + client.Mail.Page.Unclaimed) : 0;
            if (mailBadge != _lastMailBadge)
            {
                _lastMailBadge = mailBadge;
                _mailBadgeObj.SetActive(mailBadge > 0);
                if (mailBadge > 0)
                    _mailBadgeText.text = mailBadge > 9 ? "9+" : mailBadge.ToString();
            }


        }

        // 只保留上次显示的行引用。固定长度队列滚动时也要识别内容变化。
        readonly List<string> _shownLines = new List<string>(6);
        bool _feedInitialized;

        void UpdateFeed(LunaClient client)
        {
            var feed = client.Combat.State.RecentFeed;
            if (_feedInitialized && feed.Count == _shownLines.Count)
            {
                int i = 0;
                while (i < feed.Count && _shownLines[i] == feed[i]) ++i;
                if (i == feed.Count) return;
            }
            _feedInitialized = true;
            _shownLines.Clear();
            _shownLines.AddRange(feed);
            var snap = feed.Count > 0 ? string.Join("\n", feed) : "已进入冒险世界，按 [Tab] 锁定怪物，[Q/1-6] 施放技能";
            if (snap != _lastFeedSnapshot)
            {
                _lastFeedSnapshot = snap;
                _feedText.text = snap;
            }
        }

        void UpdateSkillBar(LunaClient client)
        {
            var attrs = client.Session.Attributes;
            var prof = HeroCatalog.ResolveProfession(attrs.HeroId, attrs.ProfessionId);
            if (prof != _boundProfession)
            {
                _boundProfession = prof;
                var slots = HeroCatalog.GetSkillSlots(prof);
                for (var i = 0; i < _skillSlots.Length && i < slots.Length; i++)
                {
                    var w = _skillSlots[i];
                    var s = slots[i];
                    w.BoundSlot = s;
                    w.HotkeyText.text = s.HotkeyLabel;
                    w.NameText.text = s.DisplayName;
                    w.MpText.text = s.MpCost > 0 ? s.MpCost + "MP" : "";
                    w.LastCdTenths = -1;

                    var customTex = LunaIllustrations.Skill(s, i, out var uv) ?? LoadSkillIcon(s.IconResourcePath);
                    w.CustomIconRaw.uvRect = uv;
                    if (customTex != null)
                    {
                        w.CustomIconRaw.texture = customTex;
                        w.CustomIconRaw.enabled = true;
                        w.FallbackIcon.enabled = false;
                    }
                    else
                    {
                        w.CustomIconRaw.enabled = false;
                        var fantSprite = LunaTheme.GetWarriorSkillIcon(s.SkillId);
                        w.FallbackIcon.sprite = fantSprite;
                        w.FallbackIcon.enabled = fantSprite != null;
                    }
                }
            }

            var isDead = client.Session.IsDead;
            var mp = attrs.Mp;
            for (var i = 0; i < _skillSlots.Length; i++)
            {
                var w = _skillSlots[i];
                var s = w.BoundSlot;
                if (s == null)
                    continue;

                int needed=client.LockedUntil(s.SkillId);
                w.Button.interactable=!isDead && needed==0;
                if (needed!=0)
                {
                    if (w.LastCdTenths!=-100-needed)
                        w.CdText.text=needed<0 ? "…" : "Lv."+needed;
                    w.LastCdTenths=-100-needed;
                    w.CooldownRadial.enabled=true;
                    w.CooldownRadial.fillAmount=1;
                    w.LackMpOverlay.enabled=false;
                    w.LastLackMp=false;
                    continue;
                }
                var rem = client.Combat.State.RemainingCooldown(s.SkillId);
                var cdTenths = rem > 0.05f ? Mathf.CeilToInt(rem * 10f) : 0;
                var lackMp = s.MpCost > 0 && mp < s.MpCost;

                if (cdTenths > 0)
                {
                    w.CooldownRadial.enabled = true;
                    // 估算归一化径向遮罩比例（短 CD 按 3s，长 CD 按 12s 平滑扫掠）
                    var denom = Mathf.Max(.01f, s.Cooldown);
                    w.CooldownRadial.fillAmount = Mathf.Clamp01(rem / denom);
                    if (cdTenths != w.LastCdTenths)
                        w.CdText.text = (cdTenths / 10f).ToString("0.0");
                }
                else if (w.LastCdTenths != 0)
                {
                    w.CooldownRadial.enabled = false;
                    w.CdText.text = "";
                }
                w.LastCdTenths = cdTenths;

                if (lackMp != w.LastLackMp)
                {
                    w.LastLackMp = lackMp;
                    w.LackMpOverlay.enabled = lackMp;
                }
                if (isDead != w.LastDead)
                {
                    w.LastDead = isDead;
                    w.Button.interactable = !isDead;
                }
            }

            var err = Time.unscaledTime < client.Combat.State.LastCastErrorUntil
                ? client.Combat.State.LastCastError
                : "";
            if (err != _lastCastError)
            {
                _lastCastError = err;
                _castErrorText.text = err;
            }
        }

        void UpdateRangeIndicator(LunaClient client, HeroSkillSlot hoveredSlot)
        {
            var show = hoveredSlot != null && hoveredSlot.IsGroundTargeted && hoveredSlot.Radius > 0.2f
                && client != null && client.IsOnMap && !client.Session.IsDead;
            if (!show)
            {
                if (_rangeIndicator != null && _rangeIndicator.gameObject.activeSelf)
                    _rangeIndicator.gameObject.SetActive(false);
                return;
            }

            if (_rangeIndicator == null)
            {
                var go = new GameObject("LunaSkillRangePreview");
                _rangeIndicator = go.AddComponent<LineRenderer>();
                _rangeIndicator.useWorldSpace = true;
                _rangeIndicator.loop = true;
                _rangeIndicator.widthMultiplier = 0.14f;
                _rangeIndicator.positionCount = 36;
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                    _rangeIndicator.sharedMaterial = new Material(shader);
            }

            var presenter = CombatWorldPresenter.Instance;
            var center = Vector3.zero;
            if (presenter != null && client.Combat.State.SelectedTargetId != 0 &&
                presenter.TryGetMonster(client.Combat.State.SelectedTargetId, out var mon) && !mon.IsDead)
            {
                center = mon.transform.position;
            }
            else
            {
                var binder = client.GetComponent<LunaWorldBinder>();
                if (binder != null && binder.LocalPawn != null)
                {
                    var tf = binder.LocalPawn;
                    var fwd = tf.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                    center = tf.position + fwd.normalized * Mathf.Min(hoveredSlot.Range * 0.6f, 14f);
                }
            }

            var col = hoveredSlot.ReadyColor;
            col.a = 0.85f;
            _rangeIndicator.startColor = col;
            _rangeIndicator.endColor = col;
            var r = Mathf.Max(0.8f, hoveredSlot.Radius);
            var y = center.y + 0.18f;
            const int segs = 36;
            for (var i = 0; i < segs; i++)
            {
                var ang = i * (Mathf.PI * 2f / segs);
                _rangeIndicator.SetPosition(i, new Vector3(center.x + Mathf.Cos(ang) * r, y, center.z + Mathf.Sin(ang) * r));
            }
            if (!_rangeIndicator.gameObject.activeSelf)
                _rangeIndicator.gameObject.SetActive(true);
        }

        void UpdateDeathOverlay(LunaClient client)
        {
            bool canTransfer = !client.IsBusy && !client.Session.IsDead;
            if (_vaultButton && _vaultButton.interactable != canTransfer)
                _vaultButton.interactable = canTransfer;
            if (client.Session.IsDead)
            {
                // 先丢弃旧确认，再显示复活层。复活后由玩家重新选择，不重放切图。
                LunaUiPopup.CancelMapTransfer();
                if (_deadSinceAt < 0f)
                {
                    _deadSinceAt = Time.unscaledTime;
                    _autoRespawnSent = false;
                    if (_respawnBtn != null)
                        _respawnBtn.interactable = true;
                }
                if (!_deathOverlay.activeSelf)
                {
                    _deathOverlay.transform.SetAsLastSibling();
                    _deathOverlay.SetActive(true);
                }

                var rem = Mathf.Max(0f, 3.0f - (Time.unscaledTime - _deadSinceAt));
                if (rem <= 0.05f && !_autoRespawnSent)
                {
                    _autoRespawnSent = true;
                    if (_respawnBtn != null)
                        _respawnBtn.interactable = false;
                    _ = client.RespawnAsync();
                }
                _deathCountdownText.text = rem > 0.05f
                    ? $"你已在战斗中倒下\n{rem:0.0} 秒后自动复活..."
                    : "正在向服务器请求复活...";
            }
            else
            {
                _deadSinceAt = -1f;
                _autoRespawnSent = false;
                if (_deathOverlay.activeSelf)
                    _deathOverlay.SetActive(false);
            }
        }

        static Texture2D LoadSkillIcon(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            if (IconCache.TryGetValue(path, out var tex))
                return tex;
            tex = Resources.Load<Texture2D>(path);
            IconCache[path] = tex;
            return tex;
        }
    }
}
