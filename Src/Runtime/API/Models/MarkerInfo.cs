using Newtonsoft.Json.Linq;
using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class MarkerInfo
    {
        [JsonProperty("markerId")]
        public string MarkerId { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("value")]
        public string Value { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("extras")]
        public JObject Extras { get; set; }

        [JsonProperty("originalStartDatetime")]
        public string OriginalStartDateTime { get; set; }

        [JsonProperty("startDatetime")]
        public string StartDateTime { get; set; }

        [JsonProperty("originalEndDatetime")]
        public string OriginalEndDateTime { get; set; }

        [JsonProperty("endDatetime")]
        public string EndDateTime { get; set; }

        [JsonProperty("port")]
        public string Port { get; set; }
        public string RecordId { get; set; }

        public MarkerInfo()
        {
            MarkerId = string.Empty;
            Label = string.Empty;
            Value = string.Empty;
            Type = string.Empty;
            Extras = new JObject();
            OriginalStartDateTime = string.Empty;
            StartDateTime = string.Empty;
            OriginalEndDateTime = string.Empty;
            EndDateTime = string.Empty;
            Port = string.Empty;
            RecordId = string.Empty;
        }
    }
}
