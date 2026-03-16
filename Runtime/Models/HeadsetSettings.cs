using Newtonsoft.Json;

namespace Emotiv.Cortex.Models
{
    public class HeadsetSettings
    {
        [JsonProperty("eegRate")]
        public int EegRate { get; set; }

        [JsonProperty("eegRes")]
        public int EegRes { get; set; }

        [JsonProperty("memsRate")]
        public int MemsRate { get; set; }

        [JsonProperty("memsRes")]
        public int MemsRes { get; set; }

        [JsonProperty("mode")]
        public string Mode { get; set; }
    }
}
