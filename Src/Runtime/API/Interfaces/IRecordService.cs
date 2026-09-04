using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.API
{
    public interface IRecordService : IDisposable
    {
        /// <summary>
        /// Starts a recording session on the specified headset.
        /// </summary>
        /// <param name="headsetId">The ID of the headset to record from.</param>
        /// <param name="title">The title of the recording.</param>
        /// <param name="description">Optional. The description of the recording.</param>
        /// <param name="tags">Optional. User-defined tags for the recording.</param>
        /// <returns>Success or fail result with RecordInfo metadata.</returns>
        Task<CortexResponse<RecordInfo>> StartRecordAsync(
            string headsetId,
            string title,
            string? description = null,
            List<string>? tags = null
        );

        /// <summary>
        /// Stops the recording session for the specified headset.
        /// </summary>
        /// <param name="headsetId">The ID of the headset to stop recording from.</param>
        /// <returns>Success or fail result with RecordInfo metadata.</returns>
        Task<CortexResponse<RecordInfo>> StopRecordAsync(string headsetId);

        /// <summary>
        /// Retrieves the records for the current user.
        /// </summary>
        /// <param name="pageSize">Optional. The maximum number of records to return. Defaults to 10.</param>
        /// <param name="page">Optional. The zero-based page index. Defaults to 0.</param>
        /// <param name="orderBy">Optional. The field to order by. Defaults to startDatetime.</param>
        /// <param name="ascendingOrder">Optional. Whether to sort in ascending order. Defaults to false.</param>
        /// <param name="keyword">Optional. Filters records by title, description, or subject name.</param>
        /// <param name="tags">Optional. Filters records that contain all supplied tags.</param>
        /// <param name="fromDate">Optional. Returns records created after this ISO 8601 date.</param>
        /// <param name="toDate">Optional. Returns records created before this ISO 8601 date.</param>
        /// <param name="minDuration">Optional. Minimum record duration in seconds.</param>
        /// <param name="maxDuration">Optional. Maximum record duration in seconds.</param>
        /// <param name="licenseId">Optional. Filters records created with this license ID.</param>
        /// <returns>Success or fail result containing the record list.</returns>
        Task<CortexResponse<IReadOnlyList<RecordInfo>>> GetRecordsAsync(
            int pageSize = 10,
            int page = 0,
            string orderBy = "startDatetime",
            bool ascendingOrder = false,
            string? keyword = null,
            List<string>? tags = null,
            string? fromDate = null,
            string? toDate = null,
            int? minDuration = null,
            int? maxDuration = null,
            string? licenseId = null
        );

        /// <summary>
        /// Exports one or more data streams from a stopped record to files in the specified folder.
        /// </summary>
        /// <param name="recordId">The ID of the record to export.</param>
        /// <param name="folder">The existing folder where exported files will be written.</param>
        /// <param name="format">The export format: CSV, EDF, EDFPLUS, or BDFPLUS.</param>
        /// <param name="streams">The data streams to export.</param>
        /// <param name="version">Optional CSV format version, V1 or V2. Defaults to V2.</param>
        /// <param name="licenseIds">Optional license IDs for records created by another application.</param>
        /// <param name="includeMarkerExtraInfos">Whether marker extra information is included in CSV output.</param>
        /// <returns>Success or fail result containing the exported record ID.</returns>
        Task<CortexResponse<string>> ExportRecordAsync(
            string recordId,
            string folder,
            string format,
            List<string> streams,
            string? version = null,
            List<string>? licenseIds = null,
            bool includeMarkerExtraInfos = false
        );

        /// <summary>
        /// Creates a marker during a recording session.
        /// </summary>
        /// <param name="recordId">The ID of the recording.</param>
        /// <param name="label">The label for the marker.</param>
        /// <param name="time">The start time in seconds since Unix epoch (1970-01-01T00:00:00Z). Fractional seconds are supported for sub-second precision (e.g., 1780460518.123456).</param>
        /// <param name="value">The value of the marker (can be integer or string). If it is an integer then it must be positive or zero.</param>
        /// <param name="port">Optional. The port associated with the marker.</param>
        /// <param name="extras">Optional. A JSON object that can store additional information about this marker.</param>
        /// <returns>Success or fail result with MarkerInfo metadata.</returns>
        Task<CortexResponse<MarkerInfo>> CreateMarkerAsync(
            string recordId,
            string label,
            double time,
            JToken value,
            string? port = null,
            JObject? extras = null
        );

        /// <summary>
        /// Updates an existing marker in a recording session.
        /// </summary>
        /// <param name="recordId">The ID of the recording.</param>
        /// <param name="markerId">The ID of the marker to update.</param>
        /// <param name="endTime">Optional. The end time in seconds since Unix epoch (1970-01-01T00:00:00Z). Fractional seconds are supported for sub-second precision (e.g., 1780460518.123456). If you set this value, then the marker will become an interval marker.</param>
        /// <param name="extras">Optional. A JSON object that can store additional information about this marker.</param>
        /// <returns>Success or fail result with updated MarkerInfo metadata.</returns>
        Task<CortexResponse<MarkerInfo>> UpdateMarkerAsync(
            string recordId,
            string markerId,
            double? endTime = null,
            JObject? extras = null
        );
    }
}
