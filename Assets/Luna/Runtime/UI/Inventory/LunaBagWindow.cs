using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 权威背包与货币界面（严格绑定 LunaClient.Mail.Bag = AuthoritativeBag 真实服务端快照）：
    /// - 使用 FANTASTIC UI 24 格九宫格物品槽 + 真实物品图标 + 悬停 Tooltip
    /// - 绝不在客户端凭空伪造物品或修改金币数量，数据仅来自 FullStateSnapshotRsp
    /// </summary>
    public sealed class LunaBagWindow : MonoBehaviour
    {
        public static LunaBagWindow Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._open;

        const int SlotCount = 24;
        const string WindowKey = "LunaBagWindow";

        sealed class BagSlotView
        {
            public Image Icon;
            public Text CountText;
            public Text NameText;
            public Image HoverFrame;
            public uint ItemId;
            public uint Count;
        }

        GameObject _windowObj;
        Text _goldText;
        Text _diamondText;
        Text _metaText;
        readonly BagSlotView[] _slots = new BagSlotView[SlotCount];
        readonly List<KeyValuePair<uint, uint>> _sorted = new List<KeyValuePair<uint, uint>>(SlotCount);
        bool _open;
        ulong _lastAssetVersion = ulong.MaxValue;
        int _lastItemCount = -1;

        public static void Toggle()
        {
            var inst = Ensure();
            inst.SetOpen(!inst._open);
        }

        public static LunaBagWindow Ensure()
        {
            if (Instance != null)
                return Instance;
            var root = LunaUiRoot.Ensure();
            var go = new GameObject("LunaBagWindow", typeof(RectTransform));
            go.transform.SetParent(root.WindowLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            Instance = go.AddComponent<LunaBagWindow>();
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
            var win = LunaUiFactory.CreateWindowFrame(transform, "BagPanel", "冒 险 背 包",
                new Vector2(540f, 520f), () => SetOpen(false), out _);
            _windowObj = win.gameObject;

            // 顶部货币栏（仅读取服务端真实 1001 金币 / 1002 钻石）
            var currencyBar = LunaUiFactory.CreatePanel(win, "CurrencyBar", LunaTheme.Part.LabelLeather,
                new Vector2(492f, 40f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(currencyBar, 0f, -74f, 492f, 40f);

            var coinIcon = LunaUiFactory.CreateSpriteImage(currencyBar, "CoinIcon", LunaTheme.Skin?.iconCoins, false);
            LunaUiFactory.SetAnchorTopLeft(coinIcon.rectTransform, 14f, -8f, 24f, 24f);
            coinIcon.preserveAspect = true;
            _goldText = LunaUiFactory.CreateText(currencyBar, "GoldText", "金币：0", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopLeft(_goldText.rectTransform, 44f, -6f, 170f, 28f);

            var diaIcon = LunaUiFactory.CreateSpriteImage(currencyBar, "DiaIcon", LunaTheme.Skin?.diamondIcon, false);
            LunaUiFactory.SetAnchorTopLeft(diaIcon.rectTransform, 224f, -8f, 24f, 24f);
            diaIcon.preserveAspect = true;
            _diamondText = LunaUiFactory.CreateText(currencyBar, "DiaText", "钻石：0", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.Azure);
            LunaUiFactory.SetAnchorTopLeft(_diamondText.rectTransform, 254f, -6f, 170f, 28f);

            // 6x4 物品槽网格（对象固定预创建，刷新零 Instantiate）
            var gridBg = LunaUiFactory.CreatePanel(win, "GridBg", LunaTheme.Part.PanelRunestone,
                new Vector2(492f, 336f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(gridBg, 0f, -122f, 492f, 336f);

            var gridGo = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(gridBg, false);
            LunaUiFactory.Stretch(gridGo.GetComponent<RectTransform>(), 14f, 14f, 14f, 14f);
            var grid = gridGo.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(72f, 72f);
            grid.spacing = new Vector2(6f, 6f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 6;

            for (var i = 0; i < SlotCount; i++)
            {
                var idx = i;
                var slotRect = LunaUiFactory.CreatePanel(gridGo.transform, "BagSlot_" + i,
                    LunaTheme.Part.Slot, new Vector2(72f, 72f), raycast: true);

                var icon = LunaUiFactory.CreateSpriteImage(slotRect, "ItemIcon", null, false);
                LunaUiFactory.Stretch(icon.rectTransform, 10f, 16f, 10f, 8f);
                icon.preserveAspect = true;
                icon.enabled = false;

                var countTxt = LunaUiFactory.CreateText(slotRect, "Count", "", 13, FontStyle.Bold,
                    TextAnchor.LowerRight, LunaTheme.Gold);
                LunaUiFactory.SetAnchorBottomRight(countTxt.rectTransform, -5f, 3f, 62f, 18f);

                var nameTxt = LunaUiFactory.CreateText(slotRect, "Name", "", 10, FontStyle.Normal,
                    TextAnchor.UpperLeft, LunaTheme.InkMuted);
                LunaUiFactory.SetAnchorTopLeft(nameTxt.rectTransform, 5f, -3f, 62f, 16f);

                var hover = LunaUiFactory.CreateSpriteImage(slotRect, "Hover", LunaTheme.Skin?.selectionFrame, false);
                LunaUiFactory.Stretch(hover.rectTransform, -2f, -2f, -2f, -2f);
                hover.enabled = false;

                var view = new BagSlotView
                {
                    Icon = icon,
                    CountText = countTxt,
                    NameText = nameTxt,
                    HoverFrame = hover
                };
                _slots[i] = view;

                var trigger = slotRect.gameObject.AddComponent<LunaUiTooltipTrigger>();
                trigger.ContentProvider = () => BuildItemTooltip(_slots[idx]);
                trigger.HoverChanged = h => _slots[idx].HoverFrame.enabled = h && _slots[idx].ItemId != 0;
            }

            // 底部同步版本信息与说明
            _metaText = LunaUiFactory.CreateText(win, "MetaText", "权威资产快照待同步（击杀怪物或领取邮件附件后自动刷新）",
                12, FontStyle.Normal, TextAnchor.MiddleLeft, LunaTheme.InkMuted);
            LunaUiFactory.SetAnchorBottomLeft(_metaText.rectTransform, 24f, 16f, 360f, 28f);

            var closeBtn = LunaUiFactory.CreateButton(win, "BottomClose", "关  闭", LunaTheme.Part.Button,
                new Vector2(106f, 34f), () => SetOpen(false), 14);
            LunaUiFactory.SetAnchorBottomRight(closeBtn.GetComponent<RectTransform>(), -24f, 14f, 106f, 34f);

            _windowObj.SetActive(false);
        }

        (string title, string subtitle, string body) BuildItemTooltip(BagSlotView slot)
        {
            if (slot == null || slot.ItemId == 0)
                return ("", "", "");
            var name = CombatClient.FormatItemName(slot.ItemId);
            return (name, $"物品编号 #{slot.ItemId}  |  持有数量：{slot.Count}",
                "服务端权威背包物品。可通过击杀怪物掉落与邮箱领取附件获得。");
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
                ForceRefresh();
            }
            else
            {
                LunaUiRoot.Instance?.UnregisterWindow(WindowKey);
                LunaUiTooltip.Hide();
            }
        }

        void Update()
        {
            if (!_open)
                return;
            var client = LunaClient.Instance;
            var bag = client?.Mail?.Bag;
            if (bag == null)
                return;
            if (bag.AssetVersion != _lastAssetVersion || bag.Counts.Count != _lastItemCount)
                ForceRefresh();
        }

        void ForceRefresh()
        {
            var client = LunaClient.Instance;
            var bag = client?.Mail?.Bag;
            if (bag == null)
                return;

            _lastAssetVersion = bag.AssetVersion;
            _lastItemCount = bag.Counts.Count;

            bag.Counts.TryGetValue(1001u, out var gold);
            bag.Counts.TryGetValue(1002u, out var diamond);
            _goldText.text = $"金币：{gold}";
            _diamondText.text = $"钻石：{diamond}";

            _sorted.Clear();
            foreach (var kv in bag.Counts)
            {
                if (kv.Value > 0)
                    _sorted.Add(kv);
            }
            _sorted.Sort((a, b) => a.Key.CompareTo(b.Key));

            for (var i = 0; i < SlotCount; i++)
            {
                var v = _slots[i];
                if (i < _sorted.Count)
                {
                    var pair = _sorted[i];
                    v.ItemId = pair.Key;
                    v.Count = pair.Value;
                    v.Icon.sprite = LunaTheme.GetItemIcon(pair.Key);
                    v.Icon.enabled = v.Icon.sprite != null;
                    v.CountText.text = pair.Value.ToString();
                    var fullName = CombatClient.FormatItemName(pair.Key);
                    v.NameText.text = fullName.Length > 7 ? fullName.Substring(0, 7) : fullName;
                }
                else
                {
                    v.ItemId = 0;
                    v.Count = 0;
                    v.Icon.enabled = false;
                    v.CountText.text = "";
                    v.NameText.text = "";
                }
            }

            _metaText.text = bag.HasSnapshot
                ? $"已同步权威资产 v{bag.AssetVersion}  |  已占槽位 {_sorted.Count}/{SlotCount}"
                : "等待服务端下发资产快照（领取邮件附件后自动同步）";
        }
    }
}
