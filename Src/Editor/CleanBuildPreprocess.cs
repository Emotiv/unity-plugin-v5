using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Pre-build step that fixes the EmotivCortexLib.bundle Qt framework issue on macOS.
/// 
/// WHY THIS IS NEEDED:
/// Unity's MacOSCodeSignBundleCopy adds a standard macOS framework symlink
/// "Headers -> Versions/Current/Headers" to each Qt framework during the copy.
/// However, Versions/A/Headers does NOT exist in the source bundle shipped by the
/// Emotiv SDK package. When Unity then calls SetLastWriteTimeUtc on the symlink
/// target it throws System.IO.FileNotFoundException, failing every Mac build.
/// 
/// Fix: Before each build, create empty Versions/A/Headers directories in all Qt
/// frameworks inside the PackageCache so the symlink resolves correctly.
/// Also delete any existing .app output to avoid accumulation of stale symlinks.
/// </summary>
public class CleanBuildPreprocess : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneOSX) return;

        // Delete existing .app output to avoid stale state from previous builds.
        string outputPath = report.summary.outputPath;
        if (!string.IsNullOrEmpty(outputPath) && Directory.Exists(outputPath))
        {
            Debug.Log($"[CleanBuild] Deleting existing build output: {outputPath}");
            Directory.Delete(outputPath, recursive: true);
        }

        // Patch Qt frameworks in the PackageCache so Headers symlinks resolve.
        PatchQtFrameworkHeaders();
    }

    private static void PatchQtFrameworkHeaders()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        string packageCache = Path.Combine(projectRoot, "Library", "PackageCache");

        if (!Directory.Exists(packageCache))
        {
            Debug.LogWarning("[CleanBuild] PackageCache not found – skipping Qt framework patch.");
            return;
        }

        // Find all Frameworks/ directories inside any EmotivCortexLib.bundle.
        var frameworksDirs = Directory
            .GetDirectories(packageCache, "Frameworks", SearchOption.AllDirectories)
            .Where(d => d.Replace('\\', '/').Contains("EmotivCortexLib.bundle"));

        int patched = 0;
        foreach (string frameworksDir in frameworksDirs)
        {
            foreach (string qtFramework in Directory.GetDirectories(frameworksDir, "*.framework"))
            {
                string headersDir = Path.Combine(qtFramework, "Versions", "A", "Headers");
                if (!Directory.Exists(headersDir))
                {
                    Directory.CreateDirectory(headersDir);
                    Debug.Log($"[CleanBuild] Created {headersDir}");
                    patched++;
                }
            }
        }

        if (patched > 0)
            Debug.Log($"[CleanBuild] Patched {patched} Qt framework(s) with Versions/A/Headers.");
        else
            Debug.Log("[CleanBuild] Qt frameworks already patched – nothing to do.");
    }
}
