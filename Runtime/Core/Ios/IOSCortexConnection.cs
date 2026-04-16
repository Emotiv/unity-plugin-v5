#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    public sealed partial class CortexConnectionBase
    {
        private const string Lib = "__Internal";

        [DllImport(Lib, EntryPoint = "cortexLib_start", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_start(StartedCallback handler);
        [DllImport(Lib, EntryPoint = "cortexLib_stop", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_stop();
        [DllImport(Lib, EntryPoint = "cortexLib_setLogHandler", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_setLogHandler(int logLevel, LogCallback handler);

        [DllImport(Lib, EntryPoint = "cortexClient_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr cortexClient_create(ResponseCallback handler);
        [DllImport(Lib, EntryPoint = "cortexClient_sendRequest", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_sendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size);
        [DllImport(Lib, EntryPoint = "cortexClient_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_destroy(IntPtr client);

        static partial void NativeStart(StartedCallback handler) => cortexLib_start(handler);
        static partial void NativeStop() => cortexLib_stop();

        static partial void NativeSetLogHandler(int logLevel, LogCallback handler)
            => cortexLib_setLogHandler(logLevel, handler);

        static partial void NativeCreateClient(ResponseCallback handler, ref IntPtr client)
            => client = cortexClient_create(handler);

        static partial void NativeSendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size)
            => cortexClient_sendRequest(client, requestMessage, size);

        static partial void NativeDestroyClient(IntPtr client)
            => cortexClient_destroy(client);
    }

    public sealed class IOSCortexConnection : CortexConnectionBase
    {
        public IOSCortexConnection(CortexLogLevel? nativeLogLevelOverride = null)
            : base(nativeLogLevelOverride)
        {
        }
    }
}
#endif
