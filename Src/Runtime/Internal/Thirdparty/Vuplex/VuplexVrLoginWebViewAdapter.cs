using System;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using UnityEngine;
using Vuplex.WebView;

namespace Emotiv.Cortex.Internal
{
    // Wraps a Vuplex CanvasWebViewPrefab so the core SDK can drive the VR login flow without referencing Vuplex directly.
    // Only used for the lifetime of a single login attempt, so a single stored handler per event is sufficient.
    internal sealed class VuplexVrLoginWebViewAdapter : IVrLoginWebView
    {
        private readonly CanvasWebViewPrefab _prefab;
        private EventHandler<UrlChangedEventArgs> _urlChangedHandler;
        private EventHandler<LoadFailedEventArgs> _loadFailedHandler;

        public VuplexVrLoginWebViewAdapter(CanvasWebViewPrefab prefab)
        {
            _prefab = prefab ?? throw new ArgumentNullException(nameof(prefab));
        }

        public GameObject GameObject => _prefab.gameObject;
        public bool Visible { set => _prefab.Visible = value; }

        public void SetInitialUrl(string url) => _prefab.InitialUrl = url;
        public void LoadUrl(string url) => _prefab.WebView.LoadUrl(url);
        public Task WaitUntilInitializedAsync() => _prefab.WaitUntilInitialized();

        public void AddUrlChangedListener(Action<string> handler)
        {
            _urlChangedHandler = (sender, args) => handler(args.Url);
            _prefab.WebView.UrlChanged += _urlChangedHandler;
        }

        public void RemoveUrlChangedListener(Action<string> handler)
        {
            if (_urlChangedHandler == null) return;
            _prefab.WebView.UrlChanged -= _urlChangedHandler;
            _urlChangedHandler = null;
        }

        public void AddLoadFailedListener(Action<string> handler)
        {
            _loadFailedHandler = (sender, args) => handler(args.Url);
            _prefab.WebView.LoadFailed += _loadFailedHandler;
        }

        public void RemoveLoadFailedListener(Action<string> handler)
        {
            if (_loadFailedHandler == null) return;
            _prefab.WebView.LoadFailed -= _loadFailedHandler;
            _loadFailedHandler = null;
        }
    }
}
