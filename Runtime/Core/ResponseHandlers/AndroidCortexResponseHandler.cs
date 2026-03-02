using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public sealed class AndroidCortexResponseHandler : CortexResponseHandlerBase
    {
#if UNITY_ANDROID
        private AndroidResponseProxy? _androidProxy;
#endif

        public AndroidCortexResponseHandler()
        {
#if UNITY_ANDROID
            _androidProxy = new AndroidResponseProxy(this);
#else
            Debug.LogWarning("[AndroidCortexResponseHandler] UNITY_ANDROID is not defined.");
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
        private sealed class AndroidResponseProxy : AndroidJavaProxy
        {
            private readonly AndroidCortexResponseHandler _outer;

            public AndroidResponseProxy(AndroidCortexResponseHandler outer)
                : base("com.emotiv.unityplugin.CortexConnectionInterface")
            {
                _outer = outer;
            }

            void onReceivedMessage(string msg) => _outer.OnMessageReceived(msg);

            void onCortexStarted() => _outer.RaiseStarted(true);
        }
#endif
    }
}
