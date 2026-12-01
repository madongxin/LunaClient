namespace Luna.Network
{
    public static class LunaLog
    {
        public static void Info(string message)
        {
            UnityEngine.Debug.Log("[Luna] " + Redact(message));
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Debug(string message)
        {
            UnityEngine.Debug.Log("[Luna] " + Redact(message));
        }

        public static void Warn(string message)
        {
            UnityEngine.Debug.LogWarning("[Luna] " + Redact(message));
        }

        public static void Error(string message)
        {
            UnityEngine.Debug.LogError("[Luna] " + Redact(message));
        }

        public static string Redact(string message)
        {
            if (string.IsNullOrEmpty(message))
                return message;
            return message
                .Replace("password=", "password=***")
                .Replace("credential=", "credential=***")
                .Replace("token=", "token=***")
                .Replace("reconnect_ticket=", "reconnect_ticket=***");
        }
    }
}
