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
            return new AndroidCortexConnection(logLevel);
#elif UNITY_IOS
            return new IOSCortexConnection(logLevel);
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return new MacOSCortexConnection(logLevel);
#elif UNITY_EDITOR_WINDOWS
            return new MockDesktopCortexClient();
#else
            throw new PlatformNotSupportedException(
                "No Cortex client available for this platform/build symbols. Supported: UNITY_ANDROID, UNITY_IOS, or UNITY_STANDALONE_OSX.");
#endif
        }
    }
}
