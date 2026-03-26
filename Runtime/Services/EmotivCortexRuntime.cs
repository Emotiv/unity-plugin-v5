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


            object context = null;
        #if UNITY_ANDROID
            using (var unityPlayer = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                context = unityPlayer.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity");
            }
        #endif
            _cortexApi.CortexStarted += OnCortexConnectionStarted;
        }
        
        private void OnCortexConnectionStarted(object sender, bool isConnected)
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _context.SetConnectionStatus(isConnected);
            
            if (!isConnected)
            {
                throw new InvalidOperationException("Cortex connection failed.");
            }
            UnityEngine.Debug.Log("EmotivCortexRuntime: Cortex connection established.");
        }
        public IAuthService Auth
            => _auth ??= new AuthService(_context, _cortexApi, _config);
        
            
        public void Dispose()
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
        }
    }
}
