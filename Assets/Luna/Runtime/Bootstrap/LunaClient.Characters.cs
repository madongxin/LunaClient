using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Luna.Auth;
using Luna.Protocol;
using UnityEngine;

namespace Luna.Bootstrap
{
    public sealed partial class LunaClient
    {
        // 票据只活在选角期间，不写 PlayerPrefs，也不作为 Session.Token 使用。
        string _accountTicket, _registrationDevice;
        ulong _createdPlayer;
        public ulong RosterAccount { get; private set; }

        public void ForgetRoster()
        {
            RosterAccount = 0;
            _accountTicket = null;
            _createdPlayer = 0;
        }

        public async Task<CharacterRoster> AccountLoginAsync(ulong account, string password,
            int port, bool register, bool guest)
        {
            if (_busy || _sessionLive || Session.LogoutUnconfirmed)
                throw new InvalidOperationException("请等待当前会话结束");
            ForgetRoster();
            Config.port = port;
            Config.NormalizeGatewayPorts();
            if (string.IsNullOrEmpty(LaunchArgs.DeviceId) || LaunchArgs.DeviceId == "unity-dev")
                LaunchArgs.DeviceId = "camp-" + Guid.NewGuid().ToString("N");
            if (guest)
            {
                // 旧版游客继续按原设备和注册幂等键找回账号。新设备创建独立随机凭证。
                var savedDevice = LocalIdentityStore.Load().DeviceId ?? "";
                bool legacy = !GuestCredential.Exists && savedDevice.StartsWith("unity-live-", StringComparison.Ordinal);
                if (legacy) LaunchArgs.DeviceId = savedDevice;
                else
                {
                    const string key = "Luna.Guest.Device";
                    LaunchArgs.DeviceId = PlayerPrefs.GetString(key, "camp-" + Guid.NewGuid().ToString("N"));
                    PlayerPrefs.SetString(key, LaunchArgs.DeviceId);
                    PlayerPrefs.Save();
                }
                password = legacy ? LunaLaunchArgs.DefaultPassword : GuestCredential.LoadOrCreate();
                register = true;
            }
            if (string.IsNullOrEmpty(password) || password.Length < 6 ||
                (!guest && register && password == LunaLaunchArgs.DefaultPassword))
                throw new ArgumentException("请设置至少六位的非默认密码");
            if (!register && account == 0)
                throw new ArgumentException("请输入数字账号");
            if (register && !guest)
            {
                // 新注册独立于游客设备标识；同一台机器用同一密码也可创建不同账号。
                // 暂存这次尝试的设备号，网络失败时保持注册幂等。
                if (string.IsNullOrEmpty(_registrationDevice))
                    _registrationDevice = "camp-register-" + Guid.NewGuid().ToString("N");
            }
            _busy = true;
            try
            {
                await EnsureConnectedAsync();
                if (register)
                {
                    var result = await RequestAsync(new GameRequest { Register = new RegisterReq {
                        DeviceId = guest ? LaunchArgs.DeviceId : _registrationDevice, Password = password, DisplayName = "Luna" } });
                    if (!result.Ok || result.Register == null || !result.Register.Ok || result.Register.PlayerId == 0)
                        throw new InvalidOperationException("注册失败，请检查连接或稍后重试");
                    account = result.Register.PlayerId;
                    // 注册已成功，即使随后拉取角色列表失败，下次也能找回分配的账号。
                    if (!guest) LocalIdentityStore.RememberAccount(account);
                }
                var response = await RequestAsync(new GameRequest { AccountLogin = new AccountLoginReq {
                    AccountId = account, Credential = password, DeviceId = LaunchArgs.DeviceId } });
                var roster = RequireRoster(response, response.AccountLogin, account);
                if (string.IsNullOrEmpty(roster.AccountTicket))
                    throw new InvalidOperationException("账号未返回选角票据");
                if (register && !guest) _registrationDevice = null;
                if (!guest && !register) LocalIdentityStore.RememberAccount(account);
                RosterAccount = account;
                _accountTicket = roster.AccountTicket;
                roster.AccountTicket = "";
                return roster;
            }
            finally { _busy = false; }
        }

        public Task<CharacterRoster> ListCharactersAsync() => ChangeRoster(new GameRequest {
            ListCharacters = new ListCharactersReq { AccountId = RosterAccount, AccountTicket = _accountTicket ?? "" }
        });

        public Task<CharacterRoster> CreateCharacterAsync(string name, uint hero, string key) =>
            ChangeRoster(new GameRequest { CreateCharacter = new CreateCharacterReq {
                AccountId = RosterAccount, AccountTicket = _accountTicket ?? "", Name = name,
                HeroId = hero, IdempotencyKey = key } });

        public Task<CharacterRoster> DeleteCharacterAsync(ulong player, string name) =>
            ChangeRoster(new GameRequest { DeleteCharacter = new DeleteCharacterReq {
                AccountId = RosterAccount, AccountTicket = _accountTicket ?? "",
                CharacterId = player, ConfirmName = name } });

        async Task<CharacterRoster> ChangeRoster(GameRequest request)
        {
            if (_busy || _sessionLive || RosterAccount == 0)
                throw new InvalidOperationException("请重新验证账号");
            _busy = true;
            try
            {
                await EnsureConnectedAsync();
                var result = await RequestAsync(request);
                var roster = RequireRoster(result, result.CreateCharacter ?? result.DeleteCharacter ??
                    result.ListCharacters, RosterAccount);
                if (request.CreateCharacter != null)
                {
                    foreach (var character in roster.Characters)
                        if (character.Name == request.CreateCharacter.Name &&
                            character.HeroId == request.CreateCharacter.HeroId)
                            _createdPlayer = character.PlayerId;
                }
                return roster;
            }
            finally { _busy = false; }
        }

        public static bool ValidRoster(CharacterRoster roster, ulong owner)
        {
            if (owner == 0 || roster == null || !roster.Ok || roster.AccountId != owner ||
                roster.MaxSlots != 5 || roster.Characters.Count > 5) return false;
            var slots = 0;
            var ids = new System.Collections.Generic.HashSet<ulong>();
            foreach (var ch in roster.Characters)
            {
                if (ch.PlayerId == 0 || !ids.Add(ch.PlayerId) || ch.SlotNo < 1 || ch.SlotNo > 5 ||
                    !Luna.Player.HeroCatalog.IsValidHeroId(ch.HeroId) || ch.ProfessionId != (uint)Luna.Player.HeroCatalog.Get(ch.HeroId).Profession ||
                    string.IsNullOrWhiteSpace(ch.Name)) return false;
                int mask = 1 << (int)ch.SlotNo;
                if ((slots & mask) != 0) return false;
                slots |= mask;
            }
            return true;
        }

        static CharacterRoster RequireRoster(GameResponse response, CharacterRoster roster, ulong owner)
        {
            if (response.Ok && ValidRoster(roster, owner))
                return roster;
            throw new InvalidOperationException(response.ErrorCode switch {
                "ERR_CHARACTER_ONLINE" => "在线或断线宽限期内不能删除",
                "ERR_CHARACTER_LIMIT" => "五个角色槽已满",
                "ERR_CHARACTER_NAME_TAKEN" => "这个名字已经有人使用",
                "ERR_INVALID_CHARACTER" => "名字限 2–12 个中文、英文字母或数字",
                "ERR_ACCOUNT_TICKET" => "票据已失效，请返回登录",
                "ERR_ACCOUNT_LOGIN" => "账号、密码或设备不符，或尝试过于频繁",
                "ERR_CONFIRM_NAME" => "角色名不匹配，请刷新列表",
                _ => "操作未确认，请刷新列表或重新登录"
            });
        }

        public async Task EnterWithCharacterAsync(CharacterBrief character)
        {
            if (_busy || _sessionLive || character == null || character.PlayerId == 0 ||
                string.IsNullOrEmpty(_accountTicket))
                throw new InvalidOperationException("请重新登录并选择角色");
            bool createdHere = character.PlayerId == _createdPlayer;
            string ticket = _accountTicket;
            ForgetRoster();
            if (Session.PlayerId != character.PlayerId)
            {
                Mail?.Clear();
                Friends?.Clear();
                Combat?.State.Clear();
                Aoi?.Clear();
                LocalIdentityStore.ClearLastMap();
                ForgetServerPresence();
                _enterOpId = null;
                HasPendingSpawn = HasPendingCorrection = false;
            }
            Session.PlayerId = character.PlayerId;
            Session.DisplayName = LaunchArgs.DisplayName = character.Name;
            Session.DeviceId = LaunchArgs.DeviceId;
            Session.ClearSessionKeepIdentity();
            await LoginCoreAsync("", ticket, createdHere);
            if (!IsOnMap || Session.PlayerId != character.PlayerId || !Session.Attributes.FromServer ||
                Session.Attributes.HeroId != character.HeroId)
            {
                var reason = string.IsNullOrEmpty(LastErrorUi) ? "角色档案或进图状态未确认" : LastErrorUi;
                // 已绑定但未能进入地图时走原有主动退出协议，避免下次认证沿用错误角色。
                if (_sessionLive && Session.PlayerId == character.PlayerId)
                    await LogoutAsync();
                throw new InvalidOperationException(reason);
            }
        }
    }

    // Windows DPAPI 将新游客凭证绑定到当前系统用户；解密失败时禁止自动覆盖。
    internal static class GuestCredential
    {
        static string FileName => Path.Combine(Application.persistentDataPath, "luna-guest.bin");
        public static bool Exists => File.Exists(FileName);
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int size; public IntPtr data; }
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved,
            IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved,
            IntPtr prompt, int flags, out Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

        static byte[] Transform(byte[] data, bool encrypt)
        {
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            var input = new Blob { size = data.Length, data = handle.AddrOfPinnedObject() };
            var z = IntPtr.Zero;
            Blob output = default;
            try
            {
                bool ok = encrypt ? CryptProtectData(ref input,z,z,z,z,1,out output)
                                  : CryptUnprotectData(ref input,z,z,z,z,1,out output);
                if (!ok) throw new InvalidOperationException("无法读取或保护本机游客凭证");
                var result = new byte[output.size];
                Marshal.Copy(output.data, result, 0, result.Length);
                return result;
            }
            finally
            {
                if (output.data != z) LocalFree(output.data);
                handle.Free();
            }
        }

        public static string LoadOrCreate()
        {
            if (Exists) return Convert.ToBase64String(Transform(File.ReadAllBytes(FileName),false));
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var encrypted = Transform(bytes,true);
            using (var file = File.Open(FileName, FileMode.CreateNew, FileAccess.Write))
                file.Write(encrypted,0,encrypted.Length);
            return Convert.ToBase64String(bytes);
        }
    }
}
