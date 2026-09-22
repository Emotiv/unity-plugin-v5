using System;
using UnityEngine;

namespace Emotiv.Cortex.API
{
    /// <summary>
    /// Lets an optional VR WebView integration (e.g. the Vuplex adapter) register an <see cref="IVrLoginWebView"/>
    /// factory with the core SDK at runtime, without the core SDK ever referencing the concrete WebView library.
    /// </summary>
    public static class VrLoginWebViewAdapterRegistry
    {
        /// <summary>
        /// Set by a VR WebView integration assembly on load. Returns null if <paramref name="gameObject"/> doesn't
        /// have a component the integration can wrap.
        /// </summary>
        public static Func<GameObject, IVrLoginWebView> Factory { get; set; }
    }
}
