using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class UserInfo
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
        [JsonProperty("loggedInClientId")]
        public string LoggedInClientId { get; set; }


        public UserInfo()
        {
            EmotivId = string.Empty;
            FirstName = string.Empty;
            LastName = string.Empty;
            EulaUrl = string.Empty;
            LastLoginTime = string.Empty;
            LoggedInClientId = string.Empty;
        }
    }
}
