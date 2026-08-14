#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// Opens a raw Win32 window hosting WebView2 for the OAuth login flow on Windows.
    ///
    /// WHY MANUAL COM VTABLE?
    /// The managed WebView2 SDK (CoreWebView2Environment.CreateAsync etc.) passes
    /// completion-handler objects to native code via Mono's COM Callable Wrapper (CCW).
    /// On some Unity/Mono builds the CCW produces an invalid vtable, causing an
    /// immediate native access-violation crash inside CreateCoreWebView2EnvironmentWithOptions.
    ///
    /// Fix: build all COM completion/event handlers ourselves in unmanaged heap with
    /// hand-crafted vtables — bypasses Mono CCW entirely.
    /// </summary>
    internal static class WindowsWebView2Login
    {
        #region Win32 P/Invoke

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam);

        /// <summary>Static field keeps the WndProc delegate alive for the window's lifetime.</summary>
        private static volatile WndProcDelegate _wndProcKeepAlive;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public int    cbSize;
            public uint   style;
            public IntPtr lpfnWndProc;   // IntPtr, set via Marshal.GetFunctionPointerForDelegate
            public int    cbClsExtra;
            public int    cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszMenuName;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr  hwnd;
            public uint    message;
            public UIntPtr wParam;
            public IntPtr  lParam;
            public uint    time;
            public int     ptX, ptY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int left, top, right, bottom; }

        /// <summary>COM event registration token (int64 value, returned by add_* methods).</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct EventRegistrationToken { public long value; }

        private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
        private const int  SW_SHOWNORMAL       = 1;
        private const uint WM_CLOSE            = 0x0010;
        private const uint WM_DESTROY          = 0x0002;
        private const uint WM_SIZE             = 0x0005;
        private const uint WM_TIMER            = 0x0113;
        private const uint WM_QUIT             = 0x0012;
        private const uint PM_REMOVE           = 0x0001;
        private const int  COLOR_WINDOW        = 5;
        private const uint TIMER_ID            = 1;
        private const uint QS_ALLINPUT         = 0x04FF;

        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);
        [DllImport("user32.dll", EntryPoint = "UnregisterClassW",  ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern bool UnregisterClass([MarshalAs(UnmanagedType.LPWStr)] string lpClassName, IntPtr hInstance);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW",  ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint dwExStyle,
            [MarshalAs(UnmanagedType.LPWStr)] string lpClassName,
            [MarshalAs(UnmanagedType.LPWStr)] string lpWindowName,
            uint dwStyle, int X, int Y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);
        [DllImport("user32.dll", EntryPoint = "SetWindowTextW",   ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetWindowText(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string text);
        [DllImport("user32.dll", EntryPoint = "GetWindowTextW",   ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetWindowText(IntPtr hwnd, [Out, MarshalAs(UnmanagedType.LPWStr, SizeParamIndex = 2)] System.Text.StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG lpMsg, IntPtr hwnd, uint min, uint max, uint remove);
        [DllImport("user32.dll", SetLastError = true)] private static extern int GetMessage(out MSG lpMsg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
        [DllImport("user32.dll")] private static extern void PostQuitMessage(int nExitCode);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProc(IntPtr hwnd, uint uMsg, UIntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(IntPtr hwnd, uint msg, UIntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool KillTimer(IntPtr hwnd, UIntPtr uIDEvent);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjects(uint nCount,
            [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pHandles, [MarshalAs(UnmanagedType.Bool)] bool bWaitAll,
            uint dwMilliseconds, uint dwWakeMask);
        [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle([MarshalAs(UnmanagedType.LPWStr)] string lpModuleName);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr LoadLibrary([MarshalAs(UnmanagedType.LPWStr)] string lpFileName);
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();

        // Direct P/Invoke into WebView2Loader.dll — bypass managed SDK entirely.
        // WebView2Loader.dll must be loaded via LoadLibrary(fullPath) first (PreloadWebView2Loader).
        [DllImport("WebView2Loader.dll", CharSet = CharSet.Unicode)]
        private static extern int GetAvailableCoreWebView2BrowserVersionString(
            [MarshalAs(UnmanagedType.LPWStr)] string browserExecutableFolder,
            out IntPtr versionInfo);

        [DllImport("WebView2Loader.dll", CharSet = CharSet.Unicode)]
        private static extern int CreateCoreWebView2EnvironmentWithOptions(
            [MarshalAs(UnmanagedType.LPWStr)] string browserExecutableFolder,
            [MarshalAs(UnmanagedType.LPWStr)] string userDataFolder,
            IntPtr environmentOptions,        // ICoreWebView2EnvironmentOptions* — null = defaults
            IntPtr environmentCreatedHandler); // our manual COM handler

        #endregion

        // -----------------------------------------------------------------------
        // Manual COM vtable infrastructure
        //
        // Layout of every COM handler we allocate (unmanaged heap, Marshal.AllocHGlobal):
        //
        //   [0 * IntPtr.Size]: pVtable   → points to vtable block below
        //   [1 * IntPtr.Size]: hState    → GCHandle.ToIntPtr() for callback state object
        //   --- vtable block (4 slots) ---
        //   [2 * IntPtr.Size]: QI        → COM_QI
        //   [3 * IntPtr.Size]: AddRef    → COM_AddRef
        //   [4 * IntPtr.Size]: Release   → COM_Release
        //   [5 * IntPtr.Size]: Invoke    → specific per handler
        //
        // Total per object: 6 * IntPtr.Size bytes.
        // -----------------------------------------------------------------------

        private const int COM_HEADER_SLOTS = 2; // pVtable + hState
        private const int COM_VTBL_SLOTS   = 4; // QI + AddRef + Release + Invoke

        // Static delegates — MUST be static; GC must never collect them because native
        // code holds raw function pointers into their native stubs for the window lifetime.
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int  D_QI(IntPtr p, ref Guid riid, out IntPtr ppv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint D_AddRef(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint D_Release(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int  D_EnvInvoke(IntPtr p, int hr, IntPtr pEnv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int  D_CtrlInvoke(IntPtr p, int hr, IntPtr pCtrl);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int  D_NavInvoke(IntPtr p, IntPtr pSender, IntPtr pArgs);

        private static readonly D_QI      _s_qi        = COM_QI;
        private static readonly D_AddRef  _s_addRef    = COM_AddRef;
        private static readonly D_Release _s_release   = COM_Release;
        private static readonly D_EnvInvoke  _s_envInv  = EnvCompleted_Invoke;
        private static readonly D_CtrlInvoke _s_ctrlInv = CtrlCompleted_Invoke;
        private static readonly D_NavInvoke  _s_navInv  = NavStarting_Invoke;

        // QI accepts every IID — WebView2 only QIs for IUnknown + its own interface.
        private static int  COM_QI(IntPtr p, ref Guid riid, out IntPtr ppv) { ppv = p; return 0; }
        private static uint COM_AddRef(IntPtr p)  => 1;
        private static uint COM_Release(IntPtr p) => 1;

        // ---- Callback state objects ----

        private sealed class ComCallbackState
        {
            public volatile int    Hr        = unchecked((int)0x8000FFFF); // E_UNEXPECTED
            public volatile bool   Fired     = false;
            public volatile IntPtr ResultPtr = IntPtr.Zero;
        }

        private sealed class NavHandlerState
        {
            public string  CallbackUriPrefix;
            public IntPtr  Hwnd;
            public volatile string CallbackUrl = null;
            public volatile bool   Fired       = false;
        }

        private static T GetState<T>(IntPtr pComObj) where T : class
        {
            IntPtr h = Marshal.ReadIntPtr(pComObj, IntPtr.Size);
            return h == IntPtr.Zero ? null : GCHandle.FromIntPtr(h).Target as T;
        }

        private static int EnvCompleted_Invoke(IntPtr p, int hr, IntPtr pEnv)
        {
            var s = GetState<ComCallbackState>(p);
            if (s == null) return 0;
            if (pEnv != IntPtr.Zero) VtblAddRef(pEnv);
            s.ResultPtr = pEnv;
            s.Hr        = hr;
            s.Fired     = true;
            return 0;
        }

        private static int CtrlCompleted_Invoke(IntPtr p, int hr, IntPtr pCtrl)
        {
            var s = GetState<ComCallbackState>(p);
            if (s == null) return 0;
            if (pCtrl != IntPtr.Zero) VtblAddRef(pCtrl);
            s.ResultPtr = pCtrl;
            s.Hr        = hr;
            s.Fired     = true;
            return 0;
        }

        private static int NavStarting_Invoke(IntPtr p, IntPtr pSender, IntPtr pArgs)
        {
            var s = GetState<NavHandlerState>(p);
            if (s == null || s.Fired) return 0;
            string uri = VtblGetUri(pArgs);
            if (uri != null && s.CallbackUriPrefix != null &&
                uri.StartsWith(s.CallbackUriPrefix, StringComparison.OrdinalIgnoreCase))
            {
                VtblPutCancel(pArgs, true);
                s.CallbackUrl = uri;
                s.Fired       = true;
                PostMessage(s.Hwnd, WM_CLOSE, UIntPtr.Zero, IntPtr.Zero);
            }
            return 0;
        }

        // ---- Allocate/free a manual COM handler ----
        private static IntPtr AllocComHandler(IntPtr invokeFnPtr, GCHandle stateHandle)
        {
            int size   = (COM_HEADER_SLOTS + COM_VTBL_SLOTS) * IntPtr.Size;
            IntPtr mem = Marshal.AllocHGlobal(size);
            IntPtr vtbl = mem + COM_HEADER_SLOTS * IntPtr.Size;

            // vtable
            Marshal.WriteIntPtr(vtbl, 0 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_s_qi));
            Marshal.WriteIntPtr(vtbl, 1 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_s_addRef));
            Marshal.WriteIntPtr(vtbl, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_s_release));
            Marshal.WriteIntPtr(vtbl, 3 * IntPtr.Size, invokeFnPtr);

            // COM object header
            Marshal.WriteIntPtr(mem, 0 * IntPtr.Size, vtbl);
            Marshal.WriteIntPtr(mem, 1 * IntPtr.Size, GCHandle.ToIntPtr(stateHandle));
            return mem;
        }

        // -----------------------------------------------------------------------
        // Vtable helpers — call methods on native COM objects.
        // vtable slot indices are fixed by the WebView2 IDL.
        // -----------------------------------------------------------------------

        private static IntPtr VtblFn(IntPtr pCom, int slot)
            => Marshal.ReadIntPtr(Marshal.ReadIntPtr(pCom), slot * IntPtr.Size);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint  D_VAddRef(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint  D_VRelease(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_CreateCtrl(IntPtr pEnv, IntPtr hwnd, IntPtr handler);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_PutVisible(IntPtr p, int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_PutBounds(IntPtr p, RECT r);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_Close(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_GetWV(IntPtr p, out IntPtr pWV);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_Navigate(IntPtr p, [MarshalAs(UnmanagedType.LPWStr)] string uri);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_AddNavStart(IntPtr p, IntPtr handler, out EventRegistrationToken tok);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_RemNavStart(IntPtr p, EventRegistrationToken tok);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_GetUri(IntPtr p, out IntPtr uri);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int   D_PutCancel(IntPtr p, int v);

        // IUnknown [1] AddRef / [2] Release
        private static void VtblAddRef(IntPtr p)
            => Marshal.GetDelegateForFunctionPointer<D_VAddRef>(VtblFn(p, 1))(p);
        private static void VtblRelease(IntPtr p)
        { if (p != IntPtr.Zero) Marshal.GetDelegateForFunctionPointer<D_VRelease>(VtblFn(p, 2))(p); }

        // ICoreWebView2Environment [3] CreateCoreWebView2Controller
        private static int VtblCreateController(IntPtr pEnv, IntPtr hwnd, IntPtr handler)
            => Marshal.GetDelegateForFunctionPointer<D_CreateCtrl>(VtblFn(pEnv, 3))(pEnv, hwnd, handler);

        // ICoreWebView2Controller [4] put_IsVisible
        private static void VtblPutIsVisible(IntPtr pCtrl, bool v)
            => Marshal.GetDelegateForFunctionPointer<D_PutVisible>(VtblFn(pCtrl, 4))(pCtrl, v ? 1 : 0);

        // ICoreWebView2Controller [6] put_Bounds
        private static void VtblPutBounds(IntPtr pCtrl, RECT r)
            => Marshal.GetDelegateForFunctionPointer<D_PutBounds>(VtblFn(pCtrl, 6))(pCtrl, r);

        // ICoreWebView2Controller [24] Close
        private static void VtblClose(IntPtr pCtrl)
            => Marshal.GetDelegateForFunctionPointer<D_Close>(VtblFn(pCtrl, 24))(pCtrl);

        // ICoreWebView2Controller [25] get_CoreWebView2
        private static int VtblGetCoreWebView2(IntPtr pCtrl, out IntPtr pWV)
            => Marshal.GetDelegateForFunctionPointer<D_GetWV>(VtblFn(pCtrl, 25))(pCtrl, out pWV);

        // ICoreWebView2 [5] Navigate
        private static void VtblNavigate(IntPtr pWV, string uri)
            => Marshal.GetDelegateForFunctionPointer<D_Navigate>(VtblFn(pWV, 5))(pWV, uri);

        // ICoreWebView2 [7] add_NavigationStarting
        private static EventRegistrationToken VtblAddNavigationStarting(IntPtr pWV, IntPtr handler)
        {
            Marshal.GetDelegateForFunctionPointer<D_AddNavStart>(VtblFn(pWV, 7))(pWV, handler, out var tok);
            return tok;
        }

        // ICoreWebView2 [8] remove_NavigationStarting
        private static void VtblRemoveNavigationStarting(IntPtr pWV, EventRegistrationToken tok)
            => Marshal.GetDelegateForFunctionPointer<D_RemNavStart>(VtblFn(pWV, 8))(pWV, tok);

        // ICoreWebView2NavigationStartingEventArgs [3] get_Uri
        private static string VtblGetUri(IntPtr pArgs)
        {
            if (Marshal.GetDelegateForFunctionPointer<D_GetUri>(VtblFn(pArgs, 3))(pArgs, out IntPtr p) < 0 || p == IntPtr.Zero)
                return null;
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }

        // ICoreWebView2NavigationStartingEventArgs [8] put_Cancel
        private static void VtblPutCancel(IntPtr pArgs, bool cancel)
            => Marshal.GetDelegateForFunctionPointer<D_PutCancel>(VtblFn(pArgs, 8))(pArgs, cancel ? 1 : 0);

        // -----------------------------------------------------------------------
        // Public entry point
        // -----------------------------------------------------------------------

        internal static Task<string> StartAsync(
            string authUrl,
            string callbackUriPrefix,
            CancellationToken cancellationToken)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            // Set BEFORE loading WebView2Loader.dll — the native DLL reads env vars at
            // load time, not at CreateCoreWebView2EnvironmentWithOptions time.
            System.Environment.SetEnvironmentVariable(
                "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
                "--disable-gpu --disable-renderer-backgrounding");

            PreloadWebView2Loader();

            var thread = new Thread(() =>
                RunLoginWindow(authUrl, callbackUriPrefix, tcs, cancellationToken));
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name         = "EmotivWebView2STA";
            thread.Start();
            return tcs.Task;
        }

        // -----------------------------------------------------------------------
        // STA thread — window + WebView2 lifecycle
        // -----------------------------------------------------------------------

        private static void RunLoginWindow(
            string authUrl,
            string callbackUriPrefix,
            TaskCompletionSource<string> tcs,
            CancellationToken cancellationToken)
        {
            string className = "EmotivWebView2_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            IntPtr hInst     = GetModuleHandle(null);
            IntPtr hwnd      = IntPtr.Zero;
            bool   done      = false;

            // Native COM raw pointers
            IntPtr pEnv  = IntPtr.Zero;
            IntPtr pCtrl = IntPtr.Zero;
            IntPtr pWV   = IntPtr.Zero;
            EventRegistrationToken navToken = default;

            // Unmanaged COM handler objects
            IntPtr hEnvH      = IntPtr.Zero;
            IntPtr hCtrlH     = IntPtr.Zero;
            IntPtr hNavH      = IntPtr.Zero;
            GCHandle envGch  = default;
            GCHandle ctrlGch = default;
            GCHandle navGch  = default;

            // WndProc — closes over pCtrl (IntPtr) by reference; safe because pCtrl
            // lives on this stack frame which outlives the window.
            WndProcDelegate wndProc = (h, msg, w, l) =>
            {
                if (msg == WM_SIZE && pCtrl != IntPtr.Zero)
                {
                    if (GetClientRect(h, out RECT r))
                        VtblPutBounds(pCtrl, new RECT { left = 0, top = 0, right = r.right, bottom = r.bottom });
                }
                else if (msg == WM_TIMER && (uint)w == TIMER_ID)
                {
                    if (cancellationToken.IsCancellationRequested && !done)
                    {
                        done = true;
                        tcs.TrySetCanceled(cancellationToken);
                        PostQuitMessage(0);
                    }
                }
                else if (msg == WM_CLOSE)
                {
                    DestroyWindow(h);
                    return IntPtr.Zero;
                }
                else if (msg == WM_DESTROY)
                {
                    PostQuitMessage(0);
                    return IntPtr.Zero;
                }
                return DefWindowProc(h, msg, w, l);
            };

            _wndProcKeepAlive = wndProc;
            IntPtr wndProcPtr = Marshal.GetFunctionPointerForDelegate(wndProc);

            // Explicit COM STA initialisation — Unity Mono may not call CoInitializeEx
            // for new managed threads even when ApartmentState.STA is requested.
            int coHr = CoInitializeEx(IntPtr.Zero, 0x2 /*COINIT_APARTMENTTHREADED*/);
            if (coHr < 0 && (uint)coHr != 0x80010106u) throw new COMException("CoInitializeEx", coHr);
            bool coInited = (uint)coHr != 0x80010106u; // not RPC_E_CHANGED_MODE
            Debug.Log($"[WebView2] CoInitializeEx hr=0x{coHr:X8}");

            try
            {
                // ---- Step 1: Register window class ----
                Debug.Log("[WebView2] Step 1: RegisterClassEx");

                var wc = new WNDCLASSEX
                {
                    cbSize        = Marshal.SizeOf(typeof(WNDCLASSEX)),
                    lpfnWndProc   = wndProcPtr,
                    hInstance     = hInst,
                    hbrBackground = (IntPtr)(COLOR_WINDOW + 1),
                    lpszClassName = className,
                };
                ushort classAtom = RegisterClassEx(ref wc);
                if (classAtom == 0)
                    throw new InvalidOperationException($"RegisterClassEx err={Marshal.GetLastWin32Error()}");
                Debug.Log($"[WebView2] Registered window class '{className}' atom={classAtom}");

                // ---- Step 2: Create host window (hidden until WebView2 is ready) ----
                Debug.Log("[WebView2] Step 2: CreateWindowEx");
                hwnd = CreateWindowEx(0, className, "Emotiv Login",
                    WS_OVERLAPPEDWINDOW, 100, 100, 860, 720,
                    IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
                if (hwnd == IntPtr.Zero)
                    throw new InvalidOperationException(
                        $"CreateWindowEx err={Marshal.GetLastWin32Error()} class='{className}' atom={classAtom}");
                if (!SetWindowText(hwnd, "Emotiv Login"))
                    Debug.LogWarning($"[WebView2] SetWindowText err={Marshal.GetLastWin32Error()}");

                // Diagnostic: read back what Windows actually stored for the caption,
                // to distinguish a native-storage truncation from a rendering-only glitch.
                int readLen = GetWindowTextLength(hwnd);
                var sb = new System.Text.StringBuilder(readLen + 1);
                GetWindowText(hwnd, sb, sb.Capacity);
                Debug.Log($"[WebView2] Title readback: len={readLen} text='{sb}'");
                SetTimer(hwnd, (UIntPtr)TIMER_ID, 300, IntPtr.Zero);

                // ---- Step 3a: Verify Runtime is installed ----
                Debug.Log("[WebView2] Step 3a: Checking runtime version");
                int vHr = GetAvailableCoreWebView2BrowserVersionString(null, out IntPtr vPtr);
                if (vHr < 0)
                    throw new InvalidOperationException(
                        $"WebView2 Runtime not available (hr=0x{vHr:X8}). " +
                        "Install from https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                string runtimeVersion = vPtr != IntPtr.Zero ? Marshal.PtrToStringUni(vPtr) : "?";
                if (vPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(vPtr);
                Debug.Log($"[WebView2] Runtime: {runtimeVersion}");

                string userDataFolder = Path.Combine(Path.GetTempPath(), "EmotivWebView2Data", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(userDataFolder);

                // ---- Step 3b: Create environment via DIRECT P/Invoke + manual vtable ----
                // CoreWebView2Environment.CreateAsync CRASHES in Unity/Mono because Mono's
                // CCW for ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler is broken.
                // We call CreateCoreWebView2EnvironmentWithOptions directly and supply our own
                // hand-crafted COM handler (unmanaged heap + function pointers).
                Debug.Log("[WebView2] Step 3b: CreateCoreWebView2EnvironmentWithOptions (manual vtable handler)");
                var envState = new ComCallbackState();
                envGch  = GCHandle.Alloc(envState);
                hEnvH   = AllocComHandler(Marshal.GetFunctionPointerForDelegate(_s_envInv), envGch);

                int hr3 = CreateCoreWebView2EnvironmentWithOptions(
                    null, userDataFolder, IntPtr.Zero, hEnvH);
                Debug.Log($"[WebView2] Step 3c: hr=0x{hr3:X8}");
                if (hr3 < 0) throw new COMException("CreateCoreWebView2EnvironmentWithOptions", hr3);

                PumpUntilSignaled(() => envState.Fired, cancellationToken);
                if (cancellationToken.IsCancellationRequested || done) return;
                if (envState.Hr < 0) throw new COMException("Env callback", envState.Hr);
                pEnv = envState.ResultPtr;
                Debug.Log($"[WebView2] Step 3d: pEnv=0x{pEnv.ToInt64():X}");

                // ---- Step 4: Create controller ----
                Debug.Log("[WebView2] Step 4: CreateCoreWebView2Controller");
                var ctrlState = new ComCallbackState();
                ctrlGch = GCHandle.Alloc(ctrlState);
                hCtrlH  = AllocComHandler(Marshal.GetFunctionPointerForDelegate(_s_ctrlInv), ctrlGch);

                int hr4 = VtblCreateController(pEnv, hwnd, hCtrlH);
                Debug.Log($"[WebView2] Step 4b: hr=0x{hr4:X8}");
                if (hr4 < 0) throw new COMException("CreateCoreWebView2Controller", hr4);

                PumpUntilSignaled(() => ctrlState.Fired, cancellationToken);
                if (cancellationToken.IsCancellationRequested || done) return;
                if (ctrlState.Hr < 0) throw new COMException("Ctrl callback", ctrlState.Hr);
                pCtrl = ctrlState.ResultPtr;
                Debug.Log($"[WebView2] Step 4c: pCtrl=0x{pCtrl.ToInt64():X}");

                // ---- Step 5: Configure controller ----
                VtblPutIsVisible(pCtrl, true);
                if (GetClientRect(hwnd, out RECT rc))
                    VtblPutBounds(pCtrl, new RECT { left = 0, top = 0, right = rc.right, bottom = rc.bottom });

                int hr5 = VtblGetCoreWebView2(pCtrl, out pWV);
                if (hr5 < 0 || pWV == IntPtr.Zero) throw new COMException("get_CoreWebView2", hr5);
                Debug.Log($"[WebView2] Step 5: pWV=0x{pWV.ToInt64():X}");

                // ---- Step 6: Subscribe NavigationStarting + navigate ----
                var navState = new NavHandlerState { CallbackUriPrefix = callbackUriPrefix, Hwnd = hwnd };
                navGch = GCHandle.Alloc(navState);
                hNavH  = AllocComHandler(Marshal.GetFunctionPointerForDelegate(_s_navInv), navGch);
                navToken = VtblAddNavigationStarting(pWV, hNavH);

                VtblNavigate(pWV, authUrl);
                Debug.Log("[WebView2] Step 6: Navigating — showing window");
                ShowWindow(hwnd, SW_SHOWNORMAL);
                UpdateWindow(hwnd);

                // ---- Main message loop ----
                // GetMessage returns >0 for messages, 0 for WM_QUIT, -1 for error.
                MSG msg;
                int gmRet;
                while ((gmRet = GetMessage(out msg, IntPtr.Zero, 0, 0)) > 0)
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }

                // Decide outcome
                if (navState.Fired)
                    tcs.TrySetResult(navState.CallbackUrl);
                else if (!done)
                    tcs.TrySetException(new OperationCanceledException("Login window closed by user."));
            }
            catch (Exception ex)
            {
                Debug.LogError($"[WebView2] Init failed: {FormatEx(ex)}");
                if (!done) tcs.TrySetException(ex);
                if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
            }
            finally
            {
                if (hwnd    != IntPtr.Zero) KillTimer(hwnd, (UIntPtr)TIMER_ID);
                if (pWV     != IntPtr.Zero && navToken.value != 0) VtblRemoveNavigationStarting(pWV, navToken);
                if (pCtrl   != IntPtr.Zero) VtblClose(pCtrl);
                VtblRelease(pWV);
                VtblRelease(pCtrl);
                VtblRelease(pEnv);
                if (hNavH  != IntPtr.Zero) Marshal.FreeHGlobal(hNavH);
                if (hCtrlH != IntPtr.Zero) Marshal.FreeHGlobal(hCtrlH);
                if (hEnvH  != IntPtr.Zero) Marshal.FreeHGlobal(hEnvH);
                if (navGch.IsAllocated)  navGch.Free();
                if (ctrlGch.IsAllocated) ctrlGch.Free();
                if (envGch.IsAllocated)  envGch.Free();
                UnregisterClass(className, hInst);
                _wndProcKeepAlive = null;
                GC.KeepAlive(wndProc);
                if (coInited) CoUninitialize();
            }
        }

        // -----------------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------------

        private static void PumpUntilSignaled(Func<bool> signaled, CancellationToken ct)
        {
            while (!signaled() && !ct.IsCancellationRequested)
            {
                MsgWaitForMultipleObjects(0, null, false, 50, QS_ALLINPUT);
                MSG m;
                while (PeekMessage(out m, IntPtr.Zero, 0, 0, PM_REMOVE))
                {
                    if (m.message == WM_QUIT) { PostQuitMessage(0); return; }
                    TranslateMessage(ref m);
                    DispatchMessage(ref m);
                }
            }
        }

        private static string FormatEx(Exception ex)
            => ex is COMException c
                ? $"COMException 0x{c.HResult:X8}: {c.Message}"
                : $"{ex.GetType().Name}: {ex.Message}";

        /// <summary>
        /// Loads WebView2Loader.dll by full path before any direct P/Invoke.
        /// Windows DLL search starts from Unity.exe directory, not the UPM package.
        /// </summary>
        private static void PreloadWebView2Loader()
        {
            try
            {
                // Locate the directory where Unity placed the managed assemblies for this package.
                string dir = Path.GetDirectoryName(typeof(WindowsWebView2Login).Assembly.Location);
                string[] candidates = {
                    Path.Combine(dir,     "WebView2Loader.dll"),
                    Path.Combine(dir, "..", "Plugins", "x86_64", "WebView2Loader.dll"),
                    Path.Combine(dir, "..", "Plugins",           "WebView2Loader.dll"),
                };
                foreach (string c in candidates)
                {
                    string full = Path.GetFullPath(c);
                    if (!File.Exists(full)) continue;
                    IntPtr h = LoadLibrary(full);
                    if (h != IntPtr.Zero) { Debug.Log($"[WebView2] Loaded WebView2Loader.dll: {full}"); return; }
                    Debug.LogWarning($"[WebView2] LoadLibrary failed: {full} err={Marshal.GetLastWin32Error()}");
                }
                Debug.LogWarning("[WebView2] WebView2Loader.dll not found.");
            }
            catch (Exception ex) { Debug.LogWarning($"[WebView2] PreloadWebView2Loader: {ex.Message}"); }
        }
    }
}
#endif
