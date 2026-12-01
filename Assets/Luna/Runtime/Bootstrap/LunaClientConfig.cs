using System.IO;
using UnityEngine;

namespace Luna.Bootstrap
{
    [CreateAssetMenu(menuName = "Luna/Client Config", fileName = "LunaClientConfig")]
    public sealed class LunaClientConfig : ScriptableObject
    {
        public string host = "124.222.244.169";
        public int port = 8081;
        public int portB = 8083;

        public void NormalizeGatewayPorts()
        {
            if (port <= 0)
                port = 8081;
            if (portB <= 0)
                portB = 8083;
            // One TCP stays on one Gateway. A and B must not collapse to the same port.
            if (port == portB && (port == 8081 || port == 8083))
            {
                port = 8081;
                portB = 8083;
            }
        }

        public int[] GatewayPorts()
        {
            NormalizeGatewayPorts();
            if (port == portB)
                return new[] { port };
            return new[] { port, portB };
        }

        /// <summary>Try preferred first, then the other Gateway.</summary>
        public int[] GatewayPortsPreferred(int preferred)
        {
            var ports = GatewayPorts();
            if (ports.Length <= 1)
                return ports;
            if (preferred == ports[0])
                return ports;
            if (preferred == ports[1])
                return new[] { ports[1], ports[0] };
            return ports;
        }

        public int OtherGatewayPort(int current)
        {
            NormalizeGatewayPorts();
            if (current == port)
                return portB;
            if (current == portB)
                return port;
            return portB != current ? portB : port;
        }
        public int connectTimeoutMs = 5000;
        public int requestTimeoutMs = 12000;
        public int helloTimeoutMs = 5000;
        public int heartbeatTimeoutMs = 12000;
        public int heartbeatIntervalMs = 5000;
        public int heartbeatIdleTimeoutMs = 15000;
        public int reconnectMaxAttempts = 5;
        public int reconnectMaxTotalMs = 30000;
        public float moveSendHz = 10f;
        public float moveFastSendHz = 20f;
        public float moveFastSpeed = 6f;
        public int interpolationDelayMs = 280;
        public float aoiLeaveFadeSeconds = 0.2f;
        /// <summary>
        /// Observer velocity extrapolation from EntitySnapshot.vx/vz. Default off.
        /// Open together with server LUNASERVER_AOI_EXTRAPOLATE=1 (same schema_sha256).
        /// </summary>
        public bool aoiExtrapolate;
        /// <summary>Delayed sampling of received AOI points. Default off; LEAVE still deletes immediately.</summary>
        public bool aoiInterpEnabled;
        public bool aoiInterpCoastEnabled;
        public bool aoiInterpDebugDraw;
        public bool aoiInterpMetricsEnabled;
        public bool aoiInterpAllowSnap;
        public bool aoiReconcileEnabled;
        public int aoiInterpDelayMs = 200;
        public int aoiInterpDelayMinMs = 150;
        public int aoiInterpDelayMaxMs = 250;
        public int aoiInterpCoastMaxMs = 300;
        public int aoiInterpBufferSize = 12;
        public int aoiInterpReenterReuseMs = 100;
        public int aoiInterpFarGapMs = 400;
        public int aoiInterpSlewUpMs = 40;
        public int aoiInterpSlewDownMs = 20;
        public float aoiInterpAlpha = 0.25f;
        public float aoiInterpKJitter = 1.5f;
        public int aoiInterpDebugMax = 8;
        public int maxFrameBytes = 4 * 1024 * 1024;
        public int sendQueueLimit = 128;
        public int pendingLimit = 256;
        public ulong mapTemplateId = 1002;
        public uint realmId = 1;
        public uint dataVersion = 1;
        public string mapDataHash = "";
        public string mainSceneName = "TerrainDemoScene";
        public bool disableSprint = true;
        public bool imguiFriendDebug;
        public bool friendDiagnostics;
        public float snapError = 2.5f;
        public float smoothError = 0.35f;

        public static LunaClientConfig LoadOrCreate()
        {
            var loaded = Resources.Load<LunaClientConfig>("LunaClientConfig");
            var cfg = loaded != null ? loaded : CreateInstance<LunaClientConfig>();
            cfg.ResolveMapContract();
            return cfg;
        }

        public void ResolveMapContract()
        {
            if (string.IsNullOrEmpty(mapDataHash))
            {
                var hashPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "maps",
                    mapTemplateId + ".grid.json.sha256"));
                if (File.Exists(hashPath))
                    mapDataHash = File.ReadAllText(hashPath).Trim().ToLowerInvariant();
            }

            if (dataVersion == 0)
                dataVersion = 1;
        }

        public void ApplyCommandLine(string[] args)
        {
            if (args == null)
                return;
            for (var i = 0; i < args.Length; i++)
            {
                var key = CanonicalArg(args[i]);
                var value = i + 1 < args.Length ? args[i + 1] : "";
                switch (key)
                {
                    case "-lunaHost":
                        host = value;
                        break;
                    case "-lunaPort":
                        int.TryParse(value, out port);
                        break;
                    case "-lunaMapTemplate":
                        ulong.TryParse(value, out mapTemplateId);
                        break;
                    case "-lunaMapHash":
                        mapDataHash = value ?? "";
                        break;
                    case "-lunaMapVersion":
                        uint.TryParse(value, out dataVersion);
                        break;
                }
            }
        }

        internal static string CanonicalArg(string key)
        {
            if (string.IsNullOrEmpty(key))
                return key;
            const string legacy = "-gamemesh";
            if (key.StartsWith(legacy, System.StringComparison.OrdinalIgnoreCase))
                return "-luna" + key.Substring(legacy.Length);
            return key;
        }
    }

    public sealed class LunaLaunchArgs
    {
        public const string DefaultPassword = "luna123";

        public string DeviceId = "unity-dev";
        public string Password = DefaultPassword;
        public string DisplayName = "Luna";
        public string AutoScenario = "";
        public bool AutoLogin;
        public ulong PeerPlayerId;
        public string ResultDir = "";
        public string CoordDir = "";
        public string Role = "a";
        public float MoveX = -26f;
        public float MoveY = -0.2f;
        public float MoveZ = -5f;

        public static LunaLaunchArgs Parse(string[] args)
        {
            var parsed = new LunaLaunchArgs();
            if (args == null)
                return parsed;
            for (var i = 0; i < args.Length; i++)
            {
                var value = i + 1 < args.Length ? args[i + 1] : "";
                switch (LunaClientConfig.CanonicalArg(args[i]))
                {
                    case "-lunaDevice":
                        parsed.DeviceId = value;
                        break;
                    case "-lunaPassword":
                        parsed.Password = value;
                        break;
                    case "-lunaAutoScenario":
                        parsed.AutoScenario = value;
                        break;
                    case "-lunaAutoLogin":
                        parsed.AutoLogin = value != "0" && value.ToLowerInvariant() != "false";
                        break;
                    case "-lunaPeerPlayerId":
                        ulong.TryParse(value, out parsed.PeerPlayerId);
                        break;
                    case "-lunaName":
                        parsed.DisplayName = value;
                        break;
                    case "-lunaResultDir":
                        parsed.ResultDir = value;
                        break;
                    case "-lunaCoordDir":
                        parsed.CoordDir = value;
                        break;
                    case "-lunaRole":
                        parsed.Role = value;
                        break;
                    case "-lunaMoveX":
                        float.TryParse(value, out parsed.MoveX);
                        break;
                    case "-lunaMoveY":
                        float.TryParse(value, out parsed.MoveY);
                        break;
                    case "-lunaMoveZ":
                        float.TryParse(value, out parsed.MoveZ);
                        break;
                }
            }

            return parsed;
        }

        public void ClearPassword() => Password = "";

        public void EnsureDefaultPassword()
        {
            if (string.IsNullOrEmpty(Password) || Password.Length < 6)
                Password = DefaultPassword;
        }
    }
}
