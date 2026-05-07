using System;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.Internal
{
    public interface ICortexClient : IDisposable
    {
        /// <summary>
        /// Raised when the native layer delivers a Cortex message.
        /// This is typically a JSON-RPC response, stream packet, or warning payload.
        /// 
        /// Expected usage:
        /// - Forward this payload to the higher-level Cortex client/dispatcher that parses and routes messages.
        /// - SDK normalizes payloads to JSON objects. If parsing fails or the payload is not a JSON object.
        /// </summary>
        event EventHandler<JObject>? MessageReceived;

        /// <summary>
        /// Raised when the native bridge publishes diagnostic log text.
        /// 
        /// Expected usage:
        /// - Use for debugging, analytics, or support traces.
        /// - Log content is informational and can be noisy or platform-specific.
        /// - Do not drive app workflow from this event; rely on <see cref="Started" /> and
        ///   <see cref="MessageReceived" /> for runtime state and protocol handling.
        /// </summary>
        event EventHandler<string>? LogReceived;

        /// <summary>
        /// Raised when the underlying native bridge has started (or failed to start).
        /// 
        /// Expected usage:
        /// - When true: the app can begin sending requests.
        /// - When false: initialization failed; the app should not send requests and should surface an error/retry.
        /// </summary>
        event EventHandler<bool>? Started;

        /// <summary>
        /// Initialize the platform client.
        /// Returns false when the client is not available.
        /// </summary>
        bool Init();

        void Send(JObject request);
        void Close();
    }
}
