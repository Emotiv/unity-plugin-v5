using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.API.Models
{
    public sealed class VirtualHeadset
    {
        public VirtualHeadset()
        {
            Battery = 0;
            Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Mc = new VirtualHeadsetMentalCommand();
            Name = string.Empty;
            PowerOn = false;
            Serial = string.Empty;
            Type = string.Empty;
            VirtualHeadsetId = string.Empty;
        }

        [JsonProperty("battery")]
        public int Battery { get; set; }
        
        [JsonProperty("cq")]
        public Dictionary<string, int> Cq { get; set; }

        [JsonProperty("mc")]
        public VirtualHeadsetMentalCommand Mc { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("powerOn")]
        public bool PowerOn { get; set; }

        [JsonProperty("serial")]
        public string Serial { get; set; }

        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("id")]
        public string VirtualHeadsetId { get; set; }

        [JsonIgnore]
        public HeadsetType HeadsetType { get; private set; }

        [OnDeserialized]
        internal void OnDeserialized(StreamingContext context)
        {
            HeadsetType = ParseHeadsetType(Type);
        }

        public static List<VirtualHeadset> ParseList(JArray? headsetsArray)
        {
            return headsetsArray?.ToObject<List<VirtualHeadset>>() ?? new List<VirtualHeadset>();
        }

        public static List<VirtualHeadset> ParseList(JObject? responseData, string arrayPropertyName)
        {
            if (responseData == null || string.IsNullOrWhiteSpace(arrayPropertyName))
                return new List<VirtualHeadset>();

            return ParseList(responseData[arrayPropertyName] as JArray);
        }

        private static HeadsetType ParseHeadsetType(string headsetType)
        {
            switch (headsetType?.Trim().ToUpperInvariant())
            {
                case "MN8":
                    return HeadsetType.HEADSET_TYPE_MN8;
                case "INSIGHT":
                    return HeadsetType.HEADSET_TYPE_INSIGHT;
                case "INSIGHT2":
                    return HeadsetType.HEADSET_TYPE_INSIGHT2;
                case "EPOCPLUS":
                    return HeadsetType.HEADSET_TYPE_EPOC_PLUS;
                case "EPOCFLEX":
                    return HeadsetType.HEADSET_TYPE_EPOC_FLEX;
                case "EPOCX":
                    return HeadsetType.HEADSET_TYPE_EPOC_X;
                default:
                    return HeadsetType.HEADSET_TYPE_UNKNOWN;
            }
        }
    }

    public sealed class VirtualHeadsetMentalCommand
    {
        public VirtualHeadsetMentalCommand()
        {
            Action = string.Empty;
        }

        [JsonProperty("action")]
        public string Action { get; set; }

        [JsonProperty("power")]
        public float Power { get; set; }
    }
}