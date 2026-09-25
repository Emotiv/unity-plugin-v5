using Emotiv.Cortex.API;
using Emotiv.Cortex.Internal;
using UnityEngine;
using Vuplex.WebView;

namespace Emotiv.Cortex.Internal
{
    // Registers the Vuplex adapter factory with the core SDK as soon as this assembly loads.
    [UnityEngine.Scripting.Preserve]
    public static class VuplexIntegrationBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Register()
        {
            if (VrLoginWebViewAdapterRegistry.Factory != null)
            {
                return;
            }
            CortexLog.Info(() => "VuplexIntegrationBootstrap: Registering Vuplex adapter factory.");

            VrLoginWebViewAdapterRegistry.Factory = gameObject =>
            {
                var prefab = gameObject != null ? gameObject.GetComponent<CanvasWebViewPrefab>() : null;
                return prefab != null ? new VuplexVrLoginWebViewAdapter(prefab) : null;
            };
        }
    }
}
