#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions;
using System.IO;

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

            // Embed all required xcframeworks into the main target
            string iosFrameworksBasePath = "Frameworks/com.emotiv.cortex/Runtime/Internal/Core/Ios";
            string[] xcframeworkNames = new string[]
            {
                "EmotivCortexLib.xcframework",
                "AmplitudeSwift.xcframework",
                "AnalyticsConnector.xcframework",
            };

            foreach (string xcfwName in xcframeworkNames)
            {
                string frameworkPath = Path.Combine(pathToBuiltProject, iosFrameworksBasePath, xcfwName);
                string frameworkRelativePath = iosFrameworksBasePath + "/" + xcfwName;
                string fileGuid = pbxProject.AddFile(frameworkPath, frameworkRelativePath, PBXSourceTree.Source);
                pbxProject.AddFileToBuild(targetGuid, fileGuid);
                // Embed & Sign so iOS can load the dynamic framework at runtime
                PBXProjectExtensions.AddFileToEmbedFrameworks(pbxProject, targetGuid, fileGuid);
            }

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
    }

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
#endif