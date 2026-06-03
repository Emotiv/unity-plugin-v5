using System;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class StreamSchema
    {
        private readonly IReadOnlyList<string> _eegNameByIndex;
        private readonly Dictionary<string, int> _motionIndexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public StreamSchema(IReadOnlyList<string> eegSensors, IReadOnlyList<string> motionSensors)
        {
            _eegNameByIndex = eegSensors;
            for (int i = 0; i < motionSensors.Count; i++)
            {
                _motionIndexByName[motionSensors[i]] = i;
            }
        }

        public int GetEegSensorCount() => _eegNameByIndex.Count;
        public string GetEegSensorName(int index)
        {
            if (index < 0 || index >= _eegNameByIndex.Count)
                throw new ArgumentOutOfRangeException(nameof(index), index, "EEG sensor index is out of range.");
            return _eegNameByIndex[index];
        }

        public int GetMotionSensorCount() => _motionIndexByName.Count;
        public int GetMotionSensorIndex(string name)
        {
            if (_motionIndexByName.TryGetValue(name, out int index))
                return index;
            return -1;
        }
    }
}
