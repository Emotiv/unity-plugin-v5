using Newtonsoft.Json;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class RecordInfo
    {
        [JsonProperty("recordId")]
        public string RecordId { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("tags")]
        public List<string> Tags { get; set; }

        [JsonProperty("startDatetime")]
        public string StartDateTime { get; set; }

        [JsonProperty("endDatetime")]
        public string EndDateTime { get; set; }

        public RecordInfo()
        {
            RecordId = string.Empty;
            Title = string.Empty;
            Description = string.Empty;
            Tags = new List<string>();
            StartDateTime = string.Empty;
            EndDateTime = string.Empty;
        }
    }
}
