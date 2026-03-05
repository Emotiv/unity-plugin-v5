#if UNITY_ANDROID
using System;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
        public sealed class AndroidCortexResponseHandler : IDisposable
        {
                private AndroidResponseProxy? _androidProxy;
                private bool _isDisposed;

                public event EventHandler<string>? OnCortexResponse;
                public event EventHandler<bool>? OnCortexStarted;

                public AndroidCortexResponseHandler()
                {
                        _androidProxy = new AndroidResponseProxy(this);
                }

                public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;

                private void HandleMessage(string message)
                {
                        if (_isDisposed) return;
                        if (string.IsNullOrEmpty(message)) return;

                        try { OnCortexResponse?.Invoke(this, message); }
                        catch (Exception ex) { CortexLog.Error($"[{GetType().Name}]", () => $"OnCortexResponse handler threw: {ex.Message}", ex); }
                }

                private void HandleStarted()
                {
                        if (_isDisposed) return;

                        try { OnCortexStarted?.Invoke(this, true); }
                        catch (Exception ex) { CortexLog.Error($"[{GetType().Name}]", () => $"OnCortexStarted handler threw: {ex.Message}", ex); }
                }

                public void Dispose()
                {
                        if (_isDisposed) return;
                        _isDisposed = true;

                        _androidProxy = null;
                        OnCortexResponse = null;
                        OnCortexStarted = null;
                }

                private sealed class AndroidResponseProxy : AndroidJavaProxy
                {
                        private readonly AndroidCortexResponseHandler _outer;

                        public AndroidResponseProxy(AndroidCortexResponseHandler outer)
                                : base("com.emotiv.unityplugin.CortexConnectionInterface")
                        {
                                _outer = outer;
                        }

                        public void onReceivedMessage(string msg) => _outer.HandleMessage(msg);

                        public void onCortexStarted() => _outer.HandleStarted();
                }
        }
}
#endif
