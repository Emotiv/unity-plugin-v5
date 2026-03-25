using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EmotivUnityPlugin.Core.V5
{
    public sealed class ApiEvent
    {
        [JsonProperty("event")]
        public int Event { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("data")]
        public JObject Data { get; set; }

        public ApiEvent()
        {
            Label = string.Empty;
            Data = new JObject();
        }

        public ApiEvent(int eventCode, string label, JObject? data = null)
        {
            Event = eventCode;
            Label = label;
            Data = data ?? new JObject();
        }
    }
}
