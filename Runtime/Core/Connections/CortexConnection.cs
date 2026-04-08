using System;
using System.Runtime.InteropServices;
using AOT;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Unified Cortex connection using CortexlibC + CortexClientC (via P/Invoke).
    /// Works on both iOS and Android platforms.
    /// </summary>
    public sealed class CortexConnection : ICortexClient
    {
        private const string Tag = "[CortexConnection]";

        public event EventHandler<JObject>? MessageReceived;
        public event EventHandler<JObject>? LogReceived;
        public event EventHandler<bool>? Started;

        protected bool IsStarted { get; private set; }

        protected void SetStarted(bool started)
        {
            IsStarted = started;
            Started?.Invoke(this, started);
        }

        protected void ResetStarted() => IsStarted = false;

        protected void EmitMessage(JObject message) => MessageReceived?.Invoke(this, message);

        protected void EmitLog(JObject log) => LogReceived?.Invoke(this, log);

        /// <summary>
        /// Parses a JSON object payload. Throws when the payload is not valid JSON or not a JSON object.
        /// </summary>
        protected static JObject ParseJsonObjectOrThrow(string text, string payloadName = "payload")
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new FormatException($"{payloadName} is empty.");
            }

            JToken token;
            try
            {
                token = JToken.Parse(text);
            }
            catch (Exception ex)
            {
                throw new FormatException($"{payloadName} is not valid JSON.", ex);
            }

            if (token is JObject obj) return obj;
            throw new FormatException($"{payloadName} must be a JSON object.");
        }

        protected static string StringFromObject(JObject obj) => obj.ToString(Formatting.None);

        // P/Invoke delegates for native callbacks
        private delegate void StartedCallback();
        private delegate void ResponseCallback(string message);

        // P/Invoke function declarations (calling into __Internal = native code)
        [DllImport("__Internal")]
        private static extern bool InitCortexLib();

        [DllImport("__Internal")]
        private static extern void StopCortexLib();

        [DllImport("__Internal")]
        private static extern void SendRequest(string requestJson);

        [DllImport("__Internal")]
        private static extern void RegisterUnityStartedCallback(StartedCallback callback);

        [DllImport("__Internal")]
        private static extern void RegisterUnityResponseCallback(ResponseCallback callback);

        // State tracking
        private volatile bool _isDisposed;
        private StartedCallback? _startedCallback;
        private ResponseCallback? _responseCallback;

        // Static instance for callbacks (IL2CPP requires static methods for P/Invoke callbacks)
        private static CortexConnection? s_instance;

        // =====================================================================
        // Static Callback handlers (called from native layer via P/Invoke)
        // IL2CPP does NOT support marshaling instance methods to native code
        // =====================================================================

        [MonoPInvokeCallback(typeof(StartedCallback))]
        private static void OnStartedStatic()
        {
            if (s_instance == null || s_instance._isDisposed) return;

            try
            {
                CortexLog.Info(Tag, () => "OnStartedStatic");
                s_instance.SetStarted(true);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnStartedStatic handler threw: {ex.Message}", ex);
            }
        }

        [MonoPInvokeCallback(typeof(ResponseCallback))]
        private static void OnResponseStatic(string message)
        {
            if (s_instance == null || s_instance._isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                s_instance.EmitMessage(ParseJsonObjectOrThrow(message, "cortex response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnResponseStatic handler threw: {ex.Message}", ex);
            }
        }

        // =====================================================================
        // ICortexClient implementation
        // =====================================================================

        public bool Init(object? context = null)
        {
            CortexLog.Info(Tag, () => $"{nameof(Init)} contextType={context?.GetType().FullName ?? "null"}");
            ResetStarted();
            _isDisposed = false;
            s_instance = this;

            try
            {
                // Register static callback methods (IL2CPP requirement)
                _startedCallback = new StartedCallback(OnStartedStatic);
                _responseCallback = new ResponseCallback(OnResponseStatic);

                RegisterUnityStartedCallback(_startedCallback);
                RegisterUnityResponseCallback(_responseCallback);

                bool result = InitCortexLib();

                if (!result)
                {
                    CortexLog.Error(Tag, () => $"{nameof(Init)} InitCortexLib returned false");
                    SetStarted(false);
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{nameof(Init)} threw: {ex.Message}", ex);
                SetStarted(false);
                return false;
            }
        }

        public void Send(JObject request)
        {
            if (request == null) return;

            if (!IsStarted)
            {
                CortexLog.Warn(Tag, () => $"{nameof(Send)} Sending before started callback.");
            }

            try
            {
                var requestText = StringFromObject(request);
                SendRequest(requestText);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{nameof(Send)} threw: {ex.Message}", ex);
            }
        }

        public void Close()
        {
            CortexLog.Info(Tag, () => $"{nameof(Close)}");

            _isDisposed = true;
            s_instance = null;

            try
            {
                StopCortexLib();
            }
            catch (Exception ex)
            {
                CortexLog.Warn(Tag, () => $"{nameof(Close)} StopCortexLib threw: {ex.Message}");
            }

            ResetStarted();

            _startedCallback = null;
            _responseCallback = null;
        }

        public void Dispose() => Close();
    }
}
