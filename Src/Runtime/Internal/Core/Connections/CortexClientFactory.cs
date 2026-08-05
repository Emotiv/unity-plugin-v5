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
#elif UNITY_EDITOR_OSX && UNITY_STANDALONE_WIN
            throw new PlatformNotSupportedException(
                "Building for Windows Standalone is not supported when running in the macOS Editor. " +
                "Please build from a Windows machine or use a Windows Editor.");
#elif UNITY_STANDALONE_OSX || (UNITY_EDITOR_OSX && !UNITY_STANDALONE_WIN)
            return new MacOSCortexConnection(logLevel);
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            return new WindowCortexConnection(logLevel);
#else
            throw new PlatformNotSupportedException(
                "No Cortex client available for this platform/build symbols.");
#endif
        }
    }
}
