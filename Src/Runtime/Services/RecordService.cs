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
        private const string Tag = "[RecordService]";
        private bool _disposed;

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;

        public RecordService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }

        public async Task<CortexResponse<RecordInfo>> StartRecordAsync(
            string headsetId,
            string title,
            string? description = null,
            List<string>? tags = null)
        {
            CortexLog.Info(Tag, () => $"StartRecordAsync() - headsetId={headsetId}, title={title}");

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
                CortexLog.Error(Tag, () => $"StartRecordAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<RecordInfo>.Fail(result.Error);
            }

            // Parse RecordInfo from response
            if (!TryParseRecordInfo(result.Data, out var recordInfo))
            {
                CortexLog.Warn(Tag, () => $"Failed to parse RecordInfo from response");
                return CortexResponse<RecordInfo>.Fail(new ApiError("Failed to parse record info"));
            }

            CortexLog.Info(Tag, () => $"StartRecordAsync() success - recordId={recordInfo.RecordId}");
            return CortexResponse<RecordInfo>.Success(recordInfo);
        }

        public async Task<CortexResponse<RecordInfo>> StopRecordAsync(string headsetId)
        {
            CortexLog.Info(Tag, () => $"StopRecordAsync() - headsetId={headsetId}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "record.stop",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"StopRecordAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<RecordInfo>.Fail(result.Error);
            }

            // Parse RecordInfo from response
            if (!TryParseRecordInfo(result.Data, out var recordInfo))
            {
                CortexLog.Warn(Tag, () => $"Failed to parse RecordInfo from response");
                return CortexResponse<RecordInfo>.Fail(new ApiError("Failed to parse record info"));
            }

            CortexLog.Info(Tag, () => $"StopRecordAsync() success - recordId={recordInfo.RecordId}");
            return CortexResponse<RecordInfo>.Success(recordInfo);
        }

        public async Task<CortexResponse<MarkerInfo>> CreateMarkerAsync(
            string recordId,
            string label,
            double time,
            JToken value,
            string? port = null,
            JObject? extras = null)
        {
            CortexLog.Info(Tag, () => $"CreateMarkerAsync() - recordId={recordId}, label={label}, time={time}");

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
                method: "headset.createMarker",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"CreateMarkerAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MarkerInfo>.Fail(result.Error);
            }

            // Parse MarkerInfo from response
            if (!TryParseMarkerInfo(result.Data, out var markerInfo))
            {
                CortexLog.Warn(Tag, () => $"Failed to parse MarkerInfo from response");
                return CortexResponse<MarkerInfo>.Fail(new ApiError("Failed to parse marker info"));
            }

            CortexLog.Info(Tag, () => $"CreateMarkerAsync() success - markerId={markerInfo.MarkerId}");
            return CortexResponse<MarkerInfo>.Success(markerInfo);
        }

        public async Task<CortexResponse<MarkerInfo>> UpdateMarkerAsync(
            string recordId,
            string markerId,
            double? endTime = null,
            JObject extras = null)
        {
            CortexLog.Info(Tag, () => $"UpdateMarkerAsync() - recordId={recordId}, markerId={markerId}");

            var parameters = new JObject
            {
                ["recordId"] = recordId,
                ["markerId"] = markerId,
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
                method: "headset.updateMarker",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"UpdateMarkerAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MarkerInfo>.Fail(result.Error);
            }

            // Parse MarkerInfo from response
            if (!TryParseMarkerInfo(result.Data, out var markerInfo))
            {
                CortexLog.Warn(Tag, () => $"Failed to parse MarkerInfo from response");
                return CortexResponse<MarkerInfo>.Fail(new ApiError("Failed to parse marker info"));
            }

            CortexLog.Info(Tag, () => $"UpdateMarkerAsync() success - markerId={markerInfo.MarkerId}");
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
                CortexLog.Warn(Tag, () => "TryParseRecordInfo - Response data is null");
                return false;
            }

            try
            {
                recordInfo = responseData.ToObject<RecordInfo>();
                return recordInfo != null;
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"TryParseRecordInfo - Exception: {ex.Message}");
                return false;
            }
        }

        private bool TryParseMarkerInfo(JObject responseData, out MarkerInfo markerInfo)
        {
            markerInfo = null;

            if (responseData == null)
            {
                CortexLog.Warn(Tag, () => "TryParseMarkerInfo - Response data is null");
                return false;
            }

            try
            {
                // Extract marker object from response
                var markerObject = responseData["marker"] as JObject;
                if (markerObject == null)
                {
                    CortexLog.Warn(Tag, () => "TryParseMarkerInfo - 'marker' object not found in response");
                    return false;
                }

                // Parse MarkerInfo from marker object
                markerInfo = markerObject.ToObject<MarkerInfo>();
                if (markerInfo == null)
                {
                    return false;
                }

                // Extract and set recordId from response
                var recordId = responseData["recordId"]?.ToString();
                if (!string.IsNullOrEmpty(recordId))
                {
                    markerInfo.RecordId = recordId;
                }

                return true;
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"TryParseMarkerInfo - Exception: {ex.Message}");
                return false;
            }
        }
    }
}
