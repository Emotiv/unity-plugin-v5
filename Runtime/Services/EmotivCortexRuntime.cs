using System;
using Emotiv.Cortex.Models;
using UnityEngine;
using Emotiv.Cortex.Core;

namespace Emotiv.Cortex.Service
{
    public class EmotivCortexRuntime : IEmotivCortexRuntime
    {
        private readonly CortexRuntimeContext _context;
        private CortexApi _cortexApi;
        private IAuthService _auth;
        private EmotivCortexConfig _config;
        
        public EmotivCortexRuntime(EmotivCortexConfig config)
        {
            _context = new CortexRuntimeContext();
            _cortexApi = new CortexApi();
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _cortexApi.CortexStarted += OnCortexConnectionStarted;
        }
        
        private void OnCortexConnectionStarted(object sender, bool isConnected)
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _context.SetConnectionStatus(isConnected);
            
            if (!isConnected)
            {
                UnityEngine.Debug.LogError("EmotivCortexRuntime: Failed to connect to Cortex.");
                return;
            }
            UnityEngine.Debug.Log("EmotivCortexRuntime: Cortex connection established.");
        }
        public IAuthService Auth
            => _auth ??= new AuthService(_context, _cortexApi, _config);
        
            
        public void Dispose()
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _cortexApi.Dispose();
            _auth = null;
        }
    }
}
