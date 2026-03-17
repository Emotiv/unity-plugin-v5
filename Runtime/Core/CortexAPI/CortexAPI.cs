using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core.Logging;
using Emotiv.Cortex.SDK.Core;

namespace EmotivUnityPlugin.Runtime.Core.CortexAPI
{
    /// <summary>
    /// Cortex API request/response correlator on top of <see cref="ICortexClient"/>.
    /// This type manages the transport lifecycle internally:
    /// - Create platform client
    /// - Init transport
    /// - Wait for Started=true before sending the first request
    /// </summary>
    public class CortexAPI : IDisposable
    {
        private const string Tag = "[CortexAPI]";

        // V5 event codes (referenced from V4 warning codes list)
        public enum CortexEventCode
        {
            DataStreamsCanceled = 0,
            SessionAutoClosed = 1,
            UserLoggedIn = 2,
            UserLoggedOut = 3,
            AppAccessGranted = 9,
            AppAccessDeclined = 10,
            ProfileLoaded = 13,
            ProfileUnloaded = 14,
            ProfileAutoUnloaded = 15,
            EulaAccepted = 17,
            RecordSaved = 18,
            DiskSpaceLow = 19,
            DiskSpaceCritical = 20,
            UserOptOutChanged = 21,
            CortexOptOutChanged = 22,
            CortexServiceReady = 23,
            LicenseExpiringSoon = 26,
            DataPostProcessingFinished = 30,
            RecordSyncStatusChanged = 32,

            HeadsetConnectFailed100 = 100,
            HeadsetConnectFailed101 = 101,
            HeadsetConnectTimeout = 102,
            HeadsetDisconnectedTimeout = 103,
            HeadsetConnected = 104,

            HeadsetConfigUpdated = 110,
            HeadsetConfigUpdateFailed = 111,
            HeadsetConfigUsbDongleRequired = 112,
            EpocBluetoothConfigIncompatible = 113,

            HeadsetScanFinished = 142,
        }

        public readonly struct ApiEvent
        {
            public int Code { get; }
            public string Label { get; }
            public JObject Data { get; }
            public JObject Raw { get; }

            public ApiEvent(int code, string label, JObject data, JObject raw)
            {
                Code = code;
                Label = label ?? string.Empty;
                Data = data ?? new JObject();
                Raw = raw ?? new JObject();
            }

            public bool TryGetKnownCode(out CortexEventCode known)
            {
                if (Enum.IsDefined(typeof(CortexEventCode), Code))
                {
                    known = (CortexEventCode)Code;
                    return true;
                }

                known = default;
                return false;
            }
        }

        public readonly struct ApiProgress
        {
            public int RequestId { get; }
            public string Method { get; }
            public JObject Progress { get; }
            public JObject Raw { get; }

            public ApiProgress(int requestId, string method, JObject progress, JObject raw)
            {
                RequestId = requestId;
                Method = method ?? string.Empty;
                Progress = progress ?? new JObject();
                Raw = raw ?? new JObject();
            }
        }

        public readonly struct ApiResult
        {
            public int RequestId { get; }
            public string Method { get; }
            public JToken Result { get; }
            public JObject Raw { get; }

            public ApiResult(int requestId, string method, JToken result, JObject raw)
            {
                RequestId = requestId;
                Method = method ?? string.Empty;
                Result = result ?? JValue.CreateNull();
                Raw = raw ?? new JObject();
            }
        }

        public readonly struct ApiError
        {
            public int RequestId { get; }
            public string Method { get; }
            public JObject Error { get; }
            public JObject Raw { get; }

            public ApiError(int requestId, string method, JObject error, JObject raw)
            {
                RequestId = requestId;
                Method = method ?? string.Empty;
                Error = error ?? new JObject();
                Raw = raw ?? new JObject();
            }
        }

        private sealed class PendingRequest
        {
            public TaskCompletionSource<JObject> Completion { get; }
            public Action<JObject>? OnProgress { get; }
            public string Method { get; }

            public PendingRequest(TaskCompletionSource<JObject> completion, Action<JObject>? onProgress, string method)
            {
                Completion = completion ?? throw new ArgumentNullException(nameof(completion));
                OnProgress = onProgress;
                Method = method ?? string.Empty;
            }
        }

        private readonly ICortexClient _client;
        private readonly TaskCompletionSource<bool> _startedTcs
            = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource<bool> _cortexStartedTcs
            = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _requestCounter;

        private readonly ConcurrentDictionary<int, PendingRequest> _pending
            = new ConcurrentDictionary<int, PendingRequest>();

        public event EventHandler<ApiProgress>? ProgressReceived;
        public event EventHandler<ApiResult>? ResultReceived;
        public event EventHandler<ApiError>? ErrorReceived;

        // Raised when Cortex service has started (derived from native log push message).
        public event EventHandler<string>? CortexStarted;

        // Dedicated signals per event code
        public event EventHandler<ApiEvent>? Event0_DataStreamsCanceled;
        public event EventHandler<ApiEvent>? Event1_SessionAutoClosed;
        public event EventHandler<ApiEvent>? Event2_UserLoggedIn;
        public event EventHandler<ApiEvent>? Event3_UserLoggedOut;
        public event EventHandler<ApiEvent>? Event9_AppAccessGranted;
        public event EventHandler<ApiEvent>? Event10_AppAccessDeclined;
        public event EventHandler<ApiEvent>? Event13_ProfileLoaded;
        public event EventHandler<ApiEvent>? Event14_ProfileUnloaded;
        public event EventHandler<ApiEvent>? Event15_ProfileAutoUnloaded;
        public event EventHandler<ApiEvent>? Event17_EulaAccepted;
        public event EventHandler<ApiEvent>? Event18_RecordSaved;
        public event EventHandler<ApiEvent>? Event19_DiskSpaceLow;
        public event EventHandler<ApiEvent>? Event20_DiskSpaceCritical;
        public event EventHandler<ApiEvent>? Event21_UserOptOutChanged;
        public event EventHandler<ApiEvent>? Event22_CortexOptOutChanged;
        public event EventHandler<ApiEvent>? Event23_CortexServiceReady;
        public event EventHandler<ApiEvent>? Event26_LicenseExpiringSoon;
        public event EventHandler<ApiEvent>? Event30_DataPostProcessingFinished;
        public event EventHandler<ApiEvent>? Event32_RecordSyncStatusChanged;
        public event EventHandler<ApiEvent>? Event100_HeadsetConnectFailed;
        public event EventHandler<ApiEvent>? Event101_HeadsetConnectFailed;
        public event EventHandler<ApiEvent>? Event102_HeadsetConnectTimeout;
        public event EventHandler<ApiEvent>? Event103_HeadsetDisconnectedTimeout;
        public event EventHandler<ApiEvent>? Event104_HeadsetConnected;
        public event EventHandler<ApiEvent>? Event110_HeadsetConfigUpdated;
        public event EventHandler<ApiEvent>? Event111_HeadsetConfigUpdateFailed;
        public event EventHandler<ApiEvent>? Event112_HeadsetConfigUsbDongleRequired;
        public event EventHandler<ApiEvent>? Event113_EpocBluetoothConfigIncompatible;
        public event EventHandler<ApiEvent>? Event142_HeadsetScanFinished;
        public event EventHandler<ApiEvent>? EventUnknown;

        private bool _disposed;

        /// <summary>
        /// Convenience constructor: CortexAPI manages the full transport lifecycle.
        /// It creates the platform <see cref="ICortexClient"/>, calls <c>Init()</c>, and waits for <c>Started=true</c>
        /// automatically before sending the first request.
        /// </summary>
        /// <param name="startedTimeout">How long to wait for <c>Started=true</c> before failing requests.</param>
        public CortexAPI(TimeSpan? startedTimeout = null)
        {
            _client = CortexClientFactory.Create();
            InitializeAndStartClient();
        }

        private void InitializeAndStartClient()
        {
            // Subscribe before Init so we don't miss Started.
            _client.Started += OnClientStarted;
            _client.MessageReceived += OnMessageReceived;

            CortexLog.Info(Tag, () => "subscribed to Started/MessageReceived");

            // Init transport (Android requires Activity context).
            object? platformContext = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            platformContext = AndroidUnityActivity.TryGetCurrentActivity();
#endif

            var initOk = _client.Init(platformContext);
            if (!initOk)
            {
                // Some platforms may not emit Started=false when Init fails; fail fast for callers.
                CortexLog.Error(Tag, () => "Init() failed.");
                _startedTcs.TrySetResult(false);
            }
        }

        private void OnClientStarted(object? sender, bool ok)
        {
            _startedTcs.TrySetResult(ok);

            // Treat transport Started=true as the readiness signal for sending API requests.
            // (This is the signal behind: "[CortexConnectionBase] emit Started value=True ...")
            if (ok)
            {
                if (_cortexStartedTcs.TrySetResult(true))
                {
                    CortexStarted?.Invoke(this, "Started=true");
                }
            }

            try { _client.Started -= OnClientStarted; } catch { /* ignore */ }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            _client.MessageReceived -= OnMessageReceived;

            try { _client.Started -= OnClientStarted; } catch { /* ignore */ }

            foreach (var pending in _pending.Values)
            {
                pending.Completion.TrySetException(new ObjectDisposedException(nameof(CortexAPI)));
            }

            _pending.Clear();

            try { _client.Close(); } catch { /* ignore */ }
            try { _client.Dispose(); } catch { /* ignore */ }
        }

        private Task<bool> WaitForStartedAsync() => _startedTcs.Task;

        public async Task<bool> WaitForCortexStartedAsync(TimeSpan? timeout = null)
        {
            // Default behavior is non-blocking: if timeout is not provided (or <= 0), just return current state.
            var wait = timeout ?? TimeSpan.Zero;
            if (wait <= TimeSpan.Zero)
                return _cortexStartedTcs.Task.IsCompletedSuccessfully;

            var winner = await Task.WhenAny(_cortexStartedTcs.Task, Task.Delay(wait));
            if (winner == _cortexStartedTcs.Task)
                return await _cortexStartedTcs.Task;

            return false;
        }

        public async Task<CortexResult<T>> SendRequestResultAsync<T>(
            string method,
            object? parameters = null,
            Action<JObject>? onProgress = null,
            TimeSpan? timeout = null)
        {
            try
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(CortexAPI));

                var startedOk = await WaitForStartedAsync();
                if (startedOk != true)
                {
                    return CortexResult<T>.Fail(CortexErrorCode.InvalidState, "Cortex transport failed to start (Started=false).");
                }

                if (string.IsNullOrWhiteSpace(method))
                    throw new ArgumentException("Method cannot be null/empty.", nameof(method));

                if (timeout.HasValue && timeout.Value <= TimeSpan.Zero)
                    throw new TimeoutException("CortexApi request timed out immediately.");

                var requestId = Interlocked.Increment(ref _requestCounter);

                JToken? parametersToken = null;
                if (parameters != null)
                {
                    parametersToken = parameters as JToken ?? JToken.FromObject(parameters);
                }

                var request = new JObject
                {
                    ["requestId"] = requestId.ToString(),
                    ["method"] = method,
                };

                if (parametersToken != null)
                {
                    request["parameters"] = parametersToken;
                }

                var tcs = new TaskCompletionSource<JObject>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                _pending[requestId] = new PendingRequest(tcs, onProgress, method);

                try
                {
                    _client.Send(request);
                }
                catch
                {
                    _pending.TryRemove(requestId, out _);
                    throw;
                }
                JObject message;

                if (timeout == null)
                {
                    message = await tcs.Task;
                }
                else
                {
                    message = await WaitForResponseAsync(requestId, tcs, timeout);
                }

                return ConvertMessageToResult<T>(message);
            }
            catch (TimeoutException tex)
            {
                return CortexResult<T>.Fail(CortexErrorCode.Timeout, tex.Message);
            }
            catch (ObjectDisposedException odex)
            {
                return CortexResult<T>.Fail(CortexErrorCode.InvalidState, odex.Message);
            }
            catch (Exception ex)
            {
                return CortexResult<T>.Fail(CortexErrorCode.UnknownError, ex.Message);
            }
        }

        private static CortexResult<T> ConvertMessageToResult<T>(JObject message)
        {
            if (message == null)
                return CortexResult<T>.Fail(CortexErrorCode.UnknownError, "Message is null.");

            if (message["error"] is JObject err)
            {
                var rid = message["requestId"]?.ToString() ?? string.Empty;
                var code = err["code"]?.ToString() ?? string.Empty;
                var msg = err["message"]?.ToString() ?? string.Empty;
                var data = err["data"];

                // On some mobile/embedded paths, Cortex returns an error with empty "message".
                // Preserve backwards compatibility (requestId/code/message), but also include the full error payload.
                var errPayload = err.ToString(Formatting.None);
                var dataPayload = data != null ? data.ToString(Formatting.None) : string.Empty;

                if (string.IsNullOrWhiteSpace(msg))
                {
                    msg = errPayload;
                }

                var detail = $"requestId={rid} code={code} message={msg}";
                if (!string.IsNullOrWhiteSpace(dataPayload))
                {
                    detail += $" data={dataPayload}";
                }

                return CortexResult<T>.Fail(CortexErrorCode.CortexError, detail);
            }

            if (message["result"] == null)
            {
                var rid = message["requestId"]?.ToString();
                return CortexResult<T>.Fail(CortexErrorCode.UnknownError, $"Missing result. requestId={rid ?? string.Empty}");
            }

            try
            {
                // If T is JObject, this will round-trip and return a JObject instance.
                var data = message["result"]!.ToObject<T>();
                return CortexResult<T>.Ok(data);
            }
            catch (Exception ex)
            {
                var rid = message["requestId"]?.ToString();
                return CortexResult<T>.Fail(CortexErrorCode.UnknownError, $"Result parse failed. requestId={rid ?? string.Empty} error={ex.Message}");
            }
        }

        private async Task<JObject> WaitForResponseAsync(
            int requestId,
            TaskCompletionSource<JObject> tcs,
            TimeSpan? timeout)
        {
            CancellationTokenSource? timeoutCts = null;
            Task? timeoutTask = null;

            if (timeout.HasValue)
            {
                timeoutCts = new CancellationTokenSource();
                timeoutTask = Task.Delay(timeout.Value, timeoutCts.Token);
            }

            try
            {
                if (timeoutTask == null)
                    return await tcs.Task;

                var winner = await Task.WhenAny(tcs.Task, timeoutTask);

                if (winner == tcs.Task || tcs.Task.IsCompleted)
                    return await tcs.Task;

                _pending.TryRemove(requestId, out var pending);
                pending?.Completion.TrySetException(new TimeoutException($"CortexAPI request timed out. requestId={requestId}"));
                throw new TimeoutException($"CortexAPI request timed out. requestId={requestId}");
            }
            finally
            {
                if (timeoutCts != null)
                {
                    timeoutCts.Cancel();
                    timeoutCts.Dispose();
                }
            }
        }

        private void OnMessageReceived(object? sender, JObject message)
        {
            try
            {
                if (_disposed)
                    return;

                if (message == null)
                    return;

                var isEventMessage = message["event"] != null || message["eventCode"] != null;

                int? requestId = null;
                var requestIdText = message["requestId"]?.ToString();
                if (!string.IsNullOrWhiteSpace(requestIdText) && int.TryParse(requestIdText, out var parsedRequestId))
                {
                    requestId = parsedRequestId;
                }
                if (!requestId.HasValue)
                {
                    if (isEventMessage)
                    {
                        if (TryParseV5Event(message, out var apiEvent))
                        {
                            CortexLog.Info(Tag, () => $"rx event: code={apiEvent.Code} label={apiEvent.Label} data={PreviewOneLine(apiEvent.Data)} raw={PreviewOneLine(apiEvent.Raw)}");
                            EmitEventByCode(apiEvent);
                        }
                        else
                        {
                            CortexLog.Warn(Tag, () => $"rx event message but failed to parse: msg={PreviewOneLine(message)}");
                        }
                        return;
                    }
                    else
                    {
                        // Many platforms forward native log lines as push messages with only a "message" field.
                        // These are not Cortex API envelopes (result/progress/error/event), so ignore them.
                        if (message["message"] != null)
                            return;

                        CortexLog.Warn(Tag, () => $"rx message without requestId: msg={PreviewOneLine(message)}");
                    }
                    return;
                }

            // Progress message should NOT complete the pending request.
            if (message["progress"] != null)
            {
                if (_pending.TryGetValue(requestId.Value, out var pendingRequest))
                {
                    CortexLog.Info(Tag, () => $"rx progress: requestId={requestId.Value} method={pendingRequest.Method} progress={message["progress"]} msg={PreviewOneLine(message)}");
                    if (pendingRequest.OnProgress != null)
                    {
                        try
                        {
                            pendingRequest.OnProgress(message);
                        }
                        catch (Exception ex)
                        {
                            CortexLog.Warn(Tag, () => $"progress callback threw: requestId={requestId.Value} error={ex.Message}");
                        }
                    }

                    var progressObj = message["progress"] as JObject
                                      ?? new JObject { ["value"] = message["progress"] };
                    ProgressReceived?.Invoke(this, new ApiProgress(requestId.Value, pendingRequest.Method, progressObj, message));
                    return;
                }

                // Orphan progress
                CortexLog.Warn(Tag, () => $"rx orphan progress (no pending request): requestId={requestId.Value} progress={message["progress"]} msg={PreviewOneLine(message)}");
                return;
            }

                // Non-progress response completes the pending request (single-response model).
                if (_pending.TryRemove(requestId.Value, out var pendingToComplete))
                {
                    CortexLog.Info(Tag, () => $"rx response: requestId={requestId.Value} method={pendingToComplete.Method} msg={PreviewOneLine(message)}");

                    if (message["error"] is JObject err)
                    {
                        ErrorReceived?.Invoke(this, new ApiError(requestId.Value, pendingToComplete.Method, err, message));
                    }
                    else if (message["result"] != null)
                    {
                        ResultReceived?.Invoke(this, new ApiResult(requestId.Value, pendingToComplete.Method, message["result"]!, message));
                    }

                    pendingToComplete.Completion.TrySetResult(message);
                    return;
                }

                CortexLog.Warn(Tag, () => $"rx orphan response (no pending request): requestId={requestId.Value} msg={PreviewOneLine(message)}");
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"OnMessageReceived threw: {ex.Message}", ex);
            }
        }

        private static bool TryParseV5Event(JObject message, out ApiEvent apiEvent)
        {
            apiEvent = default;
            if (message == null) return false;

            // Required: event code
            var eventToken = message["event"] ?? message["eventCode"];
            if (eventToken == null) return false;

            var eventText = eventToken.ToString();
            if (!int.TryParse(eventText, out var code)) return false;

            var label = message["label"]?.ToString() ?? string.Empty;

            // Data payload can be in 'data' or 'Data' depending on casing.
            var dataObj = message["data"] as JObject
                          ?? message["Data"] as JObject
                          ?? new JObject();

            apiEvent = new ApiEvent(code, label, dataObj, message);
            return true;
        }

        private void EmitEventByCode(ApiEvent e)
        {
            switch (e.Code)
            {
                case 0: Event0_DataStreamsCanceled?.Invoke(this, e); break;
                case 1: Event1_SessionAutoClosed?.Invoke(this, e); break;
                case 2: Event2_UserLoggedIn?.Invoke(this, e); break;
                case 3: Event3_UserLoggedOut?.Invoke(this, e); break;
                case 9: Event9_AppAccessGranted?.Invoke(this, e); break;
                case 10: Event10_AppAccessDeclined?.Invoke(this, e); break;
                case 13: Event13_ProfileLoaded?.Invoke(this, e); break;
                case 14: Event14_ProfileUnloaded?.Invoke(this, e); break;
                case 15: Event15_ProfileAutoUnloaded?.Invoke(this, e); break;
                case 17: Event17_EulaAccepted?.Invoke(this, e); break;
                case 18: Event18_RecordSaved?.Invoke(this, e); break;
                case 19: Event19_DiskSpaceLow?.Invoke(this, e); break;
                case 20: Event20_DiskSpaceCritical?.Invoke(this, e); break;
                case 21: Event21_UserOptOutChanged?.Invoke(this, e); break;
                case 22: Event22_CortexOptOutChanged?.Invoke(this, e); break;
                case 23:
                    Event23_CortexServiceReady?.Invoke(this, e);
                    break;
                case 26: Event26_LicenseExpiringSoon?.Invoke(this, e); break;
                case 30: Event30_DataPostProcessingFinished?.Invoke(this, e); break;
                case 32: Event32_RecordSyncStatusChanged?.Invoke(this, e); break;
                case 100: Event100_HeadsetConnectFailed?.Invoke(this, e); break;
                case 101: Event101_HeadsetConnectFailed?.Invoke(this, e); break;
                case 102: Event102_HeadsetConnectTimeout?.Invoke(this, e); break;
                case 103: Event103_HeadsetDisconnectedTimeout?.Invoke(this, e); break;
                case 104: Event104_HeadsetConnected?.Invoke(this, e); break;
                case 110: Event110_HeadsetConfigUpdated?.Invoke(this, e); break;
                case 111: Event111_HeadsetConfigUpdateFailed?.Invoke(this, e); break;
                case 112: Event112_HeadsetConfigUsbDongleRequired?.Invoke(this, e); break;
                case 113: Event113_EpocBluetoothConfigIncompatible?.Invoke(this, e); break;
                case 142: Event142_HeadsetScanFinished?.Invoke(this, e); break;
                default: EventUnknown?.Invoke(this, e); break;
            }
        }

        private static string PreviewOneLine(JObject obj, int maxLen = 400)
        {
            var text = obj.ToString(Formatting.None);
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var preview = text.Length > maxLen ? text.Substring(0, maxLen) + "..." : text;
            return preview
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

    }
}