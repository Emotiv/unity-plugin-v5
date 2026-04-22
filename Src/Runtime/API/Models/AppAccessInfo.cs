using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class AppAccessInfo
    {
        [JsonProperty("application")]
        public ApplicationInfo? Application { get; set; }

        [JsonProperty("user")]
        public UserInfo? User { get; set; }

        [JsonProperty("license")]
        public LicenseInfo? License { get; set; }

        [JsonProperty("initDone")]
        public bool InitDone { get; set; }
    }
}