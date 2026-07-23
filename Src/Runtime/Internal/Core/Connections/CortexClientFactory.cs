using System;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public static class CortexClientFactory
    {
        /// <summary>
        /// Creates a Cortex client with the specified log level.
        /// The log level should be obtained from CortexLog.Level after configuration.
        /// </summary>
        public static ICortexClient Create(CortexLogLevel logLevel)
        {
#if UNITY_ANDROID
            CortexLog.Info("[CortexClientFactory]", () => "Loading Android Cortex Connection");
            return new AndroidCortexConnection(logLevel);
#elif UNITY_IOS
            CortexLog.Info("[CortexClientFactory]", () => "Loading iOS Cortex Connection");
            return new IOSCortexConnection(logLevel);
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            CortexLog.Info("[CortexClientFactory]", () => "Loading macOS Cortex Connection");
            return new MacOSCortexConnection(logLevel);
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            CortexLog.Info("[CortexClientFactory]", () => "Loading Windows Cortex Connection");
            return new WindowCortexConnection(logLevel); // TODO TODO(Someone): Implement Windows Cortex client
#else
            CortexLog.Error("[CortexClientFactory]", () => "No Cortex client available for this platform/build symbols.");
            throw new PlatformNotSupportedException(
                "No Cortex client available for this platform/build symbols.");
#endif
        }
    }
}
