using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    public static class AndroidUnityActivity
    {
        private static string Step(string function) => $"Step {nameof(AndroidUnityActivity)}.{function} ";

        /// <summary>
        /// Returns UnityPlayer.currentActivity when running on Android.
        /// Returns null on non-Android platforms or if not available.
        /// </summary>
        public static AndroidJavaObject? TryGetCurrentActivity()
        {
#if UNITY_ANDROID
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                    CortexLog.Info("[AndroidUnityActivity]", () => $"{Step(nameof(TryGetCurrentActivity))}currentActivity={(activity != null ? "ok" : "null")}");
                    return activity;
                }
            }
            catch
            {
                CortexLog.Warn("[AndroidUnityActivity]", () => $"{Step(nameof(TryGetCurrentActivity))}Failed to get UnityPlayer.currentActivity");
                return null;
            }
#else
            return null;
#endif
        }
    }
}
