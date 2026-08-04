#if UNITY_STANDALONE_OSX || (UNITY_EDITOR_OSX && !UNITY_STANDALONE_WIN && !UNITY_IOS && !UNITY_ANDROID)
using System;
using System.IO;
using System.Runtime.InteropServices;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public partial class CortexConnectionBase
    {
        private const string FrameworkName = "EmotivCortexLib.framework";
        private const string LibraryName = "EmotivCortexLib";
        private static IntPtr sLibraryHandle = IntPtr.Zero;
        
        private const int RtldNow = 2;
        private const int RtldGlobal = 8;

        [DllImport("libdl", EntryPoint = "dlopen")]
        private static extern IntPtr dlopen(string fileName, int flags);

        [DllImport("libdl", EntryPoint = "dlsym")]
        private static extern IntPtr dlsym(IntPtr handle, string symbol);

        [DllImport("libdl", EntryPoint = "dlerror")]
        private static extern IntPtr dlerror();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void cortexLib_start_delegate(StartedCallback handler);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void cortexLib_stop_delegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void cortexLib_setLogHandler_delegate(int logLevel, LogCallback handler);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr cortexClient_create_delegate(ResponseCallback handler);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void cortexClient_sendRequest_delegate(IntPtr client, IntPtr requestMessage, UIntPtr size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void cortexClient_destroy_delegate(IntPtr client);

        private static cortexLib_start_delegate _cortexLib_start;
        private static cortexLib_stop_delegate _cortexLib_stop;
        private static cortexLib_setLogHandler_delegate _cortexLib_setLogHandler;
        private static cortexClient_create_delegate _cortexClient_create;
        private static cortexClient_sendRequest_delegate _cortexClient_sendRequest;
        private static cortexClient_destroy_delegate _cortexClient_destroy;

        static partial void EnsurePlatformLoaded()
        {
            if (sLibraryHandle != IntPtr.Zero) return;

            string dataPath = UnityEngine.Application.dataPath;
            string contentsDir = dataPath.Replace("/Resources/Data", "");
            string appFrameworkPath = Path.Combine(contentsDir, "Frameworks", FrameworkName);

#if UNITY_EDITOR_OSX
            string packageFrameworkPath = null;
            try
            {
                var t = Type.GetType("UnityEditor.PackageManager.PackageInfo, UnityEditor");
                var m = t?.GetMethod("FindForAssembly", new[] { typeof(System.Reflection.Assembly) });
                var pi = m?.Invoke(null, new object[] { typeof(CortexConnectionBase).Assembly });
                var resolvedPath = t?.GetProperty("resolvedPath")?.GetValue(pi) as string;
                if (!string.IsNullOrEmpty(resolvedPath))
                {
                    packageFrameworkPath = Path.Combine(resolvedPath, "Runtime", "Internal", "Core", "MacOS", FrameworkName);
                }
            }
            catch
            {
                // UnityEditor assembly may not be referenced by the runtime asmdef; fall back to Packages/ path.
            }

            if (string.IsNullOrEmpty(packageFrameworkPath))
            {
                packageFrameworkPath = Path.Combine(Path.GetDirectoryName(dataPath), "Packages", "com.emotiv.cortex", "Runtime", "Internal", "Core", "MacOS", FrameworkName);
            }

            string tempFrameworkPath = CopyFrameworkToTemp(packageFrameworkPath);
            string[] candidates = tempFrameworkPath != null
                ? new[] { appFrameworkPath, tempFrameworkPath, packageFrameworkPath }
                : new[] { appFrameworkPath, packageFrameworkPath };
#else
            string[] candidates = new[] { appFrameworkPath };
#endif

            CortexLog.Info("[CortexConnection]", () => $"Searching framework candidates: {string.Join(" | ", candidates)}");

            foreach (string candidate in candidates)
            {
                string resolvedBinary = ResolveFrameworkBinary(candidate);
                if (resolvedBinary == null) continue;

                string frameworkBundle = GetFrameworkBundlePath(candidate);
                PreloadQtFrameworks(frameworkBundle);
                frameworkBundle = candidate.EndsWith(".framework", StringComparison.Ordinal) ? candidate : Path.GetDirectoryName(candidate);

                CortexLog.Info("[CortexConnection]", () => $"Trying dlopen binary: {resolvedBinary}");
                sLibraryHandle = dlopen(resolvedBinary, RtldNow | RtldGlobal);

                if (sLibraryHandle != IntPtr.Zero)
                {
                    CortexLog.Info("[CortexConnection]", () => $"Loaded native library successfully: {resolvedBinary}");
                    BindDynamicFunctions();
                    return;
                }

                IntPtr candidateErrorPtr = dlerror();
                string candidateError = candidateErrorPtr != IntPtr.Zero ? Marshal.PtrToStringUTF8(candidateErrorPtr) : string.Empty;
                CortexLog.Warn("[CortexConnection]", () => $"dlopen failed. dlerror={candidateError}");

                if (!string.IsNullOrEmpty(frameworkBundle) && Directory.Exists(frameworkBundle))
                {
                    CortexLog.Info("[CortexConnection]", () => $"Trying dlopen framework bundle: {frameworkBundle}");
                    sLibraryHandle = dlopen(frameworkBundle, RtldNow | RtldGlobal);

                    if (sLibraryHandle != IntPtr.Zero)
                    {
                        CortexLog.Info("[CortexConnection]", () => $"Loaded native framework bundle successfully: {frameworkBundle}");
                        BindDynamicFunctions();
                        return;
                    }

                    candidateErrorPtr = dlerror();
                    candidateError = candidateErrorPtr != IntPtr.Zero ? Marshal.PtrToStringUTF8(candidateErrorPtr) : string.Empty;
                    CortexLog.Warn("[CortexConnection]", () => $"dlopen framework bundle failed. dlerror={candidateError}");
                }
            }

            throw new DllNotFoundException($"Failed to load native binary.");
        }

        private static void BindDynamicFunctions()
        {
            _cortexLib_start = GetFunction<cortexLib_start_delegate>("cortexLib_start");
            _cortexLib_stop = GetFunction<cortexLib_stop_delegate>("cortexLib_stop");
            _cortexLib_setLogHandler = GetFunction<cortexLib_setLogHandler_delegate>("cortexLib_setLogHandler");
            _cortexClient_create = GetFunction<cortexClient_create_delegate>("cortexClient_create");
            _cortexClient_sendRequest = GetFunction<cortexClient_sendRequest_delegate>("cortexClient_sendRequest");
            _cortexClient_destroy = GetFunction<cortexClient_destroy_delegate>("cortexClient_destroy");
        }

        private static T GetFunction<T>(string name) where T : Delegate
        {
            IntPtr procAddress = dlsym(sLibraryHandle, name);
            if (procAddress == IntPtr.Zero) throw new EntryPointNotFoundException($"Missing: {name}");
            return Marshal.GetDelegateForFunctionPointer<T>(procAddress);
        }

        private static string ResolveFrameworkBinary(string frameworkPath)
        {
            if (!Directory.Exists(frameworkPath)) 
            {
                CortexLog.Warn("[CortexConnection]", () => $"Framework path does not exist: {frameworkPath}");
                return null;
            }

            // Try multiple binary locations within the framework bundle
            string[] possiblePaths = new[]
            {
                Path.Combine(frameworkPath, "Contents", "MacOS", LibraryName),
                Path.Combine(frameworkPath, "Versions", "Current", LibraryName),
                Path.Combine(frameworkPath, "Versions", "A", LibraryName),
                Path.Combine(frameworkPath, LibraryName)
            };

            foreach (string binaryPath in possiblePaths)
            {
                if (File.Exists(binaryPath))
                {
                    CortexLog.Info("[CortexConnection]", () => $"Found framework binary: {binaryPath}");
                    return binaryPath;
                }
            }

            CortexLog.Warn("[CortexConnection]", () => $"No binary found under framework: {frameworkPath}");
            return null;
        }

        private static string GetFrameworkBundlePath(string frameworkPath)
        {
            if (string.IsNullOrEmpty(frameworkPath)) return null;

            if (Directory.Exists(frameworkPath) && Path.GetFileName(frameworkPath) == FrameworkName)
                return frameworkPath;

            if (File.Exists(frameworkPath))
                return Directory.GetParent(frameworkPath)?.Parent?.FullName;

            return null;
        }

        private static void PreloadQtFrameworks(string frameworkBundle)
        {
            if (string.IsNullOrEmpty(frameworkBundle) || !Directory.Exists(frameworkBundle)) return;

            string qtFrameworksDir = Path.Combine(frameworkBundle, "Contents", "Frameworks");
            if (!Directory.Exists(qtFrameworksDir)) return;

            string[] preloadOrder = new[]
            {
                "QtCore.framework",
                "QtCore5Compat.framework",
                "QtNetwork.framework",
                "QtDBus.framework",
                "QtGui.framework",
                "QtWidgets.framework",
                "QtQml.framework",
                "QtQmlModels.framework",
                "QtQmlWorkerScript.framework",
                "QtQuick.framework",
                "QtConcurrent.framework",
                "QtBluetooth.framework",
                "QtSerialPort.framework",
                "QtWebSockets.framework",
                "QtSvg.framework",
                "QtStateMachine.framework",
                "QtVirtualKeyboard.framework",
                "QtVirtualKeyboardQml.framework"
            };

            foreach (string frameworkName in preloadOrder)
            {
                string qtFrameworkDir = Path.Combine(qtFrameworksDir, frameworkName);
                if (!Directory.Exists(qtFrameworkDir)) continue;

                string qtBinaryName = Path.GetFileNameWithoutExtension(qtFrameworkDir);
                string qtBinaryPath = Path.Combine(qtFrameworkDir, qtBinaryName);

                if (!File.Exists(qtBinaryPath))
                    qtBinaryPath = Path.Combine(qtFrameworkDir, "Versions", "Current", qtBinaryName);

                if (!File.Exists(qtBinaryPath))
                    qtBinaryPath = Path.Combine(qtFrameworkDir, "Versions", "A", qtBinaryName);

                if (!File.Exists(qtBinaryPath))
                    continue;

                CortexLog.Info("[CortexConnection]", () => $"Preloading Qt framework: {qtBinaryPath}");
                IntPtr handle = dlopen(qtBinaryPath, RtldNow | RtldGlobal);
                if (handle == IntPtr.Zero)
                {
                    IntPtr errorPtr = dlerror();
                    string error = errorPtr != IntPtr.Zero ? Marshal.PtrToStringUTF8(errorPtr) : string.Empty;
                    CortexLog.Warn("[CortexConnection]", () => $"Failed to preload Qt framework {qtBinaryPath}. dlerror={error}");
                }
            }
        }

#if UNITY_EDITOR_OSX
        private static string CopyFrameworkToTemp(string frameworkPath)
        {
            if (!Directory.Exists(frameworkPath)) return null;

            string tempRoot = Path.Combine(Path.GetTempPath(), "EmotivCortexEditor");
            Directory.CreateDirectory(tempRoot);

            string targetPath = Path.Combine(tempRoot, Path.GetFileName(frameworkPath));
            if (Directory.Exists(targetPath)) return targetPath;

            CopyDirectory(frameworkPath, targetPath);
            return targetPath;
        }

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);

            foreach (string filePath in Directory.GetFiles(sourceDir))
            {
                string targetFilePath = Path.Combine(targetDir, Path.GetFileName(filePath));
                File.Copy(filePath, targetFilePath, true);
            }

            foreach (string directoryPath in Directory.GetDirectories(sourceDir))
            {
                string targetSubDir = Path.Combine(targetDir, Path.GetFileName(directoryPath));
                CopyDirectory(directoryPath, targetSubDir);
            }
        }
#endif

        static partial void NativeStart(StartedCallback handler) => _cortexLib_start?.Invoke(handler);
        static partial void NativeStop() => _cortexLib_stop?.Invoke();
        static partial void NativeSetLogHandler(int logLevel, LogCallback handler) => _cortexLib_setLogHandler?.Invoke(logLevel, handler);
        static partial void NativeCreateClient(ResponseCallback handler, ref IntPtr client) => client = _cortexClient_create != null ? _cortexClient_create.Invoke(handler) : IntPtr.Zero;
        static partial void NativeSendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size) => _cortexClient_sendRequest?.Invoke(client, requestMessage, size);
        static partial void NativeDestroyClient(IntPtr client) => _cortexClient_destroy?.Invoke(client);
    }

    // A Cortex connection implementation for macOS platforms (Standalone and Editor).
    public sealed class MacOSCortexConnection : CortexConnectionBase
    {
        public MacOSCortexConnection(CortexLogLevel logLevel) : base(logLevel) { }
    }
}
#endif
