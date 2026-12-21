using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 轻量级按钮悬停/按下微缩放反馈（替代单调静态贴图，零 GC）。
    /// </summary>
    public sealed class LunaUiButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        public float HoverScale = 1.035f;
        public float PressScale = 0.965f;
        Vector3 _baseScale = Vector3.one;
        bool _hovered;

        void Awake()
        {
            _baseScale = transform.localScale;
            if (TryGetComponent<Button>(out var button))
                button.onClick.AddListener(PlayTap);
        }

        void PlayTap() => LunaUiChimes.Play(LunaUiChimes.Cue.Tap);

        void OnDisable()
        {
            _hovered = false;
            transform.localScale = _baseScale;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (TryGetComponent<Button>(out var button) && button.IsInteractable())
                LunaUiChimes.Play(LunaUiChimes.Cue.Hover);
            _hovered = true;
            transform.localScale = _baseScale * HoverScale;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            transform.localScale = _baseScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            transform.localScale = _baseScale * PressScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            transform.localScale = _hovered ? _baseScale * HoverScale : _baseScale;
        }
    }

    /// <summary>
    /// 基于当前皮肤的统一 uGUI 控件构建工厂：
    /// - 所有非交互装饰图片默认关闭 raycastTarget，降低 GraphicRaycaster 负担
    /// - 统一九宫格窗口、金边主按钮、次级按钮、宝石功能槽、血条/蓝条、输入框与滚动容器
    /// </summary>
    public static class LunaUiFactory
    {
        public static RectTransform CreatePanel(Transform parent, string name, LunaTheme.Part part,
            Vector2 size, bool raycast = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            LunaTheme.Apply(img, part);
            img.raycastTarget = raycast;
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform CreateWindowFrame(Transform parent, string name, string titleText,
            Vector2 size, Action onClose, out Text titleLabel)
        {
            var win = CreatePanel(parent, name, LunaTheme.Part.Window, size, raycast: true);
            win.anchorMin = new Vector2(0.5f, 0.5f);
            win.anchorMax = new Vector2(0.5f, 0.5f);
            win.pivot = new Vector2(0.5f, 0.5f);
            win.anchoredPosition = Vector2.zero;

            // 悬挂式标题缎带
            var header = CreatePanel(win, "Header", LunaTheme.Part.OrnamentHorizontal, new Vector2(Mathf.Min(370, size.x - 94), 70f), false);
            header.anchorMin = new Vector2(0.5f, 1f);
            header.anchorMax = new Vector2(0.5f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0f, 12f);

            titleLabel = CreateText(header, "Title", titleText, 20, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Gold);
            Stretch(titleLabel.rectTransform, 30f, 14f, 30f, 4f);

            // 金色分隔线
            var div = CreateSpriteImage(win, "Divider", LunaTheme.Skin?.dividerGold, false);
            div.rectTransform.anchorMin = new Vector2(0f, 1f);
            div.rectTransform.anchorMax = new Vector2(1f, 1f);
            div.rectTransform.pivot = new Vector2(0.5f, 1f);
            div.rectTransform.anchoredPosition = new Vector2(0f, -64f);
            div.rectTransform.sizeDelta = new Vector2(-48f, 4f);
            if (div.sprite == null)
                div.color = new Color(0.75f, 0.58f, 0.28f, 0.65f);

            if (onClose != null)
                CreateCloseButton(win, onClose);

            win.gameObject.AddComponent<LunaWindowReveal>();
            return win;
        }

        public static Button CreateCloseButton(Transform parent, Action onClick)
        {
            var go = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-14f, -14f);
            rect.sizeDelta = new Vector2(36f, 36f);

            var btn = go.GetComponent<Button>();
            LunaTheme.ApplyButton(btn, LunaTheme.Part.ButtonClose);
            go.AddComponent<LunaUiButtonFeedback>();

            if (LunaTheme.Skin != null && LunaTheme.Skin.crossIcon != null)
            {
                var icon = CreateSpriteImage(go.transform, "Cross", LunaTheme.Skin.crossIcon, false);
                Stretch(icon.rectTransform, 8f, 8f, 8f, 8f);
                icon.preserveAspect = true;
            }
            else
            {
                var txt = CreateText(go.transform, "X", "×", 20, FontStyle.Bold, TextAnchor.MiddleCenter, LunaTheme.Ink);
                Stretch(txt.rectTransform);
            }

            if (onClick != null)
                btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static Button CreateButton(Transform parent, string name, string label,
            LunaTheme.Part part, Vector2 size, Action onClick, int fontSize = 15, Color? textColor = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;

            var btn = go.GetComponent<Button>();
            LunaTheme.ApplyButton(btn, part);
            go.AddComponent<LunaUiButtonFeedback>();

            bool light = part == LunaTheme.Part.Primary || part == LunaTheme.Part.ButtonParchment;
            var col = textColor ?? (light ? LunaTheme.InkDark : LunaTheme.Ink);
            var txt = CreateText(go.transform, "Label", label, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, col, addShadow: !light);
            Stretch(txt.rectTransform, 8f, 2f, 8f, 2f);

            if (onClick != null)
                btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static Text CreateText(Transform parent, string name, string content, int fontSize,
            FontStyle style, TextAnchor align, Color color, bool addShadow = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = LunaTheme.UiFont;
            txt.text = content ?? "";
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.color = color;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            if (addShadow)
            {
                var shadow = go.AddComponent<Shadow>();
                shadow.effectColor = LunaTheme.ShadowColor;
                shadow.effectDistance = new Vector2(1.2f, -1.2f);
            }
            return txt;
        }

        public static Image CreateSpriteImage(Transform parent, string name, Sprite sprite, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.raycastTarget = raycast;
            return img;
        }

        public static InputField CreateInputField(Transform parent, string name, string placeholderText,
            Vector2 size, bool isPassword = false, int fontSize = 15)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            LunaTheme.Apply(go.GetComponent<Image>(), LunaTheme.Part.Input);

            var text = CreateText(go.transform, "Text", "", fontSize, FontStyle.Normal, TextAnchor.MiddleLeft,
                LunaTheme.Ink, addShadow: false);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(text.rectTransform, 12f, 4f, 12f, 4f);

            var ph = CreateText(go.transform, "Placeholder", placeholderText, fontSize, FontStyle.Normal,
                TextAnchor.MiddleLeft, new Color(0.72f, 0.75f, 0.88f, 0.95f), addShadow: false);
            Stretch(ph.rectTransform, 12f, 4f, 12f, 4f);

            var field = go.GetComponent<InputField>();
            field.textComponent = text;
            field.placeholder = ph;
            field.caretColor = LunaTheme.Gold;
            field.selectionColor = new Color(0.95f, 0.76f, 0.28f, 0.35f);
            if (isPassword)
                field.contentType = InputField.ContentType.Password;
            return field;
        }

        /// <summary>创建 FANTASTIC UI 九宫格血条/蓝条（支持平滑 Filled 或 Anchor 缩放）。</summary>
        public static RectTransform CreateBar(Transform parent, string name, LunaTheme.Part fillPart,
            Vector2 size, out Image fillImage, out Text valueLabel, int fontSize = 12)
        {
            var root = CreatePanel(parent, name, LunaTheme.Part.BarTrack, size, raycast: false);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(root, false);
            fillImage = fillGo.GetComponent<Image>();
            LunaTheme.Apply(fillImage, fillPart, Image.Type.Filled);
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImage.fillAmount = 1f;
            fillImage.raycastTarget = false;
            Stretch(fillImage.rectTransform, 3f, 3f, 3f, 3f);

            valueLabel = CreateText(root, "Value", "", fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Stretch(valueLabel.rectTransform, 6f, 0f, 6f, 0f);
            return root;
        }

        public static ScrollRect CreateScrollView(Transform parent, string name, Vector2 size,
            out RectTransform content, float spacing = 6f, int pad = 8)
        {
            var root = CreatePanel(parent, name, LunaTheme.Part.PanelRunestone, size, raycast: true);
            root.GetComponent<Image>().color = new Color(0.82f, 0.80f, 0.78f, 0.92f);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(root, false);
            var vpRect = viewportGo.GetComponent<RectTransform>();
            Stretch(vpRect, 8f, 8f, 8f, 8f);
            viewportGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            content = contentGo.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(pad, pad, pad, pad);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vpRect;
            scroll.content = content;
            return scroll;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f,
            float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void SetAnchorTopLeft(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        public static void SetAnchorTopRight(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        public static void SetAnchorTopCenter(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        public static void SetAnchorBottomCenter(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        public static void SetAnchorBottomLeft(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        public static void SetAnchorBottomRight(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }
    }
}
