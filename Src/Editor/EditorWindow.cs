using System.IO;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Settings;
using UnityEditor;
using UnityEngine;

namespace Emotiv.Cortex.Editor
{
    public class EmotivCortexSDKWindow : EditorWindow
    {
        private const string SettingsAssetFileName = "EmotivCortexSettings.asset";
        private const string DefaultSettingsFolderName = "Settings";

        private const string PrefClientId = "EmotivCortex_ClientId";
        private const string PrefClientSecret = "EmotivCortex_ClientSecret";
        private const string PrefEnableDebugLog = "EmotivCortex_EnableDebugLog";
        private const string PrefDebugLogLevel = "EmotivCortex_DebugLogLevel";

        private int selectedTab;
        private readonly string[] tabs = { "Config", "Help", "About" };
        private Vector2 scrollPosition;

        private string clientId = "";
        private string clientSecret = "";
        private bool enableDebugLog;
        private CortexLogLevel debugLogLevel = CortexLogLevel.Error;

        [MenuItem("Tools/Emotiv Cortex SDK")]
        public static void ShowWindow()
        {
            var window = GetWindow<EmotivCortexSDKWindow>(false, "Emotiv Cortex SDK", true);
            window.minSize = new Vector2(500, 400);
            window.Show();
        }

        private void OnEnable()
        {
            LoadConfiguration();
        }

        private void OnGUI()
        {
            selectedTab = GUILayout.Toolbar(selectedTab, tabs);
            EditorGUILayout.Space(10);

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            switch (selectedTab)
            {
                case 0:
                    DrawConfigTab();
                    break;
                case 1:
                    DrawHelpTab();
                    break;
                case 2:
                    DrawAboutTab();
                    break;
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawConfigTab()
        {
            EditorGUILayout.LabelField("Emotiv Cortex SDK Configuration", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            EditorGUILayout.HelpBox(
                "Configure your Emotiv Cortex SDK settings. These values will be saved and can be accessed at runtime.",
                MessageType.Info);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Credentials", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("Client ID", EditorStyles.label);
            clientId = EditorGUILayout.TextField(clientId);
            EditorGUILayout.Space(5);

            EditorGUILayout.LabelField("Client Secret", EditorStyles.label);
            clientSecret = EditorGUILayout.PasswordField(clientSecret);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Debug", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            enableDebugLog = EditorGUILayout.ToggleLeft("Enable Debug Log", enableDebugLog);

            using (new EditorGUI.DisabledScope(!enableDebugLog))
            {
                debugLogLevel = (CortexLogLevel)EditorGUILayout.EnumPopup("Debug Log Level", debugLogLevel);
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Save Configuration", GUILayout.Width(150), GUILayout.Height(30)))
            {
                SaveConfiguration();
                EditorUtility.DisplayDialog("Success", "Configuration saved successfully!", "OK");
            }

            if (GUILayout.Button("Reset to Default", GUILayout.Width(150), GUILayout.Height(30)))
            {
                if (EditorUtility.DisplayDialog(
                        "Reset Configuration",
                        "Are you sure you want to reset all configuration values to default?",
                        "Yes",
                        "No"))
                {
                    ResetConfiguration();
                }
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                EditorGUILayout.HelpBox(
                    "Client ID and Client Secret are required for Cortex API calls.",
                    MessageType.Warning);
            }
        }

        private void DrawHelpTab()
        {
            EditorGUILayout.LabelField("Help", EditorStyles.boldLabel);
            EditorGUILayout.Space(10);

            EditorGUILayout.HelpBox(
                "1) Enter Client ID and Client Secret in Config tab.\n" +
                "2) (Optional) Enable Debug Log and set the log level.\n" +
                "3) Click Save Configuration before building.",
                MessageType.Info);

            EditorGUILayout.Space(10);
            if (GUILayout.Button("Cortex API Documentation", GUILayout.Height(30)))
            {
                // TODO: We need 2 manuals: one for Unity plugin v5 and one for Cortex API v5.
                // This link currently targets the v4 docs; update it when v5 documentation links are available.
                Application.OpenURL("https://emotiv.gitbook.io/cortex-api/");
            }
        }

        private void DrawAboutTab()
        {
            EditorGUILayout.LabelField("About", EditorStyles.boldLabel);
            EditorGUILayout.Space(10);

            EditorGUILayout.HelpBox(
                "Emotiv Cortex SDK for Unity\n\n" +
                "This window stores your Cortex client credentials and debug logging preferences.",
                MessageType.Info);
        }

        private void LoadConfiguration()
        {
            // Load from the single settings asset path (derived from SDK Src location).
            var settings = AssetDatabase.LoadAssetAtPath<CortexSettings>(GetSettingsAssetPath());
            if (settings != null)
            {
                clientId = settings.ClientId;
                clientSecret = settings.ClientSecret;
                enableDebugLog = settings.EnableDebugLog;
                debugLogLevel = settings.DebugLogLevel;
                return;
            }

            // Fallback to EditorPrefs
            clientId = EditorPrefs.GetString(PrefClientId, "");
            clientSecret = EditorPrefs.GetString(PrefClientSecret, "");
            enableDebugLog = EditorPrefs.GetBool(PrefEnableDebugLog, false);
            debugLogLevel = (CortexLogLevel)EditorPrefs.GetInt(PrefDebugLogLevel, (int)CortexLogLevel.Error);
        }

        private void SaveConfiguration()
        {
            // Save to EditorPrefs (Editor convenience)
            EditorPrefs.SetString(PrefClientId, clientId);
            EditorPrefs.SetString(PrefClientSecret, clientSecret);
            EditorPrefs.SetBool(PrefEnableDebugLog, enableDebugLog);
            EditorPrefs.SetInt(PrefDebugLogLevel, (int)debugLogLevel);

            // Save to the single settings asset path (derived from SDK Src location).
            var settingsAssetPath = GetSettingsAssetPath();
            EnsureAssetFolderExists(Path.GetDirectoryName(settingsAssetPath)?.Replace('\\', '/'));

            var settings = AssetDatabase.LoadAssetAtPath<CortexSettings>(settingsAssetPath);
            if (settings == null)
            {
                settings = CreateInstance<CortexSettings>();
                AssetDatabase.CreateAsset(settings, settingsAssetPath);
            }

            settings.ClientId = clientId;
            settings.ClientSecret = clientSecret;
            settings.EnableDebugLog = enableDebugLog;
            settings.DebugLogLevel = debugLogLevel;

            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EnsurePreloaded(settings);
        }

        private string GetSettingsAssetPath()
        {
            var assetsRoot = Path.GetFileName(Application.dataPath);
            var fallback = assetsRoot + "/" + DefaultSettingsFolderName + "/" + SettingsAssetFileName;

            var script = MonoScript.FromScriptableObject(this);
            var scriptPath = AssetDatabase.GetAssetPath(script)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(scriptPath) || scriptPath.StartsWith("Packages/", System.StringComparison.Ordinal))
            {
                return fallback;
            }

            const string srcMarker = "/Src/";
            var srcIndex = scriptPath.IndexOf(srcMarker, System.StringComparison.Ordinal);
            if (srcIndex < 0)
            {
                return fallback;
            }

            var sdkDir = scriptPath.Substring(0, srcIndex);
            var sdkParentDir = Path.GetDirectoryName(sdkDir)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(sdkParentDir))
            {
                return fallback;
            }

            return sdkParentDir + "/" + DefaultSettingsFolderName + "/" + SettingsAssetFileName;
        }

        private static void EnsureAssetFolderExists(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            var parts = folderPath.Split('/');
            var current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private void ResetConfiguration()
        {
            clientId = "";
            clientSecret = "";
            enableDebugLog = false;
            debugLogLevel = CortexLogLevel.Error;

            SaveConfiguration();
        }

        private static void EnsurePreloaded(CortexSettings settings)
        {
            var preloaded = PlayerSettings.GetPreloadedAssets();
            if (preloaded != null)
            {
                for (int i = 0; i < preloaded.Length; i++)
                {
                    if (preloaded[i] == settings)
                    {
                        return;
                    }
                }
            }

            var list = new System.Collections.Generic.List<UnityEngine.Object>();
            if (preloaded != null)
            {
                list.AddRange(preloaded);
            }
            list.Add(settings);
            PlayerSettings.SetPreloadedAssets(list.ToArray());
        }
    }
}
