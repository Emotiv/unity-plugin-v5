using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.Services
{
    internal sealed class VirtualHeadsetService : IVirtualHeadsetService
    {
        private const string Tag = "[VirtualHeadsetService]";
        private bool _disposed;

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;

        public VirtualHeadsetService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }

        public async Task<CortexResponse<IReadOnlyList<VirtualHeadset>>> GetVirtualHeadsetsAsync()
        {
            CortexLog.Info(Tag, () => "GetVirtualHeadsetsAsync() - Loading virtual headsets...");

            var result = await _cortexApi.SendRequestResultAsync(
                method: "virtualHeadset.list",
                parameters: null);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"GetVirtualHeadsetsAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<IReadOnlyList<VirtualHeadset>>.Fail(result.Error);
            }

            if (!TryParseVirtualHeadsetList(result.Data, out var virtualHeadsets))
            {
                CortexLog.Warn(Tag, () => "GetVirtualHeadsetsAsync() - Failed to parse virtual headset list");
                return CortexResponse<IReadOnlyList<VirtualHeadset>>.Fail(new ApiError("Failed to parse virtual headset list"));
            }

            CortexLog.Info(Tag, () => $"GetVirtualHeadsetsAsync() success - count={virtualHeadsets.Count}");
            return CortexResponse<IReadOnlyList<VirtualHeadset>>.Success(virtualHeadsets);
        }

        public async Task<CortexResponse<VirtualHeadset>> CreateAsync(JObject config)
        {
            CortexLog.Info(Tag, () => "CreateAsync() - Creating virtual headset...");

            if (config == null)
            {
                return CortexResponse<VirtualHeadset>.Fail(new ApiError("Virtual headset config cannot be null."));
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "virtualHeadset.create",
                parameters: (JObject)config.DeepClone());

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"CreateAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<VirtualHeadset>.Fail(result.Error);
            }

            if (!TryParseVirtualHeadset(result.Data, out var virtualHeadset))
            {
                CortexLog.Warn(Tag, () => "CreateAsync() - Failed to parse virtual headset from response");
                return CortexResponse<VirtualHeadset>.Fail(new ApiError("Failed to parse virtual headset"));
            }

            CortexLog.Info(Tag, () => $"CreateAsync() success - virtualHeadsetId={virtualHeadset.VirtualHeadsetId}");
            return CortexResponse<VirtualHeadset>.Success(virtualHeadset);
        }

        public async Task<CortexResponse<VirtualHeadset>> UpdateAsync(string headsetId, JObject config)
        {
            CortexLog.Info(Tag, () => $"UpdateAsync() - headsetId={headsetId}");

            if (string.IsNullOrWhiteSpace(headsetId))
            {
                return CortexResponse<VirtualHeadset>.Fail(new ApiError("Virtual headset id cannot be empty."));
            }

            if (config == null)
            {
                return CortexResponse<VirtualHeadset>.Fail(new ApiError("Virtual headset config cannot be null."));
            }

            var parameters = (JObject)config.DeepClone();
            parameters["id"] = headsetId;

            var result = await _cortexApi.SendRequestResultAsync(
                method: "virtualHeadset.update",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"UpdateAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<VirtualHeadset>.Fail(result.Error);
            }

            if (!TryParseVirtualHeadset(result.Data, out var virtualHeadset))
            {
                CortexLog.Warn(Tag, () => "UpdateAsync() - Failed to parse virtual headset from response");
                return CortexResponse<VirtualHeadset>.Fail(new ApiError("Failed to parse virtual headset"));
            }

            CortexLog.Info(Tag, () => $"UpdateAsync() success - virtualHeadsetId={virtualHeadset.VirtualHeadsetId}");
            return CortexResponse<VirtualHeadset>.Success(virtualHeadset);
        }

        public async Task<CortexResponse> DeleteAsync(string headsetId)
        {
            CortexLog.Info(Tag, () => $"DeleteAsync() - headsetId={headsetId}");

            if (string.IsNullOrWhiteSpace(headsetId))
            {
                return CortexResponse.Fail(new ApiError("Virtual headset id cannot be empty."));
            }

            var parameters = new JObject
            {
                ["id"] = headsetId
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "virtualHeadset.delete",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"DeleteAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            CortexLog.Info(Tag, () => $"DeleteAsync() success - headsetId={headsetId}");
            return CortexResponse.Success();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        private static bool TryParseVirtualHeadsetList(JObject responseData, out IReadOnlyList<VirtualHeadset> virtualHeadsets)
        {
            virtualHeadsets = Array.Empty<VirtualHeadset>();

            if (responseData == null)
                return false;

            if (responseData["headsets"] is JArray headsetsArray)
            {
                virtualHeadsets = VirtualHeadset.ParseList(headsetsArray).AsReadOnly();
                return true;
            }
            return false;
        }

        private static bool TryParseVirtualHeadset(JObject responseData, out VirtualHeadset virtualHeadset)
        {
            virtualHeadset = null;

            if (responseData == null)
                return false;

            virtualHeadset = responseData.ToObject<VirtualHeadset>();
            return virtualHeadset != null;
        }
    }
}
