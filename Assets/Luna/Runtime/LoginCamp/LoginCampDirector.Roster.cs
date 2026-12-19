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

        async Task RunRoster(Func<LunaClient,Task<CharacterRoster>> action, ulong preferred = 0)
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
                _roster = result;
                _ui.RememberAccount(result.AccountId);
                if (preferred == 0) preferred = result.AffectedPlayerId;
                if (preferred == 0)
                    ulong.TryParse(PlayerPrefs.GetString("Luna.LastCharacter." + result.AccountId), out preferred);
                _selected = null;
                foreach (var ch in result.Characters)
                    if (_selected == null || ch.PlayerId == preferred) _selected = ch;
                _createKey = null;
                PresentRoster();
            }
            catch (Exception ex)
            {
                if (this != null && epoch == _lifecycleEpoch) _errorText = ex.Message;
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
            var password = _ui.TakePassword();
            _ = RunRoster(client => client.AccountLoginAsync(account,password,_selectedPort,register,guest));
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
