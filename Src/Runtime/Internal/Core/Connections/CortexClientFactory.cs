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
            // Supported cases (fixed):
            //   UNITY_IOS        && !UNITY_EDITOR              — iOS device (runtime)
            //   UNITY_ANDROID    && !UNITY_EDITOR              — Android device (runtime)
            //   UNITY_STANDALONE_OSX && !UNITY_EDITOR          — macOS Standalone app
            //   UNITY_STANDALONE_WIN && !UNITY_EDITOR          — Windows Standalone exe
            //   UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX       — macOS Editor, target = macOS
            //   UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN       — Windows Editor, target = Windows
            //
            // Everything else throws PlatformNotSupportedException.

#if UNITY_IOS && !UNITY_EDITOR
            return new IOSCortexConnection(logLevel);
#elif UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidCortexConnection(logLevel);
#elif UNITY_STANDALONE_OSX && !UNITY_EDITOR
            return new MacOSCortexConnection(logLevel);
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return new WindowCortexConnection(logLevel);
#elif UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX
            return new MacOSCortexConnection(logLevel);
#elif UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN
            return new WindowCortexConnection(logLevel);
#else
            throw new PlatformNotSupportedException(
                "No Cortex client available for this platform/build symbols.");
#endif
        }
    }
}
