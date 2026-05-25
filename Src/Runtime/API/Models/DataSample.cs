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
}
