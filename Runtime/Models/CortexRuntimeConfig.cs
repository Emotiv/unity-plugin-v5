using EmotivUnityPlugin.Core.Logging;

namespace Emotiv.Cortex.Models
{
    public class CortexRuntimeConfig
    {
        public string ClientId { get; set; }
        public string ClientSecret { get; set; }
        public bool EnableDebugLog { get; set; } = false;
        public CortexLogLevel DebugLogLevel { get; set; } = CortexLogLevel.Info;

        public CortexRuntimeConfig(string clientId, string clientSecret)
        {
            ClientId = clientId;
            ClientSecret = clientSecret;
        }
    }
}
