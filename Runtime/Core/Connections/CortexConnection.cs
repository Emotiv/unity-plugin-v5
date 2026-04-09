using System;
using System.Runtime.InteropServices;
using AOT;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Unified Cortex connection using CortexLibC + CortexClientC (via P/Invoke).
    /// Works on both iOS and Android platforms.
    ///
    /// iOS     – statically linked via EmotivCortexLib.xcframework (__Internal).
    /// Android – dynamically linked via EmotivCortexLib.aar (libEmotivCortexLib.so).
    ///
    /// Both platforms export identical C function names:
    ///   CortexLibC  : start / stop
    ///   CortexClientC: create / sendRequest / destroy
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
                throw new FormatException($"{payloadName} is empty.");

            JToken token;
            try { token = JToken.Parse(text); }
            catch (Exception ex) { throw new FormatException($"{payloadName} is not valid JSON.", ex); }

            if (token is JObject obj) return obj;
            throw new FormatException($"{payloadName} must be a JSON object.");
        }

        protected static string StringFromObject(JObject obj) => obj.ToString(Formatting.None);

        // =====================================================================
        // P/Invoke delegate types – must match the native C ABI exactly,
        // including the trailing void* user_data parameter.
        // =====================================================================

        // void (*CortexStartedHandler)(void* user_data)
        private delegate void StartedCallback(IntPtr userData);

        // void (*CortexClientResponseHandler)(const char* message_utf8, void* user_data)
        private delegate void ResponseCallback(string message, IntPtr userData);

        // =====================================================================
        // Native function declarations
        // iOS     → __Internal (static link into app binary)
        // Android → EmotivCortexLib (libEmotivCortexLib.so inside AAR)
        // Both platforms now export identical C function names.
        // =====================================================================

#if UNITY_IOS
        private const string LibName = "__Internal";
#elif UNITY_ANDROID
        private const string LibName = "EmotivCortexLib";
#endif

#if UNITY_IOS || UNITY_ANDROID
        // --- CortexLibC (lifecycle) ---
        [DllImport(LibName)] private static extern void start(StartedCallback handler, IntPtr userData);
        [DllImport(LibName)] private static extern void stop();

        // --- CortexClientC (client handle) ---
        [DllImport(LibName)] private static extern IntPtr create(ResponseCallback handler, IntPtr userData);
        [DllImport(LibName)] private static extern void sendRequest(IntPtr client, string requestUtf8);
        [DllImport(LibName)] private static extern void destroy(IntPtr client);
#else
        // Editor stubs – keep project compilable outside of a device build.
        private static void start(StartedCallback handler, IntPtr userData) { }
        private static void stop() { }
        private static IntPtr create(ResponseCallback handler, IntPtr userData) => IntPtr.Zero;
        private static void sendRequest(IntPtr client, string requestUtf8) { }
        private static void destroy(IntPtr client) { }
#endif

        // =====================================================================
        // Instance state
        // =====================================================================

        private volatile bool _isDisposed;
        private IntPtr _clientHandle = IntPtr.Zero;

        // Delegate references kept alive to prevent GC from collecting them
        // before the native lib is done calling them.
        private StartedCallback? _startedCallback;
        private ResponseCallback? _responseCallback;

        // Static instance pointer used by the static callbacks (IL2CPP requirement:
        // native callbacks must be static methods; instance state is reached via this field).
        private static CortexConnection? s_instance;

        // =====================================================================
        // Static callbacks – called from native layer via P/Invoke.
        // IL2CPP does NOT support marshaling instance methods to native code.
        // =====================================================================

        [MonoPInvokeCallback(typeof(StartedCallback))]
        private static void OnStartedStatic(IntPtr userData)
        {
            if (s_instance == null || s_instance._isDisposed) return;

            try
            {
                CortexLog.Info(Tag, () => "OnStartedStatic – creating CortexClient");

                // The lib is ready: create the WebSocket client.
                s_instance._clientHandle = create(s_instance._responseCallback!, IntPtr.Zero);

                if (s_instance._clientHandle == IntPtr.Zero)
                {
                    CortexLog.Error(Tag, () => "OnStartedStatic: NativeClientNew returned null");
                    s_instance.SetStarted(false);
                    return;
                }

                s_instance.SetStarted(true);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnStartedStatic threw: {ex.Message}", ex);
            }
        }

        [MonoPInvokeCallback(typeof(ResponseCallback))]
        private static void OnResponseStatic(string message, IntPtr userData)
        {
            if (s_instance == null || s_instance._isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            try
            {
                s_instance.EmitMessage(ParseJsonObjectOrThrow(message, "cortex response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnResponseStatic threw: {ex.Message}", ex);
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
            _clientHandle = IntPtr.Zero;
            s_instance = this;

            try
            {
                // Keep delegate references alive (GC protection).
                _startedCallback = new StartedCallback(OnStartedStatic);
                _responseCallback = new ResponseCallback(OnResponseStatic);

                // start() is async: OnStartedStatic fires when the lib is ready,
                // which then calls NativeClientNew() to create the WebSocket client.
#if UNITY_IOS || UNITY_ANDROID
                start(_startedCallback, IntPtr.Zero);
#endif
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

            if (_clientHandle == IntPtr.Zero)
            {
                CortexLog.Warn(Tag, () => $"{nameof(Send)} Client not ready yet (lib not started).");
                return;
            }

            try
            {
                sendRequest(_clientHandle, StringFromObject(request));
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
                if (_clientHandle != IntPtr.Zero)
                {
                    destroy(_clientHandle);
                    _clientHandle = IntPtr.Zero;
                }

#if UNITY_IOS || UNITY_ANDROID
                stop();
#endif
            }
            catch (Exception ex)
            {
                CortexLog.Warn(Tag, () => $"{nameof(Close)} threw: {ex.Message}");
            }

            ResetStarted();
            _startedCallback = null;
            _responseCallback = null;
        }

        public void Dispose() => Close();
    }
}
