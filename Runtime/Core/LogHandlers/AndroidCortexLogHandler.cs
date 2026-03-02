#if UNITY_ANDROID
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
        public sealed class AndroidCortexLogHandler : CortexLogHandlerBase
        {
                private AndroidLogProxy? _androidProxy;

                public AndroidCortexLogHandler()
                {
                        _androidProxy = new AndroidLogProxy(this);
                }

                public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;

                protected override void DisposePlatform()
                {
                        _androidProxy = null;
                }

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
        }
}
#endif
