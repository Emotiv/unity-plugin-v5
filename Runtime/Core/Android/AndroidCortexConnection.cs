#if UNITY_ANDROID
using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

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

        private AndroidJavaProxy? _responseProxy;
        private AndroidJavaProxy? _logProxy;

        // Callbacks may arrive after Close(); guard to avoid spurious logs/exceptions.
        private volatile bool _isDisposed;

        private void HandleResponse(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step("OnCortexResponse")} response={PreviewOneLine(message)}");
                EmitMessage(ParseJsonObjectOrThrow(message, "cortex response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step("OnCortexResponse")} handler threw: {ex.Message}", ex);
            }
        }

        private void HandleStarted()
        {
            if (_isDisposed) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step("OnCortexStarted")}");
                SetStarted(true);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step("OnCortexStarted")} handler threw: {ex.Message}", ex);
            }
        }

        private void HandleLog(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step("OnCortexLog")} log={PreviewOneLine(message)}");
                // Android log callback is a plain string (not JSON)
                EmitLog(WrapRawText(message, "message"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step("OnCortexLog")} handler threw: {ex.Message}", ex);
            }
        }

        private sealed class ResponseProxy : AndroidJavaProxy
        {
            private readonly AndroidCortexConnection _outer;

            public ResponseProxy(AndroidCortexConnection outer)
                : base("com.emotiv.unityplugin.CortexConnectionInterface")
            {
                _outer = outer;
            }

            public void onReceivedMessage(string msg) => _outer.HandleResponse(msg);

            public void onCortexStarted() => _outer.HandleStarted();
        }

        private sealed class LogProxy : AndroidJavaProxy
        {
            private readonly AndroidCortexConnection _outer;

            public LogProxy(AndroidCortexConnection outer)
                : base("com.emotiv.unityplugin.JavaLogInterface")
            {
                _outer = outer;
            }

            public void onReceivedLog(string msg) => _outer.HandleLog(msg);
        }

        public override bool Init(object? context = null)
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Init))} contextType={context?.GetType().FullName ?? "null"}");
            Close();
            ResetStarted();
            _isDisposed = false;

            var activity = context as AndroidJavaObject;
            if (activity == null)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Expected AndroidJavaObject activity in context.");
                SetStarted(false);
                return false;
            }

            AndroidJavaObject? cortexLibManager = null;
            var initialized = false;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Creating Android proxies");
                var responseProxy = new ResponseProxy(this);
                var logProxy = new LogProxy(this);

                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Creating CortexLibManager...");
                var application = activity.Call<AndroidJavaObject>("getApplication");

                using (var cortexLibActivityClass = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibActivity"))
                {
                    cortexLibManager = cortexLibActivityClass.CallStatic<AndroidJavaObject>("getInstance");
                }
                if (cortexLibManager == null)
                {
                    CortexLog.Error(Tag, () => $"{Step(nameof(Init))} CortexLibManager is null.");
                    SetStarted(false);
                    return false;
                }

                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} load + setJavaLogInterface + start(responseProxy)");
                cortexLibManager.Call("load", application, activity);
                cortexLibManager.Call("setJavaLogInterface", logProxy);
                cortexLibManager.Call("start", responseProxy);

                _responseProxy = responseProxy;
                _logProxy = logProxy;

                _cortexLibManager = cortexLibManager;
                cortexLibManager = null;

                initialized = true;
                return true;
            }
            finally
            {
                if (!initialized)
                {
                    try { cortexLibManager?.Call("stop"); } catch { /* ignore */ }

                    _cortexLibManager = null;
                    _responseProxy = null;
                    _logProxy = null;
                    ResetStarted();
                }
            }
        }

        public override void Send(JObject request)
        {
            if (request == null) return;
            if (_cortexLibManager == null)
            {
                CortexLog.Warn(Tag, () => $"{Step(nameof(Send))} Ignored (manager not initialized).");
                return;
            }

            if (!IsStarted)
            {
                CortexLog.Warn(Tag, () => $"{Step(nameof(Send))} Sending before started callback.");
            }

            var requestText = stringFromObject(request);
            CortexLog.Info(Tag, () => $"{Step(nameof(Send))} request={PreviewOneLine(requestText)}");
            _cortexLibManager.Call("sendRequest", requestText);
        }

        public override void Close()
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Close))}");

            _isDisposed = true;

            try
            {
                _cortexLibManager?.Call("stop");
            }
            catch (Exception ex)
            {
                CortexLog.Warn(Tag, () => $"{Step(nameof(Close))} stop() threw: {ex}");
            }

            _cortexLibManager = null;
            ResetStarted();

            _responseProxy = null;
            _logProxy = null;
        }
    }
}
#endif
