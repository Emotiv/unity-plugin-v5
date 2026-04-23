using Newtonsoft.Json;
using System;

namespace Emotiv.Cortex.API.Models
{
    public class LicenseInfo
    {
        [JsonProperty("licenseId")]
        public string LicenseId { get; set; }

        [JsonProperty("expired")]
        public bool Expired { get; set; }

        [JsonProperty("validFrom")]
        public DateTimeOffset ValidFrom { get; set; }

        [JsonProperty("validTo")]
        public DateTimeOffset ValidTo { get; set; }

        public LicenseInfo()
        {
            LicenseId = string.Empty;
        }
    }
}
