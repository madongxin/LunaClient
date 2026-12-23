using System;
using System.Collections.Generic;
using Unity.FPS.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 统一分层 uGUI 根节点与输入互斥管理器：
    /// - 5 层独立 Canvas（WorldOverlay / HUD / Window / Popup / Tooltip），动静分离避免整屏重建
    /// - 全部 Canvas 使用 1920x1080 ScaleWithScreenSize + Match=0.5，适配 720p~3440x1440
    /// - 维护唯一 EventSystem，不重复创建
    /// - 维护窗口 ESC 关闭栈与 UIInputGuard（防止点击 UI 误触攻击、输入文字误触移动/技能）
    /// </summary>
    [DefaultExecutionOrder(-15000)]
    public sealed class LunaUiRoot : MonoBehaviour
    {
        public static LunaUiRoot Instance { get; private set; }

        public RectTransform WorldOverlayLayer { get; private set; }
        public RectTransform HudLayer { get; private set; }
        public RectTransform WindowLayer { get; private set; }
        public RectTransform PopupLayer { get; private set; }
        public RectTransform TooltipLayer { get; private set; }

        public Canvas WorldOverlayCanvas { get; private set; }
        public Canvas HudCanvas { get; private set; }
        public Canvas WindowCanvas { get; private set; }
        public Canvas PopupCanvas { get; private set; }
        public Canvas TooltipCanvas { get; private set; }

        readonly List<WindowEntry> _openWindows = new List<WindowEntry>(8);

        struct WindowEntry
        {
            public string Key;
            public Action CloseAction;
        }

        public static LunaUiRoot Ensure()
        {
            if (Instance != null)
                return Instance;
            var existing = FindObjectOfType<LunaUiRoot>();
            if (existing != null)
            {
                Instance = existing;
                existing.BuildLayersIfNeeded();
                return existing;
            }
            var go = new GameObject("LunaUiRoot");
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            Instance = go.AddComponent<LunaUiRoot>();
            Instance.BuildLayersIfNeeded();
            return Instance;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            Instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);
            BuildLayersIfNeeded();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void BuildLayersIfNeeded()
        {
            if (HudLayer != null)
                return;

            EnsureSingleEventSystem();

            // WorldOverlay: 无需 GraphicRaycaster（头顶血条与伤害飘字纯展示，节省射线检测开销）
            WorldOverlayCanvas = CreateCanvasLayer("WorldOverlayCanvas", 80, raycast: false, out var worldRect);
            WorldOverlayLayer = worldRect;

            HudCanvas = CreateCanvasLayer("HUDCanvas", 120, raycast: true, out var hudRect);
            HudLayer = hudRect;

            WindowCanvas = CreateCanvasLayer("WindowCanvas", 320, raycast: true, out var winRect);
            WindowLayer = winRect;

            PopupCanvas = CreateCanvasLayer("PopupCanvas", 520, raycast: true, out var popRect);
            PopupLayer = popRect;

            // Tooltip: 纯展示，禁用 raycast 防止遮挡按钮悬停事件
            TooltipCanvas = CreateCanvasLayer("TooltipCanvas", 640, raycast: false, out var tipRect);
            TooltipLayer = tipRect;

            LunaUiTooltip.Ensure(TooltipLayer);
            LunaUiPopup.Ensure(PopupLayer);
        }

        Canvas CreateCanvasLayer(string layerName, int sortOrder, bool raycast, out RectTransform rect)
        {
            var go = new GameObject(layerName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            canvas.pixelPerfect = false;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (raycast)
                go.AddComponent<GraphicRaycaster>();

            rect = go.GetComponent<RectTransform>();
            return canvas;
        }

        public static void EnsureSingleEventSystem()
        {
            var all = FindObjectsOfType<EventSystem>(true);
            if (all != null && all.Length > 0)
            {
                if (!all[0].gameObject.activeSelf)
                    all[0].gameObject.SetActive(true);
                return;
            }
            var es = new GameObject("LunaEventSystem");
            if (Application.isPlaying)
                DontDestroyOnLoad(es);
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        public void RegisterOpenWindow(string key, Action closeAction)
        {
            if (string.IsNullOrEmpty(key) || closeAction == null)
                return;
            UnregisterWindow(key);
            _openWindows.Add(new WindowEntry { Key = key, CloseAction = closeAction });
        }

        public void UnregisterWindow(string key)
        {
            if (string.IsNullOrEmpty(key))
                return;
            for (var i = _openWindows.Count - 1; i >= 0; i--)
            {
                if (_openWindows[i].Key == key)
                    _openWindows.RemoveAt(i);
            }
        }

        public bool OnlyFieldMap => FieldMap.IsOpen && _openWindows.Count==1 && _openWindows[0].Key=="FieldMap";
        public bool HasOpenWindows => _openWindows.Count > 0;

        public bool CloseTopWindow()
        {
            if (LunaUiPopup.Instance != null && LunaUiPopup.Instance.CloseActiveDialog())
                return true;
            if (_openWindows.Count == 0)
                return false;
            var top = _openWindows[_openWindows.Count - 1];
            _openWindows.RemoveAt(_openWindows.Count - 1);
            top.CloseAction?.Invoke();
            return true;
        }

        public void CloseAllWindows()
        {
            while (_openWindows.Count > 0)
            {
                var top = _openWindows[_openWindows.Count - 1];
                _openWindows.RemoveAt(_openWindows.Count - 1);
                top.CloseAction?.Invoke();
            }
            LunaUiTooltip.Hide();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && !CharacterSelectLoginFlow.IsOpen)
            {
                if (CloseTopWindow())
                    LunaUiTooltip.Hide();
            }
        }

        /// <summary>当前鼠标是否悬停在任意可交互 uGUI 元素上（用于拦截左键误触普攻/选怪）。</summary>
        public static bool IsPointerOverUi()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        /// <summary>当前是否正在 uGUI InputField 或 IMGUI 文本框内打字（用于拦截 WASD/Q/1-7/Tab/F2）。</summary>
        public static bool IsTypingInInput()
        {
            if (GUIUtility.keyboardControl != 0)
                return true;
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null)
                return false;
            var input = es.currentSelectedGameObject.GetComponent<InputField>();
            return input != null && input.isFocused;
        }

        /// <summary>当前是否有业务窗口、弹窗或选角界面要求持有鼠标指针。</summary>
        public static bool WantsCursorUnlocked()
        {
            if (CharacterSelectLoginFlow.IsOpen)
                return true;
            if (LunaUiPopup.HasModalOpen)
                return true;
            if (Instance != null && Instance.HasOpenWindows)
                return true;
            return FriendScreen.OwnsPointer || MailScreen.OwnsPointer;
        }

        /// <summary>综合判断当前帧是否应屏蔽 3D 战斗/移动输入。</summary>
        public static bool BlocksCombatInput => FieldMap.IsOpen || FirstMapView.BlocksInput || IsTypingInInput() || LunaUiPopup.HasModalOpen || CharacterSelectLoginFlow.IsOpen;
    }
}
