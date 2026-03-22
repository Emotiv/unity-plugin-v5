#if UNITY_ANDROID
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public static class AndroidUnityActivity
    {
        public static AndroidJavaObject? TryGetCurrentActivity()
        {
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            }
            catch
            {
                return null;
            }
        }
    }
}
#endif
