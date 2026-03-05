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

        private AndroidCortexResponseHandler? _responseHandler;
        private AndroidCortexLogHandler? _logHandler;

        public override bool Init(object? context = null)
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Init))} contextType={context?.GetType().FullName ?? "null"}");
            Close();
            ResetStarted();

            var activity = context as AndroidJavaObject;
            if (activity == null)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Expected AndroidJavaObject activity in context.");
                SetStarted(false);
                return false;
            }

            AndroidCortexResponseHandler? responseHandler = null;
            AndroidCortexLogHandler? logHandler = null;
            AndroidJavaObject? cortexLibManager = null;
            var initialized = false;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Creating response/log handlers");
                responseHandler = new AndroidCortexResponseHandler();
                responseHandler.OnCortexResponse += (_, msg) =>
                {
                    CortexLog.Info(Tag, () => $"{Step("OnCortexResponse")} response={PreviewOneLine(msg)}");

                    object parsedMessage;
                    try
                    {
                        parsedMessage = ParseJsonObjectOrThrow(msg, "cortex response");
                    }
                    catch (Exception ex)
                    {
                        CortexLog.Warn(Tag, () => $"{Step("OnCortexResponse")} Failed to parse cortex response as JSON object; emitting raw payload instead. Error={ex.Message}");
                        EmitMessage(WrapRawText(msg, "raw"));
                        return;
                    }

                    try
                    {
                        EmitMessage(parsedMessage);
                    }
                    catch (Exception ex)
                    {
                        CortexLog.Error(Tag, () => $"{Step("OnCortexResponse")} Error while emitting parsed cortex response. Error={ex.Message}");
                    }
                };
                responseHandler.OnCortexStarted += (_, __) =>
                {
                    CortexLog.Info(Tag, () => $"{Step("OnCortexStarted")}");
                    SetStarted(true);
                };

                logHandler = new AndroidCortexLogHandler();
                logHandler.OnCortexLog += (_, msg) =>
                {
                    CortexLog.Info(Tag, () => $"{Step("OnCortexLog")} log={PreviewOneLine(msg)}");
                    // Android log callback is a plain string (not JSON)
                    EmitLog(WrapRawText(msg));
                };

                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Getting Android proxies");
                var responseProxy = responseHandler.GetAndroidProxy();
                if (responseProxy == null)
                {
                    CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Android response proxy is null.");
                    SetStarted(false);
                    return false;
                }

                var logProxy = logHandler.GetAndroidProxy();
                if (logProxy == null)
                {
                    CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Android log proxy is null.");
                    SetStarted(false);
                    return false;
                }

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

                _responseHandler = responseHandler;
                responseHandler = null;

                _logHandler = logHandler;
                logHandler = null;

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

                    responseHandler?.Dispose();
                    logHandler?.Dispose();

                    _cortexLibManager = null;
                    _responseHandler = null;
                    _logHandler = null;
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

            var requestText = StringFromObject(request);
            CortexLog.Info(Tag, () => $"{Step(nameof(Send))} request={PreviewOneLine(requestText)}");
            _cortexLibManager.Call("sendRequest", requestText);
        }

        public override void Close()
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Close))}");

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

            _responseHandler?.Dispose();
            _responseHandler = null;

            _logHandler?.Dispose();
            _logHandler = null;
        }
    }
}
#endif
