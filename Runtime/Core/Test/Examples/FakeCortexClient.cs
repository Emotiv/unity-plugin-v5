using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core.V5.Examples
{
    /// <summary>
    /// Minimal in-memory ICortexClient implementation for deterministic message routing tests.
    /// </summary>
    public sealed class FakeCortexClient : ICortexClient
    {
        public event EventHandler<JObject>? MessageReceived;
        public event EventHandler<JObject>? LogReceived;
        public event EventHandler<bool>? Started;

        public Func<JObject, Task>? OnSendAsync;

        private bool _disposed;

        public bool Init(object? context = null)
        {
            Started?.Invoke(this, true);
            return true;
        }

        public void Send(JObject request)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FakeCortexClient));
            if (request == null) throw new ArgumentNullException(nameof(request));

            LogReceived?.Invoke(this, new JObject
            {
                ["tag"] = "FakeCortexClient",
                ["message"] = $"tx => {request}"
            });

            var handler = OnSendAsync;
            if (handler == null) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await handler(request);
                }
                catch (Exception ex)
                {
                    LogReceived?.Invoke(this, new JObject
                    {
                        ["tag"] = "FakeCortexClient",
                        ["message"] = $"OnSendAsync threw: {ex.Message}",
                        ["exception"] = ex.ToString()
                    });
                }
            });
        }

        public void Close()
        {
            // no-op
        }

        public void EmitMessage(JObject message)
        {
            if (_disposed) return;
            MessageReceived?.Invoke(this, message);
        }

        public void EmitLog(string message)
        {
            if (_disposed) return;
            LogReceived?.Invoke(this, new JObject
            {
                ["tag"] = "FakeCortexClient",
                ["message"] = message
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Close();
        }
    }
}
