using System;
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Android connection that wraps the Java plugin (CortexLibActivity/CortexLibManager).
    /// </summary>
    public sealed class AndroidCortexConnection : ICortexConnection
    {
        private const string Tag = "[AndroidCortexConnection]";

        private static string Step(string function) => $"Step {nameof(AndroidCortexConnection)}.{function} ";

        private static string PreviewOneLine(string? text, int maxLen = 200)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var preview = text.Length > maxLen ? text.Substring(0, maxLen) + "..." : text;
            return preview
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        public CortexPlatform Platform => CortexPlatform.Android;

        public event EventHandler<string>? MessageReceived;
        public event EventHandler<string>? LogReceived;
        public event EventHandler<bool>? Started;

#if UNITY_ANDROID
        private AndroidJavaObject? _cortexLibManager;
#endif

    private bool _started;

        private AndroidCortexResponseHandler? _responseHandler;
        private AndroidCortexLogHandler? _logHandler;

        public bool Init(object? context = null)
        {
#if !UNITY_ANDROID
            Debug.LogWarning($"{Step(nameof(Init))}{Tag} UNITY_ANDROID is not defined. No-op.");
            Started?.Invoke(this, false);
            return false;
#else
            Debug.Log($"{Step(nameof(Init))}{Tag} contextType={context?.GetType().FullName ?? "null"}");
            Close();
            _started = false;

            if (context is not AndroidJavaObject activity)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Expected AndroidJavaObject activity in context.");
                Started?.Invoke(this, false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} Creating response/log handlers");
            _responseHandler = new AndroidCortexResponseHandler();
            _responseHandler.OnCortexResponse += (_, msg) =>
            {
                var preview = PreviewOneLine(msg);
                Debug.Log($"{Step("OnCortexResponse")}{Tag} response={preview}");
                MessageReceived?.Invoke(this, msg);
            };
            _responseHandler.OnCortexStarted += (_, __) =>
            {
                Debug.Log($"{Step("OnCortexStarted")}{Tag}");
                _started = true;
                Started?.Invoke(this, true);
            };

            _logHandler = new AndroidCortexLogHandler();
            _logHandler.OnCortexLog += (_, msg) =>
            {
                var preview = PreviewOneLine(msg);
                Debug.Log($"{Step("OnCortexLog")}{Tag} log={preview}");
                LogReceived?.Invoke(this, msg);
            };

            Debug.Log($"{Step(nameof(Init))}{Tag} Getting Android proxies");
            var responseProxy = _responseHandler.GetAndroidProxy();
            if (responseProxy == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Android response proxy is null.");
                Started?.Invoke(this, false);
                return false;
            }

            var logProxy = _logHandler.GetAndroidProxy();
            if (logProxy == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Android log proxy is null.");
                Started?.Invoke(this, false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} Creating CortexLibManager...");
            var application = activity.Call<AndroidJavaObject>("getApplication");

            using var cortexLibActivityClass = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibActivity");
            _cortexLibManager = cortexLibActivityClass.CallStatic<AndroidJavaObject>("getInstance");
            if (_cortexLibManager == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} CortexLibManager is null.");
                Started?.Invoke(this, false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} load + setJavaLogInterface + start(responseProxy)");
            _cortexLibManager.Call("load", application, activity);
            _cortexLibManager.Call("setJavaLogInterface", logProxy);
            _cortexLibManager.Call("start", responseProxy);

            return true;
#endif
        }

        public void Send(string request)
        {
#if !UNITY_ANDROID
            Debug.LogWarning($"{Step(nameof(Send))}{Tag} UNITY_ANDROID is not defined.");
#else
            if (string.IsNullOrEmpty(request)) return;
            if (_cortexLibManager == null)
            {
                Debug.LogWarning($"{Step(nameof(Send))}{Tag} Ignored (manager not initialized).");
                return;
            }

            if (!_started)
            {
                Debug.LogWarning($"{Step(nameof(Send))}{Tag} Sending before started callback.");
            }

                var preview = PreviewOneLine(request);
                Debug.Log($"{Step(nameof(Send))}{Tag} request={preview}");
            _cortexLibManager.Call("sendRequest", request);
#endif
        }

        public void Close()
        {
    #if UNITY_ANDROID
            Debug.Log($"{Step(nameof(Close))}{Tag}");
    #else
            Debug.Log($"{Step(nameof(Close))}{Tag} (non-Android)");
    #endif
#if UNITY_ANDROID
            try
            {
                _cortexLibManager?.Call("stop");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{Step(nameof(Close))}{Tag} stop() threw: {ex}");
            }
            _cortexLibManager = null;
#endif

            _started = false;

            _responseHandler?.Dispose();
            _responseHandler = null;

            _logHandler?.Dispose();
            _logHandler = null;
        }

        public void Dispose() => Close();
    }
}
