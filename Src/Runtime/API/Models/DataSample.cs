using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.API.Models
{
    public abstract class DataSample
    {
        public DataSampleType Type { get; protected set; }
        public double Timestamp { get; protected set; }

        protected DataSample(DataSampleType type, double timestamp)
        {
            Type = type;
            Timestamp = timestamp;
        }
    }

    /// <summary>
    /// Represents the Cortex "dev" (device information) data sample.
    /// Includes battery metrics (e.g. "Battery", "BatteryPercent"), signal status, and
    /// contact quality values for EEG sensors plus an "OVERALL" CQ value.
    /// See https://emotiv.gitbook.io/cortex-api/data-subscription/data-sample-object#device-information
    /// for the stream labels and examples.
    /// </summary>
    public class DeviceInformationSample : DataSample
    {
        // contain dev metrics keys but not contact quality of each EEG sensor
        private static readonly HashSet<string> MetricKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            BatteryKey,
            BatteryPercentKey,
            BatteryLeftPercentKey,
            BatteryRightPercentKey,
            SignalKey
        };

        private const string BatteryPercentKey = "BatteryPercent";
        private const string BatteryLeftPercentKey = "batteryLeftPercent";
        private const string BatteryRightPercentKey = "batteryRightPercent";
        private const string CQOverallKey = "OVERALL";
        private const string BatteryKey = "Battery";
        private const string SignalKey = "Signal";

        /// <summary>
        /// Constructor that parses device information directly from a JArray and StreamSchema.
        /// This is the preferred constructor as it avoids creating an intermediate dictionary.
        /// </summary>
        public DeviceInformationSample(double timestamp, JArray streamData, StreamSchema schema)
            : base(DataSampleType.DeviceInfo, timestamp)
        {
            Battery = ParseBattery(streamData, schema);
            CQValues = ParseCQValues(streamData, schema, out float cqOverall);
            CQOverall = cqOverall;
        }

        /// <summary>
        /// Gets a read-only dictionary containing contact quality values for EEG sensors (e.g. "F3", "F4", "T7", "T8", "Pz", etc.).
        /// </summary>
        public IReadOnlyDictionary<string, float> CQValues { get; }

        /// <summary>
        /// Gets the overall contact quality value.
        /// </summary>
        public float CQOverall { get; }

        /// <summary>
        /// Gets battery information parsed from device metrics.
        /// </summary>
        public BatteryInfo Battery { get; }


        private static BatteryInfo ParseBattery(JArray streamData, StreamSchema schema)
        {
            var overallPercent = schema.GetNullableFloat(streamData, BatteryPercentKey);
            var leftPercent = schema.GetNullableFloat(streamData, BatteryLeftPercentKey);
            var rightPercent = schema.GetNullableFloat(streamData, BatteryRightPercentKey);
            return new BatteryInfo(overallPercent, leftPercent, rightPercent);
        }

        private static IReadOnlyDictionary<string, float> ParseCQValues(JArray streamData, StreamSchema schema, out float outCQOverall)
        {
            outCQOverall = 0f;
            var cqValues = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            foreach (var colKey in schema.Keys)
            {
                // Skip only non-CQ metric keys (Battery, Signal, BatteryPercent, etc.)
                if (MetricKeys.Contains(colKey))
                    continue;
                // if colKey is CQOverallKey, return to outCQOverall instead of adding to cqValues dictionary
                if (string.Equals(colKey, CQOverallKey, StringComparison.OrdinalIgnoreCase))
                {
                    outCQOverall = schema.GetFloat(streamData, colKey);
                    continue;
                }

                // Include all CQ values: individual sensors (T7, T8, etc.)
                float value = schema.GetFloat(streamData, colKey);
                cqValues[colKey] = value;
            }

            return cqValues;
        }

    }

    /// <summary>
    /// Holds battery information parsed from device information data.
    /// For single-battery headsets, use OverallPercent.
    /// For dual-battery headsets (e.g. MW20), use LeftPercent and RightPercent.
    /// </summary>
    public sealed class BatteryInfo
    {
        public float? OverallPercent { get; }

        public float? LeftPercent { get; }

        public float? RightPercent { get; }

        public bool IsDualBattery =>
            LeftPercent.HasValue && RightPercent.HasValue;

        public float? AveragePercent =>
            IsDualBattery
                ? (LeftPercent + RightPercent) / 2f
                : OverallPercent;

        public BatteryInfo(
            float? overallPercent,
            float? leftPercent,
            float? rightPercent)
        {
            OverallPercent = overallPercent;
            LeftPercent = leftPercent;
            RightPercent = rightPercent;
        }
    }

    public class MentalCommandDataSample : DataSample
    {
        public MentalCommandDataSample(double timestamp, string action, float power)
            : base(DataSampleType.MentalCommand, timestamp)
        {
            Action = action ?? string.Empty;
            Power = power;
        }
        public string Action { get; }
        public float Power { get; }
    }

    /// <summary>
    /// Represents the Cortex "eeg" raw EEG data sample.
    /// The exact columns depend on the headset and Cortex configuration; this sample stores
    /// all numeric columns keyed by the stream schema.
    /// </summary>
    public sealed class EEGDataSample : DataSample
    {
        public EEGDataSample(JArray streamData, StreamSchema schema, double timestamp)
            : base(DataSampleType.EEG, timestamp)
        {
            
        }

        public IReadOnlyDictionary<string, float> SensorValues { get; }
        public int Counter {get;}
        public int InterpolatedValue {get;}
        public int RawCq {get;}
        public int HardwareMarker {get;}
        public JArray Markers { get; }
    
    }

    /// <summary>
    /// Holds Scaled/Raw/Min/Max values for a metric.
    /// </summary>
    public readonly struct MetricSet
    {
        public float Scaled { get; }
        public float Raw { get; }
        public float Min { get; }
        public float Max { get; }

        public MetricSet(float scaled, float raw, float min, float max)
        {
            Scaled = scaled;
            Raw = raw;
            Min = min;
            Max = max;
        }
    }

    /// <summary>
    /// Represents the Cortex "met" (performance metrics) data sample.
    /// Stores all numeric columns keyed by the stream schema.
    /// </summary>
    public sealed class PerformanceMetricsDataSample : DataSample
    {
        public PerformanceMetricsDataSample(JArray streamData, StreamSchema schema, double timestamp)
            : base(DataSampleType.PerformanceMetrics, timestamp)
        {
            Values = ParseNumericValues(streamData, schema);

            // Typed metric members (parsing not implemented here) — leave null until parsed
            Attention = null;
            Engagement = null;
            Stress = null;
            Relaxation = null;
            Interest = null;
            Focus = null;
        }

        public MetricSet? Attention { get; }
        public MetricSet? Engagement { get; }
        public MetricSet? Stress { get; }
        public MetricSet? Relaxation { get; }
        public MetricSet? Interest { get; }
        public MetricSet? Focus { get; }

        private static IReadOnlyDictionary<string, float> ParseNumericValues(JArray streamData, StreamSchema schema)
        {
            var values = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in schema.Keys)
            {
                values[key] = schema.GetFloat(streamData, key);
            }
            return values;
        }
    }

    
    /// <summary>
    /// Simple 3D vector for motion sensor components (accelerometer, gyroscope, magnetometer).
    /// </summary>
    public readonly struct MotionVector
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public MotionVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static MotionVector Zero => new MotionVector(0f, 0f, 0f);
    }

    /// <summary>
    /// Quaternion type for orientation samples.
    /// </summary>
    public readonly struct MotionQuaternion
    {
        public float Q0 { get; }
        public float Q1 { get; }
        public float Q2 { get; }
        public float Q3 { get; }

        public MotionQuaternion(float q0, float q1, float q2, float q3)
        {
            Q0 = q0;
            Q1 = q1;
            Q2 = q2;
            Q3 = q3;
        }
    }

    /// <summary>
    /// Represents the Cortex "mot" motion data sample.
    /// Stores all numeric columns keyed by the stream schema.
    /// </summary>
    public sealed class MotionDataSample : DataSample
    {
        public MotionDataSample(JArray streamData, StreamSchema schema, double timestamp)
            : base(DataSampleType.Motion, timestamp)
        {
            Accelerometer = MotionVector.Zero;
            Gyroscope = null; // older headsets may populate this (nullable)
            Magnetometer = MotionVector.Zero;
            Quaternion = null; // newer headsets may populate this (nullable)

            // Metadata placeholders (may be populated by parsing logic later)
            Counter = 0;
            InterpolatedValue = 0;
            RawCq = 0;
            HardwareMarker = 0;
            Markers = new JArray();
        }
        public MotionVector Accelerometer { get; } // X, Y, Z axis of the accelerometer.
        public MotionVector Magnetometer { get; } // X, Y, Z axis of the magnetometer.
        public MotionQuaternion? Quaternion { get; } // Quaternions of the gyroscope (newer EMOTIV headsets)
        public MotionVector? Gyroscope { get; } // X, Y, Z axis of the gyroscope (older EMOTIV headsets)
        public int Counter { get; }
        public int InterpolatedValue { get; }
    }
}
