using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core;
using EmotivUnityPlugin.Core.Logging; // TODO (Someone): replace by Emotiv.Cortex.Core.Logging 
using Emotiv.Cortex.Models;

namespace Emotiv.Cortex.Core
{
    /// <summary>
    /// Cortex Api request/response correlator on top of <see cref="ICortexClient"/>.
    /// This type manages the transport lifecycle internally:
    /// - Create platform client
    /// - Init transport
    /// - Wait for Started=true before sending the first request
    /// </summary>
    public class CortexApi : IDisposable
    {
        private const string Tag = "[CortexApi]";

        private sealed class PendingRequest
        {
            // Completes with the *final* envelope for this requestId (result or error).
            // Progress packets do not complete this TCS.
            public TaskCompletionSource<JObject> Completion { get; }

            // Optional per-request progress callback.
            // Only APIs that emit `progress` should pass this callback.
            public Action<ApiProgress>? OnProgress { get; }

            public PendingRequest(TaskCompletionSource<JObject> completion, Action<ApiProgress>? onProgress)
            {
                Completion = completion ?? throw new ArgumentNullException(nameof(completion));
                OnProgress = onProgress;
            }
        }

        private readonly ICortexClient _client;

        // Transport start status from ICortexClient.Started.
        // - true: native bridge is up and we can begin sending.
        // - false: init failed.
        private readonly TaskCompletionSource<bool> _startedTcs
            = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Readiness gate exposed by CortexApi.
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

        // Generic event hook for any Cortex `{ event: ... }` packet.
        public event EventHandler<ApiEvent>? ApiEventReceived;

        // Forwarded transport/native logs from the underlying ICortexClient.
        public event EventHandler<JObject>? LogReceived;

        private bool _disposed;

        /// <summary>
        /// Convenience constructor: CortexApi manages the full transport lifecycle.
        /// It creates the platform <see cref="ICortexClient"/>, calls <c>Init()</c>, and waits for <c>Started=true</c>
        /// automatically before sending the first request.
        /// </summary>
        public CortexApi()
        {
            _client = CortexClientFactory.Create();
            InitializeAndStartClient();
        }

        private void InitializeAndStartClient()
        {
            // Subscribe before Init so we don't miss Started / early packets.
            _client.Started += OnClientStarted;
            _client.MessageReceived += OnMessageReceived;
            _client.LogReceived += OnClientLogReceived;

            CortexLog.Info(Tag, () => "subscribed to Started/MessageReceived/LogReceived");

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
                _cortexStartedTcs.TrySetResult(false);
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
            _client.LogReceived -= OnClientLogReceived;

            try { _client.Started -= OnClientStarted; } catch { /* ignore */ }

            foreach (var pending in _pending.Values)
            {
                // Unblock any awaiting callers.
                pending.Completion.TrySetException(new ObjectDisposedException(nameof(CortexApi)));
            }

            _pending.Clear();

            try { _client.Close(); } catch { /* ignore */ }
            try { _client.Dispose(); } catch { /* ignore */ }
        }

        private Task<bool> WaitForStartedAsync() => _startedTcs.Task;

        /// <summary>
        /// Send a single Cortex request and await the final response envelope.
        /// </summary>
        /// <remarks>
        /// Error semantics in this wrapper:
        /// - Cortex returned an <c>{ error: ... }</c> envelope.
        /// - Local wrapper/transport failures are surfaced as <see cref="ApiError"/> (raw cortex code + message).
        /// - Protocol violations (missing requestId/result) and result deserialization failures throw (fail-fast).
        /// </remarks>
        public async Task<CortexResponse<JObject>> SendRequestResultAsync(
            string method,
            JObject? parameters = null,
            Action<ApiProgress>? onProgress = null)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CortexApi));

            // Transport lifecycle guard:
            // CortexConnectionBase drops requests until its native client handle is created.
            // If we send too early, the request is lost and the caller will await forever.
            var startedOk = await WaitForStartedAsync();
            if (!startedOk)
            {
                CortexLog.Warn(Tag, () => "Cortex transport failed to start (Started=false). Request will not be sent.");

                // Do not return a synthetic CortexResponse here.
                // If we proceed to Send() anyway, the request may be dropped and the caller may await forever.
                throw new InvalidOperationException("Cortex transport failed to start (Started=false). label=transport.start_failed");
            }

            CortexLog.Info(Tag, () => $"Start send: method={method} params={(parameters == null ? "<none>" : parameters.ToString(Formatting.None))}");

            // requestId must be unique per request; used for correlating responses.
            var requestId = Interlocked.Increment(ref _requestCounter);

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

            var tcs = new TaskCompletionSource<JObject>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            // Insert into the pending map BEFORE sending, so we can catch fast responses.
            _pending[requestId] = new PendingRequest(tcs, onProgress);

            _client.Send(request);

            var message = await tcs.Task;

            return ConvertMessageToResult(message);
        }

        private static CortexResponse<JObject> ConvertMessageToResult(JObject message)
        {
            if (message == null)
                throw new ArgumentNullException(nameof(message));

            var rid = message["requestId"]?.ToString();
            if (string.IsNullOrWhiteSpace(rid))
                throw new JsonException("Cortex envelope is missing a non-empty 'requestId'.");

            // Error envelopes use { error: { code, message, data? }, requestId }.
            if (message["error"] is JObject err)
            {

                ApiError error = err.ToObject<ApiError>()
                        ?? throw new JsonException("Cortex error payload parsed to null.");

                return CortexResponse<JObject>.Fail(error);
            }

            if (message["result"] == null)
            {
                // Fail-fast: a non-error envelope without `result` is a protocol violation.
                throw new JsonException($"Cortex envelope missing 'result' (and no 'error'). requestId={rid}");
            }

            // This wrapper intentionally standardizes on JObject results.
            // If Cortex returns a non-object JSON token, this throws (fail-fast).
            var data = message["result"]!.ToObject<JObject>();
            return CortexResponse<JObject>.Success(data);
        }

        private void OnClientLogReceived(object? sender, JObject log)
        {
            if (_disposed || log == null)
                return;

            LogReceived?.Invoke(this, log);
        }

        private void OnMessageReceived(object? sender, JObject message)
        {
            if (_disposed || message == null)
                return;

            CortexLog.Info(Tag, () => $"Receive: msg={PreviewOneLine(message)}");

            if (message["event"] != null)
            {
                var apiEvent = message["event"]!.ToObject<ApiEvent>()
                    ?? throw new JsonException($"ApiEvent parse returned null. msg={PreviewOneLine(message)}");
                ApiEventReceived?.Invoke(this, apiEvent);
                return;
            }

            // All non-event messages (results/errors/progress) must have a requestId for correlation.
            var requestIdText = message["requestId"]?.ToString();
            if (string.IsNullOrWhiteSpace(requestIdText) || !int.TryParse(requestIdText, out var requestId))
                throw new JsonException($"Cortex non-event message missing/invalid requestId. msg={PreviewOneLine(message)}");

            // Progress packets should NOT complete the pending request.
            // They are optional and only routed to the per-request callback.
            if (message["progress"] != null)
            {
                var progressObj = message["progress"] as JObject
                    ?? throw new JsonException($"Progress payload must be an object. msg={PreviewOneLine(message)}");

                if (_pending.TryGetValue(requestId, out var pendingRequest))
                {
                    if (pendingRequest.OnProgress != null)
                    {
                        var progress = progressObj.ToObject<ApiProgress>() ?? new ApiProgress();
                        pendingRequest.OnProgress(progress);
                    }
                }
                else
                {
                    CortexLog.Warn(Tag, () => $"rx orphan progress (no pending request): requestId={requestId} progress={PreviewOneLine(progressObj)}");
                }
                return;
            }

            // Non-progress response completes the pending request (single-response model).
            if (_pending.TryRemove(requestId, out var pendingToComplete))
            {
                pendingToComplete.Completion.TrySetResult(message);
                return;
            }

            CortexLog.Warn(Tag, () => $"rx orphan response (no pending request): requestId={requestId} msg={PreviewOneLine(message)}");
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