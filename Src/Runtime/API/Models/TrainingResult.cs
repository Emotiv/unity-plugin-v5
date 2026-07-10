using Newtonsoft.Json;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class TrainingResult
    {
        public TrainingResult()
        {
            Action = string.Empty;
            Detection = string.Empty;
            ActiveActions = new List<string>();
            TrainingScore = 0;
            TrainingSucceeded = false;
        }

        /// <summary>
        /// The name of the action that was trained (e.g., "neutral", "pull", "push").
        /// </summary>
        [JsonProperty("action")]
        public string Action { get; set; }

        /// <summary>
        /// The list of actions that are currently active for this profile.
        /// </summary>
        [JsonProperty("activeActions")]
        public List<string> ActiveActions { get; set; }

        /// <summary>
        /// The detection type: "MC" for mental command or "FE" for facial expression.
        /// </summary>
        [JsonProperty("detection")]
        public string Detection { get; set; }

        /// <summary>
        /// The training score (0-100 or similar range).
        /// </summary>
        [JsonProperty("trainingScore")]
        public float TrainingScore { get; set; }

        /// <summary>
        /// True if the training succeeded; false otherwise.
        /// </summary>
        [JsonProperty("trainingSucceeded")]
        public bool TrainingSucceeded { get; set; }

        /// <summary>
        /// True if the training has been accepted or rejected; false otherwise.
        /// </summary>
        public bool IsCompleted { get; set; }
    }
}
