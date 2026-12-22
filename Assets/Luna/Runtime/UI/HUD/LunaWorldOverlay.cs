using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    /// <summary>
    /// 对象池化头顶血条与伤害飘字层（单 Canvas、无 GraphicRaycaster、零每帧 Instantiate/Destroy）：
    /// - 屏幕外与相机背后实体自动剔除
    /// - 超过显示上限时按距离优先展示最近怪物，保障 200 人同屏战斗流畅
    /// - 使用 FANTASTIC UI 真实血条与选中金框素材
    /// </summary>
    public sealed class LunaWorldOverlay : MonoBehaviour
    {
        public static LunaWorldOverlay Instance { get; private set; }

        const int MaxMonsterBars = 48;
        const int MaxFloatingPopups = 40;
        const float MaxBarDistanceSq = 55f * 55f;

        sealed class MonsterBarItem
        {
            public RectTransform Root;
            public Image SelectionBorder;
            public Image Fill;
            public Text NameLabel;
            public CombatBadges Badges;
            public bool Active;
            public string LastName = "";
            public bool LastBoss;
            public bool LastElite;
        }

        sealed class FloatingPopupItem
        {
            public RectTransform Root;
            public Text Label;
            public bool Active;
        }

        struct MonsterCandidate
        {
            public MonsterEntityView View;
            public ulong Id;
            public Vector3 ScreenPos;
            public float DistSq;
        }

        RectTransform _layerRect;
        readonly List<MonsterBarItem> _barPool = new List<MonsterBarItem>(MaxMonsterBars);
        readonly List<FloatingPopupItem> _popupPool = new List<FloatingPopupItem>(MaxFloatingPopups);
        readonly List<MonsterCandidate> _candidates = new List<MonsterCandidate>(64);

        public static LunaWorldOverlay Ensure()
        {
            if (Instance != null)
                return Instance;
            var root = LunaUiRoot.Ensure();
            var go = new GameObject("LunaWorldOverlay", typeof(RectTransform));
            go.transform.SetParent(root.WorldOverlayLayer, false);
            LunaUiFactory.Stretch(go.GetComponent<RectTransform>());
            Instance = go.AddComponent<LunaWorldOverlay>();
            Instance._layerRect = root.WorldOverlayLayer;
            return Instance;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        MonsterBarItem GetOrCreateBar(int index)
        {
            while (_barPool.Count <= index)
            {
                var root = new GameObject("MonsterBar_" + _barPool.Count, typeof(RectTransform));
                root.transform.SetParent(transform, false);
                var rect = root.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(124f, 34f);

                var nameTxt = LunaUiFactory.CreateText(rect, "Name", "", 13, FontStyle.Bold,
                    TextAnchor.LowerCenter, Color.white);
                LunaUiFactory.SetAnchorTopCenter(nameTxt.rectTransform, 0f, 0f, 180f, 18f);

                var track = LunaUiFactory.CreatePanel(rect, "Track", LunaTheme.Part.BarTrack,
                    new Vector2(110f, 12f), raycast: false);
                LunaUiFactory.SetAnchorBottomCenter(track, 0f, 2f, 110f, 12f);

                var sel = LunaUiFactory.CreateSpriteImage(track, "Selected", LunaTheme.Skin?.selectionFrame, false);
                LunaUiFactory.Stretch(sel.rectTransform, -3f, -3f, -3f, -3f);
                sel.enabled = false;

                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(track, false);
                var fill = fillGo.GetComponent<Image>();
                LunaTheme.Apply(fill, LunaTheme.Part.BarHp, Image.Type.Filled);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.raycastTarget = false;
                LunaUiFactory.Stretch(fill.rectTransform, 2f, 2f, 2f, 2f);

                root.SetActive(false);
                var effects=new GameObject("Effects",typeof(RectTransform)).GetComponent<RectTransform>();
                effects.SetParent(rect,false);
                LunaUiFactory.SetAnchorBottomCenter(effects,0,-17,190,17);
                _barPool.Add(new MonsterBarItem
                {
                    Root = rect,
                    SelectionBorder = sel,
                    Fill = fill,
                    NameLabel = nameTxt,
                    Badges = new CombatBadges(effects,3,compact:true),
                    Active = false
                });
            }
            return _barPool[index];
        }

        System.Collections.IEnumerator Start()
        {
            // 首次群攻前分摊文字节点和描边组件的创建成本。
            for (int i = 0; i < 12 && i < MaxFloatingPopups; ++i)
            {
                yield return null;
                GetOrCreatePopup(i);
            }
            // 首次减速和暴击会同时弹出多条飘字，提前填充对应字号的动态图集。
            var font = LunaTheme.UiFont;
            if (!font || !font.dynamic) yield break;
            font.RequestCharactersInTexture("减速 -35%灼烧!0123456789+Gold Coin Diamond Health Mana Potion Iron Sword Item#", 19, FontStyle.Bold);
            font.RequestCharactersInTexture("暴击击杀 -!0123456789", 30, FontStyle.Bold);
        }

        FloatingPopupItem GetOrCreatePopup(int index)
        {
            while (_popupPool.Count <= index)
            {
                var txt = LunaUiFactory.CreateText(transform, "FloatText_" + _popupPool.Count, "", 18,
                    FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
                var outline = txt.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.035f, .012f, .085f, .86f);
                outline.effectDistance = new Vector2(1.3f, -1.3f);
                var rect = txt.rectTransform;
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(240f, 34f);
                txt.gameObject.SetActive(false);
                _popupPool.Add(new FloatingPopupItem { Root = rect, Label = txt, Active = false });
            }
            return _popupPool[index];
        }

        void LateUpdate()
        {
            var client = LunaClient.Instance;
            var cam = Camera.main;
            var active = client != null && client.IsOnMap && client.Combat != null && cam != null &&
                         !CharacterSelectLoginFlow.IsOpen;
            if (!active)
            {
                HideAll();
                return;
            }

            UpdateMonsterBars(client, cam);
            UpdateFloatingPopups(client, cam);
        }

        void HideAll()
        {
            for (var i = 0; i < _barPool.Count; i++)
            {
                if (_barPool[i].Active)
                {
                    _barPool[i].Active = false;
                    _barPool[i].Root.gameObject.SetActive(false);
                }
            }
            for (var i = 0; i < _popupPool.Count; i++)
            {
                if (_popupPool[i].Active)
                {
                    _popupPool[i].Active = false;
                    _popupPool[i].Root.gameObject.SetActive(false);
                }
            }
        }

        void UpdateMonsterBars(LunaClient client, Camera cam)
        {
            var presenter = CombatWorldPresenter.Instance;
            _candidates.Clear();

            if (presenter != null)
            {
                var camPos = cam.transform.position;
                var sw = Screen.width;
                var sh = Screen.height;
                foreach (var kv in presenter.Monsters)
                {
                    var mv = kv.Value;
                    if (mv == null || mv.IsDead)
                        continue;
                    var worldPos = mv.HpBarWorldPosition;
                    var dsq = (worldPos - camPos).sqrMagnitude;
                    if (dsq > MaxBarDistanceSq && kv.Key != client.Combat.State.SelectedTargetId)
                        continue;
                    var sp = cam.WorldToScreenPoint(worldPos);
                    if (sp.z <= 0.1f || sp.x < -80f || sp.x > sw + 80f || sp.y < -40f || sp.y > sh + 40f)
                        continue;
                    _candidates.Add(new MonsterCandidate { View = mv, Id = kv.Key, ScreenPos = sp, DistSq = dsq });
                }
            }

            if (_candidates.Count > MaxMonsterBars)
                _candidates.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));

            var count = Mathf.Min(_candidates.Count, MaxMonsterBars);
            var selectedId = client.Combat.State.SelectedTargetId;

            for (var i = 0; i < count; i++)
            {
                var c = _candidates[i];
                var item = GetOrCreateBar(i);
                if (!item.Active)
                {
                    item.Active = true;
                    item.Root.gameObject.SetActive(true);
                }

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_layerRect, c.ScreenPos, null, out var lp))
                    item.Root.anchoredPosition = lp;

                var isSelected = c.Id == selectedId;
                item.SelectionBorder.enabled = isSelected;
                item.Badges.Show(client.Combat.State,c.Id,client.Session.PlayerId);
                var scale = c.View.IsBoss ? 1.30f : (c.View.IsElite ? 1.12f : 1.0f);
                item.Root.localScale = Vector3.one * scale;
                item.Fill.fillAmount = Mathf.Clamp01(c.View.Hp / Mathf.Max(1f, c.View.MaxHp));

                if (item.LastBoss != c.View.IsBoss || item.LastElite != c.View.IsElite || item.LastName != c.View.DisplayName)
                {
                    item.LastBoss = c.View.IsBoss;
                    item.LastElite = c.View.IsElite;
                    item.LastName = c.View.DisplayName;
                    item.NameLabel.text = c.View.IsBoss
                        ? $"[首领] {c.View.DisplayName}"
                        : (c.View.IsElite ? $"[精英] {c.View.DisplayName}" : c.View.DisplayName);
                    item.NameLabel.color = c.View.IsBoss
                        ? new Color(1f, 0.68f, 0.22f)
                        : (c.View.IsElite ? LunaTheme.Gold : LunaTheme.Ink);
                    LunaTheme.Apply(item.Fill, (c.View.IsBoss || c.View.IsElite) ? LunaTheme.Part.BarBoss : LunaTheme.Part.BarHp,
                        Image.Type.Filled);
                    item.Fill.type = Image.Type.Filled;
                    item.Fill.fillMethod = Image.FillMethod.Horizontal;
                }
            }

            for (var i = count; i < _barPool.Count; i++)
            {
                if (_barPool[i].Active)
                {
                    _barPool[i].Active = false;
                    _barPool[i].Root.gameObject.SetActive(false);
                }
            }
        }

        void UpdateFloatingPopups(LunaClient client, Camera cam)
        {
            var list = client.Combat.State.FloatingTexts;
            var now = Time.unscaledTime;
            var used = 0;

            for (var i = list.Count - 1; i >= 0; i--)
            {
                var ft = list[i];
                var age = now - ft.CreatedAt;
                if (age >= ft.Duration)
                {
                    list.RemoveAt(i);
                    continue;
                }
                if (used >= MaxFloatingPopups)
                    continue;

                var t = Mathf.Clamp01(age / Mathf.Max(0.05f, ft.Duration));
                var worldPos = ft.WorldPosition + Vector3.up * (t * 1.45f);
                var sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0.1f)
                    continue;

                var item = GetOrCreatePopup(used++);
                if (!item.Active)
                {
                    item.Active = true;
                    item.Root.gameObject.SetActive(true);
                }

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_layerRect, sp, null, out var lp))
                    item.Root.anchoredPosition = lp;

                item.Label.text = ft.Text;
                item.Label.fontSize = ft.Large ? 30 : 19;
                var col = ft.Color;
                col.a *= 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, 1, t));
                item.Label.color = col;
                float pulse = Mathf.Clamp01(1 - t / .24f);
                var popScale = 1 + (ft.Large ? .42f : .16f) * pulse * pulse;
                item.Root.localScale = Vector3.one * popScale;
            }

            for (var i = used; i < _popupPool.Count; i++)
            {
                if (_popupPool[i].Active)
                {
                    _popupPool[i].Active = false;
                    _popupPool[i].Root.gameObject.SetActive(false);
                }
            }
        }
    }
}
