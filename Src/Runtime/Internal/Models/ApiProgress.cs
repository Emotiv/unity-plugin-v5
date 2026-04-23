using Newtonsoft.Json;

namespace Emotiv.Cortex.Internal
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
