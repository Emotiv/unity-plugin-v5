using System;

namespace EmotivUnityPlugin.Core
{
    public interface ICortexConnection : IDisposable
    {
        CortexPlatform Platform { get; }

        event EventHandler<string>? MessageReceived;
        event EventHandler<string>? LogReceived;
        event EventHandler<bool>? Started;

        /// <summary>
        /// Initialize the platform connection.
        /// - Android: expects an <see cref="UnityEngine.AndroidJavaObject"/> Activity in <paramref name="context"/>.
        /// - iOS: context ignored.
        /// - EmbeddedDesktop: context ignored.
        /// Returns false when the connection is not available or context is invalid.
        /// </summary>
        bool Init(object? context = null);
        void Send(string request);
        void Close();
    }
}
