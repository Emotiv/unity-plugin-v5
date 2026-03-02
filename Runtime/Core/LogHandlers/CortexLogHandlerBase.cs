using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmotivUnityPlugin.Core
{
    public abstract class CortexLogHandlerBase : IDisposable
    {
        public delegate void onLogCallback(string message);

        private readonly object _lock = new object();
        private readonly List<onLogCallback> _callbacks = new List<onLogCallback>();
        private bool _isDisposed;

        public event EventHandler<string>? OnCortexLog;

        protected void OnLogReceived(string message)
        {
            if (_isDisposed) return;
            if (string.IsNullOrEmpty(message)) return;

            List<onLogCallback>? callbacksSnapshot;
            lock (_lock)
            {
                if (_callbacks.Count == 0 && OnCortexLog == null) return;
                callbacksSnapshot = _callbacks.Count > 0 ? new List<onLogCallback>(_callbacks) : null;
            }

            try { OnCortexLog?.Invoke(this, message); }
            catch (Exception ex) { Debug.LogError($"[{GetType().Name}] OnCortexLog handler threw: {ex.Message}"); }

            if (callbacksSnapshot == null) return;

            foreach (var cb in callbacksSnapshot)
            {
                try { cb(message); }
                catch (Exception ex) { Debug.LogError($"[{GetType().Name}] Callback threw: {ex.Message}"); }
            }
        }

        public void RegisterCallback(onLogCallback callback)
        {
            if (callback == null) return;
            lock (_lock) { _callbacks.Add(callback); }
        }

        public void UnregisterCallback(onLogCallback callback)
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
                OnCortexLog = null;
            }

            DisposePlatform();
        }
    }
}
