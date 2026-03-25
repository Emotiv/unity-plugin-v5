using Newtonsoft.Json;

namespace EmotivUnityPlugin.Core.V5
{
    public sealed class ApiProgress
    {
        [JsonProperty("percent")]
        public int? Percent { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        public ApiProgress()
        {
            Message = string.Empty;
        }
    }
}
