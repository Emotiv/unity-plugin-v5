using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core
{
    public class CortexApi : IDisposable
    {
        private readonly ICortexClient _client;
        private int _requestCounter;

        private readonly ConcurrentDictionary<int, TaskCompletionSource<JObject>> _pendingRequests
            = new ConcurrentDictionary<int, TaskCompletionSource<JObject>>();

        public event EventHandler<JObject>? UnmatchedMessageReceived;

        public CortexApi(ICortexClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _client.MessageReceived += OnMessageReceived;
        }

        public void Dispose()
        {
            _client.MessageReceived -= OnMessageReceived;

            foreach (var pending in _pendingRequests.Values)
            {
                pending.TrySetException(new ObjectDisposedException(nameof(CortexApi)));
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
                throw new TimeoutException("CortexApi request timed out immediately.");

            var requestId = Interlocked.Increment(ref _requestCounter);

            var request = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = requestId,
                ["method"] = method
            };

            if (parameters != null)
                request["params"] = parameters;

            var tcs = new TaskCompletionSource<JObject>(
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
                    throw new TimeoutException($"CortexApi request timed out. id={requestId}");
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

                throw new TimeoutException($"CortexApi request timed out. id={requestId}");
            }
            finally
            {
                if (timeoutCts != null)
                {
                    // Ensure the timeout timer is canceled and disposed as soon as we're done.
                    timeoutCts.Cancel();
                    timeoutCts.Dispose();
                }
            }
        }

        private void OnMessageReceived(object? sender, JObject message)
        {
            if (message == null) return;

            var idToken = message["id"];
            int? id = null;

            if (idToken != null)
            {
                if (idToken.Type == JTokenType.Integer)
                    id = idToken.Value<int>();
                else if (idToken.Type == JTokenType.String &&
                         int.TryParse(idToken.Value<string>(), out var parsed))
                    id = parsed;
            }

            if (!id.HasValue)
            {
                var requestIdToken = message["requestId"];

                if (requestIdToken != null)
                {
                    if (requestIdToken.Type == JTokenType.Integer)
                        id = requestIdToken.Value<int>();
                    else if (requestIdToken.Type == JTokenType.String &&
                             int.TryParse(requestIdToken.Value<string>(), out var parsed))
                        id = parsed;
                }
            }

            if (id.HasValue && _pendingRequests.TryRemove(id.Value, out var tcs))
            {
                tcs.TrySetResult(message);
                return;
            }

            UnmatchedMessageReceived?.Invoke(this, message);
        }
    }

    [Obsolete("Use CortexApi instead.")]
    public sealed class CortexAPI : CortexApi
    {
        public CortexAPI(ICortexClient client) : base(client) { }
    }
}