using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core
{
    public abstract class CortexConnectionBase : ICortexConnection
    {
        public event EventHandler<JToken>? MessageReceived;
        public event EventHandler<JToken>? LogReceived;
        public event EventHandler<bool>? Started;

        protected bool IsStarted { get; private set; }

        protected void SetStarted(bool started)
        {
            IsStarted = started;
            Started?.Invoke(this, started);
        }

        protected void ResetStarted() => IsStarted = false;

        protected void EmitMessage(JToken message) => MessageReceived?.Invoke(this, message);

        protected void EmitLog(JToken log) => LogReceived?.Invoke(this, log);

        protected static JToken ParseJsonOrString(string text)
        {
            if (string.IsNullOrEmpty(text)) return JValue.CreateString(string.Empty);

            try
            {
                return JToken.Parse(text);
            }
            catch
            {
                return JValue.CreateString(text);
            }
        }

        protected static string ToCompactJson(JToken token) => token.ToString(Formatting.None);

        public abstract bool Init(object? context = null);

        public abstract void Send(JToken request);

        public abstract void Close();

        public void Dispose() => Close();
    }
}
