#if (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
using System;
using System.Runtime.InteropServices;

namespace Emotiv.Cortex.Internal
{
    internal static class MacOSWKWebViewLogin
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NavigationCallback(IntPtr url);

        [DllImport("EmotivWebView", CallingConvention = CallingConvention.Cdecl)]
        private static extern void EmotivWebView_Open(string url, NavigationCallback callback);

        [DllImport("EmotivWebView", CallingConvention = CallingConvention.Cdecl)]
        private static extern void EmotivWebView_Close();

        internal static IDisposable ShowLoginWindow(string url, Action onUserClosedWindow)
        {
            NavigationCallback callback = nativeUrl =>
            {
                if (nativeUrl == IntPtr.Zero)
                    onUserClosedWindow?.Invoke();
            };

            EmotivWebView_Open(url, callback);
            return new LoginWindowHandle(callback);
        }

        sealed class LoginWindowHandle : IDisposable
        {
            readonly NavigationCallback _callback;
            bool _disposed;

            internal LoginWindowHandle(NavigationCallback callback)
            {
                _callback = callback;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                GC.KeepAlive(_callback);
                EmotivWebView_Close();
            }
        }
    }
}
#endif
