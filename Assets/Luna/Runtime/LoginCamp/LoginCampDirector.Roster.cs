using System;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Protocol;
using UnityEngine;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampDirector
    {
        CharacterRoster _roster;
        CharacterBrief _selected;
        string _createKey, _createName;
        uint _createHero;

        async Task RunRoster(Func<LunaClient,Task<CharacterRoster>> action, ulong preferred = 0, bool newAccount = false, Action<ulong> authenticated = null)
        {
            if (_submitting) return;
            int epoch = _lifecycleEpoch;
            _submitting = true;
            _errorText = "";
            SyncUi();
            try
            {
                var result = await action(LunaClient.Instance);
                if (this == null || epoch != _lifecycleEpoch) return;
                authenticated?.Invoke(result.AccountId);
                _roster = result;
                _ui.RememberAccount();
                if (preferred == 0) preferred = result.AffectedPlayerId;
                if (preferred == 0)
                    ulong.TryParse(PlayerPrefs.GetString("Luna.LastCharacter." + result.AccountId), out preferred);
                _selected = null;
                foreach (var ch in result.Characters)
                    if (_selected == null || ch.PlayerId == preferred) _selected = ch;
                _createKey = null;
                PresentRoster();
                if (newAccount) _ui.ShowRegistration(result.AccountId);
            }
            catch (Exception ex)
            {
                if (this != null && epoch == _lifecycleEpoch)
                {
                    if (newAccount) _ui.RememberAccount();
                    _errorText = ex.Message;
                }
            }
            finally
            {
                if (this != null && epoch == _lifecycleEpoch) { _submitting = false; SyncUi(); }
            }
        }

        void Authenticate(bool register, bool guest)
        {
            if (_submitting || _state != CampVisualState.LoginIdle) return;
            ulong.TryParse(_ui.AccountText, out var account);
            if (!guest && register && _ui.UsingSavedPassword)
            {
                _errorText = "注册新账号请单独设置密码";
                SyncUi();
                _ui.FocusPassword();
                return;
            }
            // 本地校验失败时保留输入，允许继续补齐。真正发起认证时再清空密码框。
            if (!guest && ((!register && account == 0) || (!_ui.UsingSavedPassword && _ui.PasswordLength < 6)))
            {
                _errorText = !register && account == 0 ? "请输入数字账号，新用户可直接注册" :
                    _ui.PasswordLength == 0 ? "请先输入密码，至少 6 位" : "密码不足 6 位，请继续输入";
                SyncUi();
                if (!register && account == 0) _ui.FocusAccount(); else _ui.FocusPassword();
                return;
            }
            var password = _ui.TakePassword(guest);
            if (!guest && string.IsNullOrEmpty(password))
            {
                _errorText = "请重新输入密码";
                SyncUi();
                return;
            }
            // 只有本次认证成功才可替换本机凭据。刷新列表、建角和游客不会经过该回调。
            var ui = _ui;
            var save = !guest && ui.SavePassword;
            _ = RunRoster(client => client.AccountLoginAsync(account,guest ? "" : password,_selectedPort,register,guest),
                newAccount: register && !guest, authenticated: guest ? null :
                    id => ui.OnLoginSuccess(id, password, save));
        }

        void PresentRoster()
        {
            _errorText = "";
            _statusText = _selected == null ? "请选择空槽，创建你的第一名角色" : "请选择存档，或点击空槽创建角色";
            EnterState(CampVisualState.CharacterOverview);
            _ui.ShowRoster(_roster,_selected);
            if (_selected != null)
            {
                _selectedHeroId = (int)_selected.HeroId;
                _nickname = _selected.Name;
                _heroes.SetSelectedHero(_selectedHeroId,true,true);
                _camera.FocusHeroShot(_selectedHeroId);
                _lighting.FocusHero(_heroes.GetHeroLocalPos(_selectedHeroId),true);
            }
            else
            {
                _heroes.SetSelectedHero(0,false,false);
                _camera.BlendToShot(CampCameraShot.LoginIdle,.65f);
                _lighting.FocusHero(_heroes.GetHeroLocalPos(0),false);
            }
            SyncUi();
        }

        void Choose(CharacterBrief ch)
        {
            if (_submitting || _roster == null) return;
            if (ch != null)
            {
                _selected = ch;
                PresentRoster();
                return;
            }
            _nickname = "";
            FocusHero(0,true);
        }

        void SubmitCharacter()
        {
            if (_submitting || _roster == null) return;
            if (_state == CampVisualState.CharacterOverview && _selected != null)
            {
                _ = BeginEnterWorldAsync();
                return;
            }
            if (_state != CampVisualState.CharacterFocus) return;
            var name = (_nickname ?? "").Trim();
            if (_createKey == null || _createName != name || _createHero != (uint)_selectedHeroId)
            {
                _createName = name;
                _createHero = (uint)_selectedHeroId;
                _createKey = Guid.NewGuid().ToString("N");
            }
            _ = RunRoster(c => c.CreateCharacterAsync(name,_createHero,_createKey));
        }

        void DeleteSelected(string name)
        {
            if (_submitting || _selected == null) return;
            if (name != _selected.Name) { _errorText = "角色名不一致"; SyncUi(); return; }
            _ = RunRoster(c => c.DeleteCharacterAsync(_selected.PlayerId,name));
        }
    }
}
