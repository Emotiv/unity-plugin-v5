using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;
using Emotiv.Cortex.Core;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.Service
{
    internal class HeadsetService : IHeadsetService
    {
        private bool _disposed;

        private static readonly Dictionary<DataSampleType, string> _streamMap = new Dictionary<DataSampleType, string>
        {
            { DataSampleType.DevInfo, "dev" },
            { DataSampleType.MentalCommand, "com" },
            { DataSampleType.EEG, "eeg" },
            { DataSampleType.PerformanceMetrics, "met" }
        };

        private readonly object _lock = new object();
        private readonly Dictionary<string, Dictionary<DataSampleType, DataSample>> _latestSamples = new Dictionary<string, Dictionary<DataSampleType, DataSample>>(); // store latest samples by headsetId -> streamType -> sample
    
        private readonly Dictionary<string, Dictionary<DataSampleType, StreamSchema>> _schemas = new(); // store stream schemas by headsetId -> DataSampleType -> schema
        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;

        public HeadsetService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _cortexApi.ApiEventReceived += OnApiEventReceived;
        }

        private void OnDataStreamReceived(object sender, JObject data)
        {
            if (data == null)
                return;

            var headsetId = data["headsetId"]?.ToString();
            var timestamp = data["time"]?.Value<double>();

            if (string.IsNullOrEmpty(headsetId) || !timestamp.HasValue)
            {
                UnityEngine.Debug.LogWarning($"HeadsetService: OnDataStreamReceived - Missing headsetId or timestamp");
                return;
            }

            lock (_lock)
            {
                // Ensure the headset has a sample dictionary
                if (!_latestSamples.ContainsKey(headsetId))
                {
                    _latestSamples[headsetId] = new Dictionary<DataSampleType, DataSample>();
                }

                if (!_schemas.ContainsKey(headsetId))
                {
                    UnityEngine.Debug.LogWarning($"HeadsetService: No schemas found for headset {headsetId}");
                    return;
                }

                var headsetSchemas = _schemas[headsetId];
                var headsetSamples = _latestSamples[headsetId];

                // Process each stream in the data
                foreach (var schema in headsetSchemas.Values)
                {
                    var streamName = schema.StreamName;
                    var streamData = data[streamName] as JArray;

                    if (streamData == null)
                        continue;

                    var sampleType = GetStreamType(streamName);
                    if (!sampleType.HasValue)
                        continue;

                    DataSample sample = ParseDataSample(sampleType.Value, streamData, schema, timestamp.Value);
                    if (sample != null)
                    {
                        headsetSamples[sampleType.Value] = sample;
                    }
                }
            }
        }

        private void OnApiEventReceived(object sender, ApiEvent apiEvent)
        {
            UnityEngine.Debug.Log($"HeadsetService: OnApiEventReceived - code={apiEvent.Code}");
            switch (apiEvent.Code)
            {
                case ApiEventCode.HeadsetConnected:
                    UnityEngine.Debug.Log($"HeadsetService: HeadsetConnected - {apiEvent.Message}");
                    break;

                case ApiEventCode.HeadsetDisconnected:
                    UnityEngine.Debug.Log($"HeadsetService: HeadsetDisconnected - Data: {apiEvent.Data?.ToString(Newtonsoft.Json.Formatting.Indented)}");
                    var disconnectedHeadsetId = apiEvent.Data?["headsetId"]?.ToString();
                    if (!string.IsNullOrEmpty(disconnectedHeadsetId))
                    {
                        _context.RemoveConnectedHeadset(disconnectedHeadsetId);
                        ClearHeadsetData(disconnectedHeadsetId);
                        UnityEngine.Debug.Log($"HeadsetService: Removed headset {disconnectedHeadsetId} from connected headsets");
                    }
                    break;

                case ApiEventCode.StreamStop:
                    UnityEngine.Debug.Log($"HeadsetService: StreamStop - Data: {apiEvent.Data?.ToString(Newtonsoft.Json.Formatting.Indented)}");
                    var streamStopHeadsetId = apiEvent.Data?["headsetId"]?.ToString();
                    ClearHeadsetData(streamStopHeadsetId);
                    break;

                case ApiEventCode.HeadsetListUpdated:
                    var headsetsArray = apiEvent.Data?["headsets"] as JArray;
                    if (headsetsArray != null)
                    {
                        var headsets = headsetsArray.ToObject<List<Headset>>();
                        _context.SetHeadsets(headsets);
                        UnityEngine.Debug.Log($"HeadsetService: HeadsetListUpdated - Updated {headsets.Count} headsets");
                    }
                    break;
                case ApiEventCode.DataStreamStarted:
                    UnityEngine.Debug.Log($"HeadsetService: DataStreamStarted - Data: {apiEvent.Data?.ToString(Newtonsoft.Json.Formatting.Indented)}");
                    OnDataStreamReceived(this, apiEvent.Data);
                    break;

                default:
                    // Ignore other events
                    break;
            }
        }

        public async Task<CortexResponse> ScanHeadsetAsync()
        {
            UnityEngine.Debug.Log("HeadsetService: ScanHeadsetAsync() - Scanning for headsets...");
            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.scan",
                parameters: null,
                onProgress: progress =>
                {
                    UnityEngine.Debug.Log($"HeadsetService: ScanHeadsetAsync() progress - {progress.Message}");
                });

            if (!result.IsSuccess)
            {
                return CortexResponse.Fail(result.Error);
            }

            return CortexResponse.Success();
        }

        public IReadOnlyList<Headset> GetHeadsets()
        {
            return _context.Headsets;
        }

        public async Task<CortexResponse> ConnectHeadsetAsync(
            string headsetId,
            Dictionary<string, string> mappings = null,
            IReadOnlyList<DataSampleType> streams = null)
        {
            UnityEngine.Debug.Log($"HeadsetService: StartWorkingAsync() - headsetId={headsetId}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
            };

            if (mappings != null)
            {
                parameters["sensorMapping"] = JObject.FromObject(mappings);
            }

            if (streams != null)
            {
                var streamNames = streams
                    .Select(type => GetStreamName(type))
                    .Where(name => !string.IsNullOrEmpty(name))
                    .ToList();
                parameters["streams"] = new JArray(streamNames);
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.startWorking",
                parameters: parameters,
                onProgress: progress =>
                {
                    UnityEngine.Debug.Log($"HeadsetService: StartWorkingAsync() progress - {progress.Message}");
                });

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"HeadsetService: StartWorkingAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            // Parse and store stream schemas
            if (!TryParseStreamSchemas(result.Data, out var schema))
            {
                UnityEngine.Debug.LogWarning($"HeadsetService: Failed to parse stream schemas for {headsetId}");
                return CortexResponse.Fail(new ApiError("Failed to parse stream schemas"));
            }

            // Save parsed schema to _schemas with lock
            lock (_lock)
            {
                _schemas[headsetId] = schema;
            }
            
            // Add to connected headsets in context
            _context.AddConnectedHeadset(headsetId);
            
            return CortexResponse.Success();
        }

        public async Task<CortexResponse> DisconnectHeadsetAsync(string headsetId, bool disconnect = true)
        {
            UnityEngine.Debug.Log($"HeadsetService: StopWorkingAsync() - headsetId={headsetId} disconnect={disconnect}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
                ["disconnect"] = disconnect,
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.stopWorking",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"HeadsetService: StopWorkingAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            UnityEngine.Debug.Log($"HeadsetService: StopWorkingAsync() result - {result.Data?.ToString(Newtonsoft.Json.Formatting.None)}");
            return CortexResponse.Success();
        }

        public bool TakeLatestSample(string headsetId, DataSampleType streamType, out DataSample sample)
        {
            sample = null;

            if (string.IsNullOrEmpty(headsetId))
                return false;

            lock (_lock)
            {
                if (!_latestSamples.TryGetValue(headsetId, out var headsetSamples))
                    return false;

                if (!headsetSamples.TryGetValue(streamType, out sample) || sample == null)
                {
                    return false;
                }

                headsetSamples.Remove(streamType);
                return true;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _cortexApi.ApiEventReceived -= OnApiEventReceived;

            lock (_lock)
            {
                _latestSamples.Clear();
                _schemas.Clear();
            }

            _disposed = true;
        }

        private void ClearHeadsetData(string headsetId)
        {
            lock (_lock)
            {
                _latestSamples.Remove(headsetId);
                _schemas.Remove(headsetId);
            }
        }

        private static string GetStreamName(DataSampleType type)
            => _streamMap.TryGetValue(type, out var name) ? name : null;

        private static DataSampleType? GetStreamType(string streamName)
        {
            foreach (var kvp in _streamMap)
            {
                if (string.Equals(kvp.Value, streamName, StringComparison.Ordinal))
                {
                    return kvp.Key;
                }
            }
            return null;
        }

        private bool TryParseStreamSchemas(JObject responseData, out Dictionary<DataSampleType, StreamSchema> schema)
        {
            schema = new Dictionary<DataSampleType, StreamSchema>();

            if (responseData == null)
                return false;

            // Parse streams array from the response
            var streamsArray = responseData["streams"] as JArray;
            if (streamsArray == null)
            {
                UnityEngine.Debug.LogWarning($"HeadsetService: No streams array found in response");
                return false;
            }

            foreach (var streamObj in streamsArray.OfType<JObject>())
            {
                var streamName = streamObj["streamName"]?.ToString();
                // Convert streamName to DataSampleType
                var sampleType = GetStreamType(streamName);
                if (!sampleType.HasValue)
                {
                    UnityEngine.Debug.LogWarning($"HeadsetService: Unknown stream name '{streamName}' in schema, skipping");
                    continue; // Skip unknown stream types

                }
                var columnsArray = streamObj["columns"] as JArray;
                var streamSchema = new StreamSchema(streamName, columnsArray);
                schema[sampleType.Value] = streamSchema;
            }

            if (schema.Count == 0)
            {
                UnityEngine.Debug.LogWarning($"HeadsetService: No stream schemas parsed");
                return false;
            }

            UnityEngine.Debug.Log($"HeadsetService: Successfully parsed {schema.Count} stream schemas");
            return true;
        }

        private DataSample ParseDataSample(DataSampleType type, JArray streamData, StreamSchema schema, double timestamp)
        {
            try
            {
                switch (type)
                {
                    case DataSampleType.DevInfo:
                        return ParseDeviceInformationSample(streamData, schema, timestamp);

                    case DataSampleType.MentalCommand:
                        return ParseMentalCommandDataSample(streamData, schema, timestamp);

                    case DataSampleType.EEG:
                        // TODO: Implement EEG parsing if needed
                        return null;

                    case DataSampleType.PerformanceMetrics:
                        // TODO: Implement PerformanceMetrics parsing if needed
                        return null;

                    default:
                        UnityEngine.Debug.LogWarning($"HeadsetService: Unknown data sample type {type}");
                        return null;
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"HeadsetService: Error parsing {type} sample: {ex.Message}");
                return null;
            }
        }

        private DataSample ParseDeviceInformationSample(JArray streamData, StreamSchema schema, double timestamp)
        {
            // Pass streamData and schema directly to the constructor for parsing
            return new DeviceInformationSample(timestamp, streamData, schema);
        }

        private DataSample ParseMentalCommandDataSample(JArray streamData, StreamSchema schema, double timestamp)
        {
            string action = string.Empty;
            float power = 0f;

            // Mental command format: [action, power]
            if (streamData.Count > 0 && streamData[0] is JValue actionValue)
            {
                action = actionValue.Value<string>() ?? string.Empty;
            }

            if (streamData.Count > 1 && streamData[1] is JValue powerValue)
            {
                power = powerValue.Value<float>();
            }

            return new MentalCommandDataSample(timestamp, action, power);
        }
    }
}
