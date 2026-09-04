using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json.Linq;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.Services
{
    internal class RecordService : IRecordService
    {
        private bool _disposed;

        private readonly CortexApi _cortexApi;

        public RecordService(CortexRuntimeContext _, CortexApi cortexApi)
        {
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }

        public async Task<CortexResponse<RecordInfo>> StartRecordAsync(
            string headsetId,
            string title,
            string? description = null,
            List<string>? tags = null)
        {
            CortexLog.Info(() => $"StartRecordAsync() - headsetId={headsetId}, title={title}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
                ["title"] = title,
            };

            if (!string.IsNullOrEmpty(description))
            {
                parameters["description"] = description;
            }

            if (tags != null && tags.Count > 0)
            {
                parameters["tags"] = new JArray(tags);
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "record.start",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"StartRecordAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<RecordInfo>.Fail(result.Error);
            }

            // Parse RecordInfo from response
            if (!TryParseRecordInfo(result.Data, out var recordInfo))
            {
                CortexLog.Warn(() => $"Failed to parse RecordInfo from response");
                return CortexResponse<RecordInfo>.Fail(new ApiError("Failed to parse record info"));
            }

            CortexLog.Info(() => $"StartRecordAsync() success - recordId={recordInfo.RecordId}");
            return CortexResponse<RecordInfo>.Success(recordInfo);
        }

        public async Task<CortexResponse<RecordInfo>> StopRecordAsync(string headsetId)
        {
            CortexLog.Info(() => $"StopRecordAsync() - headsetId={headsetId}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "record.stop",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"StopRecordAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<RecordInfo>.Fail(result.Error);
            }

            // Parse RecordInfo from response
            if (!TryParseRecordInfo(result.Data, out var recordInfo))
            {
                CortexLog.Warn(() => $"Failed to parse RecordInfo from response");
                return CortexResponse<RecordInfo>.Fail(new ApiError("Failed to parse record info"));
            }

            CortexLog.Info(() => $"StopRecordAsync() success - recordId={recordInfo.RecordId}");
            return CortexResponse<RecordInfo>.Success(recordInfo);
        }

        public async Task<CortexResponse<IReadOnlyList<RecordInfo>>> GetRecordsAsync(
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
            string? licenseId = null)
        {
            CortexLog.Info(() => "GetRecordsAsync() - Loading records...");

            var parameters = new JObject
            {
                ["pageSize"] = pageSize,
                ["page"] = page,
                ["orderBy"] = orderBy,
                ["ascendingOrder"] = ascendingOrder,
            };

            if (!string.IsNullOrEmpty(keyword))
            {
                parameters["keyword"] = keyword;
            }

            if (tags != null && tags.Count > 0)
            {
                parameters["tags"] = new JArray(tags);
            }

            if (!string.IsNullOrEmpty(fromDate))
            {
                parameters["fromDate"] = fromDate;
            }

            if (!string.IsNullOrEmpty(toDate))
            {
                parameters["toDate"] = toDate;
            }

            if (minDuration.HasValue)
            {
                parameters["minDuration"] = minDuration.Value;
            }

            if (maxDuration.HasValue)
            {
                parameters["maxDuration"] = maxDuration.Value;
            }

            if (!string.IsNullOrEmpty(licenseId))
            {
                parameters["licenseId"] = licenseId;
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "record.list",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"GetRecordsAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<IReadOnlyList<RecordInfo>>.Fail(result.Error);
            }

            if (!TryParseRecordList(result.Data, out var records))
            {
                CortexLog.Warn(() => "GetRecordsAsync() - Failed to parse record list");
                return CortexResponse<IReadOnlyList<RecordInfo>>.Fail(new ApiError("Failed to parse record list"));
            }

            CortexLog.Info(() => $"GetRecordsAsync() success - count={records.Count}");
            return CortexResponse<IReadOnlyList<RecordInfo>>.Success(records);
        }

        public async Task<CortexResponse<string>> ExportRecordAsync(
            string recordId,
            string folder,
            string format,
            List<string> streams,
            string? version = null,
            List<string>? licenseIds = null,
            bool includeMarkerExtraInfos = false)
        {
            CortexLog.Info(() => $"ExportRecordAsync() - recordId={recordId}, format={format}");

            var parameters = new JObject
            {
                ["id"] = recordId,
                ["folder"] = folder,
                ["format"] = format,
                ["streams"] = new JArray(streams),
            };

            if (!string.IsNullOrEmpty(version))
            {
                parameters["version"] = version;
            }

            if (licenseIds != null && licenseIds.Count > 0)
            {
                parameters["licenseIds"] = new JArray(licenseIds);
            }

            if (includeMarkerExtraInfos)
            {
                parameters["includeMarkerExtraInfos"] = true;
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "record.export",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"ExportRecordAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<string>.Fail(result.Error);
            }

            var exportedRecordId = result.Data?["id"]?.Value<string>();
            if (string.IsNullOrEmpty(exportedRecordId))
            {
                CortexLog.Warn(() => "ExportRecordAsync() - Response does not contain an exported record ID");
                return CortexResponse<string>.Fail(new ApiError("Failed to parse exported record ID"));
            }

            CortexLog.Info(() => $"ExportRecordAsync() success - recordId={exportedRecordId}");
            return CortexResponse<string>.Success(exportedRecordId);
        }

        public async Task<CortexResponse<MarkerInfo>> CreateMarkerAsync(
            string recordId,
            string label,
            double time,
            JToken value,
            string? port = null,
            JObject? extras = null)
        {
            CortexLog.Info(() => $"CreateMarkerAsync() - recordId={recordId}, label={label}, time={time}");

            var parameters = new JObject
            {
                ["recordId"] = recordId,
                ["label"] = label,
                ["time"] = time,
                ["value"] = value,
            };

            if (!string.IsNullOrEmpty(port))
            {
                parameters["port"] = port;
            }

            if (extras != null)
            {
                parameters["extras"] = extras;
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "marker.create",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"CreateMarkerAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MarkerInfo>.Fail(result.Error);
            }

            // Parse MarkerInfo from response
            if (!TryParseMarkerInfo(result.Data, out var markerInfo))
            {
                CortexLog.Warn(() => $"Failed to parse MarkerInfo from response");
                return CortexResponse<MarkerInfo>.Fail(new ApiError("Failed to parse marker info"));
            }

            CortexLog.Info(() => $"CreateMarkerAsync() success - markerId={markerInfo.MarkerId}");
            return CortexResponse<MarkerInfo>.Success(markerInfo);
        }

        public async Task<CortexResponse<MarkerInfo>> UpdateMarkerAsync(
            string recordId,
            string markerId,
            double? endTime = null,
            JObject? extras = null)
        {
            CortexLog.Info(() => $"UpdateMarkerAsync() - recordId={recordId}, markerId={markerId}");

            var parameters = new JObject
            {
                ["recordId"] = recordId,
                ["id"] = markerId,
            };

            if (endTime.HasValue)
            {
                parameters["endTime"] = endTime.Value;
            }

            if (extras != null)
            {
                parameters["extras"] = extras;
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "marker.update",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(() => $"UpdateMarkerAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MarkerInfo>.Fail(result.Error);
            }

            // Parse MarkerInfo from response
            if (!TryParseMarkerInfo(result.Data, out var markerInfo))
            {
                CortexLog.Warn(() => $"Failed to parse MarkerInfo from response");
                return CortexResponse<MarkerInfo>.Fail(new ApiError("Failed to parse marker info"));
            }

            CortexLog.Info(() => $"UpdateMarkerAsync() success - markerId={markerInfo.MarkerId}");
            return CortexResponse<MarkerInfo>.Success(markerInfo);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        private bool TryParseRecordInfo(JObject responseData, out RecordInfo recordInfo)
        {
            recordInfo = null;

            if (responseData == null)
            {
                CortexLog.Warn(() => "TryParseRecordInfo - Response data is null");
                return false;
            }

            try
            {
                recordInfo = responseData.ToObject<RecordInfo>();
                return recordInfo != null;
            }
            catch (Exception ex)
            {
                CortexLog.Error(() => $"TryParseRecordInfo - Exception: {ex.Message}");
                return false;
            }
        }

        private bool TryParseRecordList(JObject responseData, out IReadOnlyList<RecordInfo> records)
        {
            records = Array.Empty<RecordInfo>();

            if (responseData == null)
            {
                CortexLog.Warn(() => "TryParseRecordList - Response data is null");
                return false;
            }

            try
            {
                var recordsToken = responseData["records"];
                if (!(recordsToken is JArray recordsArray))
                {
                    CortexLog.Warn(() => "TryParseRecordList - Response does not contain a records array");
                    return false;
                }

                records = recordsArray.ToObject<List<RecordInfo>>();
                return records != null;
            }
            catch (Exception ex)
            {
                CortexLog.Error(() => $"TryParseRecordList - Exception: {ex.Message}");
                return false;
            }
        }

        private bool TryParseMarkerInfo(JObject responseData, out MarkerInfo markerInfo)
        {
            markerInfo = null;

            if (responseData == null)
            {
                CortexLog.Warn(() => "TryParseMarkerInfo - Response data is null");
                return false;
            }

            try
            {
                // Extract marker object from response
                var markerObject = responseData["marker"] as JObject;
                if (markerObject == null)
                {
                    CortexLog.Warn(() => "TryParseMarkerInfo - 'marker' object not found in response");
                    return false;
                }

                // Parse MarkerInfo from marker object
                markerInfo = markerObject.ToObject<MarkerInfo>();
                if (markerInfo == null)
                {
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                CortexLog.Error(() => $"TryParseMarkerInfo - Exception: {ex.Message}");
                return false;
            }
        }
    }
}
