using System;
namespace Emotiv.Cortex.Models
{
    public sealed class CortexRuntimeContext
    {
        private readonly object _lock = new();

        public CortexRuntimeContext()
        {
            _apiInfo = new AppAccessInfo();
        }

        // ------------------------
        // API Info
        // ------------------------
        private AppAccessInfo? _apiInfo;
        /// <summary>
        /// Gets the current API information, or null if not yet initialized.
        /// The API info is populated by calling GetApiInfoAsync() or InitAsync() on the AuthService.
        /// </summary>
        public AppAccessInfo? ApiInfo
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
        public void SetApiInfo(AppAccessInfo apiInfo)
        {
            if (apiInfo == null)
                throw new ArgumentNullException(nameof(apiInfo));
                
            lock (_lock)
            {
                _apiInfo = apiInfo;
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
    }
}
