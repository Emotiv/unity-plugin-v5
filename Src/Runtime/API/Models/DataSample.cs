using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.API.Models
{
    public readonly struct Marker
    {
        public string ApplicationId { get; }
        public string Label { get; }
        public string MarkerId { get; }
        public string Port { get; }
        public string RecordId { get; }
        public JToken Value { get; }
        public bool IsStop { get; }
        public JObject Extras { get; }

        public Marker(
            string applicationId,
            string label,
            string markerId,
            string port,
            string recordId,
            JToken value,
            bool isStop,
            JObject extras)
        {
            ApplicationId = applicationId;
            Label = label;
            MarkerId = markerId;
            Port = port;
            RecordId = recordId;
            Value = value;
            IsStop = isStop;
            Extras = extras;
        }
    }

    public abstract class DataSample
    {
        public DataSampleType Type { get; protected set; }
        public double Timestamp { get; protected set; }
        public string HeadsetId { get; set; } = string.Empty;

        protected DataSample(DataSampleType type, double timestamp, string headsetId)
        {
            Type = type;
            Timestamp = timestamp;
            HeadsetId = headsetId;
        }
    }

    public class ContactQualityDataSample : DataSample
    {
        public IReadOnlyDictionary<string, float> Sensors { get; }
        public float Overall { get; }
        public float Signal { get; }
        public BatteryInfo Battery { get; }

        public ContactQualityDataSample(
            double timestamp,
            string headsetId,
            IReadOnlyDictionary<string, float> sensors,
            float overall,
            float signal,
            BatteryInfo battery
            )
            : base(DataSampleType.ContactQuality, timestamp, headsetId)
        {
            Sensors = sensors;
            Overall = overall;
            Signal = signal;
            Battery = battery;
        }
    }

    /// <summary>
    /// EEG quality data sample containing EEG quality values for each EEG sensor, overall EEG quality, 
    /// sample rate quality, and battery information.
    /// </summary>
    public class EEGQualityDataSample : DataSample
    {
        public IReadOnlyDictionary<string, float> Sensors { get; }
        public float Overall { get; }
        public BatteryInfo Battery { get; }
        public float SampleRateQuality { get; }

        public EEGQualityDataSample(
            double timestamp,
            string headsetId,
            IReadOnlyDictionary<string, float> sensors,
            float overall,
            BatteryInfo battery,
            float sampleRateQuality
            )
            : base(DataSampleType.EEGQuality, timestamp, headsetId)
        {
            Sensors = sensors;
            Overall = overall;
            Battery = battery;
            SampleRateQuality = sampleRateQuality;
        }
    }


    /// <summary>
    /// EEG data sample containing raw EEG values for each EEG sensor, counter, interpolated flag, raw contact quality, hardware marker, and markers.
    /// </summary>
    public class EEGDataSample : DataSample
    {
        public IReadOnlyDictionary<string, float> Sensors { get; }
        public int Counter { get; }
        public int Interpolated { get; }
        public int RawCQ { get; }
        public int HardwareMarker { get; }
        public IReadOnlyList<Marker> Markers { get; }

        public EEGDataSample(
            double timestamp,
            string headsetId,
            IReadOnlyDictionary<string, float> sensors,
            int counter,
            int interpolated,
            int rawCQ,
            int hardwareMarker,
            List<Marker>? markers = null
            )
            : base(DataSampleType.EEG, timestamp, headsetId)
        {
            Sensors = sensors;
            Counter = counter;
            Interpolated = interpolated;
            RawCQ = rawCQ;
            HardwareMarker = hardwareMarker;
            Markers = (markers ?? new List<Marker>()).AsReadOnly();
        }
    }

    /// <summary>
    /// Holds battery information parsed from contact quality data/ EEG quality data.
    /// For single-battery headsets such as MN8, Insight, EPOC use OverallPercent.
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

    /// <summary>
    /// Mental command data sample containing the detected mental command action and its power.
    /// You also need to load a BCI profile, and train some actions, or else, the detected action will always be "neutral"
    /// </summary>
    public class MentalCommandDataSample : DataSample
    {
        public MentalCommandDataSample(double timestamp, string headsetId, string action, float power)
            : base(DataSampleType.MentalCommand, timestamp, headsetId)
        {
            Action = action ?? string.Empty;
            Power = power;
        }
        public string Action { get; }
        public float Power { get; }
    }

    /// <summary>
    /// Motion data sample containing motion sensor readings and orientation data.
    /// Note: Depending on the device and configuration, some fields may be null if the corresponding data is not available.    
    /// MN8 only has quaternion data, no accelerometer or magnetometer data. 
    /// Other headsets such as Insight and EPOC have accelerometer, magnetometer data and quaternion data.
    /// </summary>
    public class MotionDataSample : DataSample
    {
        public Axis3? Accelerometer { get; } // X, Y, Z axis of the accelerometer. 
        public Axis3? Magnetometer { get; } // X, Y, Z axis of the magnetometer.  
        public Quaternion4? Quaternion { get; }
        public int Counter { get; }
        public int Interpolated { get; }

        public MotionDataSample(
            double timestamp,
            string headsetId,
            int counter,
            int interpolated,
            Axis3? accelerometer,
            Axis3? magnetometer,
            Quaternion4? quaternion
            ) : base(DataSampleType.Motion, timestamp, headsetId)
        {
            Accelerometer = accelerometer;
            Magnetometer = magnetometer;
            Quaternion = quaternion;
            Counter = counter;
            Interpolated = interpolated;
        }
    }
    public readonly struct Axis3
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public Axis3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
    public readonly struct Quaternion4
    {
        public float Q0 { get; }
        public float Q1 { get; }
        public float Q2 { get; }
        public float Q3 { get; }
        public Quaternion4(float q0, float q1, float q2, float q3)
        {
            Q0 = q0;
            Q1 = q1;
            Q2 = q2;
            Q3 = q3;
        }
    }

    /// <summary>
    /// Band power data sample containing band power values for each EEG sensor across different frequency bands (theta, alpha, beta low, beta high, gamma).
    /// Each dictionary contains the band power values for the corresponding frequency band, with EEG sensor names as keys and their respective band power values as floats.
    /// </summary>
    public class BandPowerDataSample : DataSample
    {
        public IReadOnlyDictionary<string, float> Theta { get; }
         public IReadOnlyDictionary<string, float> Alpha { get; }
         public IReadOnlyDictionary<string, float> BetaL { get; }
         public IReadOnlyDictionary<string, float> BetaH { get; }
         public IReadOnlyDictionary<string, float> Gamma { get; }

        public BandPowerDataSample(
            double timestamp,
            string headsetId,
            IReadOnlyDictionary<string, float> theta,
            IReadOnlyDictionary<string, float> alpha,
            IReadOnlyDictionary<string, float> betaL,
            IReadOnlyDictionary<string, float> betaH,
            IReadOnlyDictionary<string, float> gamma
            ) : base(DataSampleType.BandPower, timestamp, headsetId)
        {
            Theta = theta;
            Alpha = alpha;
            BetaL = betaL;
            BetaH = betaH;
            Gamma = gamma;
        }
    }

    /// <summary>
    /// Performance metrics data sample containing performance metric data.
    /// The Metrics dictionary contains key-value pairs where the key is the name of the performance metric (e.g., "attention", "interest", etc.) 
    /// and the value is a PMData struct that holds the scaled value, raw value, minimum, maximum, and long-term value for that metric.
    /// The key is depend on headset type and configuration, and the value is depend on the specific performance metric. 
    /// For example, MN8: attention, cognitive stress.  Or EPOC, INSIGHT headsets: engagement, excitement, stress, relaxation, interest, attention
    /// </summary>
    public class PerformanceMetricsDataSample : DataSample
    {
        public IReadOnlyDictionary<string, PMData> Metrics { get; }
        public PerformanceMetricsDataSample(
            double timestamp,
            string headsetId,
            IReadOnlyDictionary<string, PMData> metrics
            ) : base(DataSampleType.PerformanceMetrics, timestamp, headsetId)
        {
            Metrics = metrics;
        }
    }
    public readonly struct PMData
    {
        public float? Scaled { get; }
        public float? Raw { get; }
        public float Min { get; }
        public float Max { get; }
        public float? LongTerm {get; }

        public PMData(float? scaled, float? raw, float min, float max, float? longTerm)
        {
            Scaled = scaled;
            Raw = raw;
            Min = min;
            Max = max;
            LongTerm = longTerm;
        }
    }

    /// <summary>
    /// Facial expression data sample containing facial expression detection.
    /// BlinkWink:  Tells you if the user if winking or blinking their eyes. Can be "neutral", "blink", "winkL", or "winkR".
    /// HorizontalEyesDirection: Tells you which direction the user is looking. Can be "neutral", "lookL", or "lookR".
    /// UpperFaceAction: The expression on the upper face of the user. Can be "frown" or "surprise"
    /// UpperFaceActionPower: The power of the upper face action. It's a number between zero and 1. Zero means "low power", 1 means "high power".
    /// LowerFaceAction: The expression on the lower face of the user. Can be "smile", "clench", "laugh", "smirkLeft", or "smirkRight".
    /// LowerFaceActionPower: The power of the lower face action. It's a number between zero and 1. Zero means "low power", 1 means "high power".
    /// </summary>
    public class FacialExpressionDataSample: DataSample
    {
        public string BlinkWink{ get; }
        public string HorizontalEyesDirection{ get; }
        public string UpperFaceAction{ get; }
        public float  UpperFaceActionPower{ get; }
        public string LowerFaceAction{ get; }
        public float LowerFaceActionPower{ get; }

        public FacialExpressionDataSample(
            double timestamp,
            string headsetId,
            string blinkWink,
            string horizontalEyesDirection,
            string upperFaceAction,
            float upperFaceActionPower,
            string lowerFaceAction,
            float lowerFaceActionPower
            ) : base(DataSampleType.FacialExpression, timestamp, headsetId)
        {
            BlinkWink = blinkWink;
            HorizontalEyesDirection = horizontalEyesDirection;
            UpperFaceAction = upperFaceAction;
            UpperFaceActionPower = upperFaceActionPower;
            LowerFaceAction = lowerFaceAction;
            LowerFaceActionPower = lowerFaceActionPower;
        }
    }
}

