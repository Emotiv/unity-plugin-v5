#if UNITY_IOS || UNITY_STANDALONE_OSX
using UnityEditor;
using UnityEditor.Callbacks;
using System.IO;
using System.Diagnostics;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
#endif

public class CortexPostBuildProcessor
{
    /*
     * iOS post-build behavior
     *
     * 1) Always:
     *    - Adds and links EmotivCortexLib.xcframework to the Xcode project.
     *    - Updates Info.plist with required Bluetooth and encryption keys.
     *
     * 2) Optional auto signing:
     *    - Controlled by environment variable IS_AUTO_SIGNING.
     *    - When IS_AUTO_SIGNING is true/1, CODE_SIGN_STYLE is set to Automatic.
     *    - DEVELOPMENT_TEAM is applied only when DEVELOPMENT_TEAM is provided.
     *    - When IS_AUTO_SIGNING is not set, signing settings are not modified.
     *
     * Example (macOS/Linux):
     *   export IS_AUTO_SIGNING=true
     *   export DEVELOPMENT_TEAM=ABCDE12345
     *
     * Example (PowerShell):
     *   $env:IS_AUTO_SIGNING = "true"
     *   $env:DEVELOPMENT_TEAM = "ABCDE12345"
     */
    [PostProcessBuild]
    public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
    {
#if UNITY_STANDALONE_OSX
        if (target == BuildTarget.StandaloneOSX)
        {
            ResignEmotivBundleMacOS(pathToBuiltProject);
            return;
        }
#endif
#if UNITY_IOS
        if (target == BuildTarget.iOS)
        {
            string pbxProjectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            PBXProject pbxProject = new PBXProject();
            pbxProject.ReadFromFile(pbxProjectPath);

            string targetGuid = pbxProject.GetUnityMainTargetGuid();
            string unityFrameworkTargetGuid = pbxProject.GetUnityFrameworkTargetGuid();

            // Auto signing is optional and enabled by a single environment toggle.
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
                }
            }

            // Add and link EmotivCortexLib.xcframework to main target
            string frameworkPath = Path.Combine(pathToBuiltProject, "Frameworks/com.emotiv.cortex/Runtime/Internal/Core/Ios/EmotivCortexLib.xcframework");
            string fileGuid = pbxProject.AddFile(frameworkPath, "Frameworks/com.emotiv.cortex/Runtime/Internal/Core/Ios/EmotivCortexLib.xcframework", PBXSourceTree.Source);
            pbxProject.AddFileToBuild(targetGuid, fileGuid);
            pbxProject.AddFileToBuild(unityFrameworkTargetGuid, fileGuid);

            // Add the framework to the "Embed Frameworks" build phase
            string embedPhase = pbxProject.AddCopyFilesBuildPhase(targetGuid, "Embed Frameworks", "", "10");
            pbxProject.AddFileToBuildSection(targetGuid, embedPhase, fileGuid);

            // Ensure "Code Sign On Copy" is enabled for the framework
            PBXProjectExtensions.AddFileToEmbedFrameworks(pbxProject, targetGuid, fileGuid);

            pbxProject.AddBuildProperty(targetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
            pbxProject.AddBuildProperty(targetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");
            pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
            pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");

            pbxProject.WriteToFile(pbxProjectPath);

            // Add NSBluetoothAlwaysUsageDescription
            string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            PlistDocument plist = new PlistDocument();
            plist.ReadFromFile(plistPath);

            PlistElementDict rootDict = plist.root;
            rootDict.SetString("NSBluetoothAlwaysUsageDescription", "This will allow app to find and connect to Bluetooth accessories.");
            rootDict.SetBoolean("ITSAppUsesNonExemptEncryption", false);

            plist.WriteToFile(plistPath);
        }
#endif
    }

#if UNITY_STANDALONE_OSX
    private static void ResignEmotivBundleMacOS(string pathToBuiltProject)
    {
        string plugInsDir = Path.Combine(pathToBuiltProject, "Contents", "PlugIns");
        string destFrameworkPath = Path.Combine(plugInsDir, "EmotivCortexLib.framework");

        // Step 1: If Unity did not copy the framework (not in plugin registry yet),
        // copy it manually from the package source so the build always works.
        if (!Directory.Exists(destFrameworkPath))
        {
            string sourceFrameworkPath = FindSourceFrameworkPath();
            if (sourceFrameworkPath == null)
            {
                UnityEngine.Debug.LogError("[CortexPostBuild] Could not locate EmotivCortexLib.framework in package. " +
                    "Expected at: Runtime/Internal/Core/MacOS/EmotivCortexLib.xcframework/macos-arm64/EmotivCortexLib.framework");
                return;
            }

            UnityEngine.Debug.Log("[CortexPostBuild] Framework not in PlugIns (Unity plugin registry miss). " +
                "Copying from: " + sourceFrameworkPath);

            Directory.CreateDirectory(plugInsDir);
            // Use cp -R to preserve symlinks inside the .framework
            RunShell("cp", "-R \"" + sourceFrameworkPath + "\" \"" + destFrameworkPath + "\"");

            if (!Directory.Exists(destFrameworkPath))
            {
                UnityEngine.Debug.LogError("[CortexPostBuild] cp -R failed. Framework not found at: " + destFrameworkPath);
                return;
            }
        }

        UnityEngine.Debug.Log("[CortexPostBuild] Restoring Qt framework symlinks and re-signing: " + destFrameworkPath);

        // Step 2: Restore top-level symlinks for EmotivCortexLib.framework itself
        RestoreFrameworkSymlinks(destFrameworkPath);

        // Step 3: Restore and sign embedded Qt sub-frameworks
        string frameworksDir = Path.Combine(destFrameworkPath, "Versions", "A", "Frameworks");
        if (Directory.Exists(frameworksDir))
        {
            foreach (var fwDir in Directory.GetDirectories(frameworksDir, "Qt*.framework"))
            {
                RestoreFrameworkSymlinks(fwDir);
                string fwName = Path.GetFileNameWithoutExtension(fwDir);
                string binary = Path.Combine(fwDir, "Versions", "A", fwName);
                if (File.Exists(binary))
                    RunCodesign(binary);
            }
        }

        // Step 4: Sign the main binary and the framework
        string mainBinary = Path.Combine(destFrameworkPath, "Versions", "A", "EmotivCortexLib");
        if (File.Exists(mainBinary))
            RunCodesign(mainBinary);

        RunCodesign(destFrameworkPath);

        UnityEngine.Debug.Log("[CortexPostBuild] EmotivCortexLib.framework re-signed successfully.");

        // Step 5: Create a .dylib symlink so Mono P/Invoke can find the library.
        // Mono resolves DllImport("EmotivCortexLib") by searching for EmotivCortexLib.dylib
        // in PlugIns/, but does NOT automatically look inside .framework directories.
        string dylibLink = Path.Combine(plugInsDir, "EmotivCortexLib.dylib");
        if (!File.Exists(dylibLink))
        {
            // Relative symlink: EmotivCortexLib.dylib -> EmotivCortexLib.framework/EmotivCortexLib
            RunShell("ln", "-sf \"EmotivCortexLib.framework/EmotivCortexLib\" \"" + dylibLink + "\"");
            UnityEngine.Debug.Log("[CortexPostBuild] Created EmotivCortexLib.dylib symlink for Mono P/Invoke.");
        }
    }

    private static string FindSourceFrameworkPath()
    {
        // xcframework slices: prefer arm64 (Apple Silicon), fallback to x86_64 (Intel)
        string[] xcframeworkRelPaths = new[]
        {
            "Runtime/Internal/Core/MacOS/EmotivCortexLib.xcframework/macos-arm64/EmotivCortexLib.framework",
            "Runtime/Internal/Core/MacOS/EmotivCortexLib.xcframework/macos-x86_64/EmotivCortexLib.framework",
            // Legacy fallback for older EmbeddedLibQt structure
            "Runtime/Internal/Core/MacOS/EmbeddedLibQt/lib/EmotivCortexLib.framework",
        };

        // Primary: resolve via PackageInfo (works for both embedded and tgz packages)
        var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CortexPostBuildProcessor).Assembly);
        if (packageInfo != null)
        {
            foreach (var relPath in xcframeworkRelPaths)
            {
                string candidate = Path.Combine(packageInfo.resolvedPath, relPath);
                if (Directory.Exists(candidate))
                    return candidate;
            }
        }

        // Fallback: embedded package path under Packages/com.emotiv.cortex
        string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
        foreach (var relPath in xcframeworkRelPaths)
        {
            string fallback = Path.Combine(projectRoot, "Packages", "com.emotiv.cortex", relPath);
            if (Directory.Exists(fallback))
                return fallback;
        }

        return null;
    }

    private static void RestoreFrameworkSymlinks(string fwDir)
    {
        string fwName = Path.GetFileNameWithoutExtension(fwDir);
        string versionsDir = Path.Combine(fwDir, "Versions");
        if (!Directory.Exists(versionsDir)) return;

        // Restore Versions/Current -> A
        string currentLink = Path.Combine(versionsDir, "Current");
        if (!IsSymlink(currentLink))
        {
            if (File.Exists(currentLink)) File.Delete(currentLink);
            if (Directory.Exists(currentLink)) Directory.Delete(currentLink, true);
            RunShell("ln", "-sf A \"" + currentLink + "\"");
        }

        // Restore top-level symlinks: QtXxx -> Versions/Current/QtXxx, Headers, Resources
        string[] topLinks = new[] { fwName, "Headers", "Resources" };
        foreach (var name in topLinks)
        {
            string linkPath = Path.Combine(fwDir, name);
            string target = Path.Combine("Versions", "Current", name);
            if (!IsSymlink(linkPath))
            {
                if (File.Exists(linkPath)) File.Delete(linkPath);
                if (Directory.Exists(linkPath)) Directory.Delete(linkPath, true);
                RunShell("ln", "-sf \"" + target + "\" \"" + linkPath + "\"");
            }
        }
    }

    private static bool IsSymlink(string path)
    {
        // FileInfo.Attributes includes ReparsePoint for symlinks on macOS/Linux
        if (File.Exists(path))
            return (new System.IO.FileInfo(path).Attributes & System.IO.FileAttributes.ReparsePoint) != 0;
        if (Directory.Exists(path))
            return (new System.IO.DirectoryInfo(path).Attributes & System.IO.FileAttributes.ReparsePoint) != 0;
        return false;
    }

    private static void RunCodesign(string path)
    {
        RunShell("codesign", "-s - --force --deep \"" + path + "\"");
    }

    private static void RunShell(string command, string args)
    {
        var psi = new ProcessStartInfo(command, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        p.WaitForExit();
        string stderr = p.StandardError.ReadToEnd();
        if (p.ExitCode != 0 && !string.IsNullOrEmpty(stderr))
            UnityEngine.Debug.LogWarning("[CortexPostBuild] " + command + " " + args + " => " + stderr.Trim());
    }
#endif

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

    private static bool GetEnvBool(params string[] keys)
    {
        string value = GetEnv(null, keys);
        return !string.IsNullOrEmpty(value)
            && (value == "1" || value.Equals("true", System.StringComparison.OrdinalIgnoreCase));
    }
}
#endif // UNITY_IOS || UNITY_STANDALONE_OSX