#if UNITY_ANDROID
using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Android connection that wraps the Java plugin (CortexLibActivity/CortexLibManager).
    /// </summary>
    public sealed class AndroidCortexConnection : CortexConnectionBase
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

        private AndroidJavaObject? _cortexLibManager;
        // Android start is asynchronous: Java will invoke onCortexStarted() sometime after start().
        // We use IsStarted (from CortexConnectionBase) to warn when Send() happens too early.

        private AndroidCortexResponseHandler? _responseHandler;
        private AndroidCortexLogHandler? _logHandler;

        public override bool Init(object? context = null)
        {
            Debug.Log($"{Step(nameof(Init))}{Tag} contextType={context?.GetType().FullName ?? "null"}");
            Close();
            ResetStarted();

            if (context is not AndroidJavaObject activity)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Expected AndroidJavaObject activity in context.");
                SetStarted(false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} Creating response/log handlers");
            _responseHandler = new AndroidCortexResponseHandler();
            _responseHandler.OnCortexResponse += (_, msg) =>
            {
                var preview = PreviewOneLine(msg);
                Debug.Log($"{Step("OnCortexResponse")}{Tag} response={preview}");
                var token = ParseJsonOrString(msg);
                EmitMessage(token);
            };
            _responseHandler.OnCortexStarted += (_, __) =>
            {
                Debug.Log($"{Step("OnCortexStarted")}{Tag}");
                SetStarted(true);
            };

            _logHandler = new AndroidCortexLogHandler();
            _logHandler.OnCortexLog += (_, msg) =>
            {
                var preview = PreviewOneLine(msg);
                Debug.Log($"{Step("OnCortexLog")}{Tag} log={preview}");
                var token = ParseJsonOrString(msg);
                EmitLog(token);
            };

            Debug.Log($"{Step(nameof(Init))}{Tag} Getting Android proxies");
            var responseProxy = _responseHandler.GetAndroidProxy();
            if (responseProxy == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Android response proxy is null.");
                SetStarted(false);
                return false;
            }

            var logProxy = _logHandler.GetAndroidProxy();
            if (logProxy == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} Android log proxy is null.");
                SetStarted(false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} Creating CortexLibManager...");
            var application = activity.Call<AndroidJavaObject>("getApplication");

            using var cortexLibActivityClass = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibActivity");
            _cortexLibManager = cortexLibActivityClass.CallStatic<AndroidJavaObject>("getInstance");
            if (_cortexLibManager == null)
            {
                Debug.LogError($"{Step(nameof(Init))}{Tag} CortexLibManager is null.");
                SetStarted(false);
                return false;
            }

            Debug.Log($"{Step(nameof(Init))}{Tag} load + setJavaLogInterface + start(responseProxy)");
            _cortexLibManager.Call("load", application, activity);
            _cortexLibManager.Call("setJavaLogInterface", logProxy);
            _cortexLibManager.Call("start", responseProxy);

            return true;
        }

        public override void Send(JToken request)
        {
            if (request == null) return;
            if (_cortexLibManager == null)
            {
                Debug.LogWarning($"{Step(nameof(Send))}{Tag} Ignored (manager not initialized).");
                return;
            }

            if (!IsStarted)
            {
                Debug.LogWarning($"{Step(nameof(Send))}{Tag} Sending before started callback.");
            }

            var requestText = ToCompactJson(request);
            var preview = PreviewOneLine(requestText);
            Debug.Log($"{Step(nameof(Send))}{Tag} request={preview}");
            _cortexLibManager.Call("sendRequest", requestText);
        }

        public override void Close()
        {
            Debug.Log($"{Step(nameof(Close))}{Tag}");

            try
            {
                _cortexLibManager?.Call("stop");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{Step(nameof(Close))}{Tag} stop() threw: {ex}");
            }

            _cortexLibManager = null;
            ResetStarted();

            _responseHandler?.Dispose();
            _responseHandler = null;

            _logHandler?.Dispose();
            _logHandler = null;
        }
    }
}
#endif
