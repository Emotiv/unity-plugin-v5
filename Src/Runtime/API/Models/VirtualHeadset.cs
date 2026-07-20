using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Emotiv.Cortex.Internal;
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
            Pm = new Dictionary<string, VirtualHeadsetPMData>(StringComparer.OrdinalIgnoreCase);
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

        [JsonProperty("pm")]
        public Dictionary<string, VirtualHeadsetPMData> Pm { get; set; }

        [JsonProperty("id")]
        public string VirtualHeadsetId { get; set; }

        [JsonIgnore]
        public HeadsetType HeadsetType { get; private set; }

        [OnDeserialized]
        internal void OnDeserialized(StreamingContext context)
        {
            HeadsetType = HeadsetUtils.ParseHeadsetTypeCode(Type);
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

    public sealed class VirtualHeadsetPMData
    {
        public VirtualHeadsetPMData()
        {
            IsActive = true;
            Score = 0.5f;
        }

        [JsonProperty("isActive")]
        public bool IsActive { get; set; }

        [JsonProperty("score")]
        public float? Score { get; set; }
    }

    public sealed class VirtualHeadsetPMName
    {
        public VirtualHeadsetPMName()
        {
            DisplayedName = string.Empty;
            Name = string.Empty;
            ApiName = string.Empty;
            ShortDisplayedName = string.Empty;
        }

        [JsonProperty("displayedName")]
        public string DisplayedName { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }
        // apiname
        [JsonProperty("apiName")]
        public string ApiName { get; set; }

        // shortDisplayedName
        [JsonProperty("shortDisplayedName")]
        public string ShortDisplayedName { get; set; }

    }
}
