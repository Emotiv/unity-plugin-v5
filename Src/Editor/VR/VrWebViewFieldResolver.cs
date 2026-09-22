using System;
using UnityEngine;

namespace Emotiv.Cortex.Editor.Validation
{
    /// <summary>
    /// Resolves the VR login WebView GameObject field (e.g. Vuplex's CanvasWebViewPrefab) via reflection so the
    /// Editor assembly never references a concrete WebView library directly.
    /// </summary>
    public static class VrWebViewFieldResolver
    {
        public static Type GetWebViewType() => Type.GetType("Vuplex.WebView.CanvasWebViewPrefab, Vuplex.WebView");

        public static bool HasWebViewComponent(GameObject gameObject)
        {
            var webViewType = GetWebViewType();
            return webViewType != null && gameObject != null && gameObject.GetComponent(webViewType) != null;
        }

        /// <summary>Finds a GameObject in the open scene(s) whose component matches the WebView type, or null.</summary>
        public static GameObject FindWebViewGameObjectInScene()
        {
            var webViewType = GetWebViewType();
            if (webViewType == null)
                return null;

            var found = UnityEngine.Object.FindObjectsByType(webViewType, FindObjectsInactive.Include, FindObjectsSortMode.None);
            return found.Length > 0 ? (found[0] as Component)?.gameObject : null;
        }
    }
}
