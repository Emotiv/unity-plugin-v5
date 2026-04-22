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
    #if UNITY_ANDROID
            return new AndroidCortexConnection(logLevel ?? DefaultLogLevel);
    #elif UNITY_IOS
            return new IOSCortexConnection(logLevel ?? DefaultLogLevel);
    #else
            throw new PlatformNotSupportedException(
            "No Cortex client available for this platform/build symbols. Supported: UNITY_ANDROID or UNITY_IOS.");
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
