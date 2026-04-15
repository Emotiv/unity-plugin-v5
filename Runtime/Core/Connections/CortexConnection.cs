using System;
using System.Runtime.InteropServices;
using System.Text;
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
    public sealed partial class CortexConnection : ICortexClient
    {
        private const string Tag = "[CortexConnection]";

        private readonly CortexLogLevel? _nativeLogLevelOverride;

        public CortexConnection(CortexLogLevel? nativeLogLevelOverride = null)
        {
            _nativeLogLevelOverride = nativeLogLevelOverride;
        }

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

        private static JObject WrapRawText(string text, int? level = null, string fieldName = "raw")
        {
            var obj = new JObject { [fieldName] = text ?? string.Empty };
            if (level != null) obj["level"] = level.Value;
            return obj;
        }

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

        // void (*CortexStartedHandler)(void)
        private delegate void StartedCallback();

        // void (*CortexClientResponseHandler)(const char* message_utf8, size_t size)
        // NOTE: size may be ignored by older native builds; we validate it at runtime.
        private delegate void ResponseCallback(IntPtr messageUtf8, UIntPtr size);

        // void (*CortexLogHandler)(int logLevel, const char* logMessage, size_t size)
        // NOTE: size may be ignored by older native builds; we validate it at runtime.
        private delegate void LogCallback(int logLevel, IntPtr logMessageUtf8, UIntPtr size);

        // Platform hooks implemented in partial files.
        static partial void EnsurePlatformLoaded(object? context);
        static partial void NativeStart(StartedCallback handler);
        static partial void NativeStop();
        static partial void NativeSetLogHandler(int logLevel, LogCallback handler);
        static partial void NativeCreateClient(ResponseCallback handler, ref IntPtr client);
        static partial void NativeSendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size);
        static partial void NativeDestroyClient(IntPtr client);

        private static string Utf8FromPtr(IntPtr ptr, UIntPtr size)
        {
            if (ptr == IntPtr.Zero) return string.Empty;

            // If native provides a length, trust it only within a safe bound.
            // This also makes the callback resilient if size is garbage (older native builds).
            const int MaxBytes = 4 * 1024 * 1024;
            var sizeU64 = size.ToUInt64();
            if (sizeU64 > 0 && sizeU64 <= (ulong)MaxBytes)
            {
                var sizeInt = (int)sizeU64;
                var bytes = new byte[sizeInt];
                Marshal.Copy(ptr, bytes, 0, sizeInt);
                return Encoding.UTF8.GetString(bytes);
            }

            // Legacy fallback: treat as null-terminated UTF8.
            try
            {
                return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        // =====================================================================
        // Instance state
        // =====================================================================

        private volatile bool _isDisposed;
        private IntPtr _clientHandle = IntPtr.Zero;

        // Delegate references kept alive to prevent GC from collecting them
        // before the native lib is done calling them.
        private StartedCallback? _startedCallback;
        private ResponseCallback? _responseCallback;
        private LogCallback? _logCallback;

        // Static instance pointer used by the static callbacks (IL2CPP requirement:
        // native callbacks must be static methods; instance state is reached via this field).
        private static CortexConnection? s_instance;

        // =====================================================================
        // Static callbacks – called from native layer via P/Invoke.
        // =====================================================================

        [MonoPInvokeCallback(typeof(StartedCallback))]
        private static void OnStartedStatic()
        {
            if (s_instance == null || s_instance._isDisposed) return;
            if (s_instance.IsStarted) return; // Guard: native lib may fire this callback more than once

            try
            {
                CortexLog.Info(Tag, () => "OnStartedStatic  creating CortexClient");

                // The lib is ready: create the WebSocket client.
                var clientHandle = IntPtr.Zero;
                NativeCreateClient(s_instance._responseCallback!, ref clientHandle);
                s_instance._clientHandle = clientHandle;

                if (s_instance._clientHandle == IntPtr.Zero)
                {
                    CortexLog.Error(Tag, () => "OnStartedStatic: create() returned null");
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
        private static void OnResponseStatic(IntPtr messageUtf8, UIntPtr size)
        {
            if (s_instance == null || s_instance._isDisposed) return;
            if (messageUtf8 == IntPtr.Zero) return;

            try
            {
                var message = Utf8FromPtr(messageUtf8, size);
                if (string.IsNullOrEmpty(message)) return;
                s_instance.EmitMessage(ParseJsonObjectOrThrow(message, "cortex response"));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnResponseStatic threw: {ex.Message}", ex);
            }
        }

        [MonoPInvokeCallback(typeof(LogCallback))]
        private static void OnLogStatic(int logLevel, IntPtr logMessageUtf8, UIntPtr size)
        {
            if (s_instance == null || s_instance._isDisposed) return;
            if (logMessageUtf8 == IntPtr.Zero) return;

            try
            {
                var logMessage = Utf8FromPtr(logMessageUtf8, size);
                if (string.IsNullOrEmpty(logMessage)) return;
                s_instance.EmitLog(WrapRawText(logMessage, logLevel));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnLogStatic threw: {ex.Message}", ex);
            }
        }

        private static int MapManagedLogLevelToNative(CortexLogLevel level)
        {
            // Native mapping (per your definition): 1=Info, 2=Warning, 3=Critical
            // Managed mapping: Error=0, Warning=1, Info=2
            switch (level)
            {
                case CortexLogLevel.Info:
                    return 1;
                case CortexLogLevel.Warning:
                    return 2;
                case CortexLogLevel.Error:
                default:
                    return 3;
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
                _logCallback = new LogCallback(OnLogStatic);

                EnsurePlatformLoaded(context);

                // Optional: register native log callback before start().
                // If the symbol is missing on a platform/build, we continue without native logs.
                try
                {
                    var levelForNative = _nativeLogLevelOverride ?? CortexLog.Level;
                    NativeSetLogHandler(MapManagedLogLevelToNative(levelForNative), _logCallback);
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
                {
                    CortexLog.Warn(Tag, () => $"NativeSetLogHandler unavailable: {ex.GetType().Name}: {ex.Message}");
                }

                // start() is async: OnStartedStatic fires when the lib is ready,
                // which then calls cortexClient_create() to create the WebSocket client.
                NativeStart(_startedCallback);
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
                var requestJson = StringFromObject(request);
                var bytes = Encoding.UTF8.GetBytes(requestJson);

                var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    NativeSendRequest(_clientHandle, pinned.AddrOfPinnedObject(), (UIntPtr)bytes.Length);
                }
                finally
                {
                    pinned.Free();
                }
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
                    NativeDestroyClient(_clientHandle);
                    _clientHandle = IntPtr.Zero;
                }

                NativeStop();
            }
            catch (Exception ex)
            {
                CortexLog.Warn(Tag, () => $"{nameof(Close)} threw: {ex.Message}");
            }

            ResetStarted();
            _startedCallback = null;
            _responseCallback = null;
            _logCallback = null;
        }

        public void Dispose() => Close();
    }
}
