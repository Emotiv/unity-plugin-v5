using System;
using System.Runtime.InteropServices;
using System.Text;
using AOT;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public partial class CortexConnectionBase : ICortexClient
    {
        private const string Tag = "[CortexConnection]";

        private readonly CortexLogLevel _logLevel;

        public CortexConnectionBase(CortexLogLevel logLevel)
        {
            _logLevel = logLevel;
        }

        public event EventHandler<JObject>? MessageReceived;
        public event EventHandler<string>? LogReceived;
        public event EventHandler<bool>? Started;

        protected bool IsStarted { get; private set; }

        protected void SetStarted(bool started)
        {
            IsStarted = started;
            Started?.Invoke(this, started);
        }

        protected void ResetStarted() => IsStarted = false;

        protected void EmitMessage(JObject message) => MessageReceived?.Invoke(this, message);

        protected void EmitLog(string logMessage) => LogReceived?.Invoke(this, logMessage);

        protected static JObject ParseJsonObjectOrThrow(string text)
        {
            if (string.IsNullOrEmpty(text))
                throw new FormatException("Payload is empty.");

            JToken token;
            try { token = JToken.Parse(text); }
            catch (Exception ex) { throw new FormatException("Payload is not valid JSON.", ex); }

            if (token is JObject obj) return obj;
            throw new FormatException("Payload must be a JSON object.");
        }

        protected static string StringFromObject(JObject obj) => obj.ToString(Formatting.None);

        private delegate void StartedCallback();
        private delegate void ResponseCallback(IntPtr message, UIntPtr size);
        private delegate void LogCallback(int logLevel, IntPtr logMessage, UIntPtr size);

        static partial void EnsurePlatformLoaded();
        static partial void NativeStart(StartedCallback handler);
        static partial void NativeStop();
        static partial void NativeSetLogHandler(int logLevel, LogCallback handler);
        static partial void NativeCreateClient(ResponseCallback handler, ref IntPtr client);
        static partial void NativeSendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size);
        static partial void NativeDestroyClient(IntPtr client);

        private static string Utf8FromPtr(IntPtr ptr, UIntPtr size)
        {
            if (ptr == IntPtr.Zero) return string.Empty;

            const int MaxBytes = 4 * 1024 * 1024;
            var sizeU64 = size.ToUInt64();
            if (sizeU64 > 0 && sizeU64 <= (ulong)MaxBytes)
            {
                var sizeInt = (int)sizeU64;
                var bytes = new byte[sizeInt];
                Marshal.Copy(ptr, bytes, 0, sizeInt);
                return Encoding.UTF8.GetString(bytes);
            }

            try
            {
                return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private volatile bool _isDisposed;
        private IntPtr _clientHandle = IntPtr.Zero;

        private StartedCallback? _startedCallback;
        private ResponseCallback? _responseCallback;
        private LogCallback? _logCallback;

        private static CortexConnectionBase? mInstance;

        [MonoPInvokeCallback(typeof(StartedCallback))]
        private static void OnStartedStatic()
        {
            CortexLog.Info(Tag, () => "OnStartedStatic called");
            
            if (mInstance == null)
            {
                CortexLog.Error(Tag, () => "OnStartedStatic: mInstance is null");
                return;
            }
            
            if (mInstance._isDisposed)
            {
                CortexLog.Error(Tag, () => "OnStartedStatic: mInstance is disposed");
                return;
            }
            
            if (mInstance.IsStarted)
            {
                CortexLog.Warn(Tag, () => "OnStartedStatic: already started");
                return;
            }

            try
            {
                CortexLog.Info(Tag, () => "OnStartedStatic: creating CortexClient");

                var clientHandle = IntPtr.Zero;
                CortexLog.Info(Tag, () => $"Calling NativeCreateClient with callback: {mInstance._responseCallback != null}");
                NativeCreateClient(mInstance._responseCallback!, ref clientHandle);
                mInstance._clientHandle = clientHandle;
                CortexLog.Info(Tag, () => $"NativeCreateClient returned handle: {mInstance._clientHandle}");

                if (mInstance._clientHandle == IntPtr.Zero)
                {
                    CortexLog.Error(Tag, () => "OnStartedStatic: NativeCreateClient returned zero handle");
                    mInstance.SetStarted(false);
                    return;
                }
                
                CortexLog.Info(Tag, () => "OnStartedStatic: client created successfully, setting Started=true");
                mInstance.SetStarted(true);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnStartedStatic threw: {ex.GetType().Name}: {ex.Message}");
            }
        }

        [MonoPInvokeCallback(typeof(ResponseCallback))]
        private static void OnResponseStatic(IntPtr message, UIntPtr size)
        {
            if (mInstance == null || mInstance._isDisposed) return;
            if (message == IntPtr.Zero) return;

            try
            {
                var text = Utf8FromPtr(message, size);
                if (string.IsNullOrEmpty(text)) return;
                mInstance.EmitMessage(ParseJsonObjectOrThrow(text));
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnResponseStatic threw: {ex.Message}");
            }
        }

        [MonoPInvokeCallback(typeof(LogCallback))]
        private static void OnLogStatic(int _logLevel, IntPtr logMessage, UIntPtr size)
        {
            if (mInstance == null || mInstance._isDisposed) return;
            if (logMessage == IntPtr.Zero) return;

            try
            {
                var text = Utf8FromPtr(logMessage, size);
                if (string.IsNullOrEmpty(text)) return;

                mInstance.EmitLog(text);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnLogStatic threw: {ex.Message}");
            }
        }

        public bool Init()
        {
            CortexLog.Info(Tag, () => $"{nameof(Init)} starting...");
            ResetStarted();
            _isDisposed = false;
            _clientHandle = IntPtr.Zero;
            mInstance = this;

            try
            {
                CortexLog.Info(Tag, () => "Creating callbacks...");
                _startedCallback = new StartedCallback(OnStartedStatic);
                _responseCallback = new ResponseCallback(OnResponseStatic);
                _logCallback = new LogCallback(OnLogStatic);

                CortexLog.Info(Tag, () => "Ensuring platform loaded...");
                EnsurePlatformLoaded();

                try
                {
                    int levelForNative = (int)_logLevel;
                    CortexLog.Info(Tag, () => $"Setting native log handler with level: {_logLevel}");
                    NativeSetLogHandler(levelForNative, _logCallback);
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
                {
                    CortexLog.Warn(Tag, () => $"NativeSetLogHandler unavailable: {ex.GetType().Name}: {ex.Message}");
                }

                CortexLog.Info(Tag, () => "Calling NativeStart...");
                NativeStart(_startedCallback);
                CortexLog.Info(Tag, () => $"{nameof(Init)} completed successfully");
                return true;
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"{nameof(Init)} threw: {ex.GetType().Name}: {ex.Message}");
                SetStarted(false);
                if (ReferenceEquals(mInstance, this))
                {
                    mInstance = null;
                }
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
                CortexLog.Error(Tag, () => $"{nameof(Send)} threw: {ex.Message}");
            }
        }

        public void Close()
        {
            CortexLog.Info(Tag, () => $"{nameof(Close)}");

            _isDisposed = true;
            mInstance = null;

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
