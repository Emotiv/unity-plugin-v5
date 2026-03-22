using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core.Logging;
using Emotiv.Cortex.SDK.Core;
using Emotiv.Cortex.Models;
using ModelsCortexError = Emotiv.Cortex.Models.CortexError;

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

            public ApiEvent(int code, string label, JObject data)
            {
                Code = code;
                Label = label ?? string.Empty;
                Data = data ?? new JObject();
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
                if (string.IsNullOrWhiteSpace(method))
                    throw new ArgumentException("Method cannot be null/empty.", nameof(method));

                Method = method;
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

        private bool _disposed;

        /// <summary>
        /// Convenience constructor: CortexAPI manages the full transport lifecycle.
        /// It creates the platform <see cref="ICortexClient"/>, calls <c>Init()</c>, and waits for <c>Started=true</c>
        /// automatically before sending the first request.
        /// </summary>
        public CortexAPI()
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
            // Always complete readiness (true/false) so callers don't hang indefinitely.
            if (_cortexStartedTcs.TrySetResult(ok))
            {
                CortexStarted?.Invoke(this, ok);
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
        public async Task<bool> WaitForCortexStartedAsync()
        {
            return await _cortexStartedTcs.Task;
        }

        /// <summary>
        /// Send a single Cortex request and await the final response envelope.
        /// </summary>
        /// <remarks>
        /// Error semantics in this wrapper:
        /// - <see cref="CortexErrorCode.CortexError"/>: Cortex returned an <c>{ error: ... }</c> envelope.
        /// - Local wrapper/transport failures are also surfaced as <see cref="CortexErrorCode.CortexError"/> (unified error code).
        /// - Protocol violations (missing requestId/result) and result deserialization failures throw (fail-fast).
        /// </remarks>
        public async Task<CortexResult<JObject>> SendRequestResultAsync(
            string method,
            JObject? parameters = null,
            Action<JObject>? onProgress = null,
            Action<int>? onRequestIdCreated = null)
        {
            try
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(CortexAPI));

                // Hard gate: never send requests until the transport says it's started.
                var startedOk = await WaitForStartedAsync();
                if (startedOk != true)
                {
                    return CortexResult<JObject>.Fail(new ModelsCortexError(CortexErrorCode.CortexError, "local_error=InvalidState detail=Cortex transport failed to start (Started=false)."));
                }

                if (string.IsNullOrWhiteSpace(method))
                    throw new ArgumentException("Method cannot be null/empty.", nameof(method));

                // requestId must be unique per request; used for correlating responses.
                var requestId = Interlocked.Increment(ref _requestCounter);
                onRequestIdCreated?.Invoke(requestId);

                // V5 spec: `params` must be an object (not an array).
                // Enforced by signature, but keep a defensive runtime check.
                if (parameters != null && parameters.Type != JTokenType.Object)
                    throw new ArgumentException("Parameters must be a JSON object (JObject) for V5 'params'.", nameof(parameters));

                var request = new JObject
                {
                    // Cortex protocol uses requestId as string in some SDK paths; we normalize to string.
                    ["requestId"] = requestId.ToString(),
                    ["method"] = method,
                };

                if (parameters != null)
                {
                    request["params"] = parameters;
                }

                // Log what we are about to send.
                // This is intentionally Info-level to help field debugging on mobile.
                CortexLog.Info(Tag, () => $"tx requestId={requestId} method={method} req={request.ToString(Formatting.None)}");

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

                message = await tcs.Task;

                return ConvertMessageToResult(message);
            }
            catch (ObjectDisposedException odex)
            {
                return CortexResult<JObject>.Fail(new ModelsCortexError(CortexErrorCode.CortexError, $"local_error=InvalidState detail={odex.Message}"));
            }
            catch (Exception ex)
            {
                // Fail-fast: unexpected exceptions (protocol violations, JSON parse errors, etc.)
                // should surface immediately rather than being silently converted into CortexResult.
                CortexLog.Error(Tag, () => $"SendRequestResultAsync threw: {ex.Message}", ex);
                throw;
            }
        }

        private static CortexResult<JObject> ConvertMessageToResult(JObject message)
        {
            if (message == null)
                throw new ArgumentNullException(nameof(message));

            static string RequireRequestId(JObject msg)
            {
                var rid = msg["requestId"]?.ToString();
                if (string.IsNullOrWhiteSpace(rid))
                    throw new JsonException("Cortex envelope is missing a non-empty 'requestId'.");
                return rid;
            }

            // Error envelopes use { error: { code, message, data? }, requestId }.
            if (message["error"] is JObject err)
            {
                // requestId still required for correlation.
                var rid = RequireRequestId(message);

                // Keep the raw error object as-is (old behavior) so call sites can inspect it.
                // Do not attempt to deserialize it into a model.
                var rawMsg = err["message"]?.ToString() ?? string.Empty;
                var rawCode = err["code"]?.Value<int?>();
                var internalCode = err["internalCode"]?.Value<int?>();
                var label = err["label"]?.ToString();

                var error = new ModelsCortexError(
                    CortexErrorCode.CortexError,
                    string.IsNullOrWhiteSpace(rawMsg) ? $"requestId={rid}" : $"requestId={rid} message={rawMsg}",
                    rawCortexCode: rawCode,
                    internalCode: internalCode,
                    label: label);

                return CortexResult<JObject>.Fail(error, err);
            }

            if (message["result"] == null)
            {
                // Fail-fast: a non-error envelope without `result` is a protocol violation.
                var rid = RequireRequestId(message);
                throw new JsonException($"Cortex envelope missing 'result' (and no 'error'). requestId={rid}");
            }

            try
            {
                // This wrapper intentionally standardizes on JObject results.
                // If Cortex returns a non-object JSON token, this throws (fail-fast).
                var data = message["result"]!.ToObject<JObject>();
                return CortexResult<JObject>.Success(data);
            }
            catch (Exception ex)
            {
                // Fail-fast: parsing into the requested type should never silently downgrade to UnknownError.
                // If this happens, Cortex returned an unexpected payload shape.
                var rid = RequireRequestId(message);
                throw new JsonException($"Cortex result parse failed. requestId={rid} error={ex.Message}", ex);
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
                    var looksLikeResponseEnvelope = message["result"] != null
                        || message["error"] != null
                        || message["progress"] != null;

                    if (isEventMessage)
                    {
                        if (TryParseV5Event(message, out var apiEvent))
                        {
                            CortexLog.Info(Tag, () => $"rx event: code={apiEvent.Code} label={apiEvent.Label} data={PreviewOneLine(apiEvent.Data)}");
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

                        // Fail-fast: a response-like envelope without requestId will break correlation and
                        // can lead to silent timeouts and wrong app state.
                        if (looksLikeResponseEnvelope)
                            throw new JsonException($"Cortex response envelope missing/invalid requestId. msg={PreviewOneLine(message)}");

                        CortexLog.Warn(Tag, () => $"rx message without requestId: msg={PreviewOneLine(message)}");
                    }
                    return;
                }

            // Progress packets should NOT complete the pending request.
            // They are optional and only routed to the per-request callback.
            if (message["progress"] != null)
            {
                if (!(message["progress"] is JObject progressObj))
                    throw new JsonException($"Progress payload must be an object. msg={PreviewOneLine(message)}");

                if (_pending.TryGetValue(requestId.Value, out var pendingRequest))
                {
                    CortexLog.Info(Tag, () => $"rx progress: requestId={requestId.Value} method={pendingRequest.Method} progress={PreviewOneLine(progressObj)}");

                    if (pendingRequest.OnProgress != null)
                    {
                        try
                        {
                            // Emit only the progress object (per V5 design).
                            pendingRequest.OnProgress(progressObj);
                        }
                        catch (Exception ex)
                        {
                            CortexLog.Warn(Tag, () => $"progress callback threw: requestId={requestId.Value} error={ex.Message}");
                        }
                    }

                    return;
                }

                // Orphan progress
                CortexLog.Warn(Tag, () => $"rx orphan progress (no pending request): requestId={requestId.Value} progress={PreviewOneLine(progressObj)}");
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
            catch (JsonException jex)
            {
                CortexLog.Error(Tag, () => $"OnMessageReceived protocol/JSON violation: {jex.Message}", jex);
                throw;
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

            apiEvent = new ApiEvent(code, label, dataObj);
            return true;
        }

        private void EmitEventByCode(ApiEvent e)
        {
            // Route by numeric code. The enum above is intentionally non-exhaustive.
            switch (e.Code)
            {
                case 104: Event104_HeadsetConnected?.Invoke(this, e); break;
                default: break;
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