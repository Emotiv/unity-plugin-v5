using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.Internal
{
    public sealed class ApiEvent
    {
        [JsonProperty("code")]
        public int? Code { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("message")]
        public string? Message { get; set; }

        [JsonProperty("data")]
        public JObject? Data { get; set; }

        [JsonProperty("time")]
        public long? TimeStamp { get; set; }
        [JsonProperty("headsetId")]
        public string? HeadsetId { get; set; }

        public ApiEvent()
        {
            Label = string.Empty;
        }
    }
}
