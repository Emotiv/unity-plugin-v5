using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;

namespace Emotiv.Cortex.Service
{
    public interface ISimpleBCIService : IDisposable
    {
        /// <summary>
        /// Creates and loads a training profile for the specified headset. The
        /// profile is bound to the headset type (for example, "MN8_profile", "INSIGHT_profile");
        /// if it already exists, it is loaded. Returns the profile on success.
        /// </summary>
        /// <param name="headsetId">The ID of the headset for which to load or create a profile.</param>
        /// <returns>Success or fail with error.</returns>
        Task<CortexResponse> LoadProfileAsync(string headsetId);

        /// <summary>
        /// Returns information about the mental command detection of a BCI profile from local context.
        /// Requires a profile to have been successfully loaded via LoadProfileAsync.
        /// </summary>
        /// <param name="headsetId">The ID of the headset.</param>
        /// <returns>The mental command info, or null if not available.</returns>
        MentalCommandInfo GetMentalCommandInfo(string headsetId);

        /// <summary>
        /// Configures mental command settings for the currently loaded profile.
        /// </summary>
        /// <param name="headsetId">The ID of the headset.</param>
        /// <param name="actionSensitivities">Optional. Set the sensitivity of each action. Keys are action names, values are sensitivity (1-10).</param>
        /// <param name="activeActions">Optional. List of actions to activate. No more than 4 actions.</param>
        /// <returns>Success with updated MentalCommandInfo, or fail with error.</returns>
        Task<CortexResponse<MentalCommandInfo>> ConfigureMentalCommandAsync(string headsetId, Dictionary<string, int> actionSensitivities = null, List<string> activeActions = null);
    }
}
