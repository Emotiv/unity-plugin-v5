using Newtonsoft.Json;

namespace Emotiv.Cortex.Models
{
    public class ApiDataInfo
    {
        [JsonProperty("application")]
        public ApplicationInfo? Application { get; set; }

        [JsonProperty("user")]
        public UserDataInfo? User { get; set; }

        [JsonProperty("license")]
        public LicenseInfo? License { get; set; }

        [JsonProperty("initDone")]
        public bool InitDone { get; set; }
    }
}