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
