using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.API
{
    public interface IVirtualHeadsetService : IDisposable
    {
        /// <summary>
        /// Retrieves the list of virtual headsets from the Cortex API.
        /// </summary>
        /// <returns>Success or fail result containing the virtual headset list.</returns>
        Task<CortexResponse<IReadOnlyList<VirtualHeadset>>> GetVirtualHeadsetsAsync();

        /// <summary>
        /// Creates a new virtual headset using the specified configuration.
        /// </summary>
        /// <param name="config">Virtual headset configuration payload.</param>
        /// <returns>Success or fail result containing the created virtual headset.</returns>
        Task<CortexResponse<VirtualHeadset>> CreateAsync(JObject config);

        /// <summary>
        /// Updates the configuration for the virtual headset with the specified headsetId.
        /// </summary>
        /// <param name="headsetId">The ID of the virtual headset to update.</param>
        /// <param name="config">Virtual headset configuration payload.</param>
        /// <returns>Success or fail result containing the updated virtual headset.</returns>
        Task<CortexResponse<VirtualHeadset>> UpdateAsync(string headsetId, JObject config);

        /// <summary>
        /// Deletes the virtual headset with the specified headsetId.
        /// </summary>
        /// <param name="headsetId">The ID of the virtual headset to delete.</param>
        /// <returns>Success or fail result.</returns>
        Task<CortexResponse> DeleteAsync(string headsetId);
    }
}
