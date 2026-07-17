using System;
using System.Collections.Generic;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using UnityEngine;

namespace Emotiv.Cortex.Editor.VirtualHeadsets
{
    internal static class VirtualHeadsetEditorUtils
    {
        internal static HeadsetType GetHeadsetType(VirtualHeadset headset)
        {
            return headset == null ? HeadsetType.HEADSET_TYPE_UNKNOWN : HeadsetUtils.ParseHeadsetTypeCode(headset.Type);
        }

        internal static int ClampContactQuality(int value)
            => Mathf.Clamp(value, 0, 4);

        internal static void NormalizeConfigForType(VirtualHeadset config, HeadsetType type)
        {
            if (config == null)
                return;

            config.Type = HeadsetUtils.GetTypeCode(type);
            config.Cq = NormalizeSensors(config.Cq, type);
        }

        private static Dictionary<string, int> NormalizeSensors(Dictionary<string, int> current, HeadsetType type)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (current != null)
            {
                foreach (var sensor in current)
                {
                    map[sensor.Key] = ClampContactQuality(sensor.Value);
                }
            }

            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var sensorName in HeadsetUtils.GetDefaultCqSensors(type))
            {
                map.TryGetValue(sensorName, out int value);
                result[sensorName] = ClampContactQuality(value);
            }

            return result;
        }

        internal static VirtualHeadset CloneConfig(VirtualHeadset source)
        {
            if (source == null)
                return null;

            var clone = new VirtualHeadset
            {
                Name = source.Name,
                Battery = source.Battery,
                Mc = source.Mc == null
                    ? new VirtualHeadsetMentalCommand()
                    : new VirtualHeadsetMentalCommand
                    {
                        Action = source.Mc.Action,
                        Power = source.Mc.Power
                    },
                PowerOn = source.PowerOn,
                Serial = source.Serial,
                Type = source.Type,
                VirtualHeadsetId = source.VirtualHeadsetId,
                Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
                Pm = new Dictionary<string, VirtualHeadsetPMData>(StringComparer.OrdinalIgnoreCase)

            };

            if (source.Cq != null)
            {
                foreach (var sensor in source.Cq)
                {
                    clone.Cq[sensor.Key] = sensor.Value;
                }
            }

            if (source.Pm != null)
            {
                foreach (var pmData in source.Pm)
                {
                    clone.Pm[pmData.Key] = new VirtualHeadsetPMData
                    {
                        IsActive = pmData.Value.IsActive,
                        Score = pmData.Value.Score
                    };
                }
            }

            return clone;
        }
    }
}
