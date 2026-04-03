using System;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;
using System.Collections.Generic;

namespace Emotiv.Cortex.Service
{
    public interface IHeadsetService : IDisposable
    {
        /// <summary>
        /// Start scanning Bluetooth Emotiv devices and query for available headsets and their status.
        /// </summary>
        /// <returns>Success or fail result. No headset data returned. To get the headset list, use GetHeadsets()</returns>
        Task<CortexResponse> ScanHeadsetAsync();

        /// <summary>
        /// Retrieves the list of available headsets. This is a synchronous API.
        /// </summary>
        /// <returns>List of available headsets.</returns>
        IReadOnlyList<Headset> GetHeadsets();

        /// <summary>
        /// Starts a working session with the headset with the specified headsetId. If not already connected, establishes the connection.
        /// If streams is not null, subscribes to the specified data streams using DataSampleType (e.g., DataSampleType.DevInfo, DataSampleType.MentalCommand).
        /// The DataSampleType will be mapped to the corresponding stream name automatically.
        /// </summary>
        /// <param name="headsetId">The ID of the headset to connect.</param>
        /// <param name="mappings">Optional. Channel mappings for the EPOC FLEX headset only.</param>
        /// <param name="streams">Optional. List of data stream (sample) types to subscribe (e.g., DataSampleType.DevInfo, DataSampleType.MentalCommand).</param>
        /// <returns>Success or fail result. No session info returned.</returns>
        Task<CortexResponse> ConnectHeadsetAsync(
            string headsetId,
            Dictionary<string, string> mappings = null,
            IReadOnlyList<DataSampleType> streams = null
        );

        /// <summary>
        /// Stops the working session with the headset with the specified headsetId.
        /// </summary>
        /// <param name="headsetId">The ID of the headset to disconnect.</param>
        /// <param name="disconnect">If true, fully disconnects the headset; otherwise, just stops the working session. Default is true.</param>
        /// <returns>Success or fail result.</returns>
        Task<CortexResponse> DisconnectHeadsetAsync(string headsetId, bool disconnect = true);

        /// <summary>
        /// Takes the latest sample of the specified subscribed data stream type for a specific headset.
        /// </summary>
        /// <param name="headsetId">The ID of the headset.</param>
        /// <param name="streamType">The type of the data stream (sample) (must be subscribed, e.g., DataSampleType.DevInfo, DataSampleType.MentalCommand).</param>
        /// <param name="sample">Output parameter for the latest sample.</param>
        /// <returns>True if a sample is available; otherwise, false.</returns>
        bool TakeLatestSample(string headsetId, DataSampleType streamType, out DataSample sample);
    }
}