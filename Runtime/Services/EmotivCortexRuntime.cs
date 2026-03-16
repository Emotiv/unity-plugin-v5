using System;
using Emotiv.Cortex.Models;
using UnityEngine;

namespace Emotiv.Cortex.Service
{
    public class EmotivCortexRuntime : IEmotivCortexRuntime
    {
        private readonly CortexRuntimeContext _context;
        private CortexAPI _client;
        private IAuthService _auth;
        
        public EmotivCortexRuntime()
        {
            _context = new CortexRuntimeContext();
            _client = new CortexAPI();


            object context = null;
        #if UNITY_ANDROID
            using (var unityPlayer = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                context = unityPlayer.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity");
            }
        #endif
            _client.Init(context);
            _client.CortexConnectionStared += OnCortexConnectionStared;
            _client.Open();
        }
        
        private void OnCortexConnectionStared(object sender, bool isConnected)
        {
            _client.CortexConnectionStared -= OnCortexConnectionStared;
            _context.SetConnectionStatus(isConnected);
            
            if (!isConnected)
            {
                throw new InvalidOperationException("Cortex connection failed.");
            }
            UnityEngine.Debug.Log("EmotivCortexRuntime: Cortex connection established.");
        }
        public IAuthService Auth
            => _auth ??= new AuthService(_context, _client);
        
            
        public void Dispose()
        {
            _client.CortexConnectionStared -= OnCortexConnectionStared;
        }
    }
}