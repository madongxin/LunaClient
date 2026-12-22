using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Luna.Auth
{
    // 每个客户端环境只保留最近一个已确认的账号。游客和账号密码使用相互独立的存储。
    internal sealed class CampCredential
    {
        const uint Generic = 1, LocalMachine = 2;
        const int NotFound = 1168;
        readonly string target;

        public CampCredential(string host)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (!string.IsNullOrWhiteSpace(host))
                target = "LunaWorld/" + (UnityEngine.Application.isEditor ? "Editor/" : "Player/") + host.Trim() + "/Camp";
#endif
        }

        public bool Supported => target != null;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential)]
        struct Credential
        {
            public uint Flags, Type;
            public IntPtr TargetName, Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME Written;
            public int BlobSize;
            public IntPtr Blob;
            public uint Persist, AttributeCount;
            public IntPtr Attributes, Alias, UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CredWriteW(ref Credential value, uint flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CredReadW(string name, uint type, uint flags, out IntPtr value);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CredDeleteW(string name, uint type, uint flags);
        [DllImport("advapi32.dll", ExactSpelling = true)]
        static extern void CredFree(IntPtr value);
#endif

        public bool Save(ulong account, string password)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (!Supported || account == 0 || string.IsNullOrEmpty(password) || password.Length > 64) return false;
            var value = new Credential { Type = Generic, Persist = LocalMachine };
            byte[] bytes = Encoding.Unicode.GetBytes(password);
            GCHandle pin = default;
            try
            {
                value.TargetName = Marshal.StringToHGlobalUni(target);
                value.UserName = Marshal.StringToHGlobalUni(account.ToString());
                pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                value.BlobSize = bytes.Length;
                value.Blob = pin.AddrOfPinnedObject();
                return CredWriteW(ref value, 0);
            }
            finally
            {
                Array.Clear(bytes, 0, bytes.Length);
                if (pin.IsAllocated) pin.Free();
                Marshal.FreeHGlobal(value.TargetName);
                Marshal.FreeHGlobal(value.UserName);
            }
#else
            return false;
#endif
        }

        // 显示登录页只核对账号，不把保存的密码放进输入框、剪贴板或 PlayerPrefs。
        public bool Matches(string account) => Read(account, false, out _);
        public bool TryLoad(string account, out string password) => Read(account, true, out password);

        bool Read(string account, bool load, out string password)
        {
            password = null;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (!Supported || string.IsNullOrEmpty(account) || !CredReadW(target, Generic, 0, out var ptr))
                return false;
            try
            {
                var value = Marshal.PtrToStructure<Credential>(ptr);
                if (Marshal.PtrToStringUni(value.UserName) != account || value.Blob == IntPtr.Zero ||
                    value.BlobSize <= 0 || value.BlobSize > 128 || value.BlobSize % 2 != 0) return false;
                if (load) password = Marshal.PtrToStringUni(value.Blob, value.BlobSize / 2);
                return true;
            }
            finally { CredFree(ptr); }
#else
            return false;
#endif
        }

        public bool Forget()
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            return !Supported || CredDeleteW(target, Generic, 0) || Marshal.GetLastWin32Error() == NotFound;
#else
            return true;
#endif
        }
    }
}
