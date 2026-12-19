using System;
using Luna.Protocol;
using Luna.Player;
using Luna.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampUi
    {
        public Action<bool, bool> OnAuthenticate;
        public Action<CharacterBrief> OnChoose;
        public Action<string> OnDelete;
        public Action OnRefresh;
        public Action OnSignOut;
        public string AccountText => _loginNickInput.text.Trim();
        public int PasswordLength => _password.text.Length;
        public string TakePassword()
        {
            var value = _password.text;
            _password.text = "";
            return value;
        }
        public void RememberAccount(ulong account) => _loginNickInput.text = account.ToString();
        public void SubmitLogin() => OnAuthenticate?.Invoke(false,false);

        InputField _password, _confirmation;
        RectTransform _rosterPanel, _deletePanel;
        Text _rosterHeader, _rosterMessage, _deletePrompt, _deleteError;
        Button _enter, _remove;
        readonly Button[] _slots = new Button[5];
        readonly RawImage[] _portraits = new RawImage[5];
        readonly CharacterBrief[] _rows = new CharacterBrief[5];

        static Button ActionButton(Transform parent, string title, float x, float y, float width,
            Action action, bool primary = false)
        {
            var button = LunaUiFactory.CreateButton(parent, title, title,
                primary ? LunaTheme.Part.Primary : LunaTheme.Part.Button,
                new Vector2(width,44), () => action(), 16);
            LunaUiFactory.SetAnchorTopLeft(button.GetComponent<RectTransform>(),x,-y,width,44);
            return button;
        }

        static Text Caption(Transform parent, string name, float y, int size)
        {
            var text = LunaUiFactory.CreateText(parent,name,"",size,FontStyle.Bold,
                TextAnchor.MiddleCenter,LunaTheme.GoldSoft);
            text.supportRichText = false;
            LunaUiFactory.SetAnchorTopCenter(text.rectTransform,0,-y,390,44);
            return text;
        }

        void BuildRoster(Transform root)
        {
            _rosterPanel = LunaUiFactory.CreatePanel(root,"CharacterRoster",LunaTheme.Part.Window,
                new Vector2(450,610),true);
            _rosterPanel.anchorMin = _rosterPanel.anchorMax = _rosterPanel.pivot = new Vector2(1,.5f);
            _rosterPanel.anchoredPosition = new Vector2(-50,0);
            _rosterPanel.gameObject.AddComponent<CanvasGroup>();
            _rosterHeader = Caption(_rosterPanel,"Account",17,20);
            for (int i=0; i<_slots.Length; i++)
            {
                int slot = i;
                var button = _slots[i] = ActionButton(_rosterPanel,"槽位 " + (slot+1),28,72+64*i,394,
                    () => OnChoose?.Invoke(_rows[slot]));
                var icon = new GameObject("Portrait",typeof(RawImage));
                icon.transform.SetParent(button.transform,false);
                var portrait = _portraits[i] = icon.GetComponent<RawImage>();
                portrait.raycastTarget = false;
                LunaUiFactory.SetAnchorTopLeft(portrait.rectTransform,8,-4,36,36);
            }
            _enter = ActionButton(_rosterPanel,"开始冒险",28,397,250,() => OnStartAdventure?.Invoke(),true);
            _remove = ActionButton(_rosterPanel,"删除",292,397,130,
                () => { _confirmation.text = ""; _deleteError.text = ""; _deletePanel.gameObject.SetActive(true); });
            ActionButton(_rosterPanel,"刷新列表",28,456,190,() => OnRefresh?.Invoke());
            ActionButton(_rosterPanel,"切换账号",232,456,190,() => OnSignOut?.Invoke());
            _rosterMessage = Caption(_rosterPanel,"Message",514,15);
            _deletePanel = LunaUiFactory.CreatePanel(_rosterPanel,"DeleteConfirmation",
                LunaTheme.Part.Window,new Vector2(450,610),true);
            LunaUiFactory.Stretch(_deletePanel);
            Caption(_deletePanel,"Title",70,22).text = "删除角色";
            _deletePrompt = Caption(_deletePanel,"Prompt",155,16);
            _confirmation = LunaUiFactory.CreateInputField(_deletePanel,"Confirmation","输入完整角色名",
                new Vector2(380,44),false,16);
            LunaUiFactory.SetAnchorTopCenter(_confirmation.GetComponent<RectTransform>(),0,-230,380,44);
            ActionButton(_deletePanel,"取消",30,310,184,() => _deletePanel.gameObject.SetActive(false));
            ActionButton(_deletePanel,"确认删除",235,310,184,() => OnDelete?.Invoke(_confirmation.text));
            _deleteError = Caption(_deletePanel,"Error",390,15);
            _deletePanel.gameObject.SetActive(false);
            _rosterPanel.gameObject.SetActive(false);
        }

        public void ShowRoster(CharacterRoster value, CharacterBrief selected)
        {
            _deletePanel.gameObject.SetActive(false);
            _rosterHeader.text = $"账号 {value.AccountId}   ·   角色 {value.Characters.Count}/5";
            Array.Clear(_rows,0,_rows.Length);
            foreach (var ch in value.Characters)
                if (ch.SlotNo >= 1 && ch.SlotNo <= 5) _rows[ch.SlotNo-1] = ch;
            for (int i=0; i<_slots.Length; i++)
            {
                var ch = _rows[i];
                var def = ch == null ? null : HeroCatalog.Get((int)ch.HeroId);
                var text = _slots[i].GetComponentInChildren<Text>();
                text.supportRichText = false;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 12;
                text.resizeTextMaxSize = 16;
                text.text = ch == null ? "＋ 创建角色" : ch.Name + "  ·  " + def.DisplayName +
                    (ch.Level > 0 ? "  Lv." + ch.Level : "");
                _portraits[i].texture = def == null ? null : CharacterSelectLoginFlow.LoadHeroPortrait(def);
                _portraits[i].enabled = _portraits[i].texture != null;
                LunaTheme.ApplyButton(_slots[i], ch != null && ch == selected ?
                    LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
            }
            _remove.interactable = _enter.interactable = selected != null;
            _deletePrompt.text = selected == null ? "" : $"删除后将立即释放名字和槽位\n请输入「{selected.Name}」确认";
        }
    }
}
