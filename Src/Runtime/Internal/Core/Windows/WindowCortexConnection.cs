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

            const string dllName = "EmotivCortexLib.dll";

            foreach (var searchPath in GetDllSearchPaths())
            {
                if (string.IsNullOrEmpty(searchPath)) continue;

                string fullPath = Path.Combine(searchPath, dllName).Replace('/', '\\');
                if (!File.Exists(fullPath)) continue;

                try
                {
                    // Prepend this lib directory to QT_PLUGIN_PATH so Qt's plugin loader finds
                    // TLS/platform plugins (e.g. lib/tls/, lib/platforms/) before any Qt DLL
                    // initializes, while preserving any pre-existing host value.
                    string libDir = Path.GetDirectoryName(fullPath);
                    string existingPluginPath = Environment.GetEnvironmentVariable("QT_PLUGIN_PATH") ?? string.Empty;
                    bool pluginPathChanged = false;
                    if (!existingPluginPath.Split(Path.PathSeparator).Contains(libDir, StringComparer.OrdinalIgnoreCase))
                    {
                        string newPluginPath = string.IsNullOrEmpty(existingPluginPath)
                            ? libDir
                            : libDir + Path.PathSeparator + existingPluginPath;
                        Environment.SetEnvironmentVariable("QT_PLUGIN_PATH", newPluginPath);
                        pluginPathChanged = true;
                    }

                    PreloadDependencies(libDir, dllName);

                    if (LoadLibrary(fullPath) != IntPtr.Zero)
                    {
                        _platformLoaded = true;
                        return;
                    }

                    // Loading failed — restore QT_PLUGIN_PATH to its original value so this
                    // lib directory does not linger for unrelated Qt components.
                    if (pluginPathChanged)
                    {
                        Environment.SetEnvironmentVariable("QT_PLUGIN_PATH",
                            string.IsNullOrEmpty(existingPluginPath) ? null : existingPluginPath);
                    }

                    int errorCode = Marshal.GetLastWin32Error();
                    CortexLog.Error("[CortexConnectionBase.Windows]", () => $"LoadLibrary returned null for: {fullPath}. Windows error code: {errorCode}.");
                }
                catch (Exception ex)
                {
                    CortexLog.Error("[CortexConnectionBase.Windows]", () => $"Failed to load DLL: {ex.GetType().Name}: {ex.Message}");
                }
            }

            CortexLog.Error("[CortexConnectionBase.Windows]", () => "EmotivCortexLib.dll not found in any search path or failed to load. Check: 1) DLL file exists, 2) All DLL dependencies present (run 'dumpbin /dependents EmotivCortexLib.dll' in Visual Studio prompt), 3) File permissions.");
        }

        private static System.Collections.Generic.IEnumerable<string> GetDllSearchPaths()
        {
            // UnityEditor reflection (works in Editor)
            string packageResolvedPath = null;
            try
            {
                var t = Type.GetType("UnityEditor.PackageManager.PackageInfo, UnityEditor");
                var m = t?.GetMethod("FindForAssembly", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public, null, new[] { typeof(System.Reflection.Assembly) }, null);
                var pi = m?.Invoke(null, new object[] { typeof(CortexConnectionBase).Assembly });
                packageResolvedPath = t?.GetProperty("resolvedPath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)?.GetValue(pi) as string;
            }
            catch { }

            if (!string.IsNullOrEmpty(packageResolvedPath))
                yield return Path.Combine(packageResolvedPath, "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib");

            // Library/PackageCache scan (handles version hashes)
            string packageCacheDir = Path.Combine(UnityEngine.Application.dataPath, "..", "Library", "PackageCache");
            if (Directory.Exists(packageCacheDir))
            {
                foreach (var dir in Directory.GetDirectories(packageCacheDir, "com.emotiv.cortex*"))
                    yield return Path.Combine(dir, "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib");
            }

            yield return Path.Combine(UnityEngine.Application.dataPath, "..", "Packages", "com.emotiv.cortex", "Runtime", "Internal", "Core", "Windows", "EmbeddedLib", "lib");
            yield return Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "");
            yield return Environment.CurrentDirectory;
        }

        private static void PreloadDependencies(string libDir, string skipDll)
        {
            if (string.IsNullOrEmpty(libDir) || !Directory.Exists(libDir)) return;

            var pending = Directory.GetFiles(libDir, "*.dll")
                .Where(p => !string.Equals(Path.GetFileName(p), skipDll, StringComparison.OrdinalIgnoreCase))
                .ToList();

            while (pending.Count > 0)
            {
                var failed = pending.Where(p => LoadLibrary(p) == IntPtr.Zero).ToList();
                if (failed.Count == pending.Count) break;
                pending = failed;
            }

            if (pending.Count > 0)
                CortexLog.Info("[CortexConnectionBase.Windows]", () => $"Some dependency DLLs could not be pre-loaded: {string.Join(", ", pending.Select(Path.GetFileName))}");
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
