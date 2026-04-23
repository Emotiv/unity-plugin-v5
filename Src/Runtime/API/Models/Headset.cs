using System.Runtime.Serialization;
using Newtonsoft.Json;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.API.Models
{
    public enum HeadsetType
    {
        HEADSET_TYPE_UNKNOWN,
        HEADSET_TYPE_INSIGHT,
        HEADSET_TYPE_INSIGHT2,
        HEADSET_TYPE_EPOC_STD,
        HEADSET_TYPE_EPOC_PLUS,
        HEADSET_TYPE_EPOC_FLEX,
        HEADSET_TYPE_EPOC_X,
        HEADSET_TYPE_MN8,
        HEADSET_TYPE_MW20,
        HEADSET_TYPE_XTRODE,
        HEADSET_TYPE_FLEX2,
    }

    public class Headset
    {
        public Headset()
        {
            Id = "";
            Status = "";
            ConnectedBy = "";
            CustomName = "";
            Dongle = "";
            Firmware = "";
            MotionSensors = new string[] { };
            Sensors = new string[] { };
            Settings = new();
        }

        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("connectedBy")]
        public string ConnectedBy { get; set; }

        [JsonProperty("customName")]
        public string CustomName { get; set; }

        [JsonProperty("dongle")]
        public string Dongle { get; set; }

        [JsonProperty("firmware")]
        public string Firmware { get; set; }

        [JsonProperty("motionSensors")]
        public string[] MotionSensors { get; set; }

        [JsonProperty("sensors")]
        public string[] Sensors { get; set; }

        [JsonProperty("settings")]
        public HeadsetSettings Settings { get; set; }

        [JsonProperty("isVirtual")]
        public bool IsVirtual { get; set; }

        // Derived from Id after deserialization — not present in the JSON payload.
        [JsonIgnore]
        public HeadsetType HeadsetType { get; private set; }

        [OnDeserialized]
        internal void OnDeserialized(StreamingContext context)
        {
            HeadsetType = HeadsetUtils.GetHeadsetTypeFromId(Id);
        }
    }
}
