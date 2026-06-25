using System;
using System.IO;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.Callbacks;

#if UNITY_IOS
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
#endif

public class CortexPostBuildProcessor
{
    private const string MacFrameworkName = "EmotivCortexLib.framework";

#if UNITY_EDITOR
    /// <summary>Post-build callback that routes to platform-specific handlers.</summary>
    /// <param name="target">Build target platform</param>
    /// <param name="pathToBuiltProject">Path to built project</param>
    [PostProcessBuild(1)]
    public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
    {
        UnityEngine.Debug.LogWarning($"[CortexPostBuild] Pipeline triggered by Editor for Target: {target} at path: {pathToBuiltProject}");

        switch (target)
        {
            case BuildTarget.StandaloneOSX:
                HandleMacOSPostBuild(pathToBuiltProject);
                break;
#if UNITY_IOS
            case BuildTarget.iOS:
                HandleiOSPostBuild(pathToBuiltProject);
                break;
#endif
        }
    }

    /// <summary>macOS post-build: copy framework, setup rpaths, code sign.</summary>
    /// <param name="pathToBuiltProject">Path to built macOS app bundle</param>
    private static void HandleMacOSPostBuild(string pathToBuiltProject)
    {
        string frameworksDir = Path.Combine(pathToBuiltProject, "Contents", "Frameworks");
        string destFrameworkPath = Path.Combine(frameworksDir, MacFrameworkName);

        // Locate framework source (works both as UPM package and in-project)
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

        // Copy framework to app bundle
        RunDirectCommand("/usr/bin/ditto", $"\"{sourceFrameworkPath}\" \"{destFrameworkPath}\"");

        // Copy embedded Qt frameworks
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

        // Copy embedded plugins (platforms, imageformats, codecs)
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

        // Locate framework binary (check multiple possible locations)
        string frameworkBinary = Path.Combine(destFrameworkPath, "Contents", "MacOS", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "Versions", "Current", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "EmotivCortexLib");

        if (File.Exists(frameworkBinary))
        {
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] Unlocking extended attributes and signing binary: {frameworkBinary}");

            // Step 1: Remove quarantine attributes from app bundle
            RunDirectCommand("/usr/bin/xattr", $"-cr \"{pathToBuiltProject}\"");
            RunDirectCommand("/bin/chmod", $"+x \"{frameworkBinary}\"");
            
            // Step 2: Make binaries executable
            string[] files = Directory.GetFiles(destFrameworkPath, "*", SearchOption.AllDirectories);
            foreach (var file in files) {
                if (!file.Contains(".") && !file.EndsWith(".plist")) RunDirectCommand("/bin/chmod", $"+x \"{file}\"");
            }

            // Step 3: Add runtime library search paths (rpath)
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../Frameworks\" \"{frameworkBinary}\"");
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../PlugIns\" \"{frameworkBinary}\"");
            UnityEngine.Debug.Log($"[CortexPostBuild] Added rpaths to framework binary: {frameworkBinary}");

            // Step 4: Create entitlements for library validation bypass
            string entitlementsPath = Path.Combine(Path.GetDirectoryName(pathToBuiltProject), "temp_entitlements.plist");
            string entitlementsContent = 
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://apple.com\">\n" +
                "<plist version=\"1.0\">\n<dict>\n" +
                "    <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>\n" +
                "    <key>com.apple.security.cs.disable-library-validation</key><true/>\n" +
                "    <key>com.apple.security.cs.allow-dyld-environment-variables</key><true/>\n" +
                "</dict>\n</plist>";
            File.WriteAllText(entitlementsPath, entitlementsContent);

            // Step 5: Sign embedded frameworks (before parent)
            string embeddedFwsDir = Path.Combine(destFrameworkPath, "Contents", "Frameworks");
            if (Directory.Exists(embeddedFwsDir)) {
                foreach (var subFw in Directory.GetDirectories(embeddedFwsDir, "*.framework")) {
                    RunDirectCommand("/usr/bin/codesign", $"-s - --force \"{subFw}\"");
                }
            }

            // Step 6: Sign framework, app binary, and bundle with entitlements
            RunDirectCommand("/usr/bin/codesign", $"-s - --force --deep \"{destFrameworkPath}\"");
            
            string appName = Path.GetFileNameWithoutExtension(pathToBuiltProject);
            string appMainBinary = Path.Combine(pathToBuiltProject, "Contents", "MacOS", appName);
            if (File.Exists(appMainBinary)) {
                RunDirectCommand("/usr/bin/codesign", $"-s - --force --entitlements \"{entitlementsPath}\" \"{appMainBinary}\"");
            }
            
            RunDirectCommand("/usr/bin/codesign", $"-s - --force --deep --entitlements \"{entitlementsPath}\" \"{pathToBuiltProject}\"");

            if (File.Exists(entitlementsPath)) File.Delete(entitlementsPath);
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] SUCCESS: macOS build post-processing completed successfully!");
        }
    }
#endif

#if UNITY_IOS
    /// <summary>iOS post-build: add frameworks, configure signing, update Info.plist.</summary>
    /// <remarks>Controlled by env vars: IS_AUTO_SIGNING, DEVELOPMENT_TEAM</remarks>
    /// <param name="pathToBuiltProject">Path to Xcode project</param>
    private static void HandleiOSPostBuild(string pathToBuiltProject)
    {
        string pbxProjectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
        PBXProject pbxProject = new PBXProject();
        pbxProject.ReadFromFile(pbxProjectPath);
        string targetGuid = pbxProject.GetUnityMainTargetGuid();
        string unityFrameworkTargetGuid = pbxProject.GetUnityFrameworkTargetGuid();

        // Enable auto signing via IS_AUTO_SIGNING env var (CI/CD friendly)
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

        // Add frameworks to both main target and unity framework target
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

        // Update Info.plist: Bluetooth permission + encryption declaration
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

    /// <summary>Get environment variable with fallback support.</summary>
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

    /// <summary>Get environment variable as boolean ("1" or "true" = true).</summary>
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
        var psi = new ProcessStartInfo(cmd, args) { UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi);
        if (p != null) p.WaitForExit();
    }
}
