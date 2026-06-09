using System;

namespace Emotiv.Cortex.API.Models
{
    public class CortexRuntimeConfig
    {
        public string ClientId { get; private set; }
        public string ClientSecret { get; private set; }
        public bool EnableDebugLog { get; set; } = false;
        public CortexLogLevel DebugLogLevel { get; set; } = CortexLogLevel.Error;
        public string CloudServerAddress { get; set; } = "cerebrum.emotivcloud.com";

        public CortexRuntimeConfig(string clientId, string clientSecret)
        {
            if (string.IsNullOrWhiteSpace(clientId))
                throw new ArgumentException("clientId cannot be null or empty.", nameof(clientId));
            if (string.IsNullOrWhiteSpace(clientSecret))
                throw new ArgumentException("clientSecret cannot be null or empty.", nameof(clientSecret));

            ClientId = clientId;
            ClientSecret = clientSecret;
        }
    }
}
