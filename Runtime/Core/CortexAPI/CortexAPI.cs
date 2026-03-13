using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    public class CortexAPI : IDisposable
    {
        private const string Tag = "[CortexAPI]";

        private readonly ICortexClient _client;
        private int _requestCounter;
        private readonly object _syncRoot = new object();

        private readonly ConcurrentDictionary<int, TaskCompletionSource<JObject>> _pendingRequests
            = new ConcurrentDictionary<int, TaskCompletionSource<JObject>>();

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
            lock (_syncRoot)
            {
                if (_disposed)
                    return;

                _disposed = true;
            }

            _client.MessageReceived -= OnMessageReceived;

            foreach (var pending in _pendingRequests.Values)
            {
                pending.TrySetException(new ObjectDisposedException(nameof(CortexAPI)));
            }

            _pendingRequests.Clear();
        }

        public Task<JObject> SendRequestAsync(string method, JObject? parameters = null)
            => SendRequestAsync(method, parameters, timeout: null, cancellationToken: default);

        public Task<JObject> SendRequestAsync(
            string method,
            JObject? parameters,
            TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(method))
                throw new ArgumentException("Method cannot be null/empty.", nameof(method));

            if (timeout.HasValue && timeout.Value <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be greater than TimeSpan.Zero for CortexAPI requests.");

            int requestId;
            TaskCompletionSource<JObject> tcs;
            JObject request;

            lock (_syncRoot)
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(CortexAPI));

                requestId = Interlocked.Increment(ref _requestCounter);

                request = new JObject
                {
                    ["requestId"] = requestId.ToString(),
                    ["method"] = method,
                };

                if (parameters != null)
                {
                    request["parameters"] = parameters;
                }

                tcs = new TaskCompletionSource<JObject>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                _pendingRequests[requestId] = tcs;

                try
                {
                    _client.Send(request);
                }
                catch
                {
                    _pendingRequests.TryRemove(requestId, out _);
                    throw;
                }
            }

            if (timeout == null && !cancellationToken.CanBeCanceled)
                return tcs.Task;

            return WaitForResponseAsync(requestId, tcs, timeout, cancellationToken);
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
            if (Volatile.Read(ref _disposed))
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
                    SafeInvoke(EventMessageReceived, message, nameof(EventMessageReceived));
                    // Event messages are routed via EventMessageReceived; do not also treat them as unmatched.
                    return;
                }

                CortexLog.Warn(Tag, () => $"rx message without requestId: msg={PreviewOneLine(message)}");
                SafeInvoke(UnmatchedMessageReceived, message, nameof(UnmatchedMessageReceived));
                return;
            }

            // Progress message should NOT complete the pending request.
            if (message["progress"] != null)
            {
                if (_pendingRequests.TryGetValue(requestId.Value, out _))
                {
                    CortexLog.Info(Tag, () => $"rx progress: requestId={requestId.Value} progress={message["progress"]} msg={PreviewOneLine(message)}");
                    SafeInvoke(ProgressReceived, message, nameof(ProgressReceived));
                    return;
                }

                // Orphan progress
                CortexLog.Warn(Tag, () => $"rx orphan progress (no pending request): requestId={requestId.Value} progress={message["progress"]} msg={PreviewOneLine(message)}");
                SafeInvoke(UnmatchedMessageReceived, message, nameof(UnmatchedMessageReceived));
                return;
            }

            // Final response (result or error) completes the pending request.
            if (_pendingRequests.TryRemove(requestId.Value, out var tcs))
            {
                if (message["error"] != null)
                {
                    var err = message["error"];
                    CortexLog.Error(Tag, () => $"rx error: requestId={requestId.Value} code={err?["code"]} message={err?["message"]} msg={PreviewOneLine(message)}");
                    // Preserve existing behavior: complete the task with the error payload.
                    tcs.TrySetResult(message);
                    SafeInvoke(ErrorReceived, message, nameof(ErrorReceived));
                }
                else if (message["result"] != null)
                {
                    CortexLog.Info(Tag, () => $"rx result: requestId={requestId.Value} msg={PreviewOneLine(message)}");
                    tcs.TrySetResult(message);
                    SafeInvoke(ResultReceived, message, nameof(ResultReceived));
                }
                else
                {
                    CortexLog.Warn(Tag, () => $"rx final response without result/error: requestId={requestId.Value} msg={PreviewOneLine(message)}");
                    // Signal failure instead of treating this as a successful completion.
                    tcs.TrySetException(new InvalidOperationException(
                        $"Final response missing 'result' and 'error' for requestId={requestId.Value}."));
                    SafeInvoke(UnmatchedMessageReceived, message, nameof(UnmatchedMessageReceived));
                }
                return;
            }

            // Orphan final response
            CortexLog.Warn(Tag, () => $"rx orphan final response (no pending request): requestId={requestId.Value} msg={PreviewOneLine(message)}");
            SafeInvoke(UnmatchedMessageReceived, message, nameof(UnmatchedMessageReceived));
        }

        private void SafeInvoke(EventHandler<JObject>? handler, JObject message, string handlerName)
        {
            if (handler == null)
                return;

            try
            {
                handler(this, message);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"Exception in {handlerName} handler: {ex}");
            }
        }

        /// <summary>
        /// Returns a single-line preview of the given JSON object, capped at <paramref name="maxLen"/> characters.
        /// Uses a capped writer to avoid allocating very large strings for large payloads.
        /// </summary>
        private static string PreviewOneLine(JObject obj, int maxLen = 400)
        {
            if (obj == null) return string.Empty;
            if (maxLen <= 0) return string.Empty;

            var writer = new CappedStringWriter(maxLen);
            using (var jsonWriter = new JsonTextWriter(writer) { Formatting = Formatting.None })
            {
                obj.WriteTo(jsonWriter);
            }

            var text = writer.ToString();
            if (string.IsNullOrEmpty(text)) return string.Empty;

            if (writer.IsTruncated)
            {
                text += "...";
            }

            return text
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        /// <summary>
        /// A StringWriter that caps the output length at a given maximum number of characters.
        /// Once the cap is reached, further writes are ignored and <see cref="IsTruncated"/> is set.
        /// </summary>
        private sealed class CappedStringWriter : StringWriter
        {
            private readonly int _maxLen;
            public bool IsTruncated { get; private set; }

            public CappedStringWriter(int maxLen)
            {
                _maxLen = maxLen;
            }

            public override void Write(char value)
            {
                if (GetStringBuilder().Length >= _maxLen)
                {
                    IsTruncated = true;
                    return;
                }

                base.Write(value);
            }

            public override void Write(char[] buffer, int index, int count)
            {
                if (buffer == null || count <= 0)
                    return;

                var sb = GetStringBuilder();
                var remaining = _maxLen - sb.Length;
                if (remaining <= 0)
                {
                    IsTruncated = true;
                    return;
                }

                if (count > remaining)
                {
                    base.Write(buffer, index, remaining);
                    IsTruncated = true;
                }
                else
                {
                    base.Write(buffer, index, count);
                }
            }

            public override void Write(string? value)
            {
                if (string.IsNullOrEmpty(value))
                    return;

                var sb = GetStringBuilder();
                var remaining = _maxLen - sb.Length;
                if (remaining <= 0)
                {
                    IsTruncated = true;
                    return;
                }

                if (value.Length > remaining)
                {
                    base.Write(value.Substring(0, remaining));
                    IsTruncated = true;
                }
                else
                {
                    base.Write(value);
                }
            }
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