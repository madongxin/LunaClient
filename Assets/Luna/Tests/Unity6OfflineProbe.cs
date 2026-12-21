#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Luna.Bootstrap;
using Luna.Network;
using Luna.Player;
using Luna.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace Luna.Tests
{
    // 仅独立验收构建启用。离线检查，不发登录、选角、进图或战斗请求。
    public sealed class Unity6OfflineProbe : MonoBehaviour
    {
        string output;
        int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-luna-offline-probe");
            if (i < 0 || i + 1 >= args.Length) return;
            var go = new GameObject("Offline scene check");
            DontDestroyOnLoad(go);
            go.AddComponent<Unity6OfflineProbe>().output = args[i + 1];
        }

        void OnEnable()
        {
            Application.logMessageReceived += OnMessage;
            Application.runInBackground = true;
            StartCoroutine(Timeout());
        }

        void OnMessage(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) ++failures;
        }

        IEnumerator Timeout()
        {
            yield return new WaitForSecondsRealtime(120);
            Debug.LogError("[Probe] timeout");
            Application.Quit(2);
        }

        IEnumerator Capture(string stage)
        {
            for (int i = 0; i < 8; ++i) yield return null;
            var camera = Camera.main;
            if (!camera || !camera.isActiveAndEnabled)
            {
                Debug.LogError("[Probe] no camera " + stage);
                yield break;
            }
            if (LunaClient.Instance.Connection.State != ConnectionState.Disconnected)
            {
                Debug.LogError("[Probe] expected offline");
                yield break;
            }
            Texture2D frame;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-luna-window-capture") >= 0)
            {
                yield return new WaitForSecondsRealtime(1.4f);
                yield return new WaitForEndOfFrame();
                frame = ScreenCapture.CaptureScreenshotAsTexture();
                Debug.Log($"[Probe] screen {stage} {frame.width}x{frame.height}");
            }
            else
            {
                var rt = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
                // 窗口隐藏时 Unity 会跳过常规绘制，直接请求 URP 绘制当前相机栈。
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = rt });
                var original = RenderTexture.active;
                RenderTexture.active = rt;
                frame = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                frame.Apply();
                RenderTexture.active = original;
                RenderTexture.ReleaseTemporary(rt);
            }
            int bright = 0, pink = 0, flatBlue = 0;
            foreach (var c in frame.GetPixels32())
            {
                if (c.r + c.g + c.b > 100) ++bright;
                if (Mathf.Abs(c.r - 82) <= 2 && Mathf.Abs(c.g - 140) <= 2 && Mathf.Abs(c.b - 232) <= 2) ++flatBlue;
                if (c.r > 228 && c.b > 228 && c.g < 30) ++pink;
            }
            File.WriteAllBytes(Path.Combine(output, stage + ".png"), frame.EncodeToPNG());
            Destroy(frame);
            Debug.Log($"[Probe] {stage} camera={camera.name} bright={bright} pink={pink} flatBlue={flatBlue}");
            if (bright < 1000 || pink > 500 || ((stage == "camp" || stage == "return") && flatBlue > 5000)) Debug.LogError("[Probe] suspect rendering " + stage);
        }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(4);
            if (!CharacterSelectLoginFlow.IsOpen || LunaClient.Instance == null ||
                string.IsNullOrEmpty(LunaClient.Instance.ProtocolSchemaShort))
                Debug.LogError("[Probe] camp or protocol missing");
            yield return Capture("camp");
            if (CharacterSelectLoginFlow.Instance) Destroy(CharacterSelectLoginFlow.Instance.gameObject);
            yield return null;
            var player = FindAnyObjectByType<PlayableScenePlayer>();
            player.SpawnOrSwitchHero(0);
            yield return Capture("world");
            yield return SceneManager.LoadSceneAsync(MoonVault.SceneName);
            yield return Capture("vault");
            if (!FindAnyObjectByType<MoonVault>()) Debug.LogError("[Probe] vault missing");
            yield return SceneManager.LoadSceneAsync("TerrainDemoScene");
            yield return new WaitForSecondsRealtime(4);
            yield return Capture("return");
            if (!CharacterSelectLoginFlow.IsOpen) Debug.LogError("[Probe] camp did not return");
            Debug.Log("[Probe] complete failures=" + failures);
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
#endif
