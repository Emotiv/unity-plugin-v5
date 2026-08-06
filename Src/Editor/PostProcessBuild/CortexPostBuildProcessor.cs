using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Callbacks;

#if UNITY_IOS
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
#endif

/// <summary>
/// Editor-only post-build hooks for the Emotiv Cortex SDK.
///
/// Supported targets:
/// - iOS: updates the generated Xcode project, adds the native frameworks, and can enable
///   automatic signing through environment variables for CI/CD.
/// - macOS Standalone: prepares the built .app bundle, copies the native framework and
///   plugins, and leaves final code signing to the host application or CI/CD pipeline.
/// - Windows Standalone: copies the native DLL and Qt plugin subdirectories into the build
///   output directory; requires no host-OS-specific tooling, so it runs from any Editor host.
/// - Android: no post-build step here; the .aar's own manifest/native libs are merged
///   automatically by Unity's Gradle build.
///
/// macOS Standalone post-processing uses macOS-only tools such as ditto, xattr,
/// chmod, and install_name_tool. For that reason, the bundle-fixup step should be run
/// from the Unity Editor on a macOS machine, even if the final app is intended for
/// distribution elsewhere. Building the macOS Standalone target from a non-macOS Editor
/// host will produce a .app missing the native framework (warning logged, build not failed).
///
/// This class is compiled only inside the Unity Editor. It does not run inside a built
/// player or inside the Unity macOS Editor runtime.
/// </summary>
[InitializeOnLoad]
public class CortexPostBuildProcessor
{
    private const string MacFrameworkName = "EmotivCortexLib.framework";

    /// <summary>
    /// Sets QT_PLUGIN_PATH for Editor play mode so Qt's plugin loader finds TLS/platform
    /// plugins in their subdirectories before any Qt DLL initializes.
    /// </summary>
    static CortexPostBuildProcessor()
    {
#if UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN
        SetEditorQtPluginPath();
#endif
    }

#if UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN
    private static void SetEditorQtPluginPath()
    {
        string libDir = FindEmbeddedLibDir();
        if (libDir == null) return;

        string existing = Environment.GetEnvironmentVariable("QT_PLUGIN_PATH") ?? string.Empty;
        if (existing.IndexOf(libDir, StringComparison.OrdinalIgnoreCase) < 0)
        {
            string newValue = string.IsNullOrEmpty(existing) ? libDir : libDir + Path.PathSeparator + existing;
            Environment.SetEnvironmentVariable("QT_PLUGIN_PATH", newValue);
        }

        // Preload all Qt dependency DLLs into the process before EmotivCortexLib.dll is
        // loaded via P/Invoke. In Editor mode the package lib dir is not on the Windows DLL
        // search path, so dependencies must be loaded explicitly.
        PreloadDependencies(libDir, "EmotivCortexLib.dll");
    }

    private static string FindEmbeddedLibDir()
    {
        // Use AssetDatabase to locate EmotivCortexLib.dll regardless of how the package
        // is installed (embedded, local file, registry, PackageCache).
        string[] guids = UnityEditor.AssetDatabase.FindAssets("EmotivCortexLib");
        foreach (string guid in guids)
        {
            string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (assetPath.EndsWith("EmotivCortexLib.dll", StringComparison.OrdinalIgnoreCase))
            {
                string fullPath = Path.GetFullPath(
                    Path.Combine(UnityEngine.Application.dataPath, "..", assetPath));
                string dir = Path.GetDirectoryName(fullPath);
                if (Directory.Exists(dir))
                    return dir;
            }
        }
        return null;
    }

    private static void PreloadDependencies(string libDir, string skipDll)
    {
        if (string.IsNullOrEmpty(libDir) || !Directory.Exists(libDir)) return;

        var pending = new List<string>(Directory.GetFiles(libDir, "*.dll")
            .Where(p => !string.Equals(Path.GetFileName(p), skipDll, StringComparison.OrdinalIgnoreCase)));

        while (pending.Count > 0)
        {
            var failed = pending.Where(p => LoadLibrary(p) == IntPtr.Zero).ToList();
            if (failed.Count == pending.Count) break;
            pending = failed;
        }

        if (pending.Count > 0)
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] Some dependency DLLs could not be pre-loaded: {string.Join(", ", pending.Select(Path.GetFileName))}");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadLibrary(string path);
#endif

#if UNITY_EDITOR
    /// <summary>
    /// Unity post-build entry point.
    ///
    /// Unity calls this method after a build completes in the Editor. The method then
    /// dispatches to the platform-specific handler based on <paramref name="target" />.
    ///
    /// CI/CD integration:
    /// - iOS: set IS_AUTO_SIGNING=true to let the SDK configure CODE_SIGN_STYLE and, when
    ///   provided, DEVELOPMENT_TEAM on the generated Xcode project.
    /// - macOS Standalone: the SDK prepares the bundle only; sign the final .app in the
    ///   host application pipeline or in your CI/CD job after Unity finishes building.
    /// </summary>
    /// <param name="target">Build target platform</param>
    /// <param name="pathToBuiltProject">Path to built project</param>
    [PostProcessBuild(1)]
    public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
    {
        UnityEngine.Debug.LogWarning($"[CortexPostBuild] Pipeline triggered by Editor for Target: {target} at path: {pathToBuiltProject}");

        switch (target)
        {
            case BuildTarget.StandaloneWindows:
            case BuildTarget.StandaloneWindows64:
                HandleWindowsPostBuild(pathToBuiltProject);
                break;
            case BuildTarget.StandaloneOSX:
#if UNITY_EDITOR_OSX
                HandleMacOSPostBuild(pathToBuiltProject);
#else
                UnityEngine.Debug.LogWarning("[CortexPostBuild] StandaloneOSX post-build steps require Unity Editor on macOS. Skipping macOS bundle processing.");
#endif
                break;
#if UNITY_IOS
            case BuildTarget.iOS:
                HandleiOSPostBuild(pathToBuiltProject);
                break;
#endif
        }
    }

    /// <summary>
    /// Windows Standalone post-build handler.
    ///
    /// This method runs after Unity creates the Windows build. It copies the native
    /// EmotivCortexLib.dll into the build directory so the P/Invoke calls can find it at runtime.
    /// </summary>
    /// <param name="pathToBuiltProject">Path to built Windows executable directory</param>
    /// <param name="target">Build target (StandaloneWindows or StandaloneWindows64)</param>
    private static void HandleWindowsPostBuild(string pathToBuiltProject)
    {
        // pathToBuiltProject may be the .exe path or its directory depending on Unity version
        string buildDir = Directory.Exists(pathToBuiltProject)
            ? pathToBuiltProject
            : Path.GetDirectoryName(pathToBuiltProject);

        // Locate the lib/ source directory containing all native DLLs
        string sourceLibDir = null;
        var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CortexPostBuildProcessor).Assembly);
        if (packageInfo != null)
        {
            sourceLibDir = Path.Combine(packageInfo.resolvedPath, "Runtime", "Internal", "Core", "Windows", "EmotivCortexLib");
        }
        else
        {
            string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            sourceLibDir = Path.Combine(projectRoot, "Packages", "com.emotiv.cortex", "Runtime", "Internal", "Core", "Windows", "EmotivCortexLib");
        }

        if (!Directory.Exists(sourceLibDir))
        {
            UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Failed to locate native lib directory at: {sourceLibDir}");
            return;
        }

        // Copy all DLLs and Qt plugin subdirectories (tls/, platforms/, etc.) to the build
        // directory, preserving relative paths so QT_PLUGIN_PATH = buildDir resolves them.
        CopyDirectoryRecursive(sourceLibDir, buildDir);

        // Write qt.conf so Qt finds plugin subdirectories (tls/, platforms/, etc.)
        // relative to buildDir without requiring QT_PLUGIN_PATH at runtime.
        WriteQtConf(buildDir);
    }

    private static void WriteQtConf(string buildDir)
    {
        string qtConfPath = Path.Combine(buildDir, "qt.conf");
        try
        {
            File.WriteAllText(qtConfPath, "[Paths]\nPlugins = .\n");
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Failed to write qt.conf: {ex.Message}");
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (var srcFile in Directory.GetFiles(sourceDir))
        {
            string destFile = Path.Combine(destDir, Path.GetFileName(srcFile));
            try
            {
                File.Copy(srcFile, destFile, overwrite: true);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Failed to copy {Path.GetFileName(srcFile)}: {ex.Message}");
            }
        }

        foreach (var srcSubDir in Directory.GetDirectories(sourceDir))
        {
            string destSubDir = Path.Combine(destDir, Path.GetFileName(srcSubDir));
            CopyDirectoryRecursive(srcSubDir, destSubDir);
        }
    }

    /// <summary>
    ///
    /// This method runs after Unity creates the macOS .app bundle. It copies the
    /// Emotiv native framework into Contents/Frameworks, copies bundled Qt frameworks and
    /// plugins, fixes executable permissions, and adds runtime search paths so the app can
    /// locate the native library at runtime.
    ///
    /// Why this should run on macOS:
    /// - The implementation shells out to macOS system tools that do not exist on Windows.
    /// - Unity may export the macOS project, but the bundle post-processing itself needs a
    ///   macOS host so these commands can complete successfully.
    ///
    /// Signing policy:
    /// - The SDK does not sign macOS Standalone builds by default.
    /// - The consuming application or CI/CD pipeline should sign the built .app as part of
    ///   its own release process.
    ///
    /// Note: Unity's macOS Editor does not call this method during normal editor usage.
    /// It only runs for a StandaloneOSX post-build.
    /// </summary>
    /// <param name="pathToBuiltProject">Path to built macOS app bundle</param>
    private static void HandleMacOSPostBuild(string pathToBuiltProject)
    {
#if !UNITY_EDITOR_OSX
        UnityEngine.Debug.Log("[CortexPostBuild] MacOS post-build handler is only supported on macOS Editor. Skipping.");
        return;
#else
        if (IsXcodeProjectExport(pathToBuiltProject))
        {
            throw new NotSupportedException($"[CortexPostBuild] macOS Xcode project export is not yet supported. Use the macOS Standalone (.app) build target instead. Path: {pathToBuiltProject}");
        }

        string frameworksDir = Path.Combine(pathToBuiltProject, "Contents", "Frameworks");
        string destFrameworkPath = Path.Combine(frameworksDir, MacFrameworkName);

        // Locate framework source. This works both when the SDK is installed as a UPM
        // package and when it is embedded directly in the project.
        string sourceFrameworkPath = null;
        var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CortexPostBuildProcessor).Assembly);
        if (packageInfo != null)
        {
            sourceFrameworkPath = Path.Combine(packageInfo.resolvedPath, "Runtime", "Internal", "Core", "MacOS", MacFrameworkName);
        }
        else
        {
            string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            sourceFrameworkPath = Path.Combine(projectRoot, "Packages", "com.emotiv.cortex", "Runtime", "Internal", "Core", "MacOS", MacFrameworkName);
        }

        if (!Directory.Exists(sourceFrameworkPath))
        {
            UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Failed to locate framework source at: {sourceFrameworkPath}");
            return;
        }

        if (Directory.Exists(destFrameworkPath)) Directory.Delete(destFrameworkPath, true);
        Directory.CreateDirectory(frameworksDir);

        // Copy the main native framework into the macOS app bundle.
        RunDirectCommand("/usr/bin/ditto", $"\"{sourceFrameworkPath}\" \"{destFrameworkPath}\"");

        // Copy any embedded Qt frameworks so the runtime bundle stays self-contained.
        string embeddedSourceFwsDir = Path.Combine(sourceFrameworkPath, "Contents", "Frameworks");
        if (Directory.Exists(embeddedSourceFwsDir))
        {
            foreach (var srcFw in Directory.GetDirectories(embeddedSourceFwsDir, "*.framework"))
            {
                string destFw = Path.Combine(frameworksDir, Path.GetFileName(srcFw));
                if (Directory.Exists(destFw)) Directory.Delete(destFw, true);
                RunDirectCommand("/usr/bin/ditto", $"\"{srcFw}\" \"{destFw}\"");
                UnityEngine.Debug.Log($"[CortexPostBuild] Copied embedded framework: {destFw}");
            }
        }

        // Copy embedded plugins such as platform, imageformat, and codec modules.
        string embeddedSourcePluginsDir = Path.Combine(sourceFrameworkPath, "Contents", "PlugIns");
        string destPluginsDir = Path.Combine(pathToBuiltProject, "Contents", "PlugIns");
        if (Directory.Exists(embeddedSourcePluginsDir))
        {
            Directory.CreateDirectory(destPluginsDir);
            foreach (var srcPluginDir in Directory.GetDirectories(embeddedSourcePluginsDir))
            {
                string destPlugin = Path.Combine(destPluginsDir, Path.GetFileName(srcPluginDir));
                if (Directory.Exists(destPlugin)) Directory.Delete(destPlugin, true);
                RunDirectCommand("/usr/bin/ditto", $"\"{srcPluginDir}\" \"{destPlugin}\"");
                UnityEngine.Debug.Log($"[CortexPostBuild] Copied embedded plugin: {destPlugin}");
            }
        }

        // Locate the native framework binary. Different framework layouts use different
        // binary paths, so we probe the common locations.
        string frameworkBinary = Path.Combine(destFrameworkPath, "Contents", "MacOS", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "Versions", "Current", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "Versions", "A", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "EmotivCortexLib");

        if (File.Exists(frameworkBinary))
        {
            UnityEngine.Debug.Log($"[CortexPostBuild] Unlocking extended attributes and preparing binary: {frameworkBinary}");

            // Remove quarantine attributes from the built app bundle so macOS can execute
            // the copied native binaries without blocking them.
            RunDirectCommand("/usr/bin/xattr", $"-cr \"{pathToBuiltProject}\"");
            RunDirectCommand("/bin/chmod", $"+x \"{frameworkBinary}\"");
            
            // Ensure bundled binaries remain executable after the copy.
            string[] files = Directory.GetFiles(destFrameworkPath, "*", SearchOption.AllDirectories);
            foreach (var file in files) {
                string fileName = Path.GetFileName(file);
                if (!fileName.Contains(".") && !fileName.EndsWith(".plist")) RunDirectCommand("/bin/chmod", $"+x \"{file}\"");
            }

            // Add runtime search paths so the built app can resolve the framework and
            // its bundled plugins at launch time.
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../Frameworks\" \"{frameworkBinary}\"");
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../PlugIns\" \"{frameworkBinary}\"");

            UnityEngine.Debug.Log($"[CortexPostBuild] SUCCESS: macOS build post-processing completed successfully!");
        }
        else
        {
            UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Failed to locate framework binary after copy. Expected one of: {Path.Combine(destFrameworkPath, "Contents", "MacOS", "EmotivCortexLib")}, {Path.Combine(destFrameworkPath, "Versions", "Current", "EmotivCortexLib")}, {Path.Combine(destFrameworkPath, "Versions", "A", "EmotivCortexLib")}, {Path.Combine(destFrameworkPath, "EmotivCortexLib")}");
            return;
        }
#endif
    }


    private static bool IsXcodeProjectExport(string pathToBuiltProject)
    {
        return !string.IsNullOrEmpty(pathToBuiltProject) && !pathToBuiltProject.EndsWith(".app", StringComparison.OrdinalIgnoreCase);
    }

#endif

#if UNITY_IOS
    /// <summary>
    /// iOS post-build handler.
    ///
    /// This method edits the generated Xcode project after Unity exports it. It adds the
    /// Emotiv iOS frameworks to the Unity targets, configures search paths and linker flags,
    /// and updates Info.plist with the Bluetooth and encryption keys required by the SDK.
    ///
    /// CI/CD integration:
    /// - Set IS_AUTO_SIGNING=true to enable automatic signing in the generated Xcode project.
    /// - Set DEVELOPMENT_TEAM when your CI/CD environment knows which Apple team to use.
    /// - If IS_AUTO_SIGNING is not set, the SDK leaves signing settings unchanged so the
    ///   host application can sign manually in Xcode or in its own pipeline.
    /// </summary>
    /// <param name="pathToBuiltProject">Path to Xcode project</param>
    private static void HandleiOSPostBuild(string pathToBuiltProject)
    {
        string pbxProjectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
        PBXProject pbxProject = new PBXProject();
        pbxProject.ReadFromFile(pbxProjectPath);
        string targetGuid = pbxProject.GetUnityMainTargetGuid();
        string unityFrameworkTargetGuid = pbxProject.GetUnityFrameworkTargetGuid();

        // Opt-in auto signing for CI/CD workflows. When disabled, the SDK leaves the
        // generated Xcode signing settings unchanged.
        bool isAutoSigning = GetEnvBool("IS_AUTO_SIGNING");
        if (isAutoSigning)
        {
            pbxProject.SetBuildProperty(targetGuid, "CODE_SIGN_STYLE", "Automatic");
            pbxProject.SetBuildProperty(unityFrameworkTargetGuid, "CODE_SIGN_STYLE", "Automatic");

            string developmentTeam = GetEnv(null, "DEVELOPMENT_TEAM");
            if (!string.IsNullOrEmpty(developmentTeam))
            {
                pbxProject.SetBuildProperty(targetGuid, "DEVELOPMENT_TEAM", developmentTeam);
                pbxProject.SetBuildProperty(unityFrameworkTargetGuid, "DEVELOPMENT_TEAM", developmentTeam);
                UnityEngine.Debug.Log($"[CortexPostBuild] Set DEVELOPMENT_TEAM to: {developmentTeam}");
            }
            UnityEngine.Debug.Log("[CortexPostBuild] Auto signing enabled via IS_AUTO_SIGNING environment variable");
        }

        string iosFrameworksBasePath = "Frameworks/com.emotiv.cortex/Runtime/Internal/Core/Ios";
        string[] xcframeworkNames = new string[] { "EmotivCortexLib.xcframework", "AmplitudeSwift.xcframework", "AnalyticsConnector.xcframework" };

        // Add the native iOS frameworks to both Unity targets so the exported Xcode
        // project links them correctly.
        foreach (string xcfwName in xcframeworkNames)
        {
            string frameworkPath = Path.Combine(pathToBuiltProject, iosFrameworksBasePath, xcfwName);
            string fileGuid = pbxProject.AddFile(frameworkPath, iosFrameworksBasePath + "/" + xcfwName, PBXSourceTree.Source);
            pbxProject.AddFileToBuild(targetGuid, fileGuid);
            pbxProject.AddFileToBuild(unityFrameworkTargetGuid, fileGuid);
            PBXProjectExtensions.AddFileToEmbedFrameworks(pbxProject, targetGuid, fileGuid);
            UnityEngine.Debug.Log($"[CortexPostBuild] Added framework to Xcode project: {xcfwName}");
        }

        pbxProject.AddBuildProperty(targetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
        pbxProject.AddBuildProperty(targetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");
        pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
        pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");
        pbxProject.WriteToFile(pbxProjectPath);

        // Update Info.plist with the permissions and declarations the SDK needs at runtime.
        string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
        PlistDocument plist = new PlistDocument();
        plist.ReadFromFile(plistPath);

        PlistElementDict rootDict = plist.root;
        rootDict.SetString("NSBluetoothAlwaysUsageDescription", 
            "This application requires Bluetooth access to connect to Emotiv headsets and receive real-time brain activity data.");
        rootDict.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        plist.WriteToFile(plistPath);
        UnityEngine.Debug.Log("[CortexPostBuild] Updated Info.plist with Bluetooth and encryption configuration");
    }
#endif

    /// <summary>
    /// Read the first non-empty environment variable from the provided list.
    ///
    /// This lets CI/CD jobs set multiple possible variable names while keeping the code
    /// path simple and deterministic.
    /// </summary>
    /// <param name="defaultValue">Default if not found</param>
    /// <param name="keys">Environment variable names to check</param>
    private static string GetEnv(string defaultValue, params string[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            string value = System.Environment.GetEnvironmentVariable(keys[i]);
            if (!string.IsNullOrEmpty(value))
            {
                return value;
            }
        }
        return defaultValue;
    }

    /// <summary>
    /// Read an environment variable as a boolean flag.
    ///
    /// The values "1" and "true" (case-insensitive) are treated as enabled.
    /// </summary>
    /// <param name="keys">Environment variable names to check</param>
    private static bool GetEnvBool(params string[] keys)
    {
        string value = GetEnv(null, keys);
        return !string.IsNullOrEmpty(value)
            && (value == "1" || value.Equals("true", System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Execute shell command without shell exposure.</summary>
    /// <param name="cmd">Command path (e.g. "/usr/bin/codesign")</param>
    /// <param name="args">Command arguments</param>
    private static void RunDirectCommand(string cmd, string args)
    {
        var psi = new ProcessStartInfo(cmd, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"[CortexPostBuild] Failed to start command: {cmd} {args}");
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"[CortexPostBuild] Failed to start command: {cmd} {args}", ex);
        }

        string standardOutput = process.StandardOutput.ReadToEnd();
        string standardError = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            string message = $"[CortexPostBuild] Command failed with exit code {process.ExitCode}: {cmd} {args}";
            if (!string.IsNullOrEmpty(standardError))
            {
                message += $"\nstderr:\n{standardError.TrimEnd()}";
            }

            UnityEngine.Debug.LogError(message);
            throw new InvalidOperationException(message);
        }

        if (!string.IsNullOrEmpty(standardError))
        {
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] {cmd} stderr:\n{standardError.TrimEnd()}");
        }
    }
}
