#if UNITY_ANDROID
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Android connection that wraps the Java plugin (CortexLibActivity/CortexLibManager).
    ///
    /// NOTE: This implementation assumes the app creates only ONE AndroidCortexConnection instance.
    /// The Java side stores the callback proxy in a single field; calling start(proxy) multiple times
    /// can overwrite callbacks ("last start wins").
    /// </summary>
    public sealed class AndroidCortexConnection : CortexConnectionBase
    {
        private const string Tag = "[AndroidCortexConnection]";

        private static string Step(string function) => $"Step {nameof(AndroidCortexConnection)}.{function} ";

        private AndroidJavaObject? _cortexLibActivity;
        private volatile bool _isDisposed;

        // Keep proxy objects stable across init/re-init cycles.
        // Java side stores the callback interface in a field; if it doesn't refresh that field
        // when already started, we must ensure the proxy instance itself stays the same.
        private static readonly StableResponseProxy SharedResponseProxy = new StableResponseProxy();
        private static readonly StableLogProxy SharedLogProxy = new StableLogProxy();

        private static string PreviewOneLine(string? text, int maxLen = 200)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var preview = text.Length > maxLen ? text.Substring(0, maxLen) + "..." : text;
            return preview.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        private static JObject ParseJsonObjectOrWrap(string text, string payloadName)
        {
            if (string.IsNullOrEmpty(text))
                return WrapRawText(string.Empty, "raw");

            try
            {
                return ParseJsonObjectOrThrow(text, payloadName);
            }
            catch
            {
                var trimmed = text.Trim('\0', ' ', '\r', '\n', '\t');
                try
                {
                    return ParseJsonObjectOrThrow(trimmed, payloadName);
                }
                catch
                {
                    CortexLog.Warn(Tag, () => $"{payloadName} is not a valid JSON object; wrapping raw. preview={PreviewOneLine(trimmed)}");
                    return WrapRawText(trimmed, "raw");
                }
            }
        }

        private void HandleResponse(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(HandleResponse))} response={PreviewOneLine(message)}");
                EmitMessage(ParseJsonObjectOrWrap(message, "response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(HandleResponse))} handler threw: {ex.Message}", ex);
            }
        }

        private void HandleStarted()
        {
            if (_isDisposed) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(HandleStarted))} onCortexStarted()");
                SetStarted(true);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(HandleStarted))} handler threw: {ex.Message}", ex);
            }
        }

        private void HandleLog(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(HandleLog))} log={PreviewOneLine(message)}");
                EmitLog(WrapRawText(message, "message"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(HandleLog))} handler threw: {ex.Message}", ex);
            }
        }

        private sealed class StableResponseProxy : AndroidJavaProxy
        {
            private readonly object _lock = new object();
            private WeakReference<AndroidCortexConnection>? _target;

            public StableResponseProxy()
                : base("com.emotiv.unityplugin.CortexConnectionInterface")
            {
            }

            public void SetTarget(AndroidCortexConnection? target)
            {
                lock (_lock)
                {
                    _target = target != null ? new WeakReference<AndroidCortexConnection>(target) : null;
                }
            }

            private AndroidCortexConnection? GetTarget()
            {
                lock (_lock)
                {
                    if (_target != null && _target.TryGetTarget(out var t))
                        return t;
                    return null;
                }
            }

            public void onReceivedMessage(string msg) => GetTarget()?.HandleResponse(msg);
            public void onCortexStarted() => GetTarget()?.HandleStarted();
        }

        private sealed class StableLogProxy : AndroidJavaProxy
        {
            private readonly object _lock = new object();
            private WeakReference<AndroidCortexConnection>? _target;

            public StableLogProxy()
                : base("com.emotiv.unityplugin.JavaLogInterface")
            {
            }

            public void SetTarget(AndroidCortexConnection? target)
            {
                lock (_lock)
                {
                    _target = target != null ? new WeakReference<AndroidCortexConnection>(target) : null;
                }
            }

            private AndroidCortexConnection? GetTarget()
            {
                lock (_lock)
                {
                    if (_target != null && _target.TryGetTarget(out var t))
                        return t;
                    return null;
                }
            }

            public void onReceivedLog(string msg) => GetTarget()?.HandleLog(msg);
        }

        public override bool Init(object? context = null)
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Init))} contextType={context?.GetType().FullName ?? "null"}");

            // Do NOT call Close() here (per request). Just reset state for a fresh init attempt.
            ResetStarted();
            _isDisposed = false;

            var activity = context as AndroidJavaObject;
            if (activity == null)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Expected AndroidJavaObject Activity in context.");
                SetStarted(false);
                return false;
            }

            // If this instance was previously initialized, stop the old Java side before re-init.
            // (Not calling Close() keeps semantics explicit, but we still must avoid leaking a running service.)
            if (_cortexLibActivity != null)
            {
                try { _cortexLibActivity.Call("stop"); }
                catch (Exception ex) { CortexLog.Warn(Tag, () => $"{Step(nameof(Init))} stop() threw: {ex.Message}"); }
                _cortexLibActivity = null;
            }

            SharedResponseProxy.SetTarget(this);
            SharedLogProxy.SetTarget(this);

            AndroidJavaObject? cortexLibActivity = null;
            var initialized = false;

            try
            {
                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Using stable Android proxies");

                using (var cortexLibActivityClass = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibActivity"))
                {
                    CortexLog.Info(Tag, () => $"{Step(nameof(Init))} Creating CortexLibActivity instance...");
                    cortexLibActivity = cortexLibActivityClass.CallStatic<AndroidJavaObject>("getInstance");
                }

                if (cortexLibActivity == null)
                {
                    CortexLog.Error(Tag, () => $"{Step(nameof(Init))} CortexLibActivity.getInstance() returned null");
                    SetStarted(false);
                    return false;
                }

                var application = activity.Call<AndroidJavaObject>("getApplication");

                // Capture stable references for the UI-thread runnable.
                // IMPORTANT: do not close over a variable that we later set to null.
                var cortexLibActivityForUi = cortexLibActivity;
                var activityForUi = activity;

                // Must call into Android UI thread.
                activityForUi.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        CortexLog.Info(Tag, () => $"{Step(nameof(Init))} UI-thread load + setJavaLogInterface + start(responseProxy)");
                        cortexLibActivityForUi.Call("load", application, activityForUi);
                        try { cortexLibActivityForUi.Call("setJavaLogInterface", SharedLogProxy); } catch { /* optional */ }
                        cortexLibActivityForUi.Call("start", SharedResponseProxy);
                    }
                    catch (Exception ex)
                    {
                        CortexLog.Error(Tag, () => $"UI-thread init failed: {ex.Message}", ex);
                        SetStarted(false);
                    }
                }));
                _cortexLibActivity = cortexLibActivity;

                // ownership transferred
                cortexLibActivity = null;

                initialized = true;

                return true;
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"Init exception: {ex.Message}", ex);
                SetStarted(false);
                return false;
            }
            finally
            {
                if (!initialized)
                {
                    try { cortexLibActivity?.Call("stop"); } catch { /* ignore */ }
                }
            }
        }

        public override void Send(JObject request)
        {
            if (request == null) return;

            if (_cortexLibActivity == null)
            {
                CortexLog.Warn(Tag, () => "Send ignored: java activity is null (Init not called or failed)");
                return;
            }

            if (!IsStarted)
            {
                CortexLog.Warn(Tag, () => $"{Step(nameof(Send))} Sending before started callback.");
                CortexLog.Warn(Tag, () => $"{Step(nameof(Send))} request={PreviewOneLine(request.ToString(Formatting.None))}");
                return;
            }

            try
            {
                var text = request.ToString(Formatting.None);
                CortexLog.Info(Tag, () => $"{Step(nameof(Send))} request={PreviewOneLine(text)}");
                _cortexLibActivity.Call("sendRequest", text);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"Send failed: {ex.Message}", ex);
            }
        }

        public override void Close()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            CortexLog.Info(Tag, () => $"{Step(nameof(Close))}");

            try
            {
                _cortexLibActivity?.Call("stop");
            }
            catch (Exception ex)
            {
                CortexLog.Warn(Tag, () => $"{Step(nameof(Close))} stop() threw: {ex.Message}");
            }

            _cortexLibActivity = null;

            // Stop forwarding callbacks to this instance.
            SharedResponseProxy.SetTarget(null);
            SharedLogProxy.SetTarget(null);
        }
    }
}
#endif
