using EmotivUnityPlugin.Core.Logging;

namespace Emotiv.Cortex.Models
{
    public class EmotivCortexConfig
    {
        public string ClientId { get; set; }
        public string ClientSecret { get; set; }
        public bool EnableDebugLog { get; set; } = false;
        public CortexLogLevel DebugLogLevel { get; set; } = CortexLogLevel.Info;

        public EmotivCortexConfig(string clientId, string clientSecret)
        {
            ClientId = clientId;
            ClientSecret = clientSecret;
        }
    }
}
