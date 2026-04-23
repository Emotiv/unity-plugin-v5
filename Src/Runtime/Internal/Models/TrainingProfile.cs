using Newtonsoft.Json;
using System;

namespace Emotiv.Cortex.Internal
{
    public class TrainingProfile
    {
        public TrainingProfile()
        {
            ProfileId = string.Empty;
            Name = string.Empty;
            EegChannels = new string[] { };
            ReadOnly = false;
        }

        /// <summary>
        /// The id of the profile.
        /// </summary>
        [JsonProperty("profileId")]
        public string ProfileId { get; set; }

        /// <summary>
        /// The name of the profile.
        /// </summary>
        [JsonProperty("name")]
        public string Name { get; set; }

        /// <summary>
        /// True if the profile is currently loaded for a headset.
        /// </summary>
        [JsonProperty("loaded")]
        public bool? Loaded { get; set; }

        /// <summary>
        /// True if the profile is currently loaded by the application that is calling this method.
        /// False if the profile was loaded by another app, or if it's not loaded.
        /// </summary>
        [JsonProperty("loadedByThisApp")]
        public bool? LoadedByThisApp { get; set; }

        /// <summary>
        /// The id of the headset that loaded this profile.
        /// Or null if the profile is not loaded.
        /// </summary>
        [JsonProperty("headsetId")]
        public string? HeadsetId { get; set; }

        /// <summary>
        /// The list of EEG channels of a headset with which this profile can be loaded.
        /// </summary>
        [JsonProperty("eegChannels")]
        public string[] EegChannels { get; set; }

        /// <summary>
        /// True if the profile was created before Cortex 3.6.5.
        /// You cannot add any training to this profile.
        /// </summary>
        [JsonProperty("readonly")]
        public bool ReadOnly { get; set; }

        /// <summary>
        /// The date and time when the profile was created.
        /// </summary>
        [JsonProperty("creationDate")]
        public DateTime? CreationDate { get; set; }
    }
}
