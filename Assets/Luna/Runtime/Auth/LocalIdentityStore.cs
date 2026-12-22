using UnityEngine;

namespace Luna.Auth
{
    public sealed class LocalIdentity
    {
        public string DeviceId = "";
        public ulong PlayerId;
        public string DisplayName = "";
        public string Host = "";
        public int Port;
    }

    public static class LocalIdentityStore
    {
        // 数字登录账号与角色 PlayerId 独立。这里不保存密码、登录票据或游客标识。
        const string LastAccountKey = "Luna.LastPasswordAccount";

        const string KeepAccountKey = "Luna.KeepPasswordAccount";

        public static bool KeepAccount
        {
            get => PlayerPrefs.GetInt(KeepAccountKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(KeepAccountKey, value ? 1 : 0);
                if (!value) PlayerPrefs.DeleteKey(LastAccountKey);
                PlayerPrefs.Save();
            }
        }

        public static string LastAccount()
        {
            var value = PlayerPrefs.GetString(LastAccountKey, "");
            return ulong.TryParse(value, out var id) && id != 0 ? id.ToString() : "";
        }

        public static void RememberAccount(ulong account)
        {
            if (!KeepAccount || account == 0 || LastAccount() == account.ToString()) return;
            PlayerPrefs.SetString(LastAccountKey, account.ToString());
            PlayerPrefs.Save();
        }

        const string DeviceKey = "Luna.DeviceId";
        const string PlayerKey = "Luna.PlayerId";
        const string NameKey = "Luna.DisplayName";
        const string HostKey = "Luna.Host";
        const string PortKey = "Luna.Port";

        public static LocalIdentity Load()
        {
            return new LocalIdentity
            {
                DeviceId = ReadString(DeviceKey),
                PlayerId = ParseUlong(ReadString(PlayerKey, "0")),
                DisplayName = ReadString(NameKey),
                Host = ReadString(HostKey),
                Port = ReadInt(PortKey)
            };
        }

        public static void Save(string deviceId, ulong playerId, string displayName, string host, int port)
        {
            if (!string.IsNullOrEmpty(deviceId))
                PlayerPrefs.SetString(DeviceKey, deviceId);
            if (playerId != 0)
                PlayerPrefs.SetString(PlayerKey, playerId.ToString());
            if (!string.IsNullOrEmpty(displayName))
                PlayerPrefs.SetString(NameKey, displayName);
            if (!string.IsNullOrEmpty(host))
                PlayerPrefs.SetString(HostKey, host);
            if (port > 0)
                PlayerPrefs.SetInt(PortKey, port);
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            DeleteKey(DeviceKey);
            DeleteKey(PlayerKey);
            DeleteKey(NameKey);
            DeleteKey(HostKey);
            DeleteKey(PortKey);
            PlayerPrefs.Save();
        }

        const string MapInstanceKey = "Luna.LastMapInstanceId";
        const string MapTemplateKey = "Luna.LastMapTemplateId";
        const string GenderKey = "Luna.CharacterGender";
        const string HeroIdKey = "Luna.HeroId";

        /// <summary>
        /// 统一读取本地选角 HeroId（0 男勇者，1 女勇者，2 弓箭手）。
        /// 首次读取时自动兼容迁移旧版 PlayerPrefs["Luna.CharacterGender"]，不丢旧玩家选择。
        /// </summary>
        public static uint LoadHeroId()
        {
            if (PlayerPrefs.HasKey(HeroIdKey))
                return Luna.Player.HeroCatalog.NormalizeHeroId(PlayerPrefs.GetInt(HeroIdKey, 0));
            if (PlayerPrefs.HasKey(GenderKey))
            {
                var migrated = Luna.Player.HeroCatalog.NormalizeHeroId(PlayerPrefs.GetInt(GenderKey, 0));
                PlayerPrefs.SetInt(HeroIdKey, (int)migrated);
                PlayerPrefs.Save();
                return migrated;
            }
            return Luna.Player.HeroCatalog.HeroMaleWarrior;
        }

        public static void SaveHeroId(uint heroId)
        {
            var clamped = Luna.Player.HeroCatalog.NormalizeHeroId((int)heroId);
            PlayerPrefs.SetInt(HeroIdKey, (int)clamped);
            PlayerPrefs.SetInt(GenderKey, (int)clamped);
            PlayerPrefs.Save();
        }

        public static bool HasSavedHeroId()
        {
            return PlayerPrefs.HasKey(HeroIdKey) || PlayerPrefs.HasKey(GenderKey);
        }

        /// <summary>保留旧接口兼容，委托至 HeroId。</summary>
        public static int LoadGender()
        {
            return (int)LoadHeroId();
        }

        public static void SaveGender(int gender)
        {
            SaveHeroId(Luna.Player.HeroCatalog.NormalizeHeroId(gender));
        }

        public static void SaveLastMap(ulong templateId, ulong instanceId)
        {
            if (instanceId == 0)
                return;
            PlayerPrefs.SetString(MapInstanceKey, instanceId.ToString());
            PlayerPrefs.SetString(MapTemplateKey, templateId.ToString());
            PlayerPrefs.Save();
        }

        public static ulong LoadLastMapInstance()
        {
            return ParseUlong(ReadString(MapInstanceKey, "0"));
        }

        public static ulong LoadLastMapTemplate()
        {
            return ParseUlong(ReadString(MapTemplateKey, "0"));
        }

        public static void ClearLastMap()
        {
            DeleteKey(MapInstanceKey);
            DeleteKey(MapTemplateKey);
            PlayerPrefs.Save();
        }

        // Keys written before the GameMesh → Luna rename.
        const string LegacyPrefix = "GameMesh.";

        static string LegacyKey(string key)
        {
            return key.StartsWith("Luna.", System.StringComparison.Ordinal)
                ? LegacyPrefix + key.Substring("Luna.".Length)
                : null;
        }

        static string ReadString(string key, string fallback = "")
        {
            if (PlayerPrefs.HasKey(key))
                return PlayerPrefs.GetString(key, fallback);
            var legacy = LegacyKey(key);
            if (legacy == null || !PlayerPrefs.HasKey(legacy))
                return fallback;
            var value = PlayerPrefs.GetString(legacy, fallback);
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.DeleteKey(legacy);
            PlayerPrefs.Save();
            return value;
        }

        static int ReadInt(string key)
        {
            if (PlayerPrefs.HasKey(key))
                return PlayerPrefs.GetInt(key, 0);
            var legacy = LegacyKey(key);
            if (legacy == null || !PlayerPrefs.HasKey(legacy))
                return 0;
            var value = PlayerPrefs.GetInt(legacy, 0);
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.DeleteKey(legacy);
            PlayerPrefs.Save();
            return value;
        }

        static void DeleteKey(string key)
        {
            PlayerPrefs.DeleteKey(key);
            var legacy = LegacyKey(key);
            if (legacy != null)
                PlayerPrefs.DeleteKey(legacy);
        }

        static ulong ParseUlong(string text)
        {
            return ulong.TryParse(text, out var v) ? v : 0UL;
        }
    }
}
