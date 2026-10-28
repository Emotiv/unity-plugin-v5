using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emotiv.Cortex.Editor.Validation
{
    public class VRValidator : IValidator
    {
        private readonly Func<bool> _getVrEnabled;
        private readonly List<ValidationItem> _items;

        public string SectionTitle => "VR Validation";
        public PlatformStatus Status { get; private set; } = PlatformStatus.NotApplicable;
        public IReadOnlyList<ValidationItem> Items => _items;
        public bool HasFixes { get; private set; }

        public VRValidator(Func<bool> getVrEnabled)
        {
            _getVrEnabled = getVrEnabled;

            _items = new List<ValidationItem>
            {
                // 0: WebView asset installed
                new ValidationItem(
                    "VR WebView asset installed for active target",
                    GetMissingWebViewDescription()),

                // 1: Adapter define enabled for the active target
                new ValidationItem(
                    "VR integration enabled for active target",
                    "VR integration is not enabled for the active build target. Save the VR configuration to apply the integration."),

                // 2: VR login WebView assigned in scene
                new ValidationItem(
                    "VR login WebView assigned",
                    "No VR login WebView GameObject is assigned on the scene's CortexRuntimeBootstrapper, or the assigned GameObject doesn't have the WebView component (e.g. Vuplex CanvasWebViewPrefab) attached. " +
                    "Click Fix VR Issue to auto-find one in the scene, or manually assign the WebView prefab instance.")
            };
        }

        public void Validate()
        {
            bool vrEnabled = _getVrEnabled?.Invoke() ?? false;

            if (!vrEnabled)
            {
                Status = PlatformStatus.NotApplicable;
                HasFixes = false;
                return;
            }

            if (!VRDefineSymbolUtility.IsSupportedVrTarget(EditorUserBuildSettings.activeBuildTarget))
            {
                Status = PlatformStatus.NotApplicable;
                HasFixes = false;
                return;
            }

            bool webViewInstalled = VrWebViewFieldResolver.GetWebViewType() != null;
            VRDefineSymbolUtility.Apply(vrEnabled);
            _items[0].IsPassed = webViewInstalled;

            bool defineEnabled = VRDefineSymbolUtility.HasDefine(EditorUserBuildSettings.selectedBuildTargetGroup);
            _items[1].IsPassed = defineEnabled;

            bool webViewAssigned = IsVrWebViewAssignedInScene();
            _items[2].IsPassed = webViewAssigned;

            HasFixes = HasBootstrapper() && (!defineEnabled || CanFixWebViewAssignment());

            Status = (webViewInstalled && defineEnabled && webViewAssigned)
                ? PlatformStatus.Ready
                : PlatformStatus.SetupRequired;
        }

        public void FixAll()
        {
            if (!VRDefineSymbolUtility.IsSupportedVrTarget(EditorUserBuildSettings.activeBuildTarget))
                return;

            VRDefineSymbolUtility.Apply(_getVrEnabled?.Invoke() ?? false);
            TryFixWebViewAssignment();
            Validate();
        }

        private static string GetMissingWebViewDescription()
        {
            return "The required Vuplex 3D WebView asset was not found for the active build target. " +
                   "Import the matching asset package for the target you want to build.";
        }

        private static bool IsVrWebViewAssignedInScene()
        {
            var current = GetAssignedWebView(out _);
            return current != null && VrWebViewFieldResolver.HasWebViewComponent(current);
        }

        // Only auto-fixable when the shared bootstrapper exists and nothing is assigned yet.
        private static bool CanFixWebViewAssignment()
        {
            if (!HasBootstrapper())
                return false;

            var current = GetAssignedWebView(out _);
            return current == null;
        }

        private static bool HasBootstrapper()
        {
            return UnityEngine.Object.FindObjectOfType<Emotiv.Cortex.API.CortexRuntimeBootstrapper>(true) != null;
        }

        private static void TryFixWebViewAssignment()
        {
            var bootstrapper = UnityEngine.Object.FindObjectOfType<Emotiv.Cortex.API.CortexRuntimeBootstrapper>(true);
            var found = VrWebViewFieldResolver.FindWebViewGameObjectInScene();
            if (bootstrapper == null || found == null)
                return;

            var serializedObject = new SerializedObject(bootstrapper);
            var prop = serializedObject.FindProperty("_vrLoginWebViewPrefab");
            if (prop == null || prop.objectReferenceValue != null)
                return;

            prop.objectReferenceValue = found;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(bootstrapper.gameObject.scene);
        }

        private static GameObject GetAssignedWebView(out SerializedProperty prop)
        {
            prop = null;
            var bootstrapper = UnityEngine.Object.FindObjectOfType<Emotiv.Cortex.API.CortexRuntimeBootstrapper>(true);
            if (bootstrapper == null)
                return null;

            var so = new SerializedObject(bootstrapper);
            prop = so.FindProperty("_vrLoginWebViewPrefab");
            return prop?.objectReferenceValue as GameObject;
        }
    }
}
