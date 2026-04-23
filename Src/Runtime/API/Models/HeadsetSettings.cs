using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    public class HeadsetSettings
    {
        public HeadsetSettings()
        {
            EegRate = 0;
            EegRes = 0;
            MemsRate = 0;
            MemsRes = 0;
            Mode = "";
        }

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
