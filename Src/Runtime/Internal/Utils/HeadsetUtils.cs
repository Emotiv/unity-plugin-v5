using System;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public static class HeadsetUtils
    {
        // Order matters for types that share a common substring (e.g. EPOCPLUS vs EPOC).
        // More specific type strings must appear before shorter ones.
        private static readonly (string TypeString, HeadsetType HeadsetType)[] _headsetTypeMap =
        {
            ("EPOCPLUS", HeadsetType.HEADSET_TYPE_EPOC_PLUS),
            ("EPOCFLEX", HeadsetType.HEADSET_TYPE_EPOC_FLEX),
            ("EPOCX",    HeadsetType.HEADSET_TYPE_EPOC_X),
            ("INSIGHT2", HeadsetType.HEADSET_TYPE_INSIGHT2),
            ("INSIGHT",  HeadsetType.HEADSET_TYPE_INSIGHT),
            ("MN8",      HeadsetType.HEADSET_TYPE_MN8),
            ("MW20",     HeadsetType.HEADSET_TYPE_MW20),
            ("BGX",      HeadsetType.HEADSET_TYPE_XTRODE),
            ("FLEX2",    HeadsetType.HEADSET_TYPE_FLEX2),
            ("EPOC",     HeadsetType.HEADSET_TYPE_EPOC_STD),
        };

        /// <summary>
        /// Resolves a <see cref="HeadsetType"/> from a headset ID string (e.g. "INSIGHT2-A12345").
        /// Returns <see cref="HeadsetType.HEADSET_TYPE_UNKNOWN"/> if the ID is null, empty, or unrecognised.
        /// </summary>
        public static HeadsetType GetHeadsetTypeFromId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return HeadsetType.HEADSET_TYPE_UNKNOWN;

            foreach (var (typeString, headsetType) in _headsetTypeMap)
            {
                if (id.StartsWith(typeString + "-", System.StringComparison.OrdinalIgnoreCase))
                    return headsetType;
            }

            return HeadsetType.HEADSET_TYPE_UNKNOWN;
        }

        public static HeadsetType GetHeadsetTypeFromTypeCode(string typeCode)
        {
            if (string.IsNullOrWhiteSpace(typeCode))
                return HeadsetType.HEADSET_TYPE_UNKNOWN;

            foreach (var (mappedTypeString, headsetType) in _headsetTypeMap)
            {
                if (string.Equals(typeCode.Trim(), mappedTypeString, StringComparison.OrdinalIgnoreCase))
                    return headsetType;
            }

            return HeadsetType.HEADSET_TYPE_UNKNOWN;
        }

        public static string[] GetDefaultCqSensors(HeadsetType headsetType)
        {
            switch (headsetType)
            {
                case HeadsetType.HEADSET_TYPE_MN8:
                    return new[] { "T7", "T8" };
                case HeadsetType.HEADSET_TYPE_INSIGHT:
                case HeadsetType.HEADSET_TYPE_INSIGHT2:
                    return new[] { "AF3", "AF4", "T7", "T8", "Pz" };
                default:
                    return Array.Empty<string>();
            }
        }

        public static bool IsEpocType(HeadsetType type)
            => type == HeadsetType.HEADSET_TYPE_EPOC_STD ||
               type == HeadsetType.HEADSET_TYPE_EPOC_PLUS ||
               type == HeadsetType.HEADSET_TYPE_EPOC_FLEX ||
               type == HeadsetType.HEADSET_TYPE_EPOC_X;

        public static bool IsInsightType(HeadsetType type)
            => type == HeadsetType.HEADSET_TYPE_INSIGHT ||
               type == HeadsetType.HEADSET_TYPE_INSIGHT2;
        public static bool IsTwoEEGChannelsType(HeadsetType type)
            => type == HeadsetType.HEADSET_TYPE_MN8 ||
               type == HeadsetType.HEADSET_TYPE_MW20;
    }
}
