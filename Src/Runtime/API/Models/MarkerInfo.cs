using Newtonsoft.Json.Linq;
using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class MarkerInfo
    {
        /// <summary>
        /// The unique identifier of the marker.
        /// </summary>
        [JsonProperty("id")]
        public string MarkerId { get; set; }

        /// <summary>
        /// The label of the marker.
        /// </summary>
        [JsonProperty("label")]
        public string Label { get; set; }

        /// <summary>
        /// The value of the marker. It can be a string or a positive integer. It can also be null
        /// </summary>
        [JsonProperty("value")]
        public JToken? Value { get; set; }

        /// <summary>
        /// The type of the marker. Can be "instance" or "interval".
        /// </summary>
        [JsonProperty("type")]
        public string Type { get; set; }

        /// <summary>
        /// Additional information about this marker. It can be an empty object.
        /// </summary>
        [JsonProperty("extras")]
        public JObject Extras { get; set; }

        /// <summary>
        /// The time you provided as the "time" parameter when you created this marker. The format is ISO 8601.
        /// </summary>
        [JsonProperty("originalStartDatetime")]
        public string OriginalStartDateTime { get; set; }

        /// <summary>
        /// The actual start time of this marker. It equal to the timestamp of the EEG sample that is the closest to the original start time. The format is ISO 8601.
        /// </summary>
        [JsonProperty("startDatetime")]
        public string StartDateTime { get; set; }

        /// <summary>
        /// The time you provided as the "endTime" parameter when you updated this marker. The format is ISO 8601.
        /// </summary>
        [JsonProperty("originalEndDatetime")]
        public string OriginalEndDateTime { get; set; }

        /// <summary>
        /// The actual end time of this marker. It equal to the timestamp of the EEG sample that is the closest to the original end time. The format is ISO 8601.
        /// </summary>
        [JsonProperty("endDatetime")]
        public string EndDateTime { get; set; }

        /// <summary>
        /// The port of the marker. It can be an empty string.
        /// </summary>
        [JsonProperty("port")]
        public string Port { get; set; }

        /// <summary>
        /// The record ID of the marker. 
        /// It is not returned by the Cortex API marker.create or marker.update, but it is populated from markers embedded in EEG data if available..
        /// </summary>
        [JsonIgnore]
        public string RecordId { get; set; }

        /// <summary>
        /// Indicates whether this marker is a stop marker. 
        /// It is not returned by the Cortex API marker.create or marker.update, but it is populated from markers embedded in EEG data if available.
        /// If true, this marks an interval marker; otherwise, it marks an instance marker.
        /// </summary>
        [JsonIgnore]
        public bool IsStop { get; set; }

        public MarkerInfo()
        {
            MarkerId = string.Empty;
            Label = string.Empty;
            Type = string.Empty;
            Extras = new JObject();
            OriginalStartDateTime = string.Empty;
            StartDateTime = string.Empty;
            OriginalEndDateTime = string.Empty;
            EndDateTime = string.Empty;
            Port = string.Empty;
            IsStop = false;
            RecordId = string.Empty;
        }
    }
}
