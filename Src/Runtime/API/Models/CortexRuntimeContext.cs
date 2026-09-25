using System;
using System.Collections.Generic;
using Emotiv.Cortex.API.Models;
using UnityEngine;

namespace Emotiv.Cortex.API.Models
{
    public sealed class CortexRuntimeContext
    {
        private readonly object _lock = new();

        public CortexRuntimeContext()
        {
            _appAccessInfo = new AppAccessInfo();
        }

        // ------------------------
        // VR Login WebView
        // ------------------------
        /// <summary>
        /// Gets the VR login WebView GameObject assigned on CortexRuntimeBootstrapper, or null if none was set.
        /// The concrete component type (e.g. a Vuplex CanvasWebViewPrefab) is resolved at runtime via <see cref="VrLoginWebViewAdapterRegistry"/>,
        /// so the core SDK never references a specific WebView library.
        /// </summary>
        public GameObject VrLoginWebViewGameObject { get; private set; }

        public void SetVrLoginWebViewGameObject(GameObject gameObject)
        {
            VrLoginWebViewGameObject = gameObject;
        }

        // ------------------------
        // API Info
        // ------------------------
        private AppAccessInfo? _appAccessInfo;
        /// <summary>
        /// Gets the current API information, or null if not yet initialized.
        /// The API info is populated by calling GetApiInfoAsync() or InitAsync() on the AuthService.
        /// </summary>
        public AppAccessInfo? AppAccessInfo
        {
            get
            {
                lock (_lock)
                {
                    return _appAccessInfo;
                }
            }
        }

        /// <summary>
        /// Sets the API information for the runtime context.
        /// </summary>
        /// <param name="appAccessInfo">The application access info to store. Cannot be null.</param>
        /// <exception cref="ArgumentNullException">Thrown if appAccessInfo is null.</exception>
        public void SetAppAccessInfo(AppAccessInfo appAccessInfo)
        {
            if (appAccessInfo == null)
                throw new ArgumentNullException(nameof(appAccessInfo));
                
            lock (_lock)
            {
                _appAccessInfo = appAccessInfo;
            }
        }

        // ------------------------
        // Cortex Ready Status
        // ------------------------
        private bool _isCortexReady;
        public bool IsCortexReady
        {
            get
            {
                lock (_lock)
                {
                    return _isCortexReady;
                }
            }
        }
        public void SetCortexReady(bool isReady)
        {
            lock (_lock)
            {
                _isCortexReady = isReady;
            }
        }

        // ------------------------
        // Headsets
        // ------------------------
        private List<Headset> _headsets = new();
        public IReadOnlyList<Headset> Headsets
        {
            get
            {
                lock (_lock)
                {
                    return _headsets.AsReadOnly();
                }
            }
        }

        public void SetHeadsets(List<Headset> headsets)
        {
            lock (_lock)
            {
                _headsets = headsets ?? new();
            }
        }

        // ------------------------
        // Connected Headsets
        // ------------------------
        private List<string> _connectedHeadsetIds = new();
        public IReadOnlyList<string> ConnectedHeadsetIds
        {
            get
            {
                lock (_lock)
                {
                    return _connectedHeadsetIds.AsReadOnly();
                }
            }
        }

        public void AddConnectedHeadset(string headsetId)
        {
            if (string.IsNullOrWhiteSpace(headsetId))
                return;

            lock (_lock)
            {
                if (!_connectedHeadsetIds.Contains(headsetId))
                {
                    _connectedHeadsetIds.Add(headsetId);
                }
            }
        }

        public void RemoveConnectedHeadset(string headsetId)
        {
            if (string.IsNullOrWhiteSpace(headsetId))
                return;

            lock (_lock)
            {
                _connectedHeadsetIds.Remove(headsetId);
            }
        }

        public void ClearConnectedHeadsetIds()
        {
            lock (_lock)
            {
                _connectedHeadsetIds.Clear();
            }
        }

        // ------------------------
        // Mental Command Info
        // ------------------------
        private readonly Dictionary<string, MentalCommandInfo> _mentalCommandInfoByHeadset = new();

        public MentalCommandInfo GetMentalCommandInfo(string headsetId)
        {
            lock (_lock)
            {
                _mentalCommandInfoByHeadset.TryGetValue(headsetId, out var info);
                return info;
            }
        }

        public void SetMentalCommandInfo(string headsetId, MentalCommandInfo info)
        {
            if (string.IsNullOrWhiteSpace(headsetId) || info == null)
                return;

            lock (_lock)
            {
                _mentalCommandInfoByHeadset[headsetId] = info;
            }
        }

        public void RemoveMentalCommandInfo(string headsetId)
        {
            if (string.IsNullOrWhiteSpace(headsetId))
                return;

            lock (_lock)
            {
                _mentalCommandInfoByHeadset.Remove(headsetId);
            }
        }

        public void ClearMentalCommandInfo()
        {
            lock (_lock)
            {
                _mentalCommandInfoByHeadset.Clear();
            }
        }
    }
}
