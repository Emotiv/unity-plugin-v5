using System;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public class StreamSchema
    {
        private readonly IReadOnlyList<string> _eegNameByIndex;
        public StreamSchema(IReadOnlyList<string> eegSensors, IReadOnlyList<string> motionSensors)
        {
            _eegNameByIndex = eegSensors;
            // TODO: parse motion sensors in index 

        }

        public int GetEegSensorCount() => _eegNameByIndex.Count;
        public string GetEegSensorName(int index)
        {
            if (index < 0 || index >= _eegNameByIndex.Count)
                throw new ArgumentOutOfRangeException(nameof(index), index, "EEG sensor index is out of range.");
            return _eegNameByIndex[index];
        }
    }
}
