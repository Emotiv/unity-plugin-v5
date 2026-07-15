using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace Emotiv.Cortex.Internal
{
    public sealed class ApiProgress
    {
        [JsonProperty("percent")]
        public int? Percent { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        // data is jobject
        [JsonProperty("data")]
        public JObject? Data { get; set; }

        public ApiProgress()
        {
            Message = string.Empty;
        }
    }
}
