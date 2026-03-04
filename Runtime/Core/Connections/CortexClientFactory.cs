using System;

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
        public static ICortexClient Create()
        {
#if UNITY_ANDROID
            return new AndroidCortexConnection();
#elif UNITY_IOS
            throw new PlatformNotSupportedException(
                "IOSCortexConnection is not implemented in this build. No Cortex client is available for UNITY_IOS."
            );
#elif USE_EMBEDDED_LIB
            throw new PlatformNotSupportedException(
                "EmbeddedCortexConnection is not implemented in this build. No Cortex client is available for USE_EMBEDDED_LIB."
            );
#else
            throw new PlatformNotSupportedException(
                "No Cortex client available for this platform/build symbols (UNITY_ANDROID / UNITY_IOS / USE_EMBEDDED_LIB)."
            );
#endif
        }
    }
}
