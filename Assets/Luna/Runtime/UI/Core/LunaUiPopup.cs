using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 通用弹窗、二次确认框、Toast 通知、加载遮罩与网络断线重连横幅（位于 PopupCanvas）。
    /// </summary>
    public sealed class LunaUiPopup : MonoBehaviour
    {
        public static LunaUiPopup Instance { get; private set; }
        public static bool HasModalOpen => Instance != null && (Instance._dialogOpen || Instance._loadingOpen);

        // Modal Confirm / Error Dialog
        GameObject _dialogRoot;
        Text _dialogTitle;
        Text _dialogMessage;
        Button _confirmBtn;
        Text _confirmBtnText;
        Button _cancelBtn;
        bool _mapTransfer;
        Action _onConfirm;
        Action _onCancel;
        bool _dialogOpen;

        // Loading Overlay
        GameObject _loadingRoot;
        Text _loadingText;
        bool _loadingOpen;

        // Reconnect / Network Banner
        GameObject _netBanner;
        Text _netBannerText;
        Button _netBannerBtn;
        Action _netBannerAction;

        // Toast Queue
        struct ToastItem
        {
            public GameObject Go;
            public CanvasGroup Group;
            public float ExpireAt;
        }
        readonly List<ToastItem> _toasts = new List<ToastItem>(6);
        RectTransform _toastContainer;

        public static LunaUiPopup Ensure(RectTransform popupLayer)
        {
            if (Instance != null)
                return Instance;
            var go = new GameObject("LunaUiPopup", typeof(RectTransform));
            go.transform.SetParent(popupLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            Instance = go.AddComponent<LunaUiPopup>();
            Instance.Build();
            return Instance;
        }

        void Build()
        {
            // 1. Toast 容器（屏幕中上方）
            var toastGo = new GameObject("ToastStack", typeof(RectTransform), typeof(VerticalLayoutGroup));
            toastGo.transform.SetParent(transform, false);
            _toastContainer = toastGo.GetComponent<RectTransform>();
            LunaUiFactory.SetAnchorTopCenter(_toastContainer, 0f, -118f, 480f, 220f);
            var tl = toastGo.GetComponent<VerticalLayoutGroup>();
            tl.spacing = 6f;
            tl.childAlignment = TextAnchor.UpperCenter;
            tl.childControlWidth = true;
            tl.childControlHeight = false;
            tl.childForceExpandWidth = false;
            tl.childForceExpandHeight = false;

            // 2. 顶部网络异常/重连提示条
            var bannerRect = LunaUiFactory.CreatePanel(transform, "NetworkBanner", LunaTheme.Part.LabelCrimson,
                new Vector2(540f, 44f), raycast: true);
            LunaUiFactory.SetAnchorTopCenter(bannerRect, 0f, -14f, 540f, 44f);
            _netBanner = bannerRect.gameObject;
            _netBannerText = LunaUiFactory.CreateText(bannerRect, "Text", "", 15, FontStyle.Bold,
                TextAnchor.MiddleLeft, Color.white);
            LunaUiFactory.Stretch(_netBannerText.rectTransform, 18f, 4f, 128f, 4f);
            _netBannerBtn = LunaUiFactory.CreateButton(bannerRect, "RetryBtn", "重新连接",
                LunaTheme.Part.Primary, new Vector2(106f, 32f), () => _netBannerAction?.Invoke(), 14);
            var retryRect = _netBannerBtn.GetComponent<RectTransform>();
            retryRect.anchorMin = new Vector2(1f, 0.5f);
            retryRect.anchorMax = new Vector2(1f, 0.5f);
            retryRect.pivot = new Vector2(1f, 0.5f);
            retryRect.anchoredPosition = new Vector2(-10f, 0f);
            _netBanner.SetActive(false);

            // 3. 通用二次确认/错误弹窗（全屏半透明遮罩防穿透）
            _dialogRoot = new GameObject("ConfirmDialogOverlay", typeof(RectTransform), typeof(Image));
            _dialogRoot.transform.SetParent(transform, false);
            LunaUiFactory.Stretch(_dialogRoot.GetComponent<RectTransform>());
            _dialogRoot.GetComponent<Image>().color = new Color(0.02f, 0.01f, 0.01f, 0.62f);

            var win = LunaUiFactory.CreateWindowFrame(_dialogRoot.transform, "DialogWindow", "提  示",
                new Vector2(460f, 240f), () => CloseActiveDialog(), out _dialogTitle);

            var bodyPanel = LunaUiFactory.CreatePanel(win, "BodyBg", LunaTheme.Part.PanelParchment,
                new Vector2(412f, 94f), raycast: false);
            LunaUiFactory.SetAnchorTopCenter(bodyPanel, 0f, -74f, 412f, 94f);
            _dialogMessage = LunaUiFactory.CreateText(bodyPanel, "Message", "", 15, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.InkDark, addShadow: false);
            LunaUiFactory.Stretch(_dialogMessage.rectTransform, 18f, 10f, 18f, 10f);

            _confirmBtn = LunaUiFactory.CreateButton(win, "ConfirmBtn", "确  定", LunaTheme.Part.Primary,
                new Vector2(146f, 42f), OnConfirmClicked, 16);
            LunaUiFactory.SetAnchorBottomCenter(_confirmBtn.GetComponent<RectTransform>(), -84f, 20f, 146f, 42f);
            _confirmBtnText = _confirmBtn.GetComponentInChildren<Text>();

            _cancelBtn = LunaUiFactory.CreateButton(win, "CancelBtn", "取  消", LunaTheme.Part.Button,
                new Vector2(146f, 42f), OnCancelClicked, 16);
            LunaUiFactory.SetAnchorBottomCenter(_cancelBtn.GetComponent<RectTransform>(), 84f, 20f, 146f, 42f);

            _dialogRoot.SetActive(false);

            // 4. 加载遮罩
            _loadingRoot = new GameObject("LoadingOverlay", typeof(RectTransform), typeof(Image));
            _loadingRoot.transform.SetParent(transform, false);
            LunaUiFactory.Stretch(_loadingRoot.GetComponent<RectTransform>());
            _loadingRoot.GetComponent<Image>().color = new Color(0.02f, 0.01f, 0.01f, 0.55f);
            var loadCard = LunaUiFactory.CreatePanel(_loadingRoot.transform, "LoadCard", LunaTheme.Part.LabelWood,
                new Vector2(360f, 68f), raycast: false);
            loadCard.anchorMin = new Vector2(0.5f, 0.5f);
            loadCard.anchorMax = new Vector2(0.5f, 0.5f);
            loadCard.pivot = new Vector2(0.5f, 0.5f);
            _loadingText = LunaUiFactory.CreateText(loadCard, "Text", "正在连接服务器...", 17, FontStyle.Bold,
                TextAnchor.MiddleCenter, LunaTheme.Gold);
            LunaUiFactory.Stretch(_loadingText.rectTransform, 16f, 8f, 16f, 8f);
            _loadingRoot.SetActive(false);
        }

        public static void ShowToast(string message, Color? textColor = null, float duration = 2.4f)
        {
            if (string.IsNullOrEmpty(message))
                return;
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null)
                return;
            Instance.AddToast(message, textColor ?? LunaTheme.Gold, duration);
        }

        void AddToast(string message, Color color, float duration)
        {
            while (_toasts.Count >= 4)
            {
                if (_toasts[0].Go != null)
                    Destroy(_toasts[0].Go);
                _toasts.RemoveAt(0);
            }

            var rect = LunaUiFactory.CreatePanel(_toastContainer, "Toast", LunaTheme.Part.TooltipBg,
                new Vector2(440f, 38f), raycast: false);
            var cg = rect.gameObject.AddComponent<CanvasGroup>();
            var txt = LunaUiFactory.CreateText(rect, "Text", message, 15, FontStyle.Bold,
                TextAnchor.MiddleCenter, color);
            LunaUiFactory.Stretch(txt.rectTransform, 16f, 4f, 16f, 4f);
            _toasts.Add(new ToastItem { Go = rect.gameObject, Group = cg, ExpireAt = Time.unscaledTime + duration });
        }

        public static void ShowConfirm(string title, string message, Action onConfirm,
            string confirmLabel = "确  定", Action onCancel = null, bool danger = false)
        {
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null)
                return;
            Instance.OpenDialog(title, message, confirmLabel, showCancel: true, danger, onConfirm, onCancel);
        }

        // 切图确认只对当前存活状态有效。死亡不会取消邮件、背包等其他确认。
        internal static void ShowMapTransferConfirm(string title, string message, Action onConfirm, string label)
        {
            ShowConfirm(title, message, onConfirm, label);
            if (Instance != null) Instance._mapTransfer = true;
        }

        internal static void CancelMapTransfer()
        {
            if (Instance != null && Instance._dialogOpen && Instance._mapTransfer)
                Instance.OnCancelClicked();
        }

        public static void ShowError(string title, string message, Action onOk = null)
        {
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null)
                return;
            Instance.OpenDialog(title, message, "知道了", showCancel: false, danger: true, onOk, null);
        }

        void OpenDialog(string title, string message, string confirmLabel, bool showCancel, bool danger,
            Action onConfirm, Action onCancel)
        {
            _dialogTitle.text = string.IsNullOrEmpty(title) ? "提  示" : title;
            _dialogMessage.text = message ?? "";
            _confirmBtnText.text = string.IsNullOrEmpty(confirmLabel) ? "确  定" : confirmLabel;
            LunaTheme.ApplyButton(_confirmBtn, danger ? LunaTheme.Part.Danger : LunaTheme.Part.Primary);
            _cancelBtn.gameObject.SetActive(showCancel);
            var cRect = _confirmBtn.GetComponent<RectTransform>();
            LunaUiFactory.SetAnchorBottomCenter(cRect, showCancel ? -84f : 0f, 20f, 146f, 42f);
            _mapTransfer = false;
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _dialogOpen = true;
            _dialogRoot.SetActive(true);
            _dialogRoot.transform.SetAsLastSibling();
        }

        void OnConfirmClicked()
        {
            var cb = _onConfirm;
            _onConfirm = null;
            _onCancel = null;
            _mapTransfer = false;
            _dialogOpen = false;
            _dialogRoot.SetActive(false);
            cb?.Invoke();
        }

        void OnCancelClicked()
        {
            var cb = _onCancel;
            _onConfirm = null;
            _onCancel = null;
            _mapTransfer = false;
            _dialogOpen = false;
            _dialogRoot.SetActive(false);
            cb?.Invoke();
        }

        public bool CloseActiveDialog()
        {
            if (!_dialogOpen)
                return false;
            OnCancelClicked();
            return true;
        }

        public static void SetLoading(bool visible, string message = "正在加载...")
        {
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null)
                return;
            Instance._loadingOpen = visible;
            if (Instance._loadingText != null)
                Instance._loadingText.text = message ?? "正在加载...";
            if (Instance._loadingRoot != null)
                Instance._loadingRoot.SetActive(visible);
        }

        public static void SetNetworkBanner(bool visible, string message = "", bool showRetry = false,
            Action onRetry = null)
        {
            if (Instance == null && !visible)
                return;
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null || Instance._netBanner == null)
                return;
            Instance._netBanner.SetActive(visible);
            if (!visible)
                return;
            Instance._netBannerText.text = message ?? "";
            Instance._netBannerBtn.gameObject.SetActive(showRetry);
            Instance._netBannerAction = onRetry;
        }

        void Update()
        {
            if (_toasts.Count == 0)
                return;
            var now = Time.unscaledTime;
            for (var i = _toasts.Count - 1; i >= 0; i--)
            {
                var item = _toasts[i];
                var rem = item.ExpireAt - now;
                if (rem <= 0f)
                {
                    if (item.Go != null)
                        Destroy(item.Go);
                    _toasts.RemoveAt(i);
                }
                else if (rem < 0.45f && item.Group != null)
                {
                    item.Group.alpha = Mathf.Clamp01(rem / 0.45f);
                }
            }
        }
    }
}
