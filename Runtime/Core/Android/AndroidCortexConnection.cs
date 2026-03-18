#if UNITY_ANDROID
using System;
using System.Collections.Generic;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Android connection that wraps the Java plugin (CortexLibActivity/CortexLibManager).
    /// 
    /// Important: the Java side behaves like a singleton; calling start(proxy) multiple times can overwrite callbacks.
    /// We therefore use a single shared Java proxy and fan-out callbacks to all active C# connections.
    /// </summary>
    public sealed class AndroidCortexConnection : CortexConnectionBase
    {
        private const string Tag = "[AndroidCortexConnection]";

        private static int NextInstanceId;
        private readonly int _instanceId = Interlocked.Increment(ref NextInstanceId);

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

        private static readonly object SharedLock = new object();
        private static AndroidJavaObject? SharedManager;
        private static SharedResponseProxy? SharedResponse;
        private static SharedLogProxy? SharedLog;
        private static int SharedRefCount;
        private static bool SharedStarted;
        private static readonly List<WeakReference<AndroidCortexConnection>> SharedConnections
            = new List<WeakReference<AndroidCortexConnection>>();

        private static void SharedDispatchResponse(string msg)
        {
            WeakReference<AndroidCortexConnection>[] snapshot;
            lock (SharedLock) { snapshot = SharedConnections.ToArray(); }

            foreach (var wr in snapshot)
            {
                if (wr.TryGetTarget(out var conn) && conn != null)
                    conn.HandleResponse(msg);
            }
        }

        private static void SharedDispatchStarted()
        {
            WeakReference<AndroidCortexConnection>[] snapshot;
            lock (SharedLock)
            {
                SharedStarted = true;
                snapshot = SharedConnections.ToArray();
            }

            foreach (var wr in snapshot)
            {
                if (wr.TryGetTarget(out var conn) && conn != null)
                    conn.HandleStarted();
            }
        }

        private static void SharedDispatchLog(string msg)
        {
            WeakReference<AndroidCortexConnection>[] snapshot;
            lock (SharedLock) { snapshot = SharedConnections.ToArray(); }

            foreach (var wr in snapshot)
            {
                if (wr.TryGetTarget(out var conn) && conn != null)
                    conn.HandleLog(msg);
            }
        }

        // Per-instance reference to the shared Java manager.
        private AndroidJavaObject? _cortexLibManager;

        // Tracks whether this instance has incremented SharedRefCount and registered in SharedConnections.
        private bool _registeredWithShared;

        // Callbacks may arrive after Close(); guard to avoid spurious logs/exceptions.
        private volatile bool _isDisposed;

        private void UnregisterFromShared(bool stopIfLast)
        {
            AndroidJavaObject? managerToStop = null;

            lock (SharedLock)
            {
                if (_registeredWithShared)
                {
                    for (var i = SharedConnections.Count - 1; i >= 0; i--)
                    {
                        if (!SharedConnections[i].TryGetTarget(out var target) || target == null || ReferenceEquals(target, this))
                            SharedConnections.RemoveAt(i);
                    }

                    if (SharedRefCount > 0)
                        SharedRefCount--;

                    _registeredWithShared = false;
                }

                if (stopIfLast && SharedRefCount == 0)
                {
                    managerToStop = SharedManager;
                    SharedManager = null;
                    SharedResponse = null;
                    SharedLog = null;
                    SharedStarted = false;
                }
            }

            if (managerToStop != null)
            {
                try { managerToStop.Call("stop"); }
                catch (Exception ex) { CortexLog.Warn(Tag, () => $"{Step(nameof(Close))} stop() threw: {ex}"); }
            }
        }

        private void HandleResponse(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                CortexLog.Info(Tag, () => $"{Step("OnCortexResponse")} response={PreviewOneLine(message)}");
                EmitMessage(ParseJsonObjectOrWrap(message, "cortex response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step("OnCortexResponse")} handler threw: {ex.Message}", ex);
            }
        }

        private static JObject ParseJsonObjectOrWrap(string text, string payloadName)
        {
            if (string.IsNullOrEmpty(text))
                return WrapRawText(string.Empty, "raw");

            JObject? TryParseObject(string candidate)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                    return null;

                try
                {
                    var token = JToken.Parse(candidate);
                    return token as JObject;
                }
                catch
                {
                    return null;
                }
            }

            var obj = TryParseObject(text);
            if (obj != null) return obj;

            var trimmed = text.Trim('\0', ' ', '\r', '\n', '\t');
            obj = TryParseObject(trimmed);
            if (obj != null) return obj;

            var firstBrace = trimmed.IndexOf('{');
            var lastBrace = trimmed.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                var slice = trimmed.Substring(firstBrace, lastBrace - firstBrace + 1);
                obj = TryParseObject(slice);
                if (obj != null) return obj;
            }

            CortexLog.Warn(Tag, () => $"{payloadName} is not a valid JSON object; wrapping raw. preview={PreviewOneLine(trimmed)}");
            return WrapRawText(trimmed, "raw");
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
                EmitLog(WrapRawText(message, "message"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{Step("OnCortexLog")} handler threw: {ex.Message}", ex);
            }
        }

        private sealed class SharedResponseProxy : AndroidJavaProxy
        {
            public SharedResponseProxy() : base("com.emotiv.unityplugin.CortexConnectionInterface") { }
            public void onReceivedMessage(string msg) => SharedDispatchResponse(msg);
            public void onCortexStarted() => SharedDispatchStarted();
        }

        private sealed class SharedLogProxy : AndroidJavaProxy
        {
            public SharedLogProxy() : base("com.emotiv.unityplugin.JavaLogInterface") { }
            public void onReceivedLog(string msg) => SharedDispatchLog(msg);
        }

        public override bool Init(object? context = null)
        {
            CortexLog.Info(Tag, () => $"{Step(nameof(Init))} instanceId={_instanceId} contextType={context?.GetType().FullName ?? "null"}");
            ResetStarted();
            _isDisposed = false;

            // If this instance was previously initialized, unregister its old shared registration.
            // IMPORTANT: do NOT stop the shared Java manager here; other connections may be using it.
            UnregisterFromShared(stopIfLast: false);
            _cortexLibManager = null;

            var activity = context as AndroidJavaObject;
            if (activity == null)
            {
                CortexLog.Error(Tag, () => $"{Step(nameof(Init))} Expected AndroidJavaObject activity in context.");
                // If this init attempt effectively removed the last active ref, ensure the shared manager is stopped.
                UnregisterFromShared(stopIfLast: true);
                SetStarted(false);
                return false;
            }

            // Register this instance for shared dispatch.
            lock (SharedLock)
            {
                SharedConnections.Add(new WeakReference<AndroidCortexConnection>(this));
                SharedRefCount++;
                _registeredWithShared = true;
            }

            // If already started previously, reflect immediately.
            lock (SharedLock)
            {
                if (SharedStarted)
                    SetStarted(true);
            }

            try
            {
                var application = activity.Call<AndroidJavaObject>("getApplication");

                lock (SharedLock)
                {
                    SharedResponse ??= new SharedResponseProxy();
                    SharedLog ??= new SharedLogProxy();

                    if (SharedManager != null)
                    {
                        _cortexLibManager = SharedManager;
                        return true;
                    }
                }

                AndroidJavaObject? manager;
                using (var cortexLibActivityClass = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibActivity"))
                {
                    manager = cortexLibActivityClass.CallStatic<AndroidJavaObject>("getInstance");
                }

                if (manager == null)
                {
                    CortexLog.Error(Tag, () => $"{Step(nameof(Init))} CortexLibManager is null.");
                    SetStarted(false);
                    return false;
                }

                CortexLog.Info(Tag, () => $"{Step(nameof(Init))} load + setJavaLogInterface + start(sharedProxy)");
                manager.Call("load", application, activity);
                manager.Call("setJavaLogInterface", SharedLog);
                manager.Call("start", SharedResponse);

                lock (SharedLock)
                {
                    SharedManager = manager;
                    _cortexLibManager = SharedManager;
                }

                return true;
            }
            catch
            {
                // Unregister on init failure
                Close();
                throw;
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
            CortexLog.Info(Tag, () => $"{Step(nameof(Close))} instanceId={_instanceId}");

            _isDisposed = true;

            UnregisterFromShared(stopIfLast: true);

            _cortexLibManager = null;
            ResetStarted();
        }
    }
}
#endif
