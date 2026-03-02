using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public sealed class AndroidCortexLogHandler : CortexLogHandlerBase
    {
#if UNITY_ANDROID
        private AndroidLogProxy? _androidProxy;
#endif

        public AndroidCortexLogHandler()
        {
#if UNITY_ANDROID
            _androidProxy = new AndroidLogProxy(this);
#else
            Debug.LogWarning("[AndroidCortexLogHandler] UNITY_ANDROID is not defined.");
#endif
        }

#if UNITY_ANDROID
        public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;
#endif

        protected override void DisposePlatform()
        {
#if UNITY_ANDROID
            _androidProxy = null;
#endif
        }

#if UNITY_ANDROID
        private sealed class AndroidLogProxy : AndroidJavaProxy
        {
            private readonly AndroidCortexLogHandler _outer;

            public AndroidLogProxy(AndroidCortexLogHandler outer)
                : base("com.emotiv.unityplugin.JavaLogInterface")
            {
                _outer = outer;
            }

            public void onReceivedLog(string msg) => _outer.OnLogReceived(msg);
        }
#endif
    }
}
