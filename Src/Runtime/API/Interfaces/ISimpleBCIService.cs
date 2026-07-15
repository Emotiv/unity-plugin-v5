using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.API
{
    public interface ISimpleBCIService : IDisposable
    {
        /// <summary>
        /// Creates and loads a training profile for the specified headset. The
        /// profile is bound to the headset type (for example, "TwoEEGChannels_Profile", "INSIGHT_profile");
        /// if it already exists, it is loaded. Returns the profile on success.
        /// </summary>
        /// <param name="headsetId">The ID of the headset for which to load or create a profile.</param>
        /// <returns>Success or fail with error.</returns>
        Task<CortexResponse> LoadProfileAsync(string headsetId);

        /// <summary>
        /// Returns information about the mental command detection of a BCI profile from local context.
        /// Requires a profile to have been successfully loaded via LoadProfileAsync.
        /// </summary>
        /// <returns>The mental command info, or null if not available.</returns>
        MentalCommandInfo GetMentalCommandInfo();

        /// <summary>
        /// Configures mental command settings for the currently loaded profile.
        /// </summary>
        /// <param name="actionSensitivities">Optional. Set the sensitivity of each action. Keys are action names, values are sensitivity (1-10).</param>
        /// <param name="activeActions">Optional. List of actions to activate. No more than 4 actions.</param>
        /// <returns>Success with updated MentalCommandInfo, or fail with error.</returns>
        Task<CortexResponse<MentalCommandInfo>> ConfigureMentalCommandAsync(Dictionary<string, int> actionSensitivities = null, List<string> activeActions = null);

        
        /// <summary>
        /// Starts training a mental command or facial expression.
        /// Requires a connected headset and a loaded profile.
        /// </summary>
        /// <param name="detection">The detection type: "MC" for mental command or "FE" for facial expression.</param>
        /// <param name="action">The name of the action to train (e.g., "push", "pull", "smile").</param>
        /// <param name="autoAccept">Optional. Whether to automatically accept the training result if training succeeds. Default is true.</param>
        /// <returns>Success with TrainingResult or fail with error.</returns>
        Task<CortexResponse<TrainingResult>> StartTrainingAsync(string detection, string action, bool autoAccept = true);
        
        /// <summary>
        /// Accepts the last training for the specified detection type.
        /// </summary>
        /// <param name="detection">The detection type: "MC" for mental command or "FE" for facial expression.</param>
        /// <returns>Success or fail with error.</returns>
        Task<CortexResponse> AcceptTrainingAsync(string detection);

        /// <summary>
        /// Cancels the training that is in progress, or rejects the last training that was completed and not yet accepted.
        /// </summary>
        /// <param name="detection">The detection type: "MC" for mental command or "FE" for facial expression.</param>
        /// <returns>Success or fail with error.</returns>
        Task<CortexResponse> CancelTrainingAsync(string detection);

        /// <summary>
        /// Deletes all the training for a specific action of the profile.
        /// </summary>
        /// <param name="detection">The detection type: "MC" for mental command or "FE" for facial expression.</param>
        /// <param name="action">The name of the action to erase (e.g., "push", "pull", "smile").</param>
        /// <returns>Success or fail with error.</returns>
        Task<CortexResponse> EraseTrainingAsync(string detection, string action);
    }
}
