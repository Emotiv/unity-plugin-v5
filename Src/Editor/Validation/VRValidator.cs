using System;
using System.Collections.Generic;
using UnityEditor;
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
                    "VR WebView asset installed (Vuplex 3D WebView)",
                    "Vuplex 3D WebView was not found in this project. Import the Vuplex 3D WebView asset that matches your target platform."),

                // 1: VR login WebView assigned in scene
                new ValidationItem(
                    "VR login WebView assigned",
                    "No VR login WebView GameObject is assigned on the scene's CortexRuntimeBootstrapper, or the assigned GameObject doesn't have the WebView component (e.g. Vuplex CanvasWebViewPrefab) attached. " +
                    "Click Fix All to auto-find one in the scene, or manually assign the WebView prefab instance.")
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

            bool webViewInstalled = VrWebViewFieldResolver.GetWebViewType() != null;
            _items[0].IsPassed = webViewInstalled;

            bool webViewAssigned = IsVrWebViewAssignedInScene();
            _items[1].IsPassed = webViewAssigned;

            HasFixes = CanFixWebViewAssignment();

            Status = (webViewInstalled && webViewAssigned)
                ? PlatformStatus.Ready
                : PlatformStatus.SetupRequired;
        }

        public void FixAll()
        {
            TryFixWebViewAssignment();
            Validate();
        }

        private static bool IsVrWebViewAssignedInScene()
        {
            var current = GetAssignedWebView(out _);
            return current != null && VrWebViewFieldResolver.HasWebViewComponent(current);
        }

        // Only auto-fixable when nothing is assigned yet; an assigned-but-wrong GameObject needs manual correction.
        private static bool CanFixWebViewAssignment()
        {
            var current = GetAssignedWebView(out _);
            return current == null && VrWebViewFieldResolver.FindWebViewGameObjectInScene() != null;
        }

        private static void TryFixWebViewAssignment()
        {
            var current = GetAssignedWebView(out var prop);
            if (prop == null || current != null)
                return;

            var found = VrWebViewFieldResolver.FindWebViewGameObjectInScene();
            if (found == null)
                return;

            prop.objectReferenceValue = found;
            prop.serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject GetAssignedWebView(out SerializedProperty prop)
        {
            prop = null;
            var bootstrapper = UnityEngine.Object.FindFirstObjectByType<Emotiv.Cortex.API.CortexRuntimeBootstrapper>(FindObjectsInactive.Include);
            if (bootstrapper == null)
                return null;

            var so = new SerializedObject(bootstrapper);
            prop = so.FindProperty("_vrLoginWebViewPrefab");
            return prop?.objectReferenceValue as GameObject;
        }
    }
}
