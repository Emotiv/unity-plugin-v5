using System;
namespace Emotiv.Cortex.Models
{
    public sealed class CortexRuntimeContext
    {
        private readonly object _lock = new();

        public CortexRuntimeContext()
        {
            _apiInfo = new ApiDataInfo();
        }

        // ------------------------
        // API Info
        // ------------------------
        private ApiDataInfo? _apiInfo;
        /// <summary>
        /// Gets the current API information, or null if not yet initialized.
        /// The API info is populated by calling GetApiInfoAsync() or InitAsync() on the AuthService.
        /// </summary>
        public ApiDataInfo? ApiInfo
        {
            get
            {
                lock (_lock)
                {
                    return _apiInfo;
                }
            }
        }

        /// <summary>
        /// Sets the API information for the runtime context.
        /// </summary>
        /// <param name="apiInfo">The API data info to store. Cannot be null.</param>
        /// <exception cref="ArgumentNullException">Thrown if apiInfo is null.</exception>
        public void SetApiInfo(ApiDataInfo apiInfo)
        {
            if (apiInfo == null)
                throw new ArgumentNullException(nameof(apiInfo));
                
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
