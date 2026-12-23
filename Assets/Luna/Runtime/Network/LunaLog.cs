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
            // 开发包的高频收发记录保留正文、序号与耗时，不为每条成功请求生成托管调用栈。
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace,
                null, "[Luna] {0}", Redact(message));
#else
            UnityEngine.Debug.Log("[Luna] " + Redact(message));
#endif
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
