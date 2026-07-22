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
                    var disconnectedHeadsetId = apiEvent.Data?["id"]?.ToString();
                    _context.RemoveConnectedHeadset(disconnectedHeadsetId);
                    ClearHeadsetData(disconnectedHeadsetId);
                    // parse headset list from event data and update context
                    var headsets = apiEvent.Data?["headsets"] as JArray;
                    ParseAndSaveHeadsets(headsets);
                    break;
                case ApiEventCode.ContactQualityReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.ContactQuality, ParseContactQualitySample);
                    break;
                case ApiEventCode.EEGQualityReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.EEGQuality, ParseEegQualitySample);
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
                case ApiEventCode.BandPowerReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.BandPower, ParseBandPowerSample);
                    break;
                case ApiEventCode.PerformanceMetricsReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.PerformanceMetrics, ParsePerformanceMetricsSample);
                    break;
                case ApiEventCode.FacialExpressionReceived:
                    HandleStreamEvent(apiEvent, DataSampleType.FacialExpression, ParseFacialExpressionSample);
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
                    CortexLog.Info(Tag, () => $"ScanHeadsetAsync() progress message - {progress.Message} - print data if available: {progress.Data?.ToString(Newtonsoft.Json.Formatting.None)}");

                    if (progress.Data != null && progress.Data.ContainsKey("headsets"))
                    {
                        CortexLog.Info(Tag, () => $"ScanHeadsetAsync() progress - headsets data: {progress.Data["headsets"]?.ToString(Newtonsoft.Json.Formatting.None)}");
                        var headsetsArray = progress.Data["headsets"] as JArray;
                        ParseAndSaveHeadsets(headsetsArray);
                    }
                });

            if (!result.IsSuccess)
            {
                return CortexResponse.Fail(result.Error);
            }

            // Parse and save headsets from the final result data
            if (result.Data != null && result.Data.ContainsKey("headsets"))
            {
                var headsetsArray = result.Data["headsets"] as JArray;
                ParseAndSaveHeadsets(headsetsArray);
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
                ["id"] = headsetId,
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
            CortexLog.Info(Tag, () => $"DisconnectHeadsetAsync() - headsetId={headsetId}");

            var parameters = new JObject
            {
                ["id"] = headsetId,
                ["disconnect"] = true, // Force to disconnect the headset. Set to false if you just want to stop the working session but keep the headset connected (if supported by the headset)
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "headset.stopWorking",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                CortexLog.Info(Tag, () => $"DisconnectHeadsetAsync() error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            CortexLog.Info(Tag, () => $"DisconnectHeadsetAsync() result - {result.Data?.ToString(Newtonsoft.Json.Formatting.None)}");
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
                DataSampleType.ContactQuality => "CQ",
                DataSampleType.MentalCommand => "MC",
                DataSampleType.EEG => "EEG",
                DataSampleType.PerformanceMetrics => "PM",
                DataSampleType.Motion => "MOT",
                DataSampleType.EEGQuality => "EQ",
                DataSampleType.BandPower => "POW",
                DataSampleType.FacialExpression => "FE",
                _ => null
            };
        }

        private bool TryParseStreamSchema(JObject responseData, out StreamSchema schema)
        {
            schema = null;
            // get "headset" object from responseData to extract sensor names for EEG and motion sensors
            var headsetObj = responseData?["headset"] as JObject;

            var eegSensors = (headsetObj?["sensors"] as JArray)
                ?.ToObject<List<string>>() ?? new List<string>();
            var motionSensors = (headsetObj?["motionSensors"] as JArray)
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
            var data = apiEvent.Data;

            if (data == null)
            {
                CortexLog.Warn(Tag, () => $"No data payload for event {apiEvent.Code}");
                return;
            }

            var headsetId = data["headsetId"]?.Value<string>();
            var timestamp = data["time"]?.Value<double>() ?? 0;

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
            var battery = ParseBatteryInfo(data);

            var sensorsArray = data["sensors"] as JArray;
            var sensors = ParseSensorData(sensorsArray, schema);
            return new ContactQualityDataSample(timestamp, headsetId, sensors, overall, signal, battery);
        }

        // parse EEG quality sample
        private DataSample ParseEegQualitySample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var overall = data["overall"]?.Value<float>() ?? 0f;
            var battery = ParseBatteryInfo(data);

            var sampleRateQuality = data["sampleRateQuality"]?.Value<float>() ?? 0;

            var sensorsArray = data["sensors"] as JArray;
            var sensors = ParseSensorData(sensorsArray, schema);
            return new EEGQualityDataSample(timestamp, headsetId, sensors, overall, battery, sampleRateQuality);
        }

        private BatteryInfo ParseBatteryInfo(JObject data)
        {
            // Some headsets may provide separate battery info for left and right sensors,
            //  while others may provide a single overall battery percentage (such as MN8, Insight, EPOC).
            //  We will try to parse both and store them in BatteryInfo.
            float? batteryPercentLeft = data["batteryPercentLeft"]?.Value<float?>();
            float? batteryPercentRight = data["batteryPercentRight"]?.Value<float?>();
            float? batteryPercent = data["batteryPercent"]?.Value<float?>();
            return new BatteryInfo(batteryPercent, batteryPercentLeft, batteryPercentRight);
        }

        private Dictionary<string, float> ParseSensorData(JArray sensorsArray, StreamSchema schema)
        {
            if (sensorsArray == null || sensorsArray.Count == 0)
                throw new InvalidOperationException("Sensor data array is null or empty");

            var sensors = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < schema.GetEegSensorCount() && i < sensorsArray.Count; i++)
            {
                var token = sensorsArray[i];
                var sensorName = schema.GetEegSensorName(i);
                if (token.Type != JTokenType.Null && !string.IsNullOrEmpty(sensorName))
                    sensors[sensorName] = token.Value<float>();
            }
            return sensors;
        }

        private DataSample ParseEegSample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var counter = data["counter"]?.Value<int>() ?? 0;
            var interpolated = data["interpolated"]?.Value<int>() ?? 0;
            var rawCQ = data["rawCq"]?.Value<int>() ?? 0;
            var hardwareMarker = data["hardwareMarker"]?.Value<int>() ?? 0;

            var markers = new List<MarkerInfo>();
            if (data["markers"] is JArray markersArray)
            {
                foreach (var item in markersArray.OfType<JObject>())
                {
                    var markerInfo = new MarkerInfo
                    {
                        MarkerId = item["markerId"]?.Value<string>() ?? string.Empty,
                        Label = item["label"]?.Value<string>() ?? string.Empty,
                        Value = item["value"] ?? new JValue(string.Empty),
                        Port = item["port"]?.Value<string>() ?? string.Empty,
                        RecordId = item["recordId"]?.Value<string>() ?? string.Empty,
                        IsStop = item["isStop"]?.Value<bool>() ?? false
                    };
                    markers.Add(markerInfo);
                }
            }

            var sensorsArray = data["sensors"] as JArray;
            var sensors = ParseSensorData(sensorsArray, schema);

            return new EEGDataSample(timestamp, headsetId, sensors, counter, interpolated, rawCQ, hardwareMarker, markers);
        }

        private MentalCommandDataSample ParseMentalCommandSample(JObject data, StreamSchema _, double timestamp, string headsetId)
        {
            var action = data["action"]?.Value<string>() ?? string.Empty;
            var power = data["actionPower"]?.Value<float>() ?? 0f;
            return new MentalCommandDataSample(timestamp, headsetId, action, power);
        }

        // parse motion sample
        private DataSample ParseMotionSample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            var counter = data["counter"]?.Value<int>() ?? 0;
            var interpolated = data["interpolated"]?.Value<int>() ?? 0;
            
            var sensorsArray = data["motionSensors"] as JArray;
            if (sensorsArray == null || sensorsArray.Count != schema.GetMotionSensorCount())
            {
                CortexLog.Warn(Tag, () => $"Motion sample sensor count mismatch - expected: {schema.GetMotionSensorCount()}, actual: {sensorsArray?.Count ?? 0}");
                return null;
            }

            // get quaternion data Q0, Q1, Q2, Q3 based on index defined in schema
            Quaternion4? quaternion = null;
            if (schema.GetMotionSensorIndex("Q0") is int q0Index && q0Index != -1
                && schema.GetMotionSensorIndex("Q1") is int q1Index && q1Index != -1
                && schema.GetMotionSensorIndex("Q2") is int q2Index && q2Index != -1
                && schema.GetMotionSensorIndex("Q3") is int q3Index && q3Index != -1)
            {
                quaternion = new Quaternion4(
                    q0: sensorsArray[q0Index].Value<float>(),
                    q1: sensorsArray[q1Index].Value<float>(),
                    q2: sensorsArray[q2Index].Value<float>(),
                    q3: sensorsArray[q3Index].Value<float>());
            }

            // get accelerometer data if available, based on index defined in schema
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

            // get magnetometer data if available, based on index defined in schema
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
            return new MotionDataSample(timestamp, headsetId, counter, interpolated, accelerometer, magnetometer, quaternion);
        }

        // parse band power sample
        private DataSample ParseBandPowerSample(JObject data, StreamSchema schema, double timestamp, string headsetId)
        {
            // parse theta
            var thetaArr = data["theta"] as JArray;
            var thetaData = ParseSensorData(thetaArr, schema);
            // parse alpha
            var alphaArr = data["alpha"] as JArray;
            var alphaData = ParseSensorData(alphaArr, schema);
            // parse beta low
            var betaLowArr = data["betaL"] as JArray;
            var betaLowData = ParseSensorData(betaLowArr, schema);
            // parse beta high
            var betaHighArr = data["betaH"] as JArray;
            var betaHighData = ParseSensorData(betaHighArr, schema);
            // parse gamma
            var gammaArr = data["gamma"] as JArray;
            var gammaData = ParseSensorData(gammaArr, schema);
            return new BandPowerDataSample(timestamp, headsetId, thetaData, alphaData, betaLowData, betaHighData, gammaData);
        }

        // parse performance metrics sample
        private DataSample ParsePerformanceMetricsSample(JObject data, StreamSchema _, double timestamp, string headsetId)
        {
            var metrics = new Dictionary<string, PMData>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in data.Properties())
            {
                if (property.Value is JObject metricObj)
                {
                    metrics[property.Name] = ParsePmData(metricObj);
                }
            }
            return new PerformanceMetricsDataSample(timestamp, headsetId, metrics);
        }

        private PMData ParsePmData(JObject metricObj)
        {
            float? raw = metricObj["raw"]?.Type == JTokenType.Null ? null : metricObj["raw"]?.Value<float?>();
            float? scaled = metricObj["scaled"]?.Type == JTokenType.Null ? null : metricObj["scaled"]?.Value<float?>();
            float min = metricObj["min"]?.Value<float?>() ?? 0f;
            float max = metricObj["max"]?.Value<float?>() ?? 0f;
            float? longTerm = metricObj["longTerm"]?.Type == JTokenType.Null ? null : metricObj["longTerm"]?.Value<float?>();

            return new PMData(
                scaled: scaled,
                raw: raw,
                min: min,
                max: max,
                longTerm: longTerm);
        }

        // parse Facial Expression sample
        private DataSample ParseFacialExpressionSample(JObject data, StreamSchema _, double timestamp, string headsetId)
        {
            var blinkWink = data["blinkWink"]?.Value<string>() ?? string.Empty;
            var horizontalEyesDirection = data["horizontalEyesDirection"]?.Value<string>() ?? string.Empty;
            var upperFaceAction = data["upperFaceAction"]?.Value<string>() ?? string.Empty;
            var upperFaceActionPower = data["upperFaceActionPower"]?.Value<float>() ?? 0f;
            var lowerFaceAction = data["lowerFaceAction"]?.Value<string>() ?? string.Empty;
            var lowerFaceActionPower = data["lowerFaceActionPower"]?.Value<float>() ?? 0f;

            return new FacialExpressionDataSample(
                timestamp,
                headsetId,
                blinkWink,
                horizontalEyesDirection,
                upperFaceAction,
                upperFaceActionPower,
                lowerFaceAction,
                lowerFaceActionPower);
        }

        // Parse the headset list from a JArray and save it to the context
        private void ParseAndSaveHeadsets(JArray data)
        {
            if (data == null)
            {
                CortexLog.Warn(Tag, () => "ParseAndSaveHeadsets() - headsets payload is null or invalid");
                return;
            }

            var headsets = data.ToObject<List<Headset>>();
            _context.SetHeadsets(headsets);
        }

    }
}
