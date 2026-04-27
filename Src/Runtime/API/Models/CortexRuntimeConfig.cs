using System;

namespace Emotiv.Cortex.API.Models
{
    public class CortexRuntimeConfig
    {
        public string ClientId { get; private set; }
        public string ClientSecret { get; private set; }
        public bool EnableDebugLog { get; set; } = false;
        public CortexLogLevel DebugLogLevel { get; set; } = CortexLogLevel.Error;

        public CortexRuntimeConfig(string clientId, string clientSecret)
        {
            ClientId = clientId ?? "";
            ClientSecret = clientSecret ?? "";
        }
    }
}
