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
        RectTransform _accountCard;
        Text _registeredNumber, _copyStatus;
        string _accountNumber;

        public void RememberAccount() => _loginNickInput.text = Luna.Auth.LocalIdentityStore.LastAccount();

        public void ShowRegistration(ulong account)
        {
            _registeredNumber.text = account.ToString();
            _copyStatus.text = "下次登录时，本机会自动填写账号";
            _accountCard.gameObject.SetActive(true);
            _accountCard.SetAsLastSibling();
        }

        void CopyAccount()
        {
            if (string.IsNullOrEmpty(_accountNumber)) return;
            GUIUtility.systemCopyBuffer = _accountNumber;
            if (_accountCard.gameObject.activeSelf) _copyStatus.text = "账号已复制，请妥善保存";
            else _rosterMessage.text = "账号已复制";
        }
        public void SubmitLogin() => OnAuthenticate?.Invoke(false,false);

        InputField _password, _confirmation;
        RectTransform _rosterPanel, _deletePanel;
        Text _rosterHeader, _rosterMessage, _deletePrompt, _deleteError;
        Button _enter, _remove;
        readonly Button[] _slots = new Button[5];
        readonly Image[] _roleIcons = new Image[5];
        readonly RawImage[] _portraits = new RawImage[5];
        readonly CharacterBrief[] _rows = new CharacterBrief[5];

        static Button ActionButton(Transform parent, string title, float x, float y, float width,
            Action action, bool primary = false, int height = 48)
        {
            var button = LunaUiFactory.CreateButton(parent, title, title,
                primary ? LunaTheme.Part.Primary : LunaTheme.Part.Button,
                new Vector2(width,height), () => action(), primary ? 21 : 17);
            LunaUiFactory.SetAnchorTopLeft(button.GetComponent<RectTransform>(),x,-y,width,height);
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
                new Vector2(450,674),true);
            _rosterPanel.anchorMin = _rosterPanel.anchorMax = _rosterPanel.pivot = new Vector2(1,.5f);
            _rosterPanel.anchoredPosition = new Vector2(-50,0);
            _rosterPanel.gameObject.AddComponent<CanvasGroup>();
            _rosterPanel.gameObject.AddComponent<LunaWindowReveal>();
            _rosterHeader = Caption(_rosterPanel,"Account",17,18);
            _rosterHeader.alignment = TextAnchor.MiddleLeft;
            _rosterHeader.resizeTextForBestFit = true;
            _rosterHeader.resizeTextMinSize = 12;
            _rosterHeader.resizeTextMaxSize = 18;
            LunaUiFactory.SetAnchorTopLeft(_rosterHeader.rectTransform,30,-17,280,44);
            ActionButton(_rosterPanel,"复制账号",314,19,108,CopyAccount,height:40);
            for (int i=0; i<_slots.Length; i++)
            {
                int slot = i;
                var button = _slots[i] = ActionButton(_rosterPanel,"槽位 " + (slot+1),28,74+72*i,394,
                    () => OnChoose?.Invoke(_rows[slot]), height: 62);
                var role = _roleIcons[i] = LunaUiFactory.CreateSpriteImage(button.transform, "Role", null, false);
                role.preserveAspect = true;
                role.enabled = false;
                LunaUiFactory.SetAnchorTopLeft(role.rectTransform, 16, -11, 40, 40);
                var icon = new GameObject("Portrait",typeof(RawImage));
                icon.transform.SetParent(button.transform,false);
                var portrait = _portraits[i] = icon.GetComponent<RawImage>();
                portrait.raycastTarget = false;
                LunaUiFactory.SetAnchorTopLeft(portrait.rectTransform,12,-7,48,48);
            }
            _enter = ActionButton(_rosterPanel,"开始冒险",28,446,250,() => OnStartAdventure?.Invoke(),true,60);
            _remove = ActionButton(_rosterPanel,"删除",292,446,130,
                () => { _confirmation.text = ""; _deleteError.text = ""; _deletePanel.gameObject.SetActive(true); }, height: 60);
            LunaTheme.ApplyButton(_remove, LunaTheme.Part.Danger);
            ActionButton(_rosterPanel,"刷新列表",28,520,190,() => OnRefresh?.Invoke());
            ActionButton(_rosterPanel,"切换账号",232,520,190,() => OnSignOut?.Invoke());
            _rosterMessage = Caption(_rosterPanel,"Message",586,16);
            _deletePanel = LunaUiFactory.CreatePanel(_rosterPanel,"DeleteConfirmation",
                LunaTheme.Part.Window,new Vector2(450,674),true);
            LunaUiFactory.Stretch(_deletePanel);
            _deletePanel.gameObject.AddComponent<LunaWindowReveal>();
            Caption(_deletePanel,"Title",70,22).text = "删除角色";
            _deletePrompt = Caption(_deletePanel,"Prompt",155,16);
            _confirmation = LunaUiFactory.CreateInputField(_deletePanel,"Confirmation","输入完整角色名",
                new Vector2(380,44),false,16);
            LunaUiFactory.SetAnchorTopCenter(_confirmation.GetComponent<RectTransform>(),0,-230,380,44);
            ActionButton(_deletePanel,"取消",30,310,184,() => _deletePanel.gameObject.SetActive(false));
            var confirmDelete = ActionButton(_deletePanel,"确认删除",235,310,184,() => OnDelete?.Invoke(_confirmation.text));
            LunaTheme.ApplyButton(confirmDelete, LunaTheme.Part.Danger);
            _deleteError = Caption(_deletePanel,"Error",390,15);
            _deletePanel.gameObject.SetActive(false);

            _accountCard = LunaUiFactory.CreatePanel(_rosterPanel,"RegistrationReceipt",LunaTheme.Part.Window,
                new Vector2(450,674),true);
            LunaUiFactory.Stretch(_accountCard);
            _accountCard.gameObject.AddComponent<LunaWindowReveal>();
            Caption(_accountCard,"Registered",72,27).text = "注册成功";
            Caption(_accountCard,"AccountLabel",161,19).text = "你的登录账号";
            _registeredNumber = Caption(_accountCard,"AccountNumber",218,32);
            _registeredNumber.resizeTextForBestFit = true;
            _registeredNumber.resizeTextMinSize = 17;
            _registeredNumber.resizeTextMaxSize = 32;
            _copyStatus = Caption(_accountCard,"Saved",288,17);
            Caption(_accountCard,"Tip",332,16).text = "换设备时，请用此账号和注册密码登录";
            ActionButton(_accountCard,"复制数字账号",65,416,320,CopyAccount,height:54);
            ActionButton(_accountCard,"继续选角",65,496,320,() => _accountCard.gameObject.SetActive(false),true,60);
            _accountCard.gameObject.SetActive(false);
            _rosterPanel.gameObject.SetActive(false);
        }

        public void ShowRoster(CharacterRoster value, CharacterBrief selected)
        {
            _deletePanel.gameObject.SetActive(false);
            _accountCard.gameObject.SetActive(false);
            _accountNumber = value.AccountId.ToString();
            _rosterHeader.text = $"账号 {_accountNumber}   ·   角色 {value.Characters.Count}/5";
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
                text.resizeTextMaxSize = 19;
                text.alignment = ch == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                LunaUiFactory.Stretch(text.rectTransform, ch == null ? 14 : 76, 4, 14, 4);
                text.text = ch == null ? "＋ 创建角色" : ch.Name + "  ·  " + def.DisplayName +
                    (ch.Level > 0 ? "  Lv." + ch.Level : "");
                _portraits[i].texture = LunaIllustrations.Portrait(def, out var uv);
                _portraits[i].uvRect = uv;
                _portraits[i].enabled = _portraits[i].texture != null;
                // 缺少专属头像时用职业徽章占位，空槽保持干净。
                _roleIcons[i].sprite = ResolveHeroFallbackIcon(def);
                _roleIcons[i].enabled = !_portraits[i].enabled && _roleIcons[i].sprite != null;
                LunaTheme.ApplyButton(_slots[i], ch != null && ch == selected ?
                    LunaTheme.Part.Button : LunaTheme.Part.ButtonDark);
                text.color = ch == null ? LunaTheme.InkMuted : LunaTheme.Ink;
            }
            _remove.interactable = _enter.interactable = selected != null;
            _deletePrompt.text = selected == null ? "" : $"删除后将立即释放名字和槽位\n请输入「{selected.Name}」确认";
        }
    }
}
