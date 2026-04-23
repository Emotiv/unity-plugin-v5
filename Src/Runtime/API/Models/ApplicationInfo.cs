using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class ApplicationInfo
    {
        [JsonProperty("applicationId")]
        public string ApplicationId { get; set; }

        [JsonProperty("clientId")]
        public string ClientId { get; set; }

        public ApplicationInfo()
        {
            ApplicationId = string.Empty;
            ClientId = string.Empty;
        }
    }
}