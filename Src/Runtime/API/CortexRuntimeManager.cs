using System;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using Emotiv.Cortex.Settings;
using Emotiv.Cortex.Services;
using UnityEngine;

namespace Emotiv.Cortex.API
{
    public class CortexRuntimeManager : ICortexRuntimeManager
    {
        private const string Tag = "[CortexRuntimeManager]";

        private readonly CortexRuntimeContext _context;
        private CortexApi _cortexApi;
        private CortexRuntimeConfig _config;
        private IAuthService _auth;
        private IHeadsetService _headset;
        private ISimpleBCIService _simpleBci;

        
        public CortexRuntimeManager(CortexRuntimeConfig config)
        {
            _context = new CortexRuntimeContext();
            _config = config ?? throw new ArgumentNullException(nameof(config));

            LogSettingsSnapshot();

            // Apply log settings from runtime config before initializing transport.
            // EnableDebugLog=false should be quiet (errors only).
            var effectiveLevel = _config.EnableDebugLog ? _config.DebugLogLevel : CortexLogLevel.Error;
            CortexClientFactory.DefaultLogLevel = effectiveLevel;
            CortexLog.Configure(effectiveLevel);

            _cortexApi = new CortexApi();
            _cortexApi.CortexStarted += OnCortexConnectionStarted;
        }

        private static void LogSettingsSnapshot()
        {
            var settings = CortexSettings.Load();
            if (settings == null)
            {
                CortexLog.Warn(Tag, () => "CortexSettings.Load() returned null (settings asset not loaded/preloaded?).");
                return;
            }

            CortexLog.Warn(Tag, () =>
                $"CortexSettings loaded. clientId='{settings.ClientId}' clientSecretLen={(settings.ClientSecret == null ? 0 : settings.ClientSecret.Length)} enableDebugLog={settings.EnableDebugLog} debugLogLevel={settings.DebugLogLevel}");
        }
        
        private void OnCortexConnectionStarted(object sender, bool isConnected)
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _context.SetCortexReady(isConnected);
            if (!isConnected)
            {
                UnityEngine.Debug.LogError("CortexRuntimeManager: Failed to connect to Cortex.");
                return;
            }
            UnityEngine.Debug.Log("CortexRuntimeManager: Cortex connection established.");
        }
        public IAuthService Auth
            => _auth ??= new AuthService(_context, _cortexApi, _config);
        
        public IHeadsetService Headset
            => _headset ??= new HeadsetService(_context, _cortexApi);
            
        public ISimpleBCIService SimpleBCI
            => _simpleBci ??= new SimpleBCIService(_context, _cortexApi);
            
        public void Dispose()
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _headset?.Dispose();
            _headset = null;
            _simpleBci?.Dispose();
            _simpleBci = null;
            _auth = null;
            _cortexApi.Dispose();
        }
    }
}
