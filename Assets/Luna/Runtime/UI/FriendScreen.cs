using System;
using System.Collections.Generic;
using System.Globalization;
using Luna.Bootstrap;
using Luna.Friends;
using Luna.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// Playable friend screen on the project's uGUI stack.
    /// The IMGUI friend panel stays available when LunaClientConfig.imguiFriendDebug is set.
    /// </summary>
    public sealed class FriendScreen : MonoBehaviour
    {
        public static bool OwnsPointer { get; private set; }

        static FriendScreen _instance;
        LunaClient _client;
        Font _font;
        GameObject _panel;
        Text _badge;
        Text _status;
        Text _count;
        InputField _query;
        RectTransform _rows;
        ScrollRect _scroll;
        int _signature;
        string _rowShape = "";
        ulong _confirmId;
        bool _confirmBlock;
        bool _confirmUnblock;
        bool _open;
        Text _diag;
        bool _diagOpen;
        Button _tabBtnFriends;
        Button _tabBtnRequests;
        Button _tabBtnBlocked;
        const string WindowKey = "FriendScreen";

        public static void ToggleFromHud()
        {
            if (_instance == null && LunaClient.Instance != null)
                Ensure(LunaClient.Instance);
            if (_instance != null)
                _instance.ToggleOpen();
        }

        public static void Ensure(LunaClient client)
        {
            if (client == null)
                return;
            if (client.Config != null && client.Config.imguiFriendDebug)
            {
                OwnsPointer = false;
                if (_instance != null)
                    _instance.gameObject.SetActive(false);
                return;
            }

            if (_instance == null)
            {
                var go = new GameObject("FriendScreen");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<FriendScreen>();
            }

            _instance.gameObject.SetActive(true);
            _instance._client = client;
            _instance.BuildOnce();
        }

        void BuildOnce()
        {
            if (_panel != null)
                return;
            _font = LunaTheme.UiFont;
            var root = LunaUiRoot.Ensure();

            var panelRect = LunaUiFactory.CreateWindowFrame(root.WindowLayer, "FriendWindow", "好  友  系  统",
                new Vector2(540f, 660f), () => Collapse(), out _);
            _panel = panelRect.gameObject;

            _count = LunaUiFactory.CreateText(_panel.transform, "FriendCount", "好友 0/0", 14, FontStyle.Bold,
                TextAnchor.MiddleLeft, LunaTheme.GoldSoft);
            Place(_count.rectTransform, 26, -72, 220, 26);

            var tabs = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabs.transform.SetParent(_panel.transform, false);
            Place(tabs.GetComponent<RectTransform>(), 24, -104, 492, 40);
            var tabLayout = tabs.GetComponent<HorizontalLayoutGroup>();
            tabLayout.spacing = 10;
            tabLayout.childControlWidth = true;
            tabLayout.childControlHeight = true;
            tabLayout.childForceExpandWidth = true;
            tabLayout.childForceExpandHeight = true;
            _tabBtnFriends = MakeButton(tabs.transform, "好  友", TabFriends);
            _tabBtnRequests = MakeButton(tabs.transform, "申  请", TabRequests);
            _tabBtnBlocked = MakeButton(tabs.transform, "黑名单", TabBlocked);

            var searchRow = new GameObject("Search", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            searchRow.transform.SetParent(_panel.transform, false);
            Place(searchRow.GetComponent<RectTransform>(), 24, -154, 492, 42);
            var sLayout = searchRow.GetComponent<HorizontalLayoutGroup>();
            sLayout.spacing = 10;
            sLayout.childControlWidth = false;
            sLayout.childControlHeight = true;
            sLayout.childForceExpandWidth = false;
            _query = MakeField(searchRow.transform, "输入角色名或 PlayerID 搜索添加");
            _query.GetComponent<LayoutElement>().minWidth = 370;
            _query.GetComponent<LayoutElement>().preferredWidth = 370;
            var searchBtn = MakeButton(searchRow.transform, "搜  索", DoSearch);
            LunaTheme.ApplyButton(searchBtn, LunaTheme.Part.Primary);
            searchBtn.GetComponent<LayoutElement>().preferredWidth = 112;

            _status = MakeLabel(_panel.transform, "", 14, TextAnchor.UpperLeft);
            Place(_status.rectTransform, 26, -204, 488, 36);
            _status.color = LunaTheme.Gold;

            _scroll = LunaUiFactory.CreateScrollView(_panel.transform, "FriendScroll", new Vector2(492, 392),
                out _rows, spacing: 6f, pad: 10);
            Place(_scroll.GetComponent<RectTransform>(), 24, -244, 492, 392);

            if (_client != null && _client.Config != null && _client.Config.friendDiagnostics)
            {
                panelRect.sizeDelta = new Vector2(540f, 780f);
                MakeButton(_panel.transform, "诊断", new Vector2(1, 1), new Vector2(1, 1),
                    new Vector2(-24, -648), new Vector2(108, 34), ToggleDiag);
                _diag = MakeLabel(_panel.transform, "", 13, TextAnchor.UpperLeft);
                Place(_diag.rectTransform, 24, -688, 492, 76);
                _diag.horizontalOverflow = HorizontalWrapMode.Wrap;
                _diag.verticalOverflow = VerticalWrapMode.Overflow;
                _diag.gameObject.SetActive(false);
            }

            _panel.SetActive(false);
        }

        void ToggleDiag()
        {
            _diagOpen = !_diagOpen;
            if (_diag != null)
                _diag.gameObject.SetActive(_diagOpen);
        }

        void LateUpdate()
        {
            var friends = _client != null ? _client.Friends : null;
            if (friends == null || _panel == null)
            {
                OwnsPointer = false;
                return;
            }

            var badgeCount = friends.RequestBadge > 0
                ? "好友 (" + friends.RequestBadge + (friends.RequestHasMore ? "+)" : ")")
                : "好友";
            var badge = badgeCount;
            if (_badge != null && _badge.text != badge)
                _badge.text = badge;
            if (_diag != null && _diagOpen)
                _diag.text = friends.DiagnosticsText();
            OwnsPointer = _open;
            if (!_open)
                return;
            var sig = Signature(friends);
            if (sig == _signature)
                return;
            _signature = sig;
            Rebuild(friends);
        }

        public static void Collapse()
        {
            if (_instance == null || !_instance._open)
                return;
            _instance._open = false;
            if (_instance._panel != null)
                _instance._panel.SetActive(false);
            if (_instance._client != null && _instance._client.Friends != null)
                _instance._client.Friends.PanelOpen = false;
            LunaUiRoot.Instance?.UnregisterWindow(WindowKey);
            _instance._signature = 0;
        }

        void ToggleOpen()
        {
            _open = !_open;
            if (_open)
            {
                MailScreen.Collapse();
                _panel.transform.SetAsLastSibling();
                LunaUiRoot.Ensure().RegisterOpenWindow(WindowKey, () => Collapse());
            }
            else
            {
                LunaUiRoot.Instance?.UnregisterWindow(WindowKey);
            }
            _panel.SetActive(_open);
            if (_client != null && _client.Friends != null)
                _client.Friends.PanelOpen = _open;
            _signature = 0;
            UpdateTabHighlight();
        }

        void UpdateTabHighlight()
        {
            if (_client?.Friends == null)
                return;
            var tab = _client.Friends.Tab;
            if (_tabBtnFriends != null)
                LunaTheme.ApplyButton(_tabBtnFriends, tab == FriendPanelTab.Friends ? LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
            if (_tabBtnRequests != null)
                LunaTheme.ApplyButton(_tabBtnRequests, tab == FriendPanelTab.Requests ? LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
            if (_tabBtnBlocked != null)
                LunaTheme.ApplyButton(_tabBtnBlocked, tab == FriendPanelTab.Blocked ? LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
        }

        void TabFriends()
        {
            SetTab(FriendPanelTab.Friends);
        }

        void TabRequests()
        {
            SetTab(FriendPanelTab.Requests);
        }

        void TabBlocked()
        {
            SetTab(FriendPanelTab.Blocked);
        }

        void SetTab(FriendPanelTab tab)
        {
            var friends = _client.Friends;
            friends.Tab = tab;
            UpdateTabHighlight();
            _signature = 0;
            if (tab == FriendPanelTab.Requests)
                _ = friends.RefreshRequestsAsync(default);
            else if (tab == FriendPanelTab.Blocked)
                _ = friends.RefreshBlockedAsync(default);
            else
                _ = friends.RefreshFriendsAsync(default);
        }

        void DoSearch()
        {
            if (_client == null || !_client.Friends.CanRequest)
                return;
            _ = _client.Friends.SearchAsync(_query != null ? _query.text : "", default);
        }

        void Rebuild(FriendClient friends)
        {
            var shape = RowShape(friends);
            if (shape == _rowShape && _rows.childCount > 0 && TryRefreshLabels(friends))
            {
                ApplyStatus(friends);
                return;
            }

            _rowShape = shape;
            for (var i = _rows.childCount - 1; i >= 0; i--)
                Destroy(_rows.GetChild(i).gameObject);

            ApplyStatus(friends);

            if (friends.SearchHit != null)
                AddSearchRow(friends);

            if (_confirmId != 0)
                AddConfirmRow(friends);

            if (friends.Tab == FriendPanelTab.Requests)
                BuildRequests(friends);
            else if (friends.Tab == FriendPanelTab.Blocked)
                BuildBlocked(friends);
            else
                BuildFriends(friends);
        }

        void ApplyStatus(FriendClient friends)
        {
            var status = !string.IsNullOrEmpty(friends.LastError) ? friends.LastError : friends.LastNotice ?? "";
            if (friends.DataStale)
                status = string.IsNullOrEmpty(status) ? "在线状态可能不是最新" : status + "\n在线状态可能不是最新";
            _status.text = status;
            _count.text = friends.FriendCount + "/" +
                          (friends.FriendCap == 0 ? "—" : friends.FriendCap.ToString(CultureInfo.InvariantCulture));
        }

        public static string RowShape(FriendClient friends)
        {
            var text = ((int)friends.Tab).ToString(CultureInfo.InvariantCulture);
            if (friends.SearchHit != null)
                text += "S" + friends.SearchHit.PlayerId.ToString(CultureInfo.InvariantCulture);
            text += "C" + friends.Tab.ToString();
            if (friends.Tab == FriendPanelTab.Requests)
            {
                for (var i = 0; i < friends.Requests.Count; i++)
                    text += "R" + (friends.Requests[i] != null ? friends.Requests[i].RequestId.ToString(CultureInfo.InvariantCulture) : "0");
            }
            else if (friends.Tab == FriendPanelTab.Blocked)
            {
                for (var i = 0; i < friends.Blocked.Count; i++)
                    text += "B" + (friends.Blocked[i] != null ? friends.Blocked[i].PlayerId.ToString(CultureInfo.InvariantCulture) : "0");
            }
            else
            {
                for (var i = 0; i < friends.Friends.Count; i++)
                    text += "F" + (friends.Friends[i] != null ? friends.Friends[i].PlayerId.ToString(CultureInfo.InvariantCulture) : "0");
            }

            return text;
        }

        public static List<string> CollectLabels(FriendClient friends, ulong confirmId, bool confirmBlock,
            bool confirmUnblock = false)
        {
            var labels = new List<string>();
            if (friends == null)
                return labels;
            if (friends.SearchHit != null)
                labels.Add(SearchLine(friends.SearchHit, friends.SearchRelation));
            if (confirmId != 0)
            {
                var ask = confirmUnblock
                    ? "确认解除拉黑 #" + confirmId + "？"
                    : (confirmBlock ? "确认拉黑 #" + confirmId + "？" : "确认删除好友 #" + confirmId + "？");
                labels.Add(ask);
            }
            if (friends.Tab == FriendPanelTab.Friends)
            {
                if (friends.Friends.Count == 0)
                    labels.Add(friends.FriendsLoading ? "加载中" : (!string.IsNullOrEmpty(friends.FriendListError) ? "加载失败，请重试" : "还没有好友"));
                else
                    for (var i = 0; i < friends.Friends.Count; i++)
                        if (friends.Friends[i] != null)
                            labels.Add(FriendClient.FormatFriendLine(friends.Friends[i]));
            }
            else if (friends.Tab == FriendPanelTab.Requests)
            {
                if (friends.Requests.Count == 0)
                    labels.Add(friends.RequestsLoading ? "加载中" : (!string.IsNullOrEmpty(friends.RequestListError) ? "加载失败，请重试" : "没有待处理的申请"));
                else
                    for (var i = 0; i < friends.Requests.Count; i++)
                    {
                        var row = friends.Requests[i];
                        if (row == null)
                            continue;
                        labels.Add(RequestLine(row));
                    }
            }
            else if (friends.Blocked.Count == 0)
            {
                labels.Add(friends.BlockedLoading ? "加载中" : (!string.IsNullOrEmpty(friends.BlockListError) ? "加载失败，请重试" : "黑名单是空的"));
            }
            else
            {
                for (var i = 0; i < friends.Blocked.Count; i++)
                {
                    if (friends.Blocked[i] == null)
                        continue;
                    labels.Add(FriendClient.DisplayName(friends.Blocked[i], true) + "  #" + friends.Blocked[i].PlayerId);
                }
            }

            return labels;
        }

        bool TryRefreshLabels(FriendClient friends)
        {
            var labels = CollectLabels(friends, _confirmId, _confirmBlock, _confirmUnblock);

            var seen = 0;
            for (var i = 0; i < _rows.childCount; i++)
            {
                var label = _rows.GetChild(i).GetComponent<Text>();
                if (label == null)
                    continue;
                if (seen >= labels.Count)
                    return false;
                label.text = labels[seen++];
            }

            return seen == labels.Count;
        }

        void BuildFriends(FriendClient friends)
        {
            if (friends.Friends.Count == 0)
                AddLine(friends.FriendsLoading ? "加载中" : (!string.IsNullOrEmpty(friends.FriendListError) ? "加载失败，请重试" : "还没有好友"));
            else
            {
                for (var i = 0; i < friends.Friends.Count; i++)
                {
                    var row = friends.Friends[i];
                    if (row == null)
                        continue;
                    var id = row.PlayerId;
                    AddLine(FriendClient.FormatFriendLine(row));
                    var actions = AddRow();
                    AddSmall(actions, "删除", () => BeginConfirm(id, false));
                    AddSmall(actions, "拉黑", () => BeginConfirm(id, true));
                }
            }

            AddFooter(friends.FriendHasMore, () => _ = friends.RefreshFriendsAsync(default),
                () => _ = friends.LoadMoreFriendsAsync(default));
        }

        void BuildRequests(FriendClient friends)
        {
            if (friends.Requests.Count == 0)
                AddLine(friends.RequestsLoading ? "加载中" : (!string.IsNullOrEmpty(friends.RequestListError) ? "加载失败，请重试" : "没有待处理的申请"));
            else
            {
                for (var i = 0; i < friends.Requests.Count; i++)
                {
                    var row = friends.Requests[i];
                    if (row == null)
                        continue;
                    AddLine(RequestLine(row));
                    if (FriendClient.IsRequestExpired(row))
                        continue;
                    var requestId = row.RequestId;
                    var actions = AddRow();
                    AddSmall(actions, "同意", () =>
                    {
                        if (friends.CanRequest)
                            _ = friends.AcceptAsync(requestId, default);
                    });
                    AddSmall(actions, "拒绝", () =>
                    {
                        if (friends.CanRequest)
                            _ = friends.RejectAsync(requestId, default);
                    });
                }
            }

            AddFooter(friends.RequestHasMore, () => _ = friends.RefreshRequestsAsync(default),
                () => _ = friends.LoadMoreRequestsAsync(default));
        }

        void BuildBlocked(FriendClient friends)
        {
            if (friends.Blocked.Count == 0)
                AddLine(friends.BlockedLoading ? "加载中" : (!string.IsNullOrEmpty(friends.BlockListError) ? "加载失败，请重试" : "黑名单是空的"));
            else
            {
                for (var i = 0; i < friends.Blocked.Count; i++)
                {
                    var row = friends.Blocked[i];
                    if (row == null)
                        continue;
                    var name = FriendClient.DisplayName(row, true);
                    AddLine(name + "  #" + row.PlayerId);
                    var id = row.PlayerId;
                    var actions = AddRow();
                    AddSmall(actions, "解除拉黑", () => BeginConfirm(id, false, true));
                }
            }

            AddFooter(friends.BlockHasMore, () => _ = friends.RefreshBlockedAsync(default),
                () => _ = friends.LoadMoreBlockedAsync(default));
        }

        void AddFooter(bool hasMore, UnityEngine.Events.UnityAction refresh, UnityEngine.Events.UnityAction more)
        {
            var actions = AddRow();
            AddSmall(actions, "刷新", refresh);
            if (hasMore)
                AddSmall(actions, "加载更多", more);
        }

        void AddSearchRow(FriendClient friends)
        {
            var hit = friends.SearchHit;
            AddLine(SearchLine(hit, friends.SearchRelation));
            var actions = AddRow();
            var relation = friends.SearchRelation;
            var id = hit.PlayerId;
            var name = hit.Name;
            if (relation == FriendRelationState.FriendRelationNone)
            {
                AddSmall(actions, "申请", () =>
                {
                    if (friends.CanRequest)
                        _ = friends.ApplyAsync(id, name, default);
                });
            }
            else if (relation == FriendRelationState.FriendRelationReceivedPending)
            {
                AddSmall(actions, "去申请列表", () => SetTab(FriendPanelTab.Requests));
            }
            else if (relation == FriendRelationState.FriendRelationFriend)
            {
                AddSmall(actions, "已是好友", null);
            }
            else if (relation == FriendRelationState.FriendRelationBlockedBySelf)
            {
                AddSmall(actions, "已拉黑", null);
            }
            else
            {
                AddSmall(actions, "已发出申请", null);
            }
        }

        void BeginConfirm(ulong playerId, bool block, bool unblock = false)
        {
            _confirmId = playerId;
            _confirmBlock = block && !unblock;
            _confirmUnblock = unblock;
            _signature = 0;
        }

        void AddConfirmRow(FriendClient friends)
        {
            AddLine(_confirmUnblock
                ? "确认解除拉黑 #" + _confirmId + "？"
                : (_confirmBlock ? "确认拉黑 #" + _confirmId + "？" : "确认删除好友 #" + _confirmId + "？"));
            var id = _confirmId;
            var block = _confirmBlock;
            var unblock = _confirmUnblock;
            var actions = AddRow();
            AddSmall(actions, "确认", () =>
            {
                _confirmId = 0;
                _confirmUnblock = false;
                if (!friends.CanRequest)
                    return;
                if (unblock)
                    _ = friends.UnblockAsync(id, default);
                else if (block)
                    _ = friends.BlockAsync(id, default);
                else
                    _ = friends.DeleteAsync(id, default);
            });
            AddSmall(actions, "取消", () =>
            {
                _confirmId = 0;
                _confirmUnblock = false;
                _signature = 0;
            });
        }

        static string SearchLine(FriendBrief hit, FriendRelationState relation)
        {
            return (hit.Online ? "在线  " : "离线  ") + FriendClient.DisplayName(hit, false) + "  #" +
                   hit.PlayerId.ToString(CultureInfo.InvariantCulture) + "  " +
                   (hit.Level == 0 ? "等级未知" : "Lv." + hit.Level.ToString(CultureInfo.InvariantCulture)) + "  " +
                   FriendClient.SearchRelationLabel(relation);
        }

        static string RequestLine(FriendRequestInfo row)
        {
            var who = row != null ? row.Applicant : null;
            var remain = row != null ? Remain(row.ExpireAt) : "";
            return FriendClient.DisplayName(who, false) + "  #" +
                   (who != null ? who.PlayerId : 0UL).ToString(CultureInfo.InvariantCulture) +
                   (string.IsNullOrEmpty(remain) ? "" : "  " + remain);
        }

        static string Remain(ulong expireAt)
        {
            if (expireAt == 0)
                return "";
            TimeSpan left;
            try
            {
                left = DateTimeOffset.FromUnixTimeSeconds((long)expireAt) - DateTimeOffset.UtcNow;
            }
            catch
            {
                return "";
            }

            if (left.TotalSeconds <= 0)
                return "已过期";
            if (left.TotalDays >= 1)
                return "剩余 " + (int)left.TotalDays + " 天";
            if (left.TotalHours >= 1)
                return "剩余 " + (int)left.TotalHours + " 小时";
            return "剩余 " + Math.Max(1, (int)left.TotalMinutes) + " 分钟";
        }

        int Signature(FriendClient friends)
        {
            unchecked
            {
                var h = (int)friends.Tab * 17 + friends.Friends.Count * 31 + friends.Requests.Count * 13 +
                        friends.Blocked.Count + friends.RequestBadge + (friends.Busy ? 7 : 0) +
                        (friends.FriendHasMore ? 11 : 0) + (friends.RequestHasMore ? 13 : 0) +
                        (friends.BlockHasMore ? 17 : 0) + (friends.DataStale ? 19 : 0) +
                        (int)_confirmId + (_confirmBlock ? 3 : 0) + (_confirmUnblock ? 5 : 0);
                h = h * 31 + (friends.FriendListError ?? "").GetHashCode();
                h = h * 31 + (friends.RequestListError ?? "").GetHashCode();
                h = h * 31 + (friends.BlockListError ?? "").GetHashCode();
                h = h * 31 + (friends.LastError ?? "").GetHashCode();
                h = h * 31 + (friends.LastNotice ?? "").GetHashCode();
                h = h * 31 + (int)friends.SearchRelation;
                if (friends.SearchHit != null)
                    h = h * 31 + friends.SearchHit.GetHashCode();
                for (var i = 0; i < friends.Friends.Count; i++)
                {
                    if (friends.Friends[i] != null)
                        h = h * 31 + friends.Friends[i].GetHashCode();
                }

                for (var i = 0; i < friends.Requests.Count; i++)
                {
                    if (friends.Requests[i] != null)
                        h = h * 31 + friends.Requests[i].GetHashCode();
                }

                return h;
            }
        }

        GameObject AddRow()
        {
            var row = new GameObject("Row", typeof(HorizontalLayoutGroup));
            row.transform.SetParent(_rows, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            var element = row.AddComponent<LayoutElement>();
            element.minHeight = 36;
            return row;
        }

        void AddLine(string text)
        {
            var label = MakeLabel(_rows, text, 16, TextAnchor.MiddleLeft);
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 28;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
        }

        void AddSmall(GameObject parent, string title, UnityEngine.Events.UnityAction click)
        {
            var button = MakeButton(parent.transform, title, click);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.minWidth = 96;
            element.minHeight = 32;
            button.interactable = click != null &&
                                   (_client == null || _client.Friends.CanRequest);
        }

        Button MakeButton(Transform parent, string title, UnityEngine.Events.UnityAction click)
        {
            return MakeButton(parent, title, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(120, 36),
                click);
        }

        Button MakeButton(Transform parent, string title, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos,
            Vector2 size, UnityEngine.Events.UnityAction click)
        {
            var go = new GameObject(title, typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            var element = go.GetComponent<LayoutElement>();
            element.preferredWidth = size.x;
            element.preferredHeight = size.y;
            element.minHeight = size.y;
            var button = go.GetComponent<Button>();
            LunaTheme.ApplyButton(button, LunaTheme.Part.Button);
            go.AddComponent<LunaUiButtonFeedback>();
            if (click != null)
                button.onClick.AddListener(click);
            var label = MakeLabel(go.transform, title, 15, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            Stretch(label.rectTransform);
            return button;
        }

        InputField MakeField(Transform parent, string placeholder)
        {
            var go = new GameObject("Query", typeof(Image), typeof(InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().minWidth = 280;
            go.GetComponent<LayoutElement>().minHeight = 36;
            LunaTheme.Apply(go.GetComponent<Image>(), LunaTheme.Part.Input);
            var text = MakeLabel(go.transform, "", 16, TextAnchor.MiddleLeft);
            text.color = LunaTheme.Ink;
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(8, 0);
            var hint = MakeLabel(go.transform, placeholder, 16, TextAnchor.MiddleLeft);
            hint.color = new Color(1f, .92f, .79f, .7f);
            hint.fontStyle = FontStyle.Italic;
            Stretch(hint.rectTransform);
            hint.rectTransform.offsetMin = new Vector2(8, 0);
            var field = go.GetComponent<InputField>();
            field.characterLimit = FriendClient.MaxSearchLength;
            field.textComponent = text;
            field.placeholder = hint;
            return field;
        }

        Text MakeLabel(Transform parent, string value, int size, TextAnchor anchor)
        {
            var go = new GameObject("Label", typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = LunaTheme.Ink;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
