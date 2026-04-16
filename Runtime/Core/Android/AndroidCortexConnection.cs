#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using EmotivUnityPlugin.Core.Logging;

namespace EmotivUnityPlugin.Core
{
    public sealed partial class CortexConnectionBase
    {
        private static bool s_androidLoaderInvoked;

        static partial void EnsurePlatformLoaded(object? context)
        {
            if (s_androidLoaderInvoked) return;

            var activity = context as AndroidJavaObject;
            if (activity == null)
            {
                try
                {
                    using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                }
                catch
                {
                    activity = null;
                }
            }

            if (activity == null)
                throw new InvalidOperationException("Android Activity context is required to load Emotiv libraries.");

            using var application = activity.Call<AndroidJavaObject>("getApplication");
            using var cortexLibManager = new AndroidJavaClass("com.emotiv.unityplugin.CortexLibManager");
            cortexLibManager.CallStatic("load", application, activity);

            s_androidLoaderInvoked = true;
        }

        private const string LibArm64 = "EmotivCortexLib_arm64-v8a";
        private const string LibArmv7 = "EmotivCortexLib_armeabi-v7a";

        [DllImport(LibArm64, EntryPoint = "cortexLib_start", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_start_arm64(StartedCallback handler);
        [DllImport(LibArm64, EntryPoint = "cortexLib_stop", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_stop_arm64();
        [DllImport(LibArm64, EntryPoint = "cortexLib_setLogHandler", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_setLogHandler_arm64(int logLevel, LogCallback handler);
        [DllImport(LibArmv7, EntryPoint = "cortexLib_start", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_start_armv7(StartedCallback handler);
        [DllImport(LibArmv7, EntryPoint = "cortexLib_stop", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_stop_armv7();
        [DllImport(LibArmv7, EntryPoint = "cortexLib_setLogHandler", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_setLogHandler_armv7(int logLevel, LogCallback handler);

        [DllImport(LibArm64, EntryPoint = "cortexClient_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr cortexClient_create_arm64(ResponseCallback handler);
        [DllImport(LibArm64, EntryPoint = "cortexClient_sendRequest", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_sendRequest_arm64(IntPtr client, IntPtr requestMessage, UIntPtr size);
        [DllImport(LibArm64, EntryPoint = "cortexClient_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_destroy_arm64(IntPtr client);

        [DllImport(LibArmv7, EntryPoint = "cortexClient_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr cortexClient_create_armv7(ResponseCallback handler);
        [DllImport(LibArmv7, EntryPoint = "cortexClient_sendRequest", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_sendRequest_armv7(IntPtr client, IntPtr requestMessage, UIntPtr size);
        [DllImport(LibArmv7, EntryPoint = "cortexClient_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_destroy_armv7(IntPtr client);

        private static bool Is64BitProcess => IntPtr.Size == 8;

        static partial void NativeStart(StartedCallback handler)
        {
            if (Is64BitProcess) cortexLib_start_arm64(handler);
            else cortexLib_start_armv7(handler);
        }

        static partial void NativeStop()
        {
            if (Is64BitProcess) cortexLib_stop_arm64();
            else cortexLib_stop_armv7();
        }

        static partial void NativeSetLogHandler(int logLevel, LogCallback handler)
        {
            if (Is64BitProcess) cortexLib_setLogHandler_arm64(logLevel, handler);
            else cortexLib_setLogHandler_armv7(logLevel, handler);
        }

        static partial void NativeCreateClient(ResponseCallback handler, ref IntPtr client)
        {
            client = Is64BitProcess ? cortexClient_create_arm64(handler) : cortexClient_create_armv7(handler);
        }

        static partial void NativeSendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size)
        {
            if (Is64BitProcess) cortexClient_sendRequest_arm64(client, requestMessage, size);
            else cortexClient_sendRequest_armv7(client, requestMessage, size);
        }

        static partial void NativeDestroyClient(IntPtr client)
        {
            if (Is64BitProcess) cortexClient_destroy_arm64(client);
            else cortexClient_destroy_armv7(client);
        }
    }

    public sealed class AndroidCortexConnection : CortexConnectionBase
    {
        public AndroidCortexConnection(CortexLogLevel? nativeLogLevelOverride = null)
            : base(nativeLogLevelOverride)
        {
        }
    }
}
#endif
