#if (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Emotiv.Cortex.Internal
{
    // Pure C# P/Invoke — only libobjc.dylib. No build step, no .bundle, no libdispatch/libdl.
    // ShowLoginWindow and Dispose are always called on the Unity main thread (which is also the
    // AppKit main thread), so no dispatch_async is needed.
    internal static class MacOSWKWebViewLogin
    {
        // ── Objective-C runtime (libobjc.dylib is always resolvable in Unity Editor) ─
        [DllImport("libobjc.dylib")] static extern IntPtr objc_getClass(string name);
        [DllImport("libobjc.dylib")] static extern IntPtr sel_registerName(string name);
        [DllImport("libobjc.dylib")] static extern IntPtr objc_msgSend(IntPtr self, IntPtr sel);
        [DllImport("libobjc.dylib")] static extern IntPtr objc_msgSend(IntPtr self, IntPtr sel, IntPtr a1);
        [DllImport("libobjc.dylib")] static extern IntPtr objc_msgSend(IntPtr self, IntPtr sel, ulong a1);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern void objc_msgSend_void(IntPtr self, IntPtr sel);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern void objc_msgSend_void_id(IntPtr self, IntPtr sel, IntPtr a1);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern void objc_msgSend_void_bool(IntPtr self, IntPtr sel, bool a1);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern void objc_msgSend_void_ulong(IntPtr self, IntPtr sel, ulong a1);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern bool objc_msgSend_bool(IntPtr self, IntPtr sel);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern IntPtr objc_msgSend_utf8(IntPtr self, IntPtr sel, [MarshalAs(UnmanagedType.LPStr)] string s);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern IntPtr objc_msgSend_initWindow(IntPtr self, IntPtr sel, CGRect r, ulong style, ulong backing, bool defer);
        [DllImport("libobjc.dylib", EntryPoint = "objc_msgSend")]
        static extern IntPtr objc_msgSend_initWebView(IntPtr self, IntPtr sel, CGRect r, IntPtr config);

        // ── Structs ──────────────────────────────────────────────────────────────────
        [StructLayout(LayoutKind.Sequential)] struct CGPoint { public double x, y; }
        [StructLayout(LayoutKind.Sequential)] struct CGSize  { public double width, height; }
        [StructLayout(LayoutKind.Sequential)] struct CGRect  { public CGPoint origin; public CGSize size; }

        const ulong WindowStyle     = 1 | 2 | 8; // Titled | Closable | Resizable
        const ulong BackingBuffered = 2;
        const ulong AutoresizeFill  = 18;         // NSViewWidthSizable(2) | NSViewHeightSizable(16)

        // ── Cached selectors (sel_registerName is thread-safe per Apple docs) ────────
        static readonly IntPtr _selAlloc              = sel_registerName("alloc");
        static readonly IntPtr _selInit               = sel_registerName("init");
        static readonly IntPtr _selInitWindow         = sel_registerName("initWithContentRect:styleMask:backing:defer:");
        static readonly IntPtr _selInitWebView        = sel_registerName("initWithFrame:configuration:");
        static readonly IntPtr _selStringWithUTF8     = sel_registerName("stringWithUTF8String:");
        static readonly IntPtr _selURLWithString      = sel_registerName("URLWithString:");
        static readonly IntPtr _selRequestWithURL     = sel_registerName("requestWithURL:");
        static readonly IntPtr _selLoadRequest        = sel_registerName("loadRequest:");
        static readonly IntPtr _selSetTitle           = sel_registerName("setTitle:");
        static readonly IntPtr _selCenter             = sel_registerName("center");
        static readonly IntPtr _selSetContentView     = sel_registerName("setContentView:");
        static readonly IntPtr _selSetAutoresizing    = sel_registerName("setAutoresizingMask:");
        // isReleasedWhenClosed=NO keeps the object alive after user-close so the polling
        // thread's captured 'w' pointer never becomes a dangling pointer.
        static readonly IntPtr _selSetReleasedOnClose = sel_registerName("setReleasedWhenClosed:");
        static readonly IntPtr _selSetDelegate        = sel_registerName("setDelegate:");
        static readonly IntPtr _selMakeKeyOrderFront  = sel_registerName("makeKeyAndOrderFront:");
        static readonly IntPtr _selActivate           = sel_registerName("activateIgnoringOtherApps:");
        static readonly IntPtr _selSharedApp          = sel_registerName("sharedApplication");
        static readonly IntPtr _selClose              = sel_registerName("close");
        static readonly IntPtr _selIsVisible          = sel_registerName("isVisible");

        // volatile so the background polling thread always reads the latest value
        static volatile IntPtr _window = IntPtr.Zero;

        // ── Window open/close (must be called on the AppKit/Unity main thread) ───────
        static void EnsureWebKitLoaded()
        {
            if (objc_getClass("WKWebView") != IntPtr.Zero) return;
            // WebKit is loaded lazily by Unity Editor; load it via NSBundle (no libdl needed).
            var clsNSBundle    = objc_getClass("NSBundle");
            var clsNSString    = objc_getClass("NSString");
            var selBundlePath  = sel_registerName("bundleWithPath:");
            var selBundleLoad  = sel_registerName("load");
            var path = objc_msgSend_utf8(clsNSString, _selStringWithUTF8,
                "/System/Library/Frameworks/WebKit.framework");
            var bundle = objc_msgSend(clsNSBundle, selBundlePath, path);
            if (bundle != IntPtr.Zero)
                objc_msgSend_void(bundle, selBundleLoad);
        }

        static void OpenWindow(string url)
        {
            CloseWindow();
            EnsureWebKitLoaded();

            // Unity Editor already loads WebKit; objc_getClass works without dlopen.
            var clsNSWindow      = objc_getClass("NSWindow");
            var clsNSString      = objc_getClass("NSString");
            var clsNSURL         = objc_getClass("NSURL");
            var clsNSURLRequest  = objc_getClass("NSURLRequest");
            var clsWKConfig      = objc_getClass("WKWebViewConfiguration");
            var clsWKWebView     = objc_getClass("WKWebView");
            var clsNSApp         = objc_getClass("NSApplication");

            var rect = new CGRect { origin = new CGPoint { x = 0, y = 0 },
                                    size   = new CGSize  { width = 900, height = 700 } };

            var window = objc_msgSend_initWindow(
                objc_msgSend(clsNSWindow, _selAlloc),
                _selInitWindow, rect, WindowStyle, BackingBuffered, false);

            objc_msgSend_void_bool(window, _selSetReleasedOnClose, false);
            _window = window;

            var titleNs = objc_msgSend_utf8(clsNSString, _selStringWithUTF8, "Emotiv Login");
            objc_msgSend_void_id(window, _selSetTitle, titleNs);
            objc_msgSend_void(window, _selCenter);

            var config  = objc_msgSend(objc_msgSend(clsWKConfig, _selAlloc), _selInit);
            var webView = objc_msgSend_initWebView(objc_msgSend(clsWKWebView, _selAlloc), _selInitWebView, rect, config);
            objc_msgSend_void(config, sel_registerName("release"));
            objc_msgSend_void_ulong(webView, _selSetAutoresizing, AutoresizeFill);
            objc_msgSend_void_id(window, _selSetContentView, webView);
            objc_msgSend_void(webView, sel_registerName("release"));

            var urlNs = objc_msgSend_utf8(clsNSString, _selStringWithUTF8, url);
            var nsUrl = objc_msgSend(clsNSURL, _selURLWithString, urlNs);
            if (nsUrl != IntPtr.Zero)
            {
                var req = objc_msgSend(clsNSURLRequest, _selRequestWithURL, nsUrl);
                objc_msgSend_void_id(webView, _selLoadRequest, req);
            }

            objc_msgSend_void_id(window, _selMakeKeyOrderFront, IntPtr.Zero);
            var app = objc_msgSend(clsNSApp, _selSharedApp);
            objc_msgSend_void_bool(app, _selActivate, true);
        }

        static void CloseWindow()
        {
            var window = _window;
            if (window == IntPtr.Zero) return;
            _window = IntPtr.Zero;
            objc_msgSend_void_id(window, _selSetDelegate, IntPtr.Zero);
            objc_msgSend_void(window, _selClose);
            // No objc_release: isReleasedWhenClosed=NO keeps the object alive until Unity exits,
            // ensuring the polling thread never reads isVisible on freed memory.
        }

        // ── Poll for user-initiated close (background thread) ────────────────────────
        static async Task PollWindowClosedAsync(Action onClosed, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(200, ct).ConfigureAwait(false);
                    var w = _window;
                    if (w == IntPtr.Zero) return;           // programmatic close — not a user cancel
                    if (!objc_msgSend_bool(w, _selIsVisible)) break;  // user closed the window
                }
            }
            catch (OperationCanceledException) { return; }

            if (!ct.IsCancellationRequested)
                onClosed?.Invoke();
        }

        // ── Public API ───────────────────────────────────────────────────────────────
        internal static IDisposable ShowLoginWindow(string url, Action onUserClosedWindow)
        {
            OpenWindow(url);

            var cts = new CancellationTokenSource();
            _ = PollWindowClosedAsync(onUserClosedWindow, cts.Token);

            return new LoginWindowHandle(cts);
        }

        sealed class LoginWindowHandle : IDisposable
        {
            readonly CancellationTokenSource _cts;
            bool _disposed;

            internal LoginWindowHandle(CancellationTokenSource cts) { _cts = cts; }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _cts.Cancel();
                _cts.Dispose();
                CloseWindow();
            }
        }
    }
}
#endif
