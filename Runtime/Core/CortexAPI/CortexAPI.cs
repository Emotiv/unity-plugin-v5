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
    public class CortexAPI : IDisposable
    {
        private const string Tag = "[CortexAPI]";

        private readonly ICortexClient _client;
        private int _requestCounter;

        private readonly ConcurrentDictionary<int, TaskCompletionSource<JObject>> _pendingRequests
            = new ConcurrentDictionary<int, TaskCompletionSource<JObject>>();

        private readonly ConcurrentDictionary<int, string> _pendingMethods
            = new ConcurrentDictionary<int, string>();

        public event EventHandler<JObject>? ProgressReceived;
        public event EventHandler<JObject>? ResultReceived;
        public event EventHandler<JObject>? ErrorReceived;
        public event EventHandler<JObject>? EventMessageReceived;
        public event EventHandler<JObject>? UnmatchedMessageReceived;

        private bool _disposed;

        public CortexAPI(ICortexClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _client.MessageReceived += OnMessageReceived;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            _client.MessageReceived -= OnMessageReceived;

            foreach (var pending in _pendingRequests.Values)
            {
                pending.TrySetException(new ObjectDisposedException(nameof(CortexAPI)));
            }

            _pendingRequests.Clear();
            _pendingMethods.Clear();
        }

        public Task<JObject> SendRequestAsync(string method, JObject? parameters = null)
            => SendRequestAsync(method, parameters, timeout: null, cancellationToken: default);

        public Task<CortexResult<JObject>> SendRequestResultAsync(string method, JObject? parameters = null)
            => SendRequestResultAsync(method, parameters, timeout: null, cancellationToken: default);

        public async Task<CortexResult<JObject>> SendRequestResultAsync(
            string method,
            JObject? parameters,
            TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            var raw = await SendRequestResultAsync<JObject>(method, parameters, timeout, cancellationToken);
            return raw;
        }

        public Task<CortexResult<T>> SendRequestResultAsync<T>(string method, JObject? parameters = null)
            => SendRequestResultAsync<T>(method, parameters, timeout: null, cancellationToken: default);

        public async Task<CortexResult<T>> SendRequestResultAsync<T>(
            string method,
            JObject? parameters,
            TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            try
            {
                var message = await SendRequestAsync(method, parameters, timeout, cancellationToken);
                return ConvertMessageToResult<T>(message);
            }
            catch (OperationCanceledException)
            {
                return CortexResult<T>.Fail(CortexErrorCode.Canceled, "Operation canceled.");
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

        public Task<JObject> SendRequestAsync(
            string method,
            JObject? parameters,
            TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CortexAPI));

            if (string.IsNullOrWhiteSpace(method))
                throw new ArgumentException("Method cannot be null/empty.", nameof(method));

            if (timeout.HasValue && timeout.Value <= TimeSpan.Zero)
                throw new TimeoutException("CortexApi request timed out immediately.");

            var requestId = Interlocked.Increment(ref _requestCounter);

            var request = new JObject
            {
                ["requestId"] = requestId.ToString(),
                ["method"] = method,
            };

            if (parameters != null)
            {
                request["parameters"] = parameters;
            }

            var tcs = new TaskCompletionSource<JObject>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _pendingRequests[requestId] = tcs;
            _pendingMethods[requestId] = method;

            try
            {
                _client.Send(request);
            }
            catch
            {
                _pendingRequests.TryRemove(requestId, out _);
                _pendingMethods.TryRemove(requestId, out _);
                throw;
            }

            if (timeout == null && !cancellationToken.CanBeCanceled)
                return tcs.Task;

            return WaitForResponseAsync(requestId, tcs, timeout, cancellationToken);
        }

        private static CortexResult<T> ConvertMessageToResult<T>(JObject message)
        {
            if (message == null)
                return CortexResult<T>.Fail(CortexErrorCode.UnknownError, "Message is null.");

            if (message["error"] is JObject err)
            {
                var code = err["code"]?.ToString();
                var msg = err["message"]?.ToString();
                var rid = message["requestId"]?.ToString();

                var detail = $"requestId={rid ?? string.Empty} code={code ?? string.Empty} message={msg ?? string.Empty}";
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
            TimeSpan? timeout,
            CancellationToken cancellationToken)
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
                if (!cancellationToken.CanBeCanceled)
                {
                    if (timeoutTask == null)
                        return await tcs.Task;

                    var winner = await Task.WhenAny(tcs.Task, timeoutTask);

                    if (winner == tcs.Task || tcs.Task.IsCompleted)
                        return await tcs.Task;

                    _pendingRequests.TryRemove(requestId, out _);
                    _pendingMethods.TryRemove(requestId, out _);
                    throw new TimeoutException($"CortexAPI request timed out. requestId={requestId}");
                }

                var cancelTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                using var reg = cancellationToken.Register(() => cancelTcs.TrySetResult(true));

                Task winnerTask;

                if (timeoutTask != null)
                    winnerTask = await Task.WhenAny(tcs.Task, timeoutTask, cancelTcs.Task);
                else
                    winnerTask = await Task.WhenAny(tcs.Task, cancelTcs.Task);

                if (winnerTask == tcs.Task || tcs.Task.IsCompleted)
                    return await tcs.Task;

                _pendingRequests.TryRemove(requestId, out _);
                _pendingMethods.TryRemove(requestId, out _);

                if (winnerTask == cancelTcs.Task)
                    throw new OperationCanceledException(cancellationToken);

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
            if (_disposed)
                return;

            if (message == null)
                return;

            var isEventMessage = message["eventCode"] != null;

            var requestId = TryGetIntId(message["requestId"]);

            // Unsolicited push/event message (no correlating request id)
            if (!requestId.HasValue)
            {
                if (isEventMessage)
                {
                    CortexLog.Info(Tag, () => $"rx event message: eventCode={message["eventCode"]} msg={PreviewOneLine(message)}");
                    EventMessageReceived?.Invoke(this, message);
                    return;
                }
                else
                {
                    CortexLog.Warn(Tag, () => $"rx message without requestId: msg={PreviewOneLine(message)}");
                }

                UnmatchedMessageReceived?.Invoke(this, message);
                return;
            }

            // Progress message should NOT complete the pending request.
            if (message["progress"] != null)
            {
                if (_pendingRequests.ContainsKey(requestId.Value))
                {
                    _pendingMethods.TryGetValue(requestId.Value, out var method);
                    CortexLog.Info(Tag, () => $"rx progress: requestId={requestId.Value} method={method ?? string.Empty} progress={message["progress"]} msg={PreviewOneLine(message)}");
                    ProgressReceived?.Invoke(this, message);
                    return;
                }

                // Orphan progress
                CortexLog.Warn(Tag, () => $"rx orphan progress (no pending request): requestId={requestId.Value} progress={message["progress"]} msg={PreviewOneLine(message)}");
                UnmatchedMessageReceived?.Invoke(this, message);
                return;
            }

            // Final response (result or error) completes the pending request.
            if (_pendingRequests.TryRemove(requestId.Value, out var tcs))
            {
                _pendingMethods.TryRemove(requestId.Value, out var method);
                if (message["error"] != null)
                {
                    var err = message["error"];
                    CortexLog.Error(Tag, () => $"rx error: requestId={requestId.Value} method={method ?? string.Empty} code={err?["code"]} message={err?["message"]} msg={PreviewOneLine(message)}");
                    ErrorReceived?.Invoke(this, message);
                }
                else if (message["result"] != null)
                {
                    CortexLog.Info(Tag, () => $"rx result: requestId={requestId.Value} method={method ?? string.Empty} msg={PreviewOneLine(message)}");
                    ResultReceived?.Invoke(this, message);
                }
                else
                {
                    CortexLog.Warn(Tag, () => $"rx final response without result/error: requestId={requestId.Value} method={method ?? string.Empty} msg={PreviewOneLine(message)}");
                    UnmatchedMessageReceived?.Invoke(this, message);
                }

                tcs.TrySetResult(message);
                return;
            }

            // Orphan final response
            CortexLog.Warn(Tag, () => $"rx orphan final response (no pending request): requestId={requestId.Value} msg={PreviewOneLine(message)}");
            UnmatchedMessageReceived?.Invoke(this, message);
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

        private static int? TryGetIntId(JToken? token)
        {
            if (token == null)
                return null;

            if (token.Type == JTokenType.Integer)
                return token.Value<int>();

            if (token.Type == JTokenType.String && int.TryParse(token.Value<string>(), out var parsed))
                return parsed;

            return null;
        }
    }
}