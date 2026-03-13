using UnityEngine;
using UnityEngine.Scripting;

namespace EmotivUnityPlugin.Core.V5.Examples
{
    /// <summary>
    /// Convenience bootstrapper:
    /// - On app start (BeforeSceneLoad), ensures a <see cref="CortexV5CortexApiMessageDemo"/> exists.
    /// - Useful for device testing without editing scenes.
    /// </summary>
    [Preserve]
    public static class CortexV5CortexApiMessageDemoBootstrap
    {
        private const string AndroidLogTag = "CortexV5Demo";

        [Preserve]
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureDemoExists()
        {
            DemoLog("[Bootstrap] EnsureDemoExists");

            // If the scene already contains it, do nothing.
            var existing = Object.FindObjectOfType<CortexV5CortexApiMessageDemo>();
            if (existing != null)
            {
                DemoLog("[Bootstrap] CortexV5CortexApiMessageDemo already present in scene.");
                return;
            }

            var go = new GameObject("[Cortex] V5 CortexAPI Message Demo");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<CortexV5CortexApiMessageDemo>();

            DemoLog("[Bootstrap] Created demo GameObject + component.");
        }

        private static void DemoLog(string message)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // 1) Android native log
            try
            {
                using var log = new AndroidJavaClass("android.util.Log");
                log.CallStatic<int>("i", AndroidLogTag, message);
            }
            catch
            {
                // ignore
            }

            // 2) Unity log in a shape that custom MyLogger preserves fully
            try
            {
                Debug.unityLogger.LogFormat(LogType.Log, null, "{0}: {1}", "CortexLog", $"[{AndroidLogTag}] {message}");
            }
            catch
            {
                // ignore
            }
#else
            // Editor / iOS / other platforms
            Debug.Log($"[{AndroidLogTag}] {message}");
#endif
        }
    }
}
