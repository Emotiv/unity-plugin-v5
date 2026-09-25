using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Emotiv.Cortex.API
{
    /// <summary>
    /// Abstraction over a 3D VR WebView component (e.g. a Vuplex CanvasWebViewPrefab) used to drive the VR login flow.
    /// Implemented by optional WebView integration assemblies; the core SDK never references a concrete WebView library.
    /// </summary>
    public interface IVrLoginWebView
    {
        GameObject GameObject { get; }
        bool Visible { set; }

        void SetInitialUrl(string url);
        void LoadUrl(string url);
        Task WaitUntilInitializedAsync();

        void AddUrlChangedListener(Action<string> handler);
        void RemoveUrlChangedListener(Action<string> handler);
        void AddLoadFailedListener(Action<string> handler);
        void RemoveLoadFailedListener(Action<string> handler);
    }
}
