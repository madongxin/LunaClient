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

        // config/tables/items.json 的展示副本，只展示配置，不参与定价、发奖和扣款。
        [System.Serializable]
        sealed class ItemRow
        {
            public uint item_id = 0;
            public string category = "";
            public uint max_stack = 0;
            public uint sell_price = 0;
        }

        [System.Serializable]
        sealed class DisplayTable { public ItemRow[] items = null; }

        readonly Dictionary<uint,ItemRow> _rows = new Dictionary<uint,ItemRow>();
        uint _pinned;
        uint _compare;
        Text _details, _comparison;
        Image _preview;

        static string Title(uint id) => id switch
        {
            1001 => "金币", 1002 => "钻石", 2001 => "生命药水", 2002 => "法力药水",
            3001 => "铁剑", _ => CombatClient.FormatItemName(id)
        };

        static string Category(ItemRow row) => row.category switch
        {
            "currency" => "货币", "equipment" => "装备", "consumable" => "消耗品", _ => "物品"
        };

        sealed class BagSlotView
        {
            public Image Frame;
            public Button Select;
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
        Text _metaText, weaponStatus;
        ulong shownProgress,shownPlayer;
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
                new Vector2(834f, 520f), () => SetOpen(false), out _);
            _windowObj = win.gameObject;

            // 顶部货币栏（仅读取服务端真实 1001 金币 / 1002 钻石）
            var currencyBar = LunaUiFactory.CreatePanel(win, "CurrencyBar", LunaTheme.Part.LabelLeather,
                new Vector2(492f, 40f), raycast: false);
            LunaUiFactory.SetAnchorTopLeft(currencyBar, 24f, -74f, 492f, 40f);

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

            var table = Resources.Load<TextAsset>("LunaItemDisplay");
            if (table)
            {
                var rows = JsonUtility.FromJson<DisplayTable>(table.text)?.items;
                if (rows != null) foreach (var row in rows) _rows[row.item_id] = row;
            }
            var info = LunaUiFactory.CreatePanel(win, "Inspect", LunaTheme.Part.PanelRunestone,
                new Vector2(280,384),false);
            LunaUiFactory.SetAnchorTopRight(info,-24,-74,280,384);
            _preview = LunaUiFactory.CreateSpriteImage(info, "Preview", null, false);
            _preview.preserveAspect = true;
            LunaUiFactory.SetAnchorTopCenter(_preview.rectTransform,0,-18,74,74);
            _details = LunaUiFactory.CreateText(info,"Details","",17,FontStyle.Bold,TextAnchor.UpperCenter,LunaTheme.Gold);
            LunaUiFactory.SetAnchorTopCenter(_details.rectTransform,0,-101,254,114);
            _comparison = LunaUiFactory.CreateText(info,"Comparison","",15,FontStyle.Normal,TextAnchor.UpperCenter,LunaTheme.Ink);
            LunaUiFactory.SetAnchorTopCenter(_comparison.rectTransform,0,-220,254,146);

            // 6x4 物品槽网格（对象固定预创建，刷新零 Instantiate）
            var gridBg = LunaUiFactory.CreatePanel(win, "GridBg", LunaTheme.Part.PanelRunestone,
                new Vector2(492f, 336f), raycast: false);
            LunaUiFactory.SetAnchorTopLeft(gridBg, 24f, -122f, 492f, 336f);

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
                    Frame = slotRect.GetComponent<Image>(),
                    Select = slotRect.gameObject.AddComponent<Button>(),
                    Icon = icon,
                    CountText = countTxt,
                    NameText = nameTxt,
                    HoverFrame = hover
                };
                _slots[i] = view;

                view.Select.targetGraphic = view.Frame;
                view.Select.transition = Selectable.Transition.None;
                view.Select.onClick.AddListener(() => Inspect(_slots[idx].ItemId));
                slotRect.gameObject.AddComponent<LunaUiButtonFeedback>();
                var trigger = slotRect.gameObject.AddComponent<LunaUiTooltipTrigger>();
                trigger.ContentProvider = () => BuildItemTooltip(_slots[idx]);
                trigger.HoverChanged = h => _slots[idx].HoverFrame.enabled = _slots[idx].ItemId != 0 && (h || _slots[idx].ItemId == _pinned);
            }

            // 底部同步版本信息与说明
            _metaText = LunaUiFactory.CreateText(win, "MetaText", "权威资产快照待同步（击杀怪物或领取邮件附件后自动刷新）",
                12, FontStyle.Normal, TextAnchor.MiddleLeft, LunaTheme.InkMuted);
            LunaUiFactory.SetAnchorBottomLeft(_metaText.rectTransform, 24f, 16f, 360f, 28f);

            weaponStatus=LunaUiFactory.CreateText(win,"TrainingWeapon","",15,FontStyle.Bold,TextAnchor.MiddleRight,LunaTheme.Gold);
            LunaUiFactory.SetAnchorBottomRight(weaponStatus.rectTransform,-144,14,312,34);
            var closeBtn = LunaUiFactory.CreateButton(win, "BottomClose", "关  闭", LunaTheme.Part.Button,
                new Vector2(106f, 34f), () => SetOpen(false), 14);
            LunaUiFactory.SetAnchorBottomRight(closeBtn.GetComponent<RectTransform>(), -24f, 14f, 106f, 34f);

            _windowObj.SetActive(false);
        }

        (string title, string subtitle, string body) BuildItemTooltip(BagSlotView slot)
        {
            if (slot == null || slot.ItemId == 0)
                return ("", "", "");
            var name = Title(slot.ItemId);
            return (name, $"物品编号 #{slot.ItemId}  |  持有数量：{slot.Count}",
                "点击查看详情，再点另一件物品进行对比。");
        }

        bool _loadingBag;

        // 进图首屏可能只包含 AOI。复用邮件模块的只读对账请求，不将未知资产当成零。
        async void RefreshMissingBag()
        {
            var client = LunaClient.Instance;
            if (_loadingBag || client == null || !client.IsOnMap || client.Mail == null ||
                client.Mail.Bag.HasSnapshot) return;
            _loadingBag = true;
            try
            {
                await client.Mail.ReconcileBagAsync(default);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("背包同步失败 " + ex.GetType().Name);
            }
            finally
            {
                _loadingBag = false;
                if (this && _open) ForceRefresh();
            }
        }

        public void SetOpen(bool open)
        {
            _open = open;
            _pinned = _compare = 0;
            if (_windowObj != null)
                _windowObj.SetActive(open);
            if (open)
            {
                _windowObj.transform.SetAsLastSibling();
                LunaUiRoot.Ensure().RegisterOpenWindow(WindowKey, () => SetOpen(false));
                RefreshMissingBag();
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
            var state=client.CampaignState;
            if(state==null) { weaponStatus.text=""; shownProgress=0; }
            else if(shownProgress!=state.Version || shownPlayer!=state.PlayerId) {
                shownProgress=state.Version; shownPlayer=state.PlayerId;
                var job=client.Chapter.Job(client.Session.Attributes.ProfessionId);
                weaponStatus.text=job==null?"":job.Weapon+" +"+state.WeaponRank+"    锻材 "+state.ForgeMaterial+
                    (state.Flags.Contains("FORGE_SEAL")?"    锻印":"");
            }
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
            _goldText.text = bag.HasSnapshot ? $"金币：{gold}" : "金币：—";
            _diamondText.text = bag.HasSnapshot ? $"钻石：{diamond}" : "钻石：—";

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
                    var fullName = Title(pair.Key);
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
                v.Select.interactable = v.ItemId != 0;
                var part = LunaTheme.Part.Slot;
                if (_rows.TryGetValue(v.ItemId, out var data))
                    part = data.category == "equipment" ? LunaTheme.Part.SlotGold :
                        data.category == "consumable" ? LunaTheme.Part.SlotDeep : LunaTheme.Part.SlotBone;
                LunaTheme.Apply(v.Frame,part);
            }
            if (!Find(_pinned,out _)) _pinned = _compare = 0;
            if (!Find(_compare,out _)) _compare = 0;
            RefreshDetails();
            _metaText.text = bag.HasSnapshot
                ? $"背包 v{bag.AssetVersion}  ·  已占槽位 {_sorted.Count}/{SlotCount}"
                : (_loadingBag ? "正在同步背包…" : "未取得资产快照，请重新打开背包");
        }

        bool Find(uint id, out uint count)
        {
            if (id != 0)
                foreach (var slot in _slots)
                    if (slot.ItemId == id) { count = slot.Count; return true; }
            count = 0;
            return false;
        }

        void Inspect(uint id)
        {
            if (!Find(id,out _)) return;
            if (_pinned == 0 || _pinned == id || _compare != 0)
            {
                _pinned = id == _pinned ? 0 : id;
                _compare = 0;
            }
            else _compare = id;
            RefreshDetails();
        }

        string Describe(uint id, uint count)
        {
            string label = $"{Title(id)}   × {count}";
            if (!_rows.TryGetValue(id,out var row)) return label + $"\n物品编号  {id}";
            return label + $"\n{Category(row)}   ·   编号 {id}\n堆叠上限  {row.max_stack}\n配置售价  {row.sell_price}";
        }

        void RefreshDetails()
        {
            foreach (var slot in _slots)
                slot.HoverFrame.enabled = slot.ItemId != 0 && slot.ItemId == _pinned;
            _preview.sprite = _pinned == 0 ? LunaTheme.Skin?.iconBackpack : LunaTheme.GetItemIcon(_pinned);
            _preview.enabled = _preview.sprite != null;
            _details.text = Find(_pinned,out var qty) ? Describe(_pinned,qty) : "物品详情";
            _comparison.text = Find(_compare,out var other)
                ? "——  对比物品  ——\n" + Describe(_compare,other)
                : (_pinned == 0 ? "点击物品查看详情" : "再选一件物品进行对比\n点击已选物品取消固定");
        }
    }
}
