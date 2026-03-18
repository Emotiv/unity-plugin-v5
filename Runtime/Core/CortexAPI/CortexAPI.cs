using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core.Logging;
using Emotiv.Cortex.SDK.Core;

namespace EmotivUnityPlugin.Core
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

        // Representative V5 event codes.
        // Keep this intentionally small: V5 event codes are not fully defined/stable here.
        public enum CortexEventCode
        {
            HeadsetConnected = 104,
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

        private sealed class PendingRequest
        {
            // Completes with the *final* envelope for this requestId (result or error).
            // Progress packets do not complete this TCS.
            public TaskCompletionSource<JObject> Completion { get; }

            // Optional per-request progress callback.
            // Only APIs that emit `progress` should pass this callback.
            public Action<JObject>? OnProgress { get; }

            // Stored for logging/telemetry only (helps when parsing orphan packets).
            public string Method { get; }

            public PendingRequest(TaskCompletionSource<JObject> completion, Action<JObject>? onProgress, string method)
            {
                Completion = completion ?? throw new ArgumentNullException(nameof(completion));
                OnProgress = onProgress;
                Method = method ?? string.Empty;
            }
        }

        private readonly ICortexClient _client;

        // Transport start status from ICortexClient.Started.
        // - true: native bridge is up and we can begin sending.
        // - false: init failed.
        private readonly TaskCompletionSource<bool> _startedTcs
            = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Readiness gate exposed by CortexAPI.
        // In this implementation, readiness is equivalent to ICortexClient.Started == true.
        private readonly TaskCompletionSource<bool> _cortexStartedTcs
            = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _requestCounter;

        // Pending requests keyed by requestId.
        // Used to correlate async responses back to the awaiting caller.
        private readonly ConcurrentDictionary<int, PendingRequest> _pending
            = new ConcurrentDictionary<int, PendingRequest>();

        // Raised when Cortex transport is ready to send requests.
        // `true` means the underlying ICortexClient has reported Started=true.
        public event EventHandler<bool>? CortexStarted;

        // Dedicated signals for representative event codes.
        public event EventHandler<ApiEvent>? Event23_CortexServiceReady;
        public event EventHandler<ApiEvent>? Event104_HeadsetConnected;
        public event EventHandler<ApiEvent>? EventUnknown;

        private bool _disposed;

        /// <summary>
        /// Convenience constructor: CortexAPI manages the full transport lifecycle.
        /// It creates the platform <see cref="ICortexClient"/>, calls <c>Init()</c>, and waits for <c>Started=true</c>
        /// automatically before sending the first request.
        /// </summary>
        /// <param name="startedTimeout">Reserved for API compatibility; currently unused (no implicit timeouts).</param>
        public CortexAPI(TimeSpan? startedTimeout = null)
        {
            _client = CortexClientFactory.Create();
            InitializeAndStartClient();
        }

        private void InitializeAndStartClient()
        {
            // Subscribe before Init so we don't miss Started / early packets.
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
                    CortexStarted?.Invoke(this, true);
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
                // Unblock any awaiting callers.
                pending.Completion.TrySetException(new ObjectDisposedException(nameof(CortexAPI)));
            }

            _pending.Clear();

            try { _client.Close(); } catch { /* ignore */ }
            try { _client.Dispose(); } catch { /* ignore */ }
        }

        private Task<bool> WaitForStartedAsync() => _startedTcs.Task;

        // Non-throwing readiness helper.
        // With timeout <= 0, this is a fast "is-ready" check (no waiting).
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

                // Hard gate: never send requests until the transport says it's started.
                var startedOk = await WaitForStartedAsync();
                if (startedOk != true)
                {
                    return CortexResult<T>.Fail(CortexErrorCode.InvalidState, "Cortex transport failed to start (Started=false).");
                }

                if (string.IsNullOrWhiteSpace(method))
                    throw new ArgumentException("Method cannot be null/empty.", nameof(method));

                if (timeout.HasValue && timeout.Value <= TimeSpan.Zero)
                    throw new TimeoutException("CortexApi request timed out immediately.");

                // requestId must be unique per request; used for correlating responses.
                var requestId = Interlocked.Increment(ref _requestCounter);

                JToken? parametersToken = null;
                if (parameters != null)
                {
                    parametersToken = parameters as JToken ?? JToken.FromObject(parameters);
                }

                var request = new JObject
                {
                    // Cortex protocol uses requestId as string in some SDK paths; we normalize to string.
                    ["requestId"] = requestId.ToString(),
                    ["method"] = method,
                };

                if (parametersToken != null)
                {
                    request["parameters"] = parametersToken;
                }

                var tcs = new TaskCompletionSource<JObject>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                // Insert into the pending map BEFORE sending, so we can catch fast responses.
                _pending[requestId] = new PendingRequest(tcs, onProgress, method);

                try
                {
                    _client.Send(request);
                }
                catch
                {
                    // If Send throws, remove the pending entry to avoid leaks.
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
                    // Explicit per-request timeout only.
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

            // Error envelopes use { error: { code, message, data? }, requestId }.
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

                // Two broad categories of inbound packets in this wrapper:
                // 1) Push events: { event, ... }
                // 2) Request-correlated packets: { requestId, result|error|progress }
                var isEventMessage = message["event"] != null;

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

            // Progress packets should NOT complete the pending request.
            // They are optional and only routed to the per-request callback.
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

                    // Complete the awaiting call site with the final envelope.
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
            var eventToken = message["event"];
            if (eventToken == null) return false;

            var eventText = eventToken.ToString();
            if (!int.TryParse(eventText, out var code)) return false;

            var label = message["label"]?.ToString() ?? string.Empty;

            // V5 event payload field is `Data` (capital D).
            var dataObj = message["Data"] as JObject
                          ?? new JObject();

            apiEvent = new ApiEvent(code, label, dataObj, message);
            return true;
        }

        private void EmitEventByCode(ApiEvent e)
        {
            // Route by numeric code. The enum above is intentionally non-exhaustive.
            switch (e.Code)
            {
                case 104: Event104_HeadsetConnected?.Invoke(this, e); break;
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