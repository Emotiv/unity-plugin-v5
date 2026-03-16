using Newtonsoft.Json;

namespace Emotiv.Cortex.Models
{
    public class ApplicationInfo
    {
        [JsonProperty("applicationId")]
        public string ApplicationId { get; set; }

        [JsonProperty("clientId")]
        public string ClientId { get; set; }
    }
}