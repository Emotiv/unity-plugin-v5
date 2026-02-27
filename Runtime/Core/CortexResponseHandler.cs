using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public enum CortexPlatform
    {
        EmbeddedDesktop,
        Android,
        IOS
    }

    public sealed class CortexResponseHandler
    {
        public delegate void onMessageCallback(string message);

        public bool EnableDebugLogs { get; set; }

        private readonly object _lock = new object();
        private readonly List<onMessageCallback> _callbacks = new List<onMessageCallback>();
        private bool _isDisposed;

        public CortexPlatform Platform { get; }

        public event EventHandler<string>? OnCortexResponse;

        public event EventHandler<bool>? OnCortexStarted;

    #if USE_EMBEDDED_LIB
        private EmbeddedResponseHandler? _embeddedHandler;
    #endif

    #if UNITY_ANDROID
        private AndroidResponseProxy? _androidProxy;
    #endif

        public CortexResponseHandler(CortexPlatform platform)
        {
            Platform = platform;

            if (EnableDebugLogs)
            {
                Debug.Log($"[CortexResponseHandler] ctor Platform={platform}");
            }

            switch (platform)
            {
            case CortexPlatform.EmbeddedDesktop:
    #if USE_EMBEDDED_LIB
                _embeddedHandler = new EmbeddedResponseHandler(this);
    #else
                Debug.LogWarning("[CortexResponseHandler] EmbeddedDesktop selected but USE_EMBEDDED_LIB is not defined.");
    #endif
                break;

            case CortexPlatform.Android:
    #if UNITY_ANDROID
                _androidProxy = new AndroidResponseProxy(this);
    #else
                Debug.LogWarning("[CortexResponseHandler] Android selected but UNITY_ANDROID is not defined.");
    #endif
                break;

            case CortexPlatform.IOS:
    #if UNITY_IOS
                    CortexIOSHandler.RegisterCallback(OnMessageReceived, () => OnCortexStarted?.Invoke(this, true));
    #else
                Debug.LogWarning("[CortexResponseHandler] IOS selected but UNITY_IOS is not defined.");
    #endif
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(platform), platform, null);
            }
        }

        public ResponseHandlerCpp? GetEmbeddedHandler()
        {
    #if USE_EMBEDDED_LIB
            if (EnableDebugLogs)
            {
                Debug.Log($"[CortexResponseHandler] GetEmbeddedHandler: {(_embeddedHandler != null ? "ok" : "null")}");
            }
            return _embeddedHandler;
    #else
            return null;
    #endif
        }

    #if UNITY_ANDROID
        public AndroidJavaProxy? GetAndroidProxy() => _androidProxy;
    #endif

        /// <summary>
        /// Register a listener to receive raw message strings.
        /// </summary>
        public void RegisterCallback(onMessageCallback callback)
        {
            if (callback == null) return;

            if (EnableDebugLogs)
            {
                Debug.Log("[CortexResponseHandler] RegisterCallback");
            }

            lock (_lock)
            {
                _callbacks.Add(callback);
            }
        }

        /// <summary>
        /// Unregister a previously registered listener.
        /// </summary>
        public void UnregisterCallback(onMessageCallback callback)
        {
            if (callback == null) return;

            if (EnableDebugLogs)
            {
                Debug.Log("[CortexResponseHandler] UnregisterCallback");
            }

            lock (_lock)
            {
                _callbacks.Remove(callback);
            }
        }

        /// <summary>
        /// Forward the raw message to all registered listeners.
        /// NOTE: This may be invoked from a native/Java callback thread (not Unity main thread).
        /// </summary>
        public void OnMessageReceived(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            if (EnableDebugLogs)
            {
                var preview = message.Length > 200 ? message.Substring(0, 200) + "..." : message;
                Debug.Log($"[CortexResponseHandler] OnMessageReceived: {preview}");
            }

            List<onMessageCallback> callbacksSnapshot;
            lock (_lock)
            {
                if (_callbacks.Count == 0 && OnCortexResponse == null) return;
                callbacksSnapshot = _callbacks.Count > 0 ? new List<onMessageCallback>(_callbacks) : null;
            }

            try
            {
                OnCortexResponse?.Invoke(this, message);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[CortexResponseHandler] OnCortexResponse handler threw: {ex.Message}");
            }

            if (callbacksSnapshot == null) return;

            foreach (var cb in callbacksSnapshot)
            {
                try
                {
                    cb(message);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[CortexResponseHandler] Callback threw: {ex.Message}");
                }
            }
        }

        public void Clear()
        {
            if (EnableDebugLogs)
            {
                Debug.Log("[CortexResponseHandler] Clear");
            }
            lock (_lock)
            {
                _callbacks.Clear();
                OnCortexResponse = null;
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            if (EnableDebugLogs)
            {
                Debug.Log("[CortexResponseHandler] Dispose");
            }

            Clear();

#if USE_EMBEDDED_LIB
            try
            {
                _embeddedHandler?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CortexResponseHandler] Embedded handler dispose failed: {ex.Message}");
            }
            _embeddedHandler = null;
#endif

#if UNITY_ANDROID
            _androidProxy = null;
#endif
        }

#if USE_EMBEDDED_LIB
        private sealed class EmbeddedResponseHandler : ResponseHandlerCpp
        {
            private readonly CortexResponseHandler _outer;

            public EmbeddedResponseHandler(CortexResponseHandler outer) : base()
            {
                _outer = outer;
            }

            public override void processResponse(string responseMessage)
            {
                if (_outer.EnableDebugLogs)
                {
                    var preview = responseMessage != null && responseMessage.Length > 200
                        ? responseMessage.Substring(0, 200) + "..."
                        : responseMessage;
                    Debug.Log($"[CortexResponseHandler] Embedded processResponse: {preview}");
                }
                _outer.OnMessageReceived(responseMessage);
            }
        }
#endif

#if UNITY_ANDROID
        private sealed class AndroidResponseProxy : AndroidJavaProxy
        {
            private readonly CortexResponseHandler _outer;

            public AndroidResponseProxy(CortexResponseHandler outer)
                : base("com.emotiv.unityplugin.CortexConnectionInterface")
            {
                _outer = outer;
            }

            // Called by Java plugin
            void onReceivedMessage(string msg)
            {
                if (_outer.EnableDebugLogs)
                {
                    var preview = msg != null && msg.Length > 200 ? msg.Substring(0, 200) + "..." : msg;
                    Debug.Log($"[CortexResponseHandler] Android onReceivedMessage: {preview}");
                }
                _outer.OnMessageReceived(msg);
            }

            // Part of the same interface; keep it to avoid NoSuchMethod errors.
            void onCortexStarted()
            {
                if (_outer.EnableDebugLogs)
                {
                    Debug.Log("[CortexResponseHandler] Android onCortexStarted");
                }
                _outer.OnCortexStarted?.Invoke(_outer, true);
            }
        }
#endif
    }
}
