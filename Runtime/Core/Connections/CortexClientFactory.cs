using System;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    public static class CortexClientFactory
    {
        private static readonly object LoggingLock = new object();
        private static bool _loggingConfigured;

        public static CortexLogLevel DefaultLogLevel { get; set; } = CortexLogLevel.Warning;

        public static ICortexLogger? DefaultLogger { get; set; }

        public static ICortexClient Create() => Create(null, null);

        public static ICortexClient Create(CortexLogLevel? logLevel, ICortexLogger? logger)
        {
            EnsureLoggingConfigured(logLevel, logger);
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidCortexConnection(logLevel ?? DefaultLogLevel);
#elif UNITY_IOS && !UNITY_EDITOR
            return new IOSCortexConnection(logLevel ?? DefaultLogLevel);
#else
            return new CortexConnectionBase(logLevel ?? DefaultLogLevel);
#endif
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
