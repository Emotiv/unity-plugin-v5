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
    [PostProcessBuild(1)]
    public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
    {
        UnityEngine.Debug.LogWarning($"[CortexPostBuild] Pipeline triggered by Editor for Target: {target} at path: {pathToBuiltProject}");

        if (target == BuildTarget.StandaloneOSX)
        {
            HandleMacOSPostBuild(pathToBuiltProject);
        }
#if UNITY_IOS
        else if (target == BuildTarget.iOS)
        {
            HandleiOSPostBuild(pathToBuiltProject);
        }
#endif
    }

    private static void HandleMacOSPostBuild(string pathToBuiltProject)
    {
        string frameworksDir = Path.Combine(pathToBuiltProject, "Contents", "Frameworks");
        string destFrameworkPath = Path.Combine(frameworksDir, MacFrameworkName);

        // Định vị động thư mục gốc nguồn của framework trong Package thông qua GUID Assembly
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
            UnityEngine.Debug.LogError($"[CortexPostBuild] ERROR: Không tìm thấy framework nguồn tại: {sourceFrameworkPath}");
            return;
        }

        if (Directory.Exists(destFrameworkPath)) Directory.Delete(destFrameworkPath, true);
        Directory.CreateDirectory(frameworksDir);

        // Copy framework nguyên bản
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

        // Copy embedded plugins (platforms, imageformats, etc.)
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

        // Tìm tệp thực thi chính bên trong cấu trúc Contents/MacOS/ của framework mới
        string frameworkBinary = Path.Combine(destFrameworkPath, "Contents", "MacOS", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "Versions", "Current", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "EmotivCortexLib");

        if (File.Exists(frameworkBinary))
        {
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] Unlocking extended attributes and signing binary: {frameworkBinary}");

            // Bước 1: Xóa thuộc tính cách ly Quarantine (Gatekeeper) của Mac M4
            RunDirectCommand("/usr/bin/xattr", $"-cr \"{pathToBuiltProject}\"");
            RunDirectCommand("/bin/chmod", $"+x \"{frameworkBinary}\"");
            
            // Bước 2: Cấp quyền thực thi cho các file Mach-O/Qt con
            string[] files = Directory.GetFiles(destFrameworkPath, "*", SearchOption.AllDirectories);
            foreach (var file in files) {
                if (!file.Contains(".") && !file.EndsWith(".plist")) RunDirectCommand("/bin/chmod", $"+x \"{file}\"");
            }

            // Bước 3: Định tuyến lại rpath liên kết để framework tìm thấy Qt con từ app bundle
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../Frameworks\" \"{frameworkBinary}\"");
            RunDirectCommand("/usr/bin/install_name_tool", $"-add_rpath \"@executable_path/../PlugIns\" \"{frameworkBinary}\"");
            UnityEngine.Debug.Log($"[CortexPostBuild] Added rpaths to framework binary: {frameworkBinary}");

            // Bước 4: Tạo file quyền hạn Entitlements phá bỏ Library Validation chặn nạp động của Mac
            string entitlementsPath = Path.Combine(Path.GetDirectoryName(pathToBuiltProject), "temp_entitlements.plist");
            string entitlementsContent = 
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://apple.com\">\n" +
                "<plist version=\"1.0\">\n<dict>\n" +
                "    <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>\n" +
                "    <key>com.apple.security.cs.disable-library-validation</key><true/>\n" +
                "    <key>com.apple.security.cs.allow-dyld-environment-variables</key><true/>\n" +
                "</dict>\n</plist>";
            File.WriteAllText(entitlementsPath, entitlementsContent);

            // Bước 5: Ký số cuốn chiếu các phần tử Qt phụ thuộc trước
            string embeddedFwsDir = Path.Combine(destFrameworkPath, "Contents", "Frameworks");
            if (Directory.Exists(embeddedFwsDir)) {
                foreach (var subFw in Directory.GetDirectories(embeddedFwsDir, "*.framework")) {
                    RunDirectCommand("/usr/bin/codesign", $"-s - --force \"{subFw}\"");
                }
            }

            // Bước 6: Ký số tổng thể áp Entitlements mở khóa vào lõi thực thi của Game
            RunDirectCommand("/usr/bin/codesign", $"-s - --force --deep \"{destFrameworkPath}\"");
            
            string appName = Path.GetFileNameWithoutExtension(pathToBuiltProject);
            string appMainBinary = Path.Combine(pathToBuiltProject, "Contents", "MacOS", appName);
            if (File.Exists(appMainBinary)) {
                RunDirectCommand("/usr/bin/codesign", $"-s - --force --entitlements \"{entitlementsPath}\" \"{appMainBinary}\"");
            }
            
            RunDirectCommand("/usr/bin/codesign", $"-s - --force --deep --entitlements \"{entitlementsPath}\" \"{pathToBuiltProject}\"");

            if (File.Exists(entitlementsPath)) File.Delete(entitlementsPath);
            UnityEngine.Debug.LogWarning($"[CortexPostBuild] SUCCESS: macOS Standalone build fully unlocked!");
        }
    }
#endif

#if UNITY_IOS
    private static void HandleiOSPostBuild(string pathToBuiltProject)
    {
        string pbxProjectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
        PBXProject pbxProject = new PBXProject();
        pbxProject.ReadFromFile(pbxProjectPath);
        string targetGuid = pbxProject.GetUnityMainTargetGuid();
        string unityFrameworkTargetGuid = pbxProject.GetUnityFrameworkTargetGuid();

        string iosFrameworksBasePath = "Frameworks/com.emotiv.cortex/Runtime/Internal/Core/Ios";
        string[] xcframeworkNames = new string[] { "EmotivCortexLib.xcframework", "AmplitudeSwift.xcframework", "AnalyticsConnector.xcframework" };

        foreach (string xcfwName in xcframeworkNames) {
            string frameworkPath = Path.Combine(pathToBuiltProject, iosFrameworksBasePath, xcfwName);
            string fileGuid = pbxProject.AddFile(frameworkPath, iosFrameworksBasePath + "/" + xcfwName, PBXSourceTree.Source);
            pbxProject.AddFileToBuild(targetGuid, fileGuid);
            PBXProjectExtensions.AddFileToEmbedFrameworks(pbxProject, targetGuid, fileGuid);
        }

        pbxProject.AddBuildProperty(targetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
        pbxProject.AddBuildProperty(targetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");
        pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "FRAMEWORK_SEARCH_PATHS", "$(PROJECT_DIR)/Frameworks");
        pbxProject.AddBuildProperty(unityFrameworkTargetGuid, "OTHER_LDFLAGS", "-framework EmotivCortexLib");
        pbxProject.WriteToFile(pbxProjectPath);
    }
#endif

    private static void RunDirectCommand(string cmd, string args)
    {
        var psi = new ProcessStartInfo(cmd, args) { UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi);
        if (p != null) p.WaitForExit();
    }
}
