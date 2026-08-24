using Newtonsoft.Json;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class RecordInfo
    {
        [JsonProperty("id")]
        public string RecordId { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("applicationId")]
        public string ApplicationId { get; set; }

        [JsonProperty("licenseId")]
        public string LicenseId { get; set; }

        [JsonProperty("syncStatus")]
        public RecordSyncStatus SyncStatus { get; set; }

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
            ApplicationId = string.Empty;
            LicenseId = string.Empty;
            SyncStatus = new RecordSyncStatus();
            Tags = new List<string>();
            StartDateTime = string.Empty;
            EndDateTime = string.Empty;
        }
    }

    public class RecordSyncStatus
    {
        [JsonProperty("dataOnCloud")]
        public bool DataOnCloud { get; set; }

        [JsonProperty("dataOnLocal")]
        public bool DataOnLocal { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        public RecordSyncStatus()
        {
            Status = string.Empty;
        }
    }
}
