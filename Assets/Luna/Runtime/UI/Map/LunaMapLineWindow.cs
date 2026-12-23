using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 地图、分线切换、副本入口与轻量级实时小地图窗口（严格绑定真实 LunaClient.Lines 与 AOI 坐标）：
    /// - 展示当前地图、当前分线、真实在线人数（绝不伪造人数）
    /// - 调用原有 QueryMapLinesAsync / SwitchLineAsync / EnterDungeonAsync / EnterMapAsync
    /// - 内置轻量级 2D 雷达视图（本地主角绿点 + 可见远端玩家金点）
    /// </summary>
    public sealed class LunaMapLineWindow : MonoBehaviour
    {
        public static LunaMapLineWindow Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._open;

        const string WindowKey = "LunaMapLineWindow";
        const int MaxRadarDots = 36;

        GameObject _windowObj;
        Text _summaryText;
        Text _queueText;
        RectTransform _lineRows;
        Button _dungeonBtn;
        Text _dungeonBtnLabel;
        RectTransform _radarArea;
        RectTransform _selfDot;
        readonly List<RectTransform> _remoteDots = new List<RectTransform>(MaxRadarDots);

        bool _open;
        float _nextPollAt;
        string _lastLineSig = "";

        public static void Toggle()
        {
            var inst = Ensure();
            inst.SetOpen(!inst._open);
        }

        public static LunaMapLineWindow Ensure()
        {
            if (Instance != null)
                return Instance;
            var root = LunaUiRoot.Ensure();
            var go = new GameObject("LunaMapLineWindow", typeof(RectTransform));
            go.transform.SetParent(root.WindowLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            Instance = go.AddComponent<LunaMapLineWindow>();
            Instance.Build();
            return Instance;
        }

        void OnDestroy()
        {
            if (LunaUiRoot.Instance != null)
                LunaUiRoot.Instance.UnregisterWindow(WindowKey);
            if (Instance == this)
                Instance = null;
        }

        void Build()
        {
            var win = LunaUiFactory.CreateWindowFrame(transform, "MapLinePanel", "地 图 与 分 线",
                new Vector2(680f, 476f), () => SetOpen(false), out _);
            _windowObj = win.gameObject;

            // 左侧：轻量级实时小地图（以本地主角为中心 60m 视野）
            var leftCard = LunaUiFactory.CreatePanel(win, "RadarCard", LunaTheme.Part.PanelParchment,
                new Vector2(260f, 326f), raycast: false);
            LunaUiFactory.SetAnchorTopLeft(leftCard, 24f, -76f, 260f, 326f);

            var radarTitle = LunaUiFactory.CreateText(leftCard, "RadarTitle", "周围视野雷达 (60m)", 14, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.SetAnchorTopCenter(radarTitle.rectTransform, 0f, -10f, 240f, 24f);

            _radarArea = LunaUiFactory.CreatePanel(leftCard, "RadarBox", LunaTheme.Part.SlotDeep,
                new Vector2(228f, 228f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(_radarArea, 0f, -40f, 228f, 228f);

            var selfImg = LunaUiFactory.CreateSpriteImage(_radarArea, "SelfDot", LunaTheme.Skin?.roundedWhite, false);
            selfImg.color = LunaTheme.Emerald;
            _selfDot = selfImg.rectTransform;
            _selfDot.anchorMin = new Vector2(0.5f, 0.5f);
            _selfDot.anchorMax = new Vector2(0.5f, 0.5f);
            _selfDot.sizeDelta = new Vector2(10f, 10f);

            for (var i = 0; i < MaxRadarDots; i++)
            {
                var d = LunaUiFactory.CreateSpriteImage(_radarArea, "RemoteDot_" + i, LunaTheme.Skin?.roundedWhite, false);
                d.color = LunaTheme.Gold;
                d.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                d.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                d.rectTransform.sizeDelta = new Vector2(7f, 7f);
                d.gameObject.SetActive(false);
                _remoteDots.Add(d.rectTransform);
            }

            _summaryText = LunaUiFactory.CreateText(leftCard, "MapSummary", "当前位置待同步", 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.SetAnchorBottomCenter(_summaryText.rectTransform, 0f, 10f, 240f, 44f);

            // 右侧：分线列表 + 副本切换
            var rightTitle = LunaUiFactory.CreateText(win, "LinesTitle", "可用分线列表（点击切换）", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(rightTitle.rectTransform, 300f, -76f, 230f, 26f);

            var refreshBtn = LunaUiFactory.CreateButton(win, "RefreshLinesBtn", "刷新分线", LunaTheme.Part.Button,
                new Vector2(96f, 30f), RequestQueryLines, 13);
            LunaUiFactory.SetAnchorTopRight(refreshBtn.GetComponent<RectTransform>(), -24f, -74f, 96f, 30f);

            var scroll = LunaUiFactory.CreateScrollView(win, "LinesScroll", new Vector2(356f, 246f),
                out _lineRows, spacing: 6f, pad: 8);
            LunaUiFactory.SetAnchorTopLeft(scroll.GetComponent<RectTransform>(), 300f, -110f, 356f, 246f);

            _queueText = LunaUiFactory.CreateText(win, "QueueText", "", 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(_queueText.rectTransform, 300f, -364f, 356f, 28f);

            // 底部副本 / 主世界操作按钮
            _dungeonBtn = LunaUiFactory.CreateButton(win, "DungeonToggleBtn", "月轮圣殿 · 2102",
                LunaTheme.Part.Primary, new Vector2(220f, 40f), OnDungeonButtonClicked, 15);
            LunaUiFactory.SetAnchorBottomLeft(_dungeonBtn.GetComponent<RectTransform>(), 300f, 18f, 220f, 40f);
            _dungeonBtnLabel = _dungeonBtn.GetComponentInChildren<Text>();

            var closeBtn = LunaUiFactory.CreateButton(win, "CloseMapBtn", "关  闭", LunaTheme.Part.Button,
                new Vector2(116f, 40f), () => SetOpen(false), 15);
            LunaUiFactory.SetAnchorBottomRight(closeBtn.GetComponent<RectTransform>(), -24f, 18f, 116f, 40f);

            _windowObj.SetActive(false);
        }

        public void SetOpen(bool open)
        {
            _open = open;
            if (_windowObj != null)
                _windowObj.SetActive(open);
            if (open)
            {
                _windowObj.transform.SetAsLastSibling();
                LunaUiRoot.Ensure().RegisterOpenWindow(WindowKey, () => SetOpen(false));
                RequestQueryLines();
                RefreshLinesUi(force: true);
            }
            else
            {
                LunaUiRoot.Instance?.UnregisterWindow(WindowKey);
            }
        }

        void RequestQueryLines()
        {
            var client = LunaClient.Instance;
            if (client != null && client.IsOnMap && !client.IsDungeon)
                _ = client.QueryMapLinesAsync(quiet: true);
            _nextPollAt = Time.unscaledTime + 4f;
        }

        internal static void OnDungeonButtonClicked() => ConfirmDungeon(null);

        internal static void ConfirmDungeon(Luna.Protocol.PortalDef trial)
        {
            var client = LunaClient.Instance;
            if (client == null || !client.IsOnMap || client.IsBusy) return;
            if (client.Session.IsDead)
            {
                LunaUiPopup.ShowToast("请复活后再切换地图");
                return;
            }
            bool leaving = client.IsDungeon;
            if (!leaving && trial?.PortalId=="outpost_trial" && !client.CanEnterEmber) {
                LunaUiPopup.ShowToast(client.CampaignState?.Flags.Contains("OPEN_LATCH")==true ?
                    "瑟恩已获救，回村捷径已开启" : client.CampaignState?.StepId=="P03_LATCH" ?
                    "瑟恩已获救，跟随指引去松开木闩" : "请先完成粮车救援，按主线指引到达旧哨所");
                return;
            }
            var source = client.Session.MapInstanceId;
            LunaUiPopup.ShowMapTransferConfirm(leaving ? "返回大世界" : trial != null ? "余烬试炼 · 个人试炼" : "月轮圣殿 · 2102",
                leaving ? (client.InEmberTrial ? (client.CampaignState?.StepId=="P03_LATCH" ?
                    "瑟恩已获救。返回旧哨所，松开木闩？" : "提前返回旧哨所？本轮尚未完成，重新入场需从头挑战。") :
                    "离开当前副本，返回野外地图 1002？") : trial != null ? "Lv.3 · 单人挑战\n循着两声敲盾躲避黑矛，击碎三枚黑钉，救出瑟恩。" : "可单人进入，无需寻找传送门。\n确认离开当前地图，挑战遗迹守卫？",
                async () =>
                {
                    if (client == null || client.IsBusy || !client.IsOnMap || client.Session.IsDead ||
                        client.Session.MapInstanceId != source || client.IsDungeon != leaving) return;
                    if (IsOpen) Instance.SetOpen(false);
                    try
                    {
                        LunaUiPopup.ShowToast(leaving ? "正在返回大世界…" : trial != null ? "正在进入个人试炼…" : "正在进入月轮圣殿…");
                        if (leaving) await client.SwitchPublicMapAsync(Luna.Map.HelloMapCatalog.LineTemplateId);
                        else if (trial != null) await client.InteractPortalAsync(trial.PortalId);
                        else await client.EnterDungeonAsync();
                        if (client != null && client.IsDungeon == leaving && !string.IsNullOrEmpty(client.LastErrorUi))
                            LunaUiPopup.ShowError("切换地图失败", client.LastErrorUi);
                    }
                    catch (System.Exception ex)
                    {
                        LunaUiPopup.ShowError("切换地图失败", ex.Message);
                    }
                }, leaving ? "返回大世界" : "进入副本");
        }

        void Update()
        {
            if (!_open)
                return;
            var client = LunaClient.Instance;
            if (client == null)
                return;

            if (Time.unscaledTime >= _nextPollAt)
                RequestQueryLines();

            RefreshLinesUi(force: false);
            UpdateRadar(client);
        }

        void RefreshLinesUi(bool force)
        {
            var client = LunaClient.Instance;
            if (client == null)
                return;

            var lines = client.Lines;
            _dungeonBtnLabel.text = client.IsDungeon ? "返 回 主 世 界" : "月轮圣殿 · 2102";
            LunaTheme.ApplyButton(_dungeonBtn, client.IsDungeon ? LunaTheme.Part.Danger : LunaTheme.Part.Primary);

            _queueText.text = lines.QueuePosition > 0
                ? $"分线排队中：第 {lines.QueuePosition} 位{(lines.QueueReady ? "（已就绪）" : "")}"
                : (client.IsDungeon ? "当前位于独立副本实例" : $"当前位于：分线 {Mathf.Max(1, (int)lines.LineNo)}");

            var sig = $"{client.IsDungeon}|{lines.LineNo}|{lines.Occupancy}|{lines.Lines.Count}";
            for (var i = 0; i < lines.Lines.Count; i++)
            {
                var l = lines.Lines[i];
                sig += $"|{l.LineNo}:{l.Occupancy}/{l.SoftCap}";
            }
            if (!force && sig == _lastLineSig)
                return;
            _lastLineSig = sig;

            for (var i = _lineRows.childCount - 1; i >= 0; i--)
                Destroy(_lineRows.GetChild(i).gameObject);

            if (lines.Lines.Count == 0)
            {
                var empty = LunaUiFactory.CreateText(_lineRows, "Empty",
                    client.IsDungeon ? "副本内无需切换野外分线" : "暂无其他分线信息，点击“刷新分线”获取",
                    13, FontStyle.Normal, TextAnchor.MiddleCenter, LunaTheme.InkMuted);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;
                return;
            }

            for (var i = 0; i < lines.Lines.Count; i++)
            {
                var info = lines.Lines[i];
                var lineNo = info.LineNo;
                var isCurrent = !client.IsDungeon && lineNo == lines.LineNo;
                var cap = info.SoftCap > 0 ? info.SoftCap : lines.EffectiveSplitAt;

                var row = LunaUiFactory.CreatePanel(_lineRows, "LineRow_" + lineNo,
                    isCurrent ? LunaTheme.Part.LabelGold : LunaTheme.Part.TileLeather,
                    new Vector2(330f, 44f), raycast: false);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;

                var txt = LunaUiFactory.CreateText(row, "Info",
                    $"分线 {lineNo}   ({info.Occupancy} / {cap} 人){(isCurrent ? "  [当前]" : "")}",
                    14, FontStyle.Bold, TextAnchor.MiddleLeft,
                    isCurrent ? LunaTheme.InkDark : LunaTheme.Ink, addShadow: !isCurrent);
                LunaUiFactory.Stretch(txt.rectTransform, 14f, 4f, 100f, 4f);

                if (!isCurrent)
                {
                    var swBtn = LunaUiFactory.CreateButton(row, "Switch", "切  换", LunaTheme.Part.Primary,
                        new Vector2(82f, 30f), () =>
                        {
                            LunaUiPopup.ShowToast($"正在切换至分线 {lineNo}...");
                            _ = client.SwitchLineAsync(lineNo);
                        }, 13);
                    var r = swBtn.GetComponent<RectTransform>();
                    r.anchorMin = new Vector2(1f, 0.5f);
                    r.anchorMax = new Vector2(1f, 0.5f);
                    r.pivot = new Vector2(1f, 0.5f);
                    r.anchoredPosition = new Vector2(-10f, 0f);
                }
            }
        }

        void UpdateRadar(LunaClient client)
        {
            var binder = client.GetComponent<LunaWorldBinder>();
            Vector3 selfPos = Vector3.zero;
            var hasSelf = binder != null && binder.TryLocalPosition(out selfPos);
            _summaryText.text = hasSelf
                ? $"地图 {client.Session.MapTemplateId}  ·  分线 {Mathf.Max(1, (int)client.Lines.LineNo)}\n坐标 ({selfPos.x:0.0}, {selfPos.z:0.0})  ·  可见玩家 {client.Aoi.Entities.Count}"
                : $"地图 {client.Session.MapTemplateId}  ·  等待坐标同步";

            const float radarHalfPx = 104f;
            const float worldRange = 60f;
            var used = 0;

            if (hasSelf && client.Aoi != null)
            {
                foreach (var kv in client.Aoi.Entities)
                {
                    if (used >= MaxRadarDots)
                        break;
                    var e = kv.Value;
                    if (e == null || e.IsMonster)
                        continue;
                    var dx = (e.X - selfPos.x) / worldRange;
                    var dz = (e.Z - selfPos.z) / worldRange;
                    if (dx * dx + dz * dz > 1f)
                        continue;
                    var dot = _remoteDots[used++];
                    dot.gameObject.SetActive(true);
                    dot.anchoredPosition = new Vector2(dx * radarHalfPx, dz * radarHalfPx);
                }
            }

            for (var i = used; i < _remoteDots.Count; i++)
            {
                if (_remoteDots[i].gameObject.activeSelf)
                    _remoteDots[i].gameObject.SetActive(false);
            }
        }
    }
}
