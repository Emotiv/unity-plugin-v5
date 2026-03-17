using System;
namespace Emotiv.Cortex.Models
{
    public sealed class CortexRuntimeContext
    {
        private readonly object _lock = new();

        // ------------------------
        // API Info
        // ------------------------
        private ApiDataInfo _apiInfo;
        public ApiDataInfo ApiInfo
        {
            get
            {
                lock (_lock)
                {
                    return _apiInfo;
                }
            }
        }

        public void SetApiInfo(ApiDataInfo apiInfo)
        {
            lock (_lock)
            {
                _apiInfo = apiInfo;
            }
        }

        // ------------------------
        // Connection Status
        // ------------------------
        private bool _isConnected;
        public bool IsConnected
        {
            get
            {
                lock (_lock)
                {
                    return _isConnected;
                }
            }
        }
        public void SetConnectionStatus(bool isConnected)
        {
            lock (_lock)
            {
                _isConnected = isConnected;
            }
        }
    }
}
