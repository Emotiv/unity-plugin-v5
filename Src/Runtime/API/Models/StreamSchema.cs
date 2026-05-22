using System;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class StreamSchema
    {
        private readonly Dictionary<int, string> _eegNameByIndex;
        private readonly Dictionary<int, string> _motionNameByIndex;

        public StreamSchema(IReadOnlyList<string> eegSensors, IReadOnlyList<string> motionSensors)
        {
            _eegNameByIndex = BuildNameByIndexMap(eegSensors);
            _motionNameByIndex = BuildNameByIndexMap(motionSensors);
        }

        private static Dictionary<int, string> BuildNameByIndexMap(IReadOnlyList<string> sensors)
        {
            var map = new Dictionary<int, string>();
            for (int i = 0; i < sensors.Count; i++)
                map[i] = sensors[i];
            return map;
        }

        public int GetEegSensorCount() => _eegNameByIndex.Count;
        public string GetEegSensorName(int index)
        {
            if (!_eegNameByIndex.TryGetValue(index, out var name))
                throw new ArgumentOutOfRangeException(nameof(index), index, "EEG sensor index is out of range.");
            return name;
        }

        public int GetMotionSensorCount() => _motionNameByIndex.Count;
        public string GetMotionSensorName(int index)
        {
            if (!_motionNameByIndex.TryGetValue(index, out var name))
                throw new ArgumentOutOfRangeException(nameof(index), index, "Motion sensor index is out of range.");
            return name;
        }
    }
}
