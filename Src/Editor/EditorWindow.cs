using System.Collections.Generic;
using System.IO;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Editor.Validation;
using Emotiv.Cortex.Settings;
using Emotiv.Cortex.API;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emotiv.Cortex.Editor
{
    public class EmotivCortexSDKWindow : EditorWindow
    {
        private const string SettingsAssetFileName = "EmotivCortexSettings.asset";
        private const string DefaultSettingsFolderName = "Settings";

        private static string PrefClientId => PlayerSettings.applicationIdentifier + "_EmotivCortex_ClientId";
        private static string PrefClientSecret => PlayerSettings.applicationIdentifier + "_EmotivCortex_ClientSecret";
        private static string PrefEnableDebugLog => PlayerSettings.applicationIdentifier + "_EmotivCortex_EnableDebugLog";
        private static string PrefDebugLogLevel => PlayerSettings.applicationIdentifier + "_EmotivCortex_DebugLogLevel";
        private static string PrefEnableVRSupport => PlayerSettings.applicationIdentifier + "_EmotivCortex_EnableVRSupport";

        private int selectedTab;
        private readonly string[] tabs = { "Config", "Validation", "Help", "About" };
        private Vector2 scrollPosition;

        // Validation
        private IValidator[] _validators;
        private bool _sdkConfigFoldout = true;
        private bool _androidFoldout = true;
        private bool _iosFoldout = false;
        private bool _vrFoldout = false;

        private string clientId = "";
        private string clientSecret = "";
        private bool enableDebugLog;
        private CortexLogLevel debugLogLevel = CortexLogLevel.Error;
        private bool enableVRSupport;

        private static string AssetsRoot => Path.GetFileName(Application.dataPath);

        [MenuItem("Tools/Emotiv Cortex SDK/Configuration")]
        public static void ShowWindow()
        {
            var window = GetWindow<EmotivCortexSDKWindow>(false, "Emotiv Cortex SDK", true);
            window.minSize = new Vector2(500, 400);
            window.Show();
        }



        [MenuItem("Tools/Emotiv Cortex SDK/Add Bootstrapper to Current Scene")]
        public static void AddBootstrapperToCurrentScene()
        {
            // Check if bootstrapper already exists in the scene
            var existingBootstrapper = Object.FindFirstObjectByType<CortexRuntimeBootstrapper>(FindObjectsInactive.Include);
            if (existingBootstrapper != null)
            {
                EditorUtility.DisplayDialog(
                    "Cortex Runtime Bootstrapper Already Exists",
                    "A CortexRuntimeBootstrapper instance already exists in the scene.\n\n" +
                    "The bootstrapper uses a singleton pattern and persists across scene loads, so only one instance is needed.\n\n" +
                    "Select the existing instance to modify its settings.",
                    "OK");
                Selection.activeGameObject = existingBootstrapper.gameObject;
                return;
            }

            // Create the bootstrapper GameObject with components
            var bootstrapperObject = new GameObject("CortexRuntimeBootstrapper");
            Undo.RegisterCreatedObjectUndo(bootstrapperObject, "Create Cortex Runtime Bootstrapper");
            Undo.AddComponent<CortexRuntimeBootstrapper>(bootstrapperObject);

            var managerObject = new GameObject("VirtualHeadsetManager");
            Undo.RegisterCreatedObjectUndo(managerObject, "Create Virtual Headset Manager");
            Undo.SetTransformParent(managerObject.transform, bootstrapperObject.transform, "Parent Virtual Headset Manager");
            Undo.AddComponent<VirtualHeadsetManager>(managerObject);

            Selection.activeGameObject = bootstrapperObject;
            EditorSceneManager.MarkSceneDirty(bootstrapperObject.scene);
            EditorUtility.DisplayDialog(
                "Bootstrapper Added",
                "CortexRuntimeBootstrapper has been added to your scene.\n\n" +
                "It will persist across all scene transitions. You can customize its settings in the Inspector.",
                "OK");
        }

        private void OnEnable()
        {
            LoadConfiguration();
            InitValidators();
        }

        private void InitValidators()
        {
            _validators = new IValidator[]
            {
                new SDKConfigurationValidator(() => clientId, () => clientSecret, () => selectedTab = 0),
                new AndroidValidator(() => clientId),
                new IOSValidator(),
                new VRValidator(() => enableVRSupport)
            };
            foreach (var v in _validators)
                v.Validate();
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
                    DrawValidationTab();
                    break;
                case 2:
                    DrawHelpTab();
                    break;
                case 3:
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
            EditorGUILayout.LabelField("VR Support", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            enableVRSupport = EditorGUILayout.ToggleLeft("Enable VR Support", enableVRSupport);
            EditorGUILayout.HelpBox(
                "Enables SDK support for VR devices (currently Windows PCVR and Android; iOS/visionOS coming later), including VR-specific authentication. " +
                "Required third-party assets are not bundled with this SDK and must be imported separately. " +
                "Check the Validation tab for setup status.",
                MessageType.Info);

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            bool canSave = !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);
            using (new EditorGUI.DisabledScope(!canSave))
            {
                if (GUILayout.Button("Save Configuration", GUILayout.Width(150), GUILayout.Height(30)))
                {
                    SaveConfiguration();
                    EditorUtility.DisplayDialog("Success", "Configuration saved successfully!", "OK");
                    GUIUtility.ExitGUI();
                }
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
                GUIUtility.ExitGUI();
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

        private void DrawValidationTab()
        {
            if (_validators == null || _validators.Length < 4)
            {
                EditorGUILayout.HelpBox(
                    "Validators are not initialized. Try closing and reopening this window.",
                    MessageType.Warning);
                if (GUILayout.Button("Retry", GUILayout.Width(80)))
                    InitValidators();
                return;
            }

            // Re-validate SDKConfiguration/VR in case Config tab values changed
            _validators[0].Validate();
            _validators[3].Validate();

            EditorGUILayout.LabelField("Validation Center", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);

            // ---- Platform Overview ----
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("Platform Overview", EditorStyles.boldLabel);
            EditorGUILayout.Space(3);

            DrawPlatformRow("SDK Configuration", _validators[0].Status);
            DrawPlatformRow("Android", _validators[1].Status);
            DrawPlatformRow("iOS", _validators[2].Status);
            DrawPlatformRow("VR", _validators[3].Status);

            EditorGUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Validate All", GUILayout.Width(120), GUILayout.Height(28)))
            {
                foreach (var v in _validators)
                    v.Validate();
            }

            bool anyFix = false;
            foreach (var v in _validators)
                if (v.HasFixes) { anyFix = true; break; }

            using (new EditorGUI.DisabledScope(!anyFix))
            {
                if (GUILayout.Button("Fix All", GUILayout.Width(120), GUILayout.Height(28)))
                {
                    foreach (var v in _validators)
                        if (v.HasFixes) v.FixAll();
                    foreach (var v in _validators)
                        v.Validate();
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            // ---- SDK Configuration section ----
            _sdkConfigFoldout = EditorGUILayout.Foldout(_sdkConfigFoldout, "SDK Configuration", true, EditorStyles.foldoutHeader);
            if (_sdkConfigFoldout)
            {
                EditorGUILayout.BeginVertical("box");
                DrawValidationItems(_validators[0].Items, showOpenConfig: true);
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.Space(5);

            // ---- Android Validation section ----
            _androidFoldout = EditorGUILayout.Foldout(_androidFoldout, "Android Validation", true, EditorStyles.foldoutHeader);
            if (_androidFoldout)
            {
                EditorGUILayout.BeginVertical("box");
                DrawValidationItems(_validators[1].Items, showOpenConfig: false);

                // Only offer the fix once the manifest itself exists, since permissions/activity are patched into it.
                bool androidManifestConfigured = _validators[1].Items.Count > 0 && _validators[1].Items[0].IsPassed;
                DrawSectionFixButton("Fix Android Issues", _validators[1], androidManifestConfigured);

                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.Space(5);

            // ---- iOS Validation section ----
            _iosFoldout = EditorGUILayout.Foldout(_iosFoldout, "iOS Validation", true, EditorStyles.foldoutHeader);
            if (_iosFoldout)
            {
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.LabelField("Status: N/A", EditorStyles.centeredGreyMiniLabel);
                EditorGUILayout.HelpBox(
                    "Validation support will be available in a future release.",
                    MessageType.Info);
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.Space(5);

            // ---- VR Validation section ----
            _vrFoldout = EditorGUILayout.Foldout(_vrFoldout, "VR Validation", true, EditorStyles.foldoutHeader);
            if (_vrFoldout)
            {
                EditorGUILayout.BeginVertical("box");
                if (!enableVRSupport)
                {
                    EditorGUILayout.LabelField("Status: N/A", EditorStyles.centeredGreyMiniLabel);
                    EditorGUILayout.HelpBox(
                        "VR Support is disabled. Enable it in the Config tab to validate the VR WebView setup.",
                        MessageType.Info);
                }
                else
                {
                    DrawValidationItems(_validators[3].Items, showOpenConfig: true);

                    // Only offer the fix once the VR WebView asset is installed, since defines/assignment fixes need it present.
                    bool vrWebViewInstalled = _validators[3].Items.Count > 0 && _validators[3].Items[0].IsPassed;
                    DrawSectionFixButton("Fix VR Issues", _validators[3], vrWebViewInstalled);
                }
                EditorGUILayout.EndVertical();
            }
        }

        private static void DrawSectionFixButton(string label, IValidator validator, bool allowed)
        {
            if (!allowed || !validator.HasFixes)
                return;

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(label, GUILayout.Width(140), GUILayout.Height(24)))
            {
                validator.FixAll();
                validator.Validate();
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawPlatformRow(string platform, PlatformStatus status)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(platform, GUILayout.Width(160));

            string label;
            Color color;
            switch (status)
            {
                case PlatformStatus.Ready:
                    label = "Ready";
                    color = new Color(0.2f, 0.7f, 0.2f);
                    break;
                case PlatformStatus.NotApplicable:
                    label = "N/A";
                    color = Color.gray;
                    break;
                default:
                    label = "Setup Required";
                    color = new Color(0.85f, 0.6f, 0.1f);
                    break;
            }

            Color prev = GUI.color;
            GUI.color = color;
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            GUI.color = prev;
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawValidationItems(IReadOnlyList<ValidationItem> items, bool showOpenConfig)
        {
            if (items == null || items.Count == 0)
            {
                EditorGUILayout.LabelField("No checks defined.", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            foreach (var item in items)
            {
                EditorGUILayout.BeginHorizontal();

                GUIContent icon = item.IsPassed
                    ? EditorGUIUtility.IconContent("TestPassed")
                    : EditorGUIUtility.IconContent("console.warnicon.sml");
                GUILayout.Label(icon, GUILayout.Width(20), GUILayout.Height(18));
                EditorGUILayout.LabelField(item.Name);
                EditorGUILayout.EndHorizontal();

                if (!item.IsPassed)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.LabelField(item.FailDescription, EditorStyles.wordWrappedMiniLabel);
                    if (showOpenConfig && item.OpenConfig != null)
                    {
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.Space(15);
                        if (GUILayout.Button("Open Config", GUILayout.Width(100)))
                            item.OpenConfig();
                        EditorGUILayout.EndHorizontal();
                    }
                    EditorGUI.indentLevel--;
                    EditorGUILayout.Space(4);
                }
            }
        }

        private void DrawHelpTab()
        {
            EditorGUILayout.LabelField("Help", EditorStyles.boldLabel);
            EditorGUILayout.Space(10);

            EditorGUILayout.LabelField("SDK Setup Steps", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            EditorGUILayout.HelpBox(
                "1) Enter Client ID and Client Secret in Config tab.\n" +
                "2) (Optional) Enable Debug Log and set the log level.\n" +
                "3) Click Save Configuration before building.",
                MessageType.Info);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Cortex Runtime Bootstrapper Setup", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            EditorGUILayout.HelpBox(
                "The CortexRuntimeBootstrapper initializes the SDK and automatically persists across all scene loads.\n\n" +
                "SETUP:\n" +
                "1. Open your first scene (or any scene where you need the bootstrapper)\n" +
                "2. Click 'Add Bootstrapper to Current Scene'\n" +
                "3. The bootstrapper will be added and will automatically persist across all other scenes\n\n" +
                "CUSTOMIZATION:\n" +
                "- Select the bootstrapper in the scene and use the Inspector to enable/disable features (e.g., Virtual Headset Manager)",
                MessageType.Info);

            EditorGUILayout.Space(10);
            EditorGUILayout.BeginHorizontal();
            
            // Disable button if bootstrapper already exists in the scene
            var existingBootstrapper = Object.FindFirstObjectByType<CortexRuntimeBootstrapper>(FindObjectsInactive.Include);
            using (new EditorGUI.DisabledScope(existingBootstrapper != null))
            {
                if (GUILayout.Button("Add Bootstrapper to Current Scene", GUILayout.Height(30)))
                {
                    AddBootstrapperToCurrentScene();
                }
            }
            
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(5);
            if (GUILayout.Button("Cortex API Documentation", GUILayout.Height(30)))
            {
                Application.OpenURL("https://emotiv.gitbook.io/cortex-api-v5");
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
                enableVRSupport = settings.EnableVRSupport;
                return;
            }

            // Fallback to EditorPrefs
            clientId = EditorPrefs.GetString(PrefClientId, "");
            clientSecret = EditorPrefs.GetString(PrefClientSecret, "");
            enableDebugLog = EditorPrefs.GetBool(PrefEnableDebugLog, false);
            debugLogLevel = (CortexLogLevel)EditorPrefs.GetInt(PrefDebugLogLevel, (int)CortexLogLevel.Error);
            enableVRSupport = EditorPrefs.GetBool(PrefEnableVRSupport, false);
        }

        private void SaveConfiguration()
        {
            // Save to EditorPrefs (Editor convenience)
            EditorPrefs.SetString(PrefClientId, clientId);
            EditorPrefs.SetString(PrefClientSecret, clientSecret);
            EditorPrefs.SetBool(PrefEnableDebugLog, enableDebugLog);
            EditorPrefs.SetInt(PrefDebugLogLevel, (int)debugLogLevel);
            EditorPrefs.SetBool(PrefEnableVRSupport, enableVRSupport);

            // Save to the single settings asset path (derived from SDK Src location).
            var settingsAssetPath = GetSettingsAssetPath();
            if (!AssetDatabase.IsValidFolder(AssetsRoot + "/" + DefaultSettingsFolderName))
                AssetDatabase.CreateFolder(AssetsRoot, DefaultSettingsFolderName);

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
            settings.EnableVRSupport = enableVRSupport;

            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EnsurePreloaded(settings);

            // Keep the internal VR scripting define in sync for the active build target.
            VRDefineSymbolUtility.Apply(enableVRSupport);
        }

        private static string GetSettingsAssetPath()
        {
            return AssetsRoot + "/" + DefaultSettingsFolderName + "/" + SettingsAssetFileName;
        }

        private void ResetConfiguration()
        {
            clientId = "";
            clientSecret = "";
            enableDebugLog = false;
            debugLogLevel = CortexLogLevel.Error;
            enableVRSupport = false;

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
