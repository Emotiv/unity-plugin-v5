using System;
using System.Collections.Generic;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using UnityEngine;

namespace Emotiv.Cortex.Editor.VirtualHeadsets
{
    internal static class VirtualHeadsetEditorUtils
    {
        private static readonly HeadsetType[] SupportedTypes =
        {
            HeadsetType.HEADSET_TYPE_MN8,
            HeadsetType.HEADSET_TYPE_INSIGHT
        };

        internal static IReadOnlyList<HeadsetType> GetSupportedTypes() => SupportedTypes;

        internal static string GetTypeDisplayName(HeadsetType type)
        {
            switch (type)
            {
                case HeadsetType.HEADSET_TYPE_MN8:
                    return "MN8";
                case HeadsetType.HEADSET_TYPE_INSIGHT:
                    return "Insight";
                case HeadsetType.HEADSET_TYPE_INSIGHT2:
                    return "Insight 2.0";
                default:
                    return type.ToString();
            }
        }

        internal static string GetTypeCode(HeadsetType type)
        {
            switch (type)
            {
                case HeadsetType.HEADSET_TYPE_MN8:
                    return "MN8";
                case HeadsetType.HEADSET_TYPE_INSIGHT:
                    return "INSIGHT";
                case HeadsetType.HEADSET_TYPE_INSIGHT2:
                    return "INSIGHT2";
                default:
                    return string.Empty;
            }
        }

        internal static HeadsetType GetHeadsetType(VirtualHeadset headset)
        {
            return headset == null ? HeadsetType.HEADSET_TYPE_UNKNOWN : HeadsetUtils.GetHeadsetTypeFromTypeCode(headset.Type);
        }

        internal static string GetStatus(bool isPoweredOn) => isPoweredOn ? "connected" : "disconnected";

        internal static int ClampContactQuality(int value)
            => Mathf.Clamp(value, 0, 4);

        internal static VirtualHeadset CreateDefaultConfig(HeadsetType type, string headsetName = "")
        {
            var config = new VirtualHeadset
            {
                Name = headsetName,
                Battery = 100,
                Mc = new VirtualHeadsetMentalCommand(),
                PowerOn = true,
                Serial = string.Empty,
                Type = GetTypeCode(type),
                VirtualHeadsetId = string.Empty,
                Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            };

            NormalizeConfigForType(config, type);
            return config;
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
                Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            };

            if (source.Cq != null)
            {
                foreach (var sensor in source.Cq)
                {
                    clone.Cq[sensor.Key] = sensor.Value;
                }
            }

            return clone;
        }

        internal static void NormalizeConfigForType(VirtualHeadset config, HeadsetType type)
        {
            if (config == null)
                return;

            config.Type = GetTypeCode(type);
            config.Cq = NormalizeSensors(config.Cq, type);
        }

        private static Dictionary<string, int> NormalizeSensors(Dictionary<string, int> current, HeadsetType type)
        {
            var map = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
            if (current != null)
            {
                foreach (var sensor in current)
                {
                    if (string.IsNullOrWhiteSpace(sensor.Key))
                        continue;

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
    }
}
