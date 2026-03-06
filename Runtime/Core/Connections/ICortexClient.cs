using System;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core
{
    public interface ICortexClient : IDisposable
    {
        /// <summary>
        /// Raised when the native layer delivers a Cortex message.
        /// This is typically a JSON-RPC response, stream packet, or warning payload.
        /// 
        /// Expected usage:
        /// - Forward this payload to the higher-level Cortex client/dispatcher that parses and routes messages.
        /// - SDK normalizes payloads to JSON objects. If parsing fails or the payload is not a JSON object,
        ///   it will be wrapped as an object with a "raw" field.
        /// </summary>
        event EventHandler<JObject>? MessageReceived;

        /// <summary>
        /// Raised when the native layer emits diagnostic logs.
        /// 
        /// Expected usage:
        /// - Treat as optional debug/telemetry.
        /// - Do not use this as the authoritative signal for app state; use <see cref="Started" /> and
        ///   the actual Cortex messages instead.
        /// - SDK normalizes payloads to JSON objects. If parsing fails, payload is wrapped as { "raw": "..." }.
        /// </summary>
        event EventHandler<JObject>? LogReceived;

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
        /// - Android: expects an <see cref="UnityEngine.AndroidJavaObject"/> Activity in <paramref name="context"/>.
        /// - iOS: context ignored.
        /// - EmbeddedDesktop: context ignored.
        /// Returns false when the client is not available or context is invalid.
        /// </summary>
        bool Init(object? context = null);

        void Send(JObject request);
        void Close();
    }
}
