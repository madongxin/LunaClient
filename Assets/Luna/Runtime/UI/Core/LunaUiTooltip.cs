using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 统一 FANTASTIC UI 悬浮提示框（Tooltip_Ink + Divider_Gold），自动防出屏截断。
    /// </summary>
    public sealed class LunaUiTooltip : MonoBehaviour
    {
        public static LunaUiTooltip Instance { get; private set; }

        RectTransform _panel;
        RectTransform _canvasRect;
        Text _title;
        Text _subtitle;
        Text _body;
        bool _visible;

        public static LunaUiTooltip Ensure(RectTransform tooltipLayer)
        {
            if (Instance != null)
                return Instance;
            var go = new GameObject("LunaUiTooltip", typeof(RectTransform));
            go.transform.SetParent(tooltipLayer, false);
            Instance = go.AddComponent<LunaUiTooltip>();
            Instance.Build(tooltipLayer);
            return Instance;
        }

        void Build(RectTransform layer)
        {
            _canvasRect = layer;
            _panel = LunaUiFactory.CreatePanel(transform, "TooltipPanel", LunaTheme.Part.TooltipBg,
                new Vector2(310f, 118f), raycast: false);
            _panel.anchorMin = new Vector2(0f, 0f);
            _panel.anchorMax = new Vector2(0f, 0f);
            _panel.pivot = new Vector2(0f, 0f);

            var layout = _panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 12, 12);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = _panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _title = LunaUiFactory.CreateText(_panel, "Title", "", 16, FontStyle.Bold, TextAnchor.UpperLeft, LunaTheme.Gold);
            _subtitle = LunaUiFactory.CreateText(_panel, "Subtitle", "", 12, FontStyle.Normal, TextAnchor.UpperLeft, LunaTheme.Azure);

            var divGo = new GameObject("Div", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            divGo.transform.SetParent(_panel, false);
            var divImg = divGo.GetComponent<Image>();
            divImg.sprite = LunaTheme.Skin != null ? LunaTheme.Skin.dividerGold : null;
            divImg.color = divImg.sprite != null ? Color.white : new Color(0.8f, 0.65f, 0.3f, 0.6f);
            divImg.raycastTarget = false;
            divGo.GetComponent<LayoutElement>().preferredHeight = 3f;

            _body = LunaUiFactory.CreateText(_panel, "Body", "", 13, FontStyle.Normal, TextAnchor.UpperLeft, LunaTheme.Ink);

            _panel.gameObject.SetActive(false);
            _visible = false;
        }

        public static void Show(string title, string subtitle, string body)
        {
            if (Instance == null)
                LunaUiRoot.Ensure();
            if (Instance == null || Instance._panel == null)
                return;
            Instance._title.text = title ?? "";
            Instance._subtitle.text = subtitle ?? "";
            Instance._subtitle.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
            Instance._body.text = body ?? "";
            Instance._panel.gameObject.SetActive(true);
            Instance._visible = true;
            LayoutRebuilder.ForceRebuildLayoutImmediate(Instance._panel);
            Instance.FollowPointer();
        }

        public static void Hide()
        {
            if (Instance == null || Instance._panel == null)
                return;
            Instance._visible = false;
            Instance._panel.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (_visible)
                FollowPointer();
        }

        void FollowPointer()
        {
            if (_canvasRect == null || _panel == null)
                return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, Input.mousePosition, null, out var local))
                return;

            var canvasSize = _canvasRect.rect.size;
            var tipSize = _panel.sizeDelta;
            // local 原点在 Canvas 中心，转换到左下角坐标以和 anchor(0,0) 对齐
            var x = local.x + canvasSize.x * 0.5f + 18f;
            var y = local.y + canvasSize.y * 0.5f + 18f;
            if (x + tipSize.x > canvasSize.x - 14f)
                x = local.x + canvasSize.x * 0.5f - tipSize.x - 18f;
            if (y + tipSize.y > canvasSize.y - 14f)
                y = local.y + canvasSize.y * 0.5f - tipSize.y - 18f;

            x = Mathf.Clamp(x, 12f, Mathf.Max(12f, canvasSize.x - tipSize.x - 12f));
            y = Mathf.Clamp(y, 12f, Mathf.Max(12f, canvasSize.y - tipSize.y - 12f));
            _panel.anchoredPosition = new Vector2(x, y);
        }
    }

    /// <summary>挂载在任意 uGUI 技能槽/物品槽/按钮上，鼠标悬停自动展示 FANTASTIC UI Tooltip。</summary>
    public sealed class LunaUiTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Func<(string title, string subtitle, string body)> ContentProvider;
        public Action<bool> HoverChanged;
        bool _hovered;

        void OnDisable()
        {
            if (_hovered)
            {
                _hovered = false;
                HoverChanged?.Invoke(false);
                LunaUiTooltip.Hide();
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            HoverChanged?.Invoke(true);
            if (ContentProvider == null)
                return;
            var data = ContentProvider();
            if (!string.IsNullOrEmpty(data.title) || !string.IsNullOrEmpty(data.body))
                LunaUiTooltip.Show(data.title, data.subtitle, data.body);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            HoverChanged?.Invoke(false);
            LunaUiTooltip.Hide();
        }
    }
}
