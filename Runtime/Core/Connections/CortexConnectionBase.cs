using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core
{
    public abstract class CortexConnectionBase : ICortexClient
    {
        public event EventHandler<JObject>? MessageReceived;
        public event EventHandler<JObject>? LogReceived;
        public event EventHandler<bool>? Started;

        protected bool IsStarted { get; private set; }

        protected void SetStarted(bool started)
        {
            IsStarted = started;
            Started?.Invoke(this, started);
        }

        protected void ResetStarted() => IsStarted = false;

        protected void EmitMessage(JObject message) => MessageReceived?.Invoke(this, message);

        protected void EmitLog(JObject log) => LogReceived?.Invoke(this, log);

        protected static JObject WrapRawText(string text, string fieldName = "raw")
        {
            return new JObject { [fieldName] = text ?? string.Empty };
        }

        /// <summary>
        /// Parses a JSON object payload. Throws when the payload is not valid JSON or not a JSON object.
        /// </summary>
        protected static JObject ParseJsonObjectOrThrow(string text, string payloadName = "payload")
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new FormatException($"{payloadName} is empty.");
            }

            JToken token;
            try
            {
                token = JToken.Parse(text);
            }
            catch (Exception ex)
            {
                throw new FormatException($"{payloadName} is not valid JSON.", ex);
            }

            if (token is JObject obj) return obj;
            throw new FormatException($"{payloadName} must be a JSON object.");
        }

        protected static string StringFromObject(JObject obj) => obj.ToString(Formatting.None);

        public abstract bool Init(object? context = null);

        public abstract void Send(JObject request);

        public abstract void Close();

        public void Dispose() => Close();
    }
}
