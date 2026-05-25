using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json.Linq;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.Services
{
    internal class HeadsetService : IHeadsetService
    {
        private const string Tag = "[HeadsetService]";
        private bool _disposed;

        private readonly object _lock = new object();
        private readonly Dictionary<string, Dictionary<DataSampleType, DataSample>> _latestSamples = new Dictionary<string, Dictionary<DataSampleType, DataSample>>(); // store latest samples by headsetId -> streamType -> sample
        private readonly Dictionary<string, StreamSchema> _schemas = new(); // store stream schema by headsetId -> StreamSchema
        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;

        public HeadsetService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _cortexApi.ApiEventReceived += OnApiEventReceived;
        }

        private void OnApiEventReceived(object sender, ApiEvent apiEvent)
        {
            CortexLog.Info(Tag, () => $"OnApiEventReceived - code={apiEvent.Code}");
            switch (apiEvent.Code)
            {
                case ApiEventCode.HeadsetDisconnected:
                    CortexLog.Info(Tag, () => $"HeadsetDisconnected - Data: {apiEvent.Data?.ToString(Newtonsoft.Json.Formatting.Indented)}");
                    var disconnectedHeadsetId = apiEvent.Data?["headsetId"]?.ToString();
                    if (!string.IsNullOrEmpty(disconnectedHeadsetId))
                    {
                        _context.RemoveConnectedHeadset(disconnectedHeadsetId);
                        ClearHeadsetData(disconnectedHeadsetId);
                        CortexLog.Info(Tag, () => $"Removed headset {disconnectedHeadsetId} from connected headsets");
                    }
                    break;

                case ApiEventCode.HeadsetListUpdated:
                    var headsetsArray = apiEvent.Data?["headsets"] as JArray;
                    if (headsetsArray != null)
                    {
                        var headsets = headsetsArray.ToObject<List<Headset>>();
                        _context.SetHeadsets(headsets);
                        CortexLog.Info(Tag, () => $"HeadsetListUpdated - Updated {headsets.Count} headsets");
                    }
                    break;
                case ApiEventCode.ContactQualityReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.ContactQuality, ParseContactQualitySample);
                    break;

                case ApiEventCode.EEGReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.EEG, ParseEegSample);
                    break;

                case ApiEventCode.MentalCommandReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.MentalCommand, ParseMentalCommandSample);
                    break;

                case ApiEventCode.MotionReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.Motion, ParseMotionSample);
                    break;

                case ApiEventCode.PerformanceMetricsReceived:
                    // TODO: implement when PM data format is confirmed
                    break;

                default:
                    // Ignore other events
                    break;
            }
        }

        public async Task<CortexResponse> ScanHeadsetAsync()
        {
            CortexLog.Info(Tag, () => "ScanHeadsetAsync() - Scanning for headsets...");
            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.scan",
                parameters: null,
                onProgress: progress =>
                {
                    CortexLog.Info(Tag, () => $"ScanHeadsetAsync() progress - {progress.Message}");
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
            CortexLog.Info(Tag, () => $"StartWorkingAsync() - headsetId={headsetId}");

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
                    CortexLog.Info(Tag, () => $"StartWorkingAsync() progress - {progress.Message}");
                });

            if (!result.IsSuccess)
            {
                CortexLog.Info(Tag, () => $"StartWorkingAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            // Parse and store stream schema
            if (!TryParseStreamSchema(result.Data, out var schema))
            {
                CortexLog.Warn(Tag, () => $"Failed to parse stream schema for {headsetId}");
                return CortexResponse.Fail(new ApiError("Failed to parse stream schema"));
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

        public async Task<CortexResponse> DisconnectHeadsetAsync(string headsetId)
        {
            CortexLog.Info(Tag, () => $"StopWorkingAsync() - headsetId={headsetId}");

            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
                ["disconnect"] = true, // Force to disconnect the headset. Set to false if you just want to stop the working session but keep the headset connected (if supported by the headset)
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.stopWorking",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Info(Tag, () => $"StopWorkingAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            CortexLog.Info(Tag, () => $"StopWorkingAsync() result - {result.Data?.ToString(Newtonsoft.Json.Formatting.None)}");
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
        {
            return type switch
            {
                DataSampleType.ContactQuality => "dev",
                DataSampleType.MentalCommand => "com",
                DataSampleType.EEG => "eeg",
                DataSampleType.PerformanceMetrics => "met",
                _ => null
            };
        }

        private bool TryParseStreamSchema(JObject responseData, out StreamSchema schema)
        {
            schema = null;
            if (responseData == null)
                return false;

            var eegSensors = (responseData["eegSensors"] as JArray)
                ?.ToObject<List<string>>() ?? new List<string>();
            var motionSensors = (responseData["motionSensors"] as JArray)
                ?.ToObject<List<string>>() ?? new List<string>();

            if (eegSensors.Count == 0 || motionSensors.Count == 0)
            {
                CortexLog.Warn(Tag, () => $"Parsed stream schema is missing sensors - EEG count: {eegSensors.Count}, Motion count: {motionSensors.Count}");
                return false;
            }

            schema = new StreamSchema(eegSensors, motionSensors);
            return true;
        }

        /// <summary>
        /// Define a delegate for parsing stream samples to avoid code duplication in HandleStreamEvent
        /// </summary>
        /// <param name="data">The JSON data of the stream sample.</param>
        /// <param name="schema">The data stream schema for a headset.</param>
        /// <param name="timestamp">The timestamp of the sample.</param>
        /// <param name="headsetId">The ID of the headset.</param>
        /// <returns>The parsed data sample.</returns>
        private delegate DataSample StreamSampleParser(
            JObject data,
            StreamSchema schema,
            double timestamp,
            string headsetId);

        
        /// <summary>
        /// A helper method to handle stream events, parse the data using the provided parser, and store the latest sample. This helps to reduce code duplication for different stream types (EEG, Contact Quality, Mental Command, etc.)
        /// </summary>
        /// <param name="apiEvent">The API event containing the stream data.</param>
        /// <param name="type">The type of data sample.</param>
        /// <param name="parser">The parser delegate to convert JSON data into a DataSample.</param>
        private void HandleStreamEvent(
            ApiEvent apiEvent,
            DataSampleType type,
            StreamSampleParser parser)
        {
            if (apiEvent == null) return;
            var headsetId = apiEvent.HeadsetId;
            if (string.IsNullOrEmpty(headsetId)) return;
            var timestamp = apiEvent.Timestamp ?? 0;
            var data = apiEvent.Data;

            if (data == null)
            {
                CortexLog.Warn(Tag, () => $"No data payload for event {apiEvent.Code} on headset {headsetId}");
                return;
            }

            StreamSchema schema;
            lock (_lock)
            {
                if (!_schemas.TryGetValue(headsetId, out schema))
                {
                    CortexLog.Warn(Tag, () => $"No schema for headset {headsetId}");
                    return;
                }

                if (!_latestSamples.ContainsKey(headsetId))
                    _latestSamples[headsetId] = new Dictionary<DataSampleType, DataSample>();
            }

            DataSample sample;
            try
            {
                sample = parser(data, schema, timestamp, headsetId);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"Error parsing {type}: {ex.Message}");
                return;
            }

            if (sample == null) return;

            lock (_lock)
            {
                if (!_latestSamples.ContainsKey(headsetId))
                    _latestSamples[headsetId] = new Dictionary<DataSampleType, DataSample>();

                _latestSamples[headsetId][type] = sample;
            }
        }

        private DataSample ParseContactQualitySample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var signal = data["signal"]?.Value<float>() ?? 0f;
            var overall = data["overall"]?.Value<float>() ?? 0f;

            // Some headsets may provide separate battery info for left and right sensors,
            //  while others may provide a single overall battery percentage (such as MN8, Insight, EPOC).
            //  We will try to parse both and store them in BatteryInfo.
            float? leftBatteryPercent = data["leftBatteryPercent"]?.Value<float?>();
            float? rightBatteryPercent = data["rightBatteryPercent"]?.Value<float?>();
            float? batteryPercent = data["batteryPercent"]?.Value<float?>();
            var battery = new BatteryInfo(batteryPercent, leftBatteryPercent, rightBatteryPercent);

            

            var sensorsArray = data["sensors"] as JArray;
            var sensors = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < schema.GetEegSensorCount() && i < sensorsArray.Count; i++)
            {
                var token = sensorsArray[i];
                var sensorName = schema.GetEegSensorName(i);
                if (token.Type != JTokenType.Null && !string.IsNullOrEmpty(sensorName))
                    sensors[sensorName] = token.Value<float>();
            }
            return new ContactQualityDataSample(timestamp, headsetId, sensors, overall, signal, battery);
        }

        private DataSample ParseEegSample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var counter = data["counter"]?.Value<int>() ?? 0;
            var interpolated = data["interpolated"]?.Value<int>() ?? 0;
            var rawCQ = data["rawCq"]?.Value<int>() ?? 0;
            var hardwareMarker = data["hardwareMarker"]?.Value<int>() ?? 0;

            var markers = new List<Marker>();
            if (data["markers"] is JArray markersArray)
            {
                foreach (var item in markersArray.OfType<JObject>())
                {
                    markers.Add(new Marker(
                        applicationId: item["applicationId"]?.Value<string>(),
                        label:         item["label"]?.Value<string>(),
                        markerId:      item["markerId"]?.Value<string>(),
                        port:          item["port"]?.Value<string>(),
                        recordId:      item["recordId"]?.Value<string>(),
                        value:         item["value"],
                        isStop:        item["isStop"]?.Value<bool>() ?? false,
                        extras:        item["extras"] as JObject
                    ));
                }
            }

            var sensorsArray = data["sensors"] as JArray;
            var sensors = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < schema.GetEegSensorCount() && i < sensorsArray.Count; i++)
            {
                var token = sensorsArray[i];
                var sensorName = schema.GetEegSensorName(i);
                if (token.Type != JTokenType.Null && !string.IsNullOrEmpty(sensorName))
                    sensors[sensorName] = token.Value<float>();
            }

            #if ENABLE_QA_LOG
            CortexLog.Info(Tag, () => $"Parsed EEG sample - timestamp: {timestamp}, counter: {counter}, sensors: {string.Join(", ", sensors.Select(kv => $"{kv.Key}:{kv.Value}"))}, markers: {markers.Count}");
            #endif
            return new EEGDataSample(timestamp, headsetId, sensors, counter, interpolated, rawCQ, hardwareMarker, markers);
        }

        private MentalCommandDataSample ParseMentalCommandSample(JObject data, StreamSchema _, double timestamp, string headsetId)
        {
            var action = data["action"]?.Value<string>() ?? string.Empty;
            var power = data["actionPower"]?.Value<float>() ?? 0f;
            #if ENABLE_QA_LOG
            CortexLog.Info(Tag, () => $"Parsed Mental Command sample - timestamp: {timestamp}, action: {action}, power: {power}");
            #endif
            return new MentalCommandDataSample(timestamp, headsetId, action, power);
        }

        // parse motion sample
        private DataSample ParseMotionSample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var counter = data["counter"]?.Value<int>() ?? 0;
            var interpolated = data["interpolated"]?.Value<int>() ?? 0;
            
            var sensorsArray = data["sensors"] as JArray;
            if (sensorsArray == null || sensorsArray.Count != schema.GetMotionSensorCount())
            {
                CortexLog.Warn(Tag, () => $"Motion sample sensor count mismatch - expected: {schema.GetMotionSensorCount()}, actual: {sensorsArray?.Count ?? 0}");
                return null;
            }

            // get quaternion data Q0, Q1, Q2, Q3 base on index defined in schema
            Quaternion4? quaternion = null;
            if (schema.GetMotionSensorIndex("Q0") is int q0Index && q0Index != -1
                && schema.GetMotionSensorIndex("Q1") is int q1Index && q1Index != -1
                && schema.GetMotionSensorIndex("Q2") is int q2Index && q2Index != -1
                && schema.GetMotionSensorIndex("Q3") is int q3Index && q3Index != -1)
            {
                quaternion = new Quaternion4(
                    x: sensorsArray[q0Index].Value<float>(),
                    y: sensorsArray[q1Index].Value<float>(),
                    z: sensorsArray[q2Index].Value<float>(),
                    w: sensorsArray[q3Index].Value<float>());
            }

            // get accelerometer data if available, base on index defined in schema
            Axis3? accelerometer = null;
            if (schema.GetMotionSensorIndex("ACCX") is int accXIndex && accXIndex != -1
                && schema.GetMotionSensorIndex("ACCY") is int accYIndex && accYIndex != -1
                && schema.GetMotionSensorIndex("ACCZ") is int accZIndex && accZIndex != -1)
            {
                accelerometer = new Axis3(
                    x: sensorsArray[accXIndex].Value<float>(),
                    y: sensorsArray[accYIndex].Value<float>(),
                    z: sensorsArray[accZIndex].Value<float>());
            }

            // get magnetometer data if available, base on index defined in schema
            Axis3? magnetometer = null;
            if (schema.GetMotionSensorIndex("MAGX") is int magXIndex && magXIndex != -1
                && schema.GetMotionSensorIndex("MAGY") is int magYIndex && magYIndex != -1
                && schema.GetMotionSensorIndex("MAGZ") is int magZIndex && magZIndex != -1)
            {
                magnetometer = new Axis3(
                    x: sensorsArray[magXIndex].Value<float>(),
                    y: sensorsArray[magYIndex].Value<float>(),
                    z: sensorsArray[magZIndex].Value<float>());
            }

            //print out parsed motion sample for QA
            #if ENABLE_QA_LOG
            CortexLog.Info(Tag, () =>
            {
                var accStr = accelerometer.HasValue ? $"ACC=({accelerometer.Value.X},{accelerometer.Value.Y},{accelerometer.Value.Z})" : "ACC=null";
                var magStr = magnetometer.HasValue ? $"MAG=({magnetometer.Value.X},{magnetometer.Value.Y},{magnetometer.Value.Z})" : "MAG=null";
                var quatStr = quaternion.HasValue ? $"Q=({quaternion.Value.Q0},{quaternion.Value.Q1},{quaternion.Value.Q2},{quaternion.Value.Q3})" : "Q=null";
                return $"Parsed Motion sample - timestamp: {timestamp}, {accStr}, {magStr}, {quatStr}";
            });
            #endif

            return new MotionDataSample(timestamp, headsetId, counter, interpolated, accelerometer, magnetometer, quaternion);
        }
    }
}
