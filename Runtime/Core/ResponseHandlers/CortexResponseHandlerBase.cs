using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public abstract class CortexResponseHandlerBase : IDisposable
    {
        public delegate void onMessageCallback(string message);

        private readonly object _lock = new object();
        private readonly List<onMessageCallback> _callbacks = new List<onMessageCallback>();
        private bool _isDisposed;

        public event EventHandler<string>? OnCortexResponse;
        public event EventHandler<bool>? OnCortexStarted;

        protected void RaiseStarted(bool started)
        {
            try { OnCortexStarted?.Invoke(this, started); }
            catch (Exception ex) { Debug.LogError($"[{GetType().Name}] OnCortexStarted handler threw: {ex.Message}"); }
        }

        protected void OnMessageReceived(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            List<onMessageCallback>? callbacksSnapshot;
            lock (_lock)
            {
                if (_callbacks.Count == 0 && OnCortexResponse == null) return;
                callbacksSnapshot = _callbacks.Count > 0 ? new List<onMessageCallback>(_callbacks) : null;
            }

            try { OnCortexResponse?.Invoke(this, message); }
            catch (Exception ex) { Debug.LogError($"[{GetType().Name}] OnCortexResponse handler threw: {ex.Message}"); }

            if (callbacksSnapshot == null) return;

            foreach (var cb in callbacksSnapshot)
            {
                try { cb(message); }
                catch (Exception ex) { Debug.LogError($"[{GetType().Name}] Callback threw: {ex.Message}"); }
            }
        }

        public void RegisterCallback(onMessageCallback callback)
        {
            if (callback == null) return;
            lock (_lock) { _callbacks.Add(callback); }
        }

        public void UnregisterCallback(onMessageCallback callback)
        {
            if (callback == null) return;
            lock (_lock) { _callbacks.Remove(callback); }
        }

        protected virtual void DisposePlatform() { }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            lock (_lock)
            {
                _callbacks.Clear();
                OnCortexResponse = null;
                OnCortexStarted = null;
            }

            DisposePlatform();
        }
    }
}
