using Newtonsoft.Json;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class TrainedMCActionInfo
    {
        [JsonProperty("action")]
        public string Action { get; set; } = string.Empty;

        [JsonProperty("trainingCount")]
        public int TrainingCount { get; set; }

        [JsonProperty("active")]
        public bool Active { get; set; }

        [JsonProperty("sensitivity")]
        public float? Sensitivity { get; set; }

    }

    public class MentalCommandInfo
    {
        [JsonProperty("currentTrainingThreshold")]
        public float CurrentTrainingThreshold { get; set; }

        [JsonProperty("lastTrainingScore")]
        public float LastTrainingScore { get; set; }

        [JsonProperty("possibleActions")]
        public List<string> PossibleActions { get; set; } = new List<string>();

        [JsonProperty("totalTrainingCount")]
        public int TotalTrainingCount { get; set; }

        [JsonProperty("activeActions")]
        public List<string> ActiveActions { get; set; } = new List<string>();

        [JsonProperty("trainedActions")]
        public List<TrainedMCActionInfo> TrainedActions { get; set; } = new List<TrainedMCActionInfo>();

        [JsonProperty("trainingDuration")]
        public int TrainingDuration { get; set; }

        public float? GetActionSensitivity(string action)
        {
            return TrainedActions?.Find(a => string.Equals(a.Action, action, System.StringComparison.Ordinal))?.Sensitivity;
        }
    }
}
