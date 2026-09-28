using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    /// <summary>
    /// Represents the user's acknowledgement state for the current AI policy.
    /// </summary>
    public sealed class AiAcknowledgement
    {
        /// <summary>
        /// Gets whether the latest AI acknowledgement was accepted. True means the acknowledgement was accepted;
        /// false means it has not been accepted.
        /// </summary>
        [JsonProperty("accepted")]
        public bool Accepted { get; private set; }

        /// <summary>
        /// Gets the acknowledgement preference when the acknowledgement was accepted.
        /// </summary>
        [JsonProperty("preference")]
        public string? Preference { get; private set; }
    }
}
