using System;

namespace EmotivUnityPlugin.Core
{
    /// <summary>
    /// Factory to create platform-specific <see cref="ICortexConnection"/> implementations.
    /// 
    /// Notes:
    /// - Android connections still require an Android Activity passed later to <see cref="ICortexConnection.Init"/>.
    /// - This factory does not initialize the connection; it only constructs the instance.
    /// </summary>
    public static class CortexConnectionFactory
    {
        public static ICortexConnection Create()
        {
#if UNITY_ANDROID
            return new AndroidCortexConnection();
#elif UNITY_IOS
            return new IOSCortexConnection();
#elif USE_EMBEDDED_LIB
            return new EmbeddedCortexConnection();
#else
            throw new PlatformNotSupportedException(
                "No Cortex connection available for this platform/build symbols (UNITY_ANDROID / UNITY_IOS / USE_EMBEDDED_LIB)."
            );
#endif
        }
    }
}
