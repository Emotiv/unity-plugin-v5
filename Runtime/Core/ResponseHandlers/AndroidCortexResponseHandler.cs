#if UNITY_ANDROID
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
        public sealed class AndroidCortexResponseHandler : CortexResponseHandlerBase
        {
                private AndroidResponseProxy? _androidProxy;

                public AndroidCortexResponseHandler()
                {
                        _androidProxy = new AndroidResponseProxy(this);
                }

                public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;

                protected override void DisposePlatform()
                {
                        _androidProxy = null;
                }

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
        }
}
#endif
