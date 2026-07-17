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
        /// Creates a new virtual headset using the specified configuration object.
        /// The <c>type</c> field is required. Other fields are optional; if included, they will be
        /// applied to the created virtual headset.
        /// <para>
        /// Key fields:
        /// <list type="bullet">
        /// <item><description><c>type</c>: The headset type. Examples: <c>MN8</c>, <c>INSIGHT</c>, <c>INSIGHT2</c>, <c>EPOCPLUS</c>, <c>EPOCX</c>, <c>EPOCFLEX</c>.</description></item>
        /// <item><description><c>name</c>: Optional custom name for the virtual headset.</description></item>
        /// <item><description><c>powerOn</c>: Optional power state flag. If <c>true</c>, the headset is created in the on state.</description></item>
        /// <item><description><c>battery</c>: Optional battery level from 0 to 4.</description></item>
        /// <item><description><c>cq</c>: Optional contact-quality map for EEG sensors, for example <c>{ "T7": 4, "T8": 4 }</c>.</description></item>
        /// <item><description><c>mc</c>: Optional mental-command settings object.</description></item>
        /// </list>
        /// </para>
        /// <para>
        /// Example:
        /// <code>
        /// {
        ///     "type": "MN8",
        ///     "name": "virtual headset",
        ///     "cq": {
        ///         "T7": 4,
        ///         "T8": 4
        ///     }
        /// }
        /// </code>
        /// </para>
        /// </summary>
        /// <param name="config">Virtual headset configuration payload.</param>
        /// <returns>Success or fail result containing the created virtual headset.</returns>
        Task<CortexResponse<VirtualHeadset>> CreateAsync(JObject config);

        /// <summary>
        /// Updates the configuration for the virtual headset with the specified uuid.
        /// The <c>type</c> field is not supported for updates and cannot be changed.
        /// Other fields are optional; if included, they will be applied to the virtual headset.
        /// <para>
        /// Key fields:
        /// <list type="bullet">
        /// <item><description><c>name</c>: Optional custom name for the virtual headset.</description></item>
        /// <item><description><c>powerOn</c>: Optional power state flag. If <c>true</c>, the headset is created in the on state.</description></item>
        /// <item><description><c>battery</c>: Optional battery level from 0 to 4.</description></item>
        /// <item><description><c>cq</c>: Optional contact-quality map for EEG sensors, for example <c>{ "T7": 4, "T8": 4 }</c>.</description></item>
        /// <item><description><c>mc</c>: Optional mental-command settings object.</description></item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="id">The uuid of the virtual headset to update.</param>
        /// <param name="config">Virtual headset configuration payload.</param>
        /// <returns>Success or fail result containing the updated virtual headset.</returns>
        Task<CortexResponse<VirtualHeadset>> UpdateAsync(string id, JObject config);

        /// <summary>
        /// Deletes the virtual headset with the specified uuid.
        /// </summary>
        /// <param name="id">The uuid of the virtual headset to delete.</param>
        /// <returns>Success or fail result.</returns>
        Task<CortexResponse> DeleteAsync(string id);

        // add function to get virtual headset features which return pm detection for each headset type
        /// <summary>
        /// Retrieves the features of the virtual headsets such as performance metrics for all supported headset types.
        /// </summary>
        /// <returns>Success or fail result containing the virtual headset features.</returns>
        Task<CortexResponse<JObject>> GetFeaturesAsync();
    }
}
