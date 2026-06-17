#if UNITY_EDITOR
using System;
using System.IO;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.Callbacks;

public class CortexPostBuildProcessor 
{
    [PostProcessBuild(1)]
    public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
    {
        UnityEngine.Debug.LogWarning("[CortexPostBuild] Chế độ gộp STATIC thô: Chỉ sao chép file .framework từ nguồn...");
        if (target == BuildTarget.StandaloneOSX)
        {
            ResignEmotivBundleMacOS(pathToBuiltProject);
        }
    }

    private static void ResignEmotivBundleMacOS(string pathToBuiltProject)
    {
        string plugInsDir = Path.Combine(pathToBuiltProject, "Contents", "PlugIns");
        string destFrameworkPath = Path.Combine(plugInsDir, "EmotivCortexLib.framework");

        string oldDylib1 = Path.Combine(plugInsDir, "EmotivCortexLib.dylib");
        string oldDylib2 = Path.Combine(plugInsDir, "EmotivCortexLib");
        if (File.Exists(oldDylib1)) File.Delete(oldDylib1);
        if (File.Exists(oldDylib2)) File.Delete(oldDylib2);

        if (!Directory.Exists(destFrameworkPath))
        {
            string sourceFrameworkPath = FindSourceFrameworkPath();
            if (sourceFrameworkPath == null)
            {
                UnityEngine.Debug.LogError("[CortexPostBuild] ERROR: Không tìm thấy framework nguồn!");
                return;
            }
            Directory.CreateDirectory(plugInsDir);
            RunDirectCommand("/bin/cp", $"-R \"{sourceFrameworkPath}\" \"{destFrameworkPath}\"");
        }

        string frameworkBinary = Path.Combine(destFrameworkPath, "Versions", "A", "EmotivCortexLib");
        if (!File.Exists(frameworkBinary)) frameworkBinary = Path.Combine(destFrameworkPath, "EmotivCortexLib");

        if (File.Exists(frameworkBinary))
        {
            RunDirectCommand("/bin/chmod", $"+x \"{frameworkBinary}\"");
            RunDirectCommand("/usr/bin/codesign", $"-s - --force --deep \"{destFrameworkPath}\"");
            RunDirectCommand("/usr/bin/xattr", $"-cr \"{pathToBuiltProject}\"");
            UnityEngine.Debug.LogWarning("[CortexPostBuild] Đã sao chép thô và kí mã Static Framework hoàn tất.");
        }
    }

    private static string FindSourceFrameworkPath()
    {
        string relPath = "Runtime/Internal/Core/MacOS/EmotivCortexLib.framework";
        var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CortexPostBuildProcessor).Assembly);
        if (packageInfo != null)
        {
            string candidate = Path.Combine(packageInfo.resolvedPath, relPath);
            if (Directory.Exists(candidate)) return candidate;
        }
        string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
        string fallback = Path.Combine(projectRoot, "Packages", "com.emotiv.cortex", relPath);
        if (Directory.Exists(fallback)) return fallback;
        return null;
    }

    private static void RunDirectCommand(string cmd, string args)
    {
        var psi = new ProcessStartInfo(cmd, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p != null) p.WaitForExit();
    }
}
#endif
