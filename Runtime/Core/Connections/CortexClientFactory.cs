using System;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Factory to create platform-specific <see cref="ICortexClient"/> implementations.
    /// 
    /// Notes:
    /// - Android clients still require an Android Activity passed later to <see cref="ICortexClient.Init"/>.
    /// - This factory does not initialize the client; it only constructs the instance.
    /// </summary>
    public static class CortexClientFactory
    {
        private static readonly object LoggingLock = new object();
        private static bool _loggingConfigured;

        /// <summary>
        /// Default SDK log level applied on first <see cref="Create()"/>.
        /// - <see cref="CortexLogLevel.Warning"/> (default): quiet (recommended for production)
        /// - <see cref="CortexLogLevel.Info"/>: verbose debugging
        /// - <see cref="CortexLogLevel.Error"/>: errors only
        /// </summary>
        public static CortexLogLevel DefaultLogLevel { get; set; } = CortexLogLevel.Info;

        /// <summary>
        /// Optional custom logger sink. If null, keeps the current <see cref="CortexLog.Logger"/>.
        /// </summary>
        public static ICortexLogger? DefaultLogger { get; set; }

        public static ICortexClient Create() => Create(null, null);

        public static ICortexClient Create(CortexLogLevel? logLevel, ICortexLogger? logger)
        {
            EnsureLoggingConfigured(logLevel, logger);
            // Also drives native cortexLib_setLogHandler level (registered during CortexConnection.Init).
            return new CortexConnection(logLevel ?? DefaultLogLevel);
        }

        private static void EnsureLoggingConfigured(CortexLogLevel? logLevel, ICortexLogger? logger)
        {
            lock (LoggingLock)
            {
                if (_loggingConfigured && logLevel == null && logger == null) return;

                CortexLog.Configure(logLevel ?? DefaultLogLevel, logger ?? DefaultLogger);
                _loggingConfigured = true;
            }
        }
    }
}
