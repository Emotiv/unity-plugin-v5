using System;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using Emotiv.Cortex.Services;
using UnityEngine;

namespace Emotiv.Cortex.API
{
    public class CortexRuntimeManager : ICortexRuntimeManager
    {
        private readonly CortexRuntimeContext _context;
        private CortexApi _cortexApi;
        private CortexRuntimeConfig _config;
        private IAuthService _auth;
        private IHeadsetService _headset;
        private IVirtualHeadsetService _virtualHeadset;
        private ISimpleBCIService _simpleBci;
        private IRecordService _record;

        
        /// <summary>
        /// Creates a new Cortex runtime manager.
        /// </summary>
        /// <remarks>
        /// Initialization flow (recommended):
        /// - Load the runtime settings asset first via <c>CortexSettings.Load()</c>
        /// - Convert to runtime config via <c>settings.ToRuntimeConfig()</c>
        /// - Pass the config into this constructor
        ///
        /// Example:
        /// <code>
        /// var settings = CortexSettings.Load();
        /// var config = settings.ToRuntimeConfig();
        /// var cortexRuntime = new CortexRuntimeManager(config);
        /// </code>
        /// </remarks>
        public CortexRuntimeManager(CortexRuntimeConfig config
#if USING_3D_VUPLEX
            , Vuplex.WebView.CanvasWebViewPrefab vrLoginWebViewPrefab = null
#endif
        )
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));

            // Runtime manager owns app-level logging configuration.
            CortexLog.Configure(_config.DebugLogLevel, _config.EnableDebugLog);

            _context = new CortexRuntimeContext();
#if USING_3D_VUPLEX
            _context.SetVrLoginWebViewPrefab(vrLoginWebViewPrefab);
#endif
            _cortexApi = new CortexApi();

            _cortexApi.CortexStarted += OnCortexConnectionStarted;
            _cortexApi.ApiEventReceived += OnApiEventReceived;
        }

        private void OnApiEventReceived(object sender, ApiEvent apiEvent)
        {
            if (apiEvent.Code != ApiEventCode.CortexReady)
            {
                return;
            }

            bool isReady = apiEvent.Data?["success"]?.ToObject<bool>() == true;
            _context.SetCortexReady(isReady);
        }
        
        private void OnCortexConnectionStarted(object sender, bool isConnected)
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            if (!isConnected)
            {
                CortexLog.Error(() => "Failed to connect to Cortex.");
                return;
            }
            CortexLog.Info(() => "Cortex connection established.");
        }
        public IAuthService Auth
            => _auth ??= new AuthService(_context, _cortexApi, _config);
        
        public IHeadsetService Headset
            => _headset ??= new HeadsetService(_context, _cortexApi);

        public IVirtualHeadsetService VirtualHeadset
            => _virtualHeadset ??= new VirtualHeadsetService(_context, _cortexApi);
            
        public ISimpleBCIService SimpleBCI
            => _simpleBci ??= new SimpleBCIService(_context, _cortexApi);
            
        public IRecordService Record
            => _record ??= new RecordService(_context, _cortexApi);
            
        public void Dispose()
        {
            _cortexApi.CortexStarted -= OnCortexConnectionStarted;
            _cortexApi.ApiEventReceived -= OnApiEventReceived;
            _headset?.Dispose();
            _headset = null;
            _virtualHeadset?.Dispose();
            _virtualHeadset = null;
            _simpleBci?.Dispose();
            _simpleBci = null;
            _auth = null;
            _record?.Dispose();
            _record = null;
            _cortexApi.Dispose();
        }
    }
}
