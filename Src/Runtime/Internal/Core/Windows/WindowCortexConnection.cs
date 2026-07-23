#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public partial class CortexConnectionBase
    {
        private const string Lib = "EmotivCortexLib";
        private static bool _platformLoaded;

        [DllImport(Lib, EntryPoint = "cortexLib_start", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_start(StartedCallback handler);
        [DllImport(Lib, EntryPoint = "cortexLib_stop", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_stop();
        [DllImport(Lib, EntryPoint = "cortexLib_setLogHandler", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexLib_setLogHandler(int logLevel, LogCallback handler);

        [DllImport(Lib, EntryPoint = "cortexClient_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr cortexClient_create(ResponseCallback handler);
        [DllImport(Lib, EntryPoint = "cortexClient_sendRequest", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_sendRequest(IntPtr client, IntPtr requestMessage, UIntPtr size);
        [DllImport(Lib, EntryPoint = "cortexClient_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void cortexClient_destroy(IntPtr client);

        static partial void EnsurePlatformLoaded()
        {
            if (_platformLoaded) return;

            var searchPaths = new System.Collections.Generic.List<string>();
            
            // Try to resolve package path via UnityEditor reflection
            try
            {
                var packageInfoType = Type.GetType("UnityEditor.PackageManager.PackageInfo, UnityEditor");
                var findMethodInfo = packageInfoType?.GetMethod("FindForAssembly", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public, null, new[] { typeof(System.Reflection.Assembly) }, null);
                var packageInfoInstance = findMethodInfo?.Invoke(null, new object[] { typeof(CortexConnectionBase).Assembly });
                var resolvedPathProperty = packageInfoType?.GetProperty("resolvedPath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                string packageResolvedPath = resolvedPathProperty?.GetValue(packageInfoInstance) as string;
                
                if (!string.IsNullOrEmpty(packageResolvedPath))
                    searchPaths.Add(Path.Combine(packageResolvedPath, "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib"));
            }
            catch { }
            
            // Scan Library/PackageCache for com.emotiv.cortex* (handles version hashes)
            string packageCacheDir = Path.Combine(UnityEngine.Application.dataPath, "..", "Library", "PackageCache");
            if (Directory.Exists(packageCacheDir))
            {
                foreach (var dir in Directory.GetDirectories(packageCacheDir, "com.emotiv.cortex*"))
                {
                    string dllPath = Path.Combine(dir, "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib");
                    if (!searchPaths.Contains(dllPath))
                        searchPaths.Add(dllPath);
                }
            }
            
            searchPaths.Add(Path.Combine(UnityEngine.Application.dataPath, "..", "Packages", "com.emotiv.cortex", "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib"));
            searchPaths.Add(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? ""));
            searchPaths.Add(Environment.CurrentDirectory);

            const string dllName = "EmotivCortexLib.dll";
            bool found = false;

            foreach (var searchPath in searchPaths)
            {
                if (string.IsNullOrEmpty(searchPath)) continue;
                
                string fullPath = Path.Combine(searchPath, dllName).Replace('/', '\\');
                
                if (!File.Exists(fullPath)) continue;

                try
                {
                    string libDir = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(libDir) && Directory.Exists(libDir))
                    {
                        var pending = new System.Collections.Generic.List<string>(
                            Directory.GetFiles(libDir, "*.dll")
                                .Where(p => !string.Equals(Path.GetFileName(p), dllName, StringComparison.OrdinalIgnoreCase)));
                        
                        int maxPasses = pending.Count + 1;
                        while (pending.Count > 0 && maxPasses-- > 0)
                        {
                            var stillPending = new System.Collections.Generic.List<string>();
                            foreach (var depPath in pending)
                            {
                                if (LoadLibrary(depPath) == IntPtr.Zero)
                                    stillPending.Add(depPath);
                            }
                            if (stillPending.Count == pending.Count) break;
                            pending = stillPending;
                        }
                        
                        if (pending.Count > 0)
                            CortexLog.Info("[CortexConnectionBase.Windows]", () => $"Some dependency DLLs could not be pre-loaded: {string.Join(", ", pending.Select(p => Path.GetFileName(p)))}");
                    }
                    
                    IntPtr handle = LoadLibrary(fullPath);
                    if (handle != IntPtr.Zero)
                    {
                        _platformLoaded = true;
                        found = true;
                        break;
                    }
                    
                    int errorCode = Marshal.GetLastWin32Error();
                    CortexLog.Error("[CortexConnectionBase.Windows]", () => $"LoadLibrary returned null for: {fullPath}. Windows error code: {errorCode}.");
                }
                catch (Exception ex)
                {
                    CortexLog.Error("[CortexConnectionBase.Windows]", () => $"Failed to load DLL: {ex.GetType().Name}: {ex.Message}");
                }
            }

            if (!found)
                CortexLog.Error("[CortexConnectionBase.Windows]", () => "EmotivCortexLib.dll not found in any search path or failed to load. Check: 1) DLL file exists, 2) All DLL dependencies present (run 'dumpbin /dependents EmotivCortexLib.dll' in Visual Studio prompt), 3) File permissions.");
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LoadLibrary(string dllToLoad);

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

    public sealed class WindowCortexConnection : CortexConnectionBase
    {
        public WindowCortexConnection(CortexLogLevel logLevel)
            : base(logLevel)
        {
        }
    }
}
#endif
