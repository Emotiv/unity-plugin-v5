#if UNITY_ANDROID
using System;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
        public sealed class AndroidCortexLogHandler : IDisposable
        {
                private AndroidLogProxy? _androidProxy;
                private bool _isDisposed;

                public event EventHandler<string>? OnCortexLog;

                public AndroidCortexLogHandler()
                {
                        _androidProxy = new AndroidLogProxy(this);
                }

                public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;

                private void HandleLog(string message)
                {
                        if (_isDisposed) return;
                        if (string.IsNullOrEmpty(message)) return;

                        try { OnCortexLog?.Invoke(this, message); }
                        catch (Exception ex) { CortexLog.Error($"[{GetType().Name}]", () => $"OnCortexLog handler threw: {ex.Message}", ex); }
                }

                public void Dispose()
                {
                        if (_isDisposed) return;
                        _isDisposed = true;

                        _androidProxy = null;
                        OnCortexLog = null;
                }

                private sealed class AndroidLogProxy : AndroidJavaProxy
                {
                        private readonly AndroidCortexLogHandler _outer;

                        public AndroidLogProxy(AndroidCortexLogHandler outer)
                                : base("com.emotiv.unityplugin.JavaLogInterface")
                        {
                                _outer = outer;
                        }

                        public void onReceivedLog(string msg) => _outer.HandleLog(msg);
                }
        }
}
#endif
