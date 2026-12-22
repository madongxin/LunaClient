using Luna.Auth;
using Luna.Bootstrap;
using Luna.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampUi
    {
        CanvasGroup _loginForm;
        CampCredential _vault;
        string _host, _savedFor;
        Image _idFrame, _passwordFrame, _idIcon, _keyIcon, _keepId, _keepPassword;
        InputField _highlight;
        bool _savePassword;
        int _handledFrame = -1;
        const string PasswordHint = "密码（至少 6 位）";
        static string Host => LunaClient.Instance?.Config?.host;

        internal bool SavePassword => _savePassword && _host == Host;
        internal bool UsingSavedPassword => SavePassword && _savedFor != null &&
            _password.text.Length == 0 && _savedFor == AccountText;
        internal bool HandlesKeyboard => Time.frameCount == _handledFrame ||
            (EventSystem.current && EventSystem.current.currentSelectedGameObject &&
             EventSystem.current.currentSelectedGameObject.transform.IsChildOf(_loginGroup.transform));

        internal void FocusPassword() => FocusField(_password);
        internal void FocusAccount() => FocusField(_loginNickInput);
        void FocusField(InputField field)
        {
            _handledFrame = Time.frameCount;
            field.Select();
            field.ActivateInputField();
        }

        void BuildAccountPanel(Transform stage)
        {
            var panel = Wash(stage,"LoginPanel",new Color32(7,15,32,247),new Color32(22,40,68,245),true);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1,.5f);
            panel.sizeDelta = new Vector2(510,736);
            panel.anchoredPosition = new Vector2(-62,-14);
            _loginForm = panel.gameObject.AddComponent<CanvasGroup>();
            panel.gameObject.AddComponent<LunaWindowReveal>();
            Rule(panel,0,0,510,3,Bronze);
            Rule(panel,0,733,510,3,Bronze);
            Rule(panel,0,0,2,736,Bronze);
            Rule(panel,508,0,2,736,Bronze);
            Rule(panel,42,62,72,2,Bronze);
            Rule(panel,396,62,72,2,Bronze);
            Jewel(panel,126,63,9,Honey);
            Jewel(panel,384,63,9,Honey);
            Inscription(panel,"Heading","冒 险 者 登 录",34,Honey,130,25,250,72,TextAnchor.MiddleCenter,true);
            Inscription(panel,"AccountLabel","数字账号",22,Mist,43,111,200,35);
            Inscription(panel,"PasswordLabel","登录密码",22,Mist,43,232,200,35);
            _loginNickInput = Entry("NickInput","输入注册时获得的账号",153,false,
                LunaTheme.Skin?.iconSilhouetteHuman,out _idFrame,out _idIcon);
            _password = Entry("Password",PasswordHint,274,true,LunaTheme.Skin?.passwordIcon,
                out _passwordFrame,out _keyIcon);
            _loginNickInput.characterLimit = 20;
            _loginNickInput.keyboardType = TouchScreenKeyboardType.NumberPad;
            _loginNickInput.onValidateInput = (_,__,ch) => ch >= '0' && ch <= '9' ? ch :
                ch >= '０' && ch <= '９' ? (char)('0' + ch - '０') : (char)0;
            _password.characterLimit = 64;
            _loginNickInput.onValueChanged.AddListener(_ => InvalidateFill(true));
            _password.onValueChanged.AddListener(_ => InvalidateFill(false));
            _loginNickInput.onSubmit.AddListener(_ => FocusPassword());
            _password.onSubmit.AddListener(_ => { _handledFrame = Time.frameCount; SubmitLogin(); });

            _keepId = Option("KeepAccount","记住账号",43,ToggleAccount);
            _keepPassword = Option("KeepPassword","记住密码",265,TogglePassword);
            Inscription(panel,"Region","选择区服",22,Mist,43,422,200,34);
            _srvBtn1 = Choice(panel,"Srv1","晨曦一区",43,462,204,54,() => OnSelectServerPort?.Invoke(8081));
            _srvBtn2 = Choice(panel,"Srv2","星辉二区",263,462,204,54,() => OnSelectServerPort?.Invoke(8083));
            _toCharSelectBtn = Choice(panel,"SelectHeroBtn","进 入 月 境",43,542,424,73,SubmitLogin,30);
            var cta = _toCharSelectBtn.transform;
            _toCharSelectBtn.image.color = Honey;
            var fill = Wash(cta,"Sunrise",new Color32(220,156,62,255),new Color32(255,227,156,255),true);
            LunaUiFactory.Stretch(fill,3,3,3,3);
            fill.SetAsFirstSibling();
            cta.Find("Inlay").GetComponent<Image>().color = Bronze;
            _toCharSelectBtn.GetComponentInChildren<Text>().color = Abyss;
            Jewel(cta,73,37,9,new Color32(114,73,26,216));
            Jewel(cta,351,37,9,new Color32(114,73,26,216));
            Button Link(string id,string label,int x,System.Action action)
            {
                var b = Choice(panel,id,label,x,618,204,56,action,22);
                b.image.color = Color.clear;
                b.transform.Find("Inlay").gameObject.SetActive(false);
                return b;
            }
            Link("Register","注册新账号",43,() => OnAuthenticate?.Invoke(true,false));
            _quickEnterBtn = Link("QuickEnterBtn","游客登录",263,() => OnAuthenticate?.Invoke(true,true));
            Rule(panel,254,634,2,24,Edge);
            _loginStatusText = Inscription(panel,"StatusText","",20,Mist,14,674,482,47,TextAnchor.MiddleCenter);

            Image Option(string id, string caption, int x, System.Action click)
            {
                var b = Choice(panel,id,"",x,354,204,56,click);
                b.image.color = Color.clear;
                b.transform.Find("Inlay").gameObject.SetActive(false);
                Rule(b.transform,1,13,30,30,Bronze);
                Rule(b.transform,3,15,26,26,Abyss);
                Inscription(b.transform,"Caption",caption,22,Pearl,46,2,155,50);
                var mark = Rule(b.transform,16,28,14,14,Honey);
                mark.rectTransform.pivot = Vector2.one*.5f;
                mark.rectTransform.localRotation = Quaternion.Euler(0,0,45);
                return mark;
            }

            InputField Entry(string id,string hint,int y,bool secret,Sprite sprite,out Image frame,out Image icon)
            {
                frame = Rule(panel,43,y,424,67,Edge);
                var accent = Rule(frame.transform,-10,0,5,67,Honey);
                accent.enabled = false;
                var field = LunaUiFactory.CreateInputField(panel,id,hint,new Vector2(416,59),secret,25);
                LunaUiFactory.SetAnchorTopLeft(field.image.rectTransform,47,-y-4,416,59);
                field.image.sprite = null;
                field.image.type = Image.Type.Simple;
                field.image.raycastTarget = true;
                field.image.color = Abyss;
                field.transition = Selectable.Transition.None;
                field.customCaretColor = true;
                field.caretColor = Honey;
                field.caretWidth = 4;
                field.selectionColor = new Color(.32f,.64f,1,.65f);
                field.textComponent.color = Pearl;
                field.textComponent.fontSize = 29;
                ((Text)field.placeholder).fontSize = 22;
                icon = LunaUiFactory.CreateSpriteImage(field.transform,"Icon",sprite,false);
                icon.enabled = sprite;
                icon.color = Mist;
                LunaUiFactory.SetAnchorTopLeft(icon.rectTransform,14,-15,29,29);
                icon.preserveAspect = true;
                LunaUiFactory.Stretch(field.textComponent.rectTransform,58,2,12,2);
                LunaUiFactory.Stretch(field.placeholder.rectTransform,58,2,12,2);
                return field;
            }
        }

        void RestoreLogin()
        {
            _host = Host;
            RememberAccount();
            _password.SetTextWithoutNotify("");
            RestorePassword(new CampCredential(_host), LocalIdentityStore.KeepAccount);
        }

        internal void RestorePassword(CampCredential source, bool keep)
        {
            _vault = source;
            _savePassword = keep && _vault.Matches(AccountText);
            _savedFor = _savePassword ? AccountText : null;
            RefreshOptions();
        }

        void InvalidateFill(bool accountChanged)
        {
            if (_savedFor == null) return;
            _savedFor = null;
            if (accountChanged) _savePassword = false;
            RefreshOptions();
        }

        void RefreshOptions()
        {
            _keepId.enabled = LocalIdentityStore.KeepAccount;
            _keepPassword.enabled = _savePassword;
            ((Text)_password.placeholder).text = UsingSavedPassword ? "已记住密码，输入可更换" : PasswordHint;
        }

        void ToggleAccount()
        {
            bool enable = !LocalIdentityStore.KeepAccount;
            if (!enable && !ForgetPassword()) return;
            LocalIdentityStore.KeepAccount = enable;
            RefreshOptions();
        }

        bool ForgetPassword()
        {
            if (!_vault.Forget())
            {
                _loginStatusText.text = "无法移除凭据，请检查 Windows 凭据管理器";
                return false;
            }
            _savePassword = false;
            _savedFor = null;
            return true;
        }

        void TogglePassword()
        {
            if (!_vault.Supported || _host != Host)
            {
                _loginStatusText.text = "当前环境不支持保存密码";
                return;
            }
            if (_savePassword)
            {
                if (!ForgetPassword()) return;
            }
            else
            {
                LocalIdentityStore.KeepAccount = true;
                _savePassword = true;
            }
            RefreshOptions();
        }

        internal string TakePassword(bool guest)
        {
            string value = _password.text;
            if (!guest && UsingSavedPassword && !_vault.TryLoad(AccountText,out value))
                InvalidateFill(false);
            _password.SetTextWithoutNotify("");
            return guest ? "" : value;
        }

        internal void OnLoginSuccess(ulong account, string password, bool save)
        {
            bool ok = save && Host == _host ? _vault.Save(account,password) : _vault.Forget();
            if (!ok) Debug.LogWarning("[Login] Windows 凭据更新失败，请在凭据管理器中检查本机保存状态");
        }

        void UpdateLogin()
        {
            var rect = (RectTransform)_loginGroup.transform;
            var area = ((RectTransform)rect.parent).rect.size;
            if (area.x > 0 && area.y > 0)
            {
                var scale = Mathf.Min(1,Mathf.Min(area.x/1810f,area.y/1010f));
                rect.localScale = Vector3.one * scale;
                rect.sizeDelta = area*(1/scale-1);
            }
            if (Input.GetKeyDown(KeyCode.Tab) && _loginForm.interactable && string.IsNullOrEmpty(Input.compositionString))
            {
                if (_loginNickInput.isFocused) FocusPassword();
                else FocusAccount();
            }
            InputField next = _loginNickInput.isFocused ? _loginNickInput : _password.isFocused ? _password : null;
            if (_highlight == next) return;
            _highlight = next;
            Light(_loginNickInput,_idFrame,_idIcon);
            Light(_password,_passwordFrame,_keyIcon);
            void Light(InputField field, Image frame, Image icon)
            {
                bool on = field == next;
                frame.color = on ? Honey : Edge;
                frame.transform.GetChild(0).GetComponent<Image>().enabled = on;
                field.image.color = on ? new Color32(33,53,83,255) : Abyss;
                icon.color = on ? Honey : Mist;
            }
        }
    }
}
