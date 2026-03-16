using Newtonsoft.Json;

namespace Emotiv.Cortex.Models
{
    public class UserDataInfo
    {
        [JsonProperty("emotivId")]
        public string EmotivId { get; set; }

        [JsonProperty("firstName")]
        public string FirstName { get; set; }

        [JsonProperty("lastName")]
        public string LastName { get; set; }

        [JsonProperty("eulaAccepted")]
        public bool EulaAccepted { get; set; }

        [JsonProperty("eulaUrl")]
        public string EulaUrl { get; set; }

        [JsonProperty("lastLoginTime")]
        public string LastLoginTime { get; set; }

        [JsonProperty("currentOSUId")]
        public string CurrentOSUId { get; set; }

        [JsonProperty("currentOSUsername")]
        public string CurrentOSUsername { get; set; }

        [JsonProperty("loggedInOSUId")]
        public string LoggedInOSUId { get; set; }

        [JsonProperty("loggedInOSUsername")]
        public string LoggedInOSUsername { get; set; }
    }
}