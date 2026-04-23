using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace Emotiv.Cortex.API.Models
{
    public readonly struct ColumnIndex
    {
        public int Index { get; }
        public int SubIndex { get; } // -1 if not nested

        public ColumnIndex(int index, int subIndex = -1)
        {
            Index = index;
            SubIndex = subIndex;
        }

        public bool IsNested => SubIndex >= 0;
    }

    public class StreamSchema
    {
        private readonly Dictionary<string, ColumnIndex> _indexMap;

        public string StreamName { get; }

        public IEnumerable<string> Keys => _indexMap.Keys;

        public StreamSchema(string streamName, JArray columns)
        {
            StreamName = streamName;
            _indexMap = BuildIndexMap(columns);
        }

        // =============================
        // Build schema
        // =============================
        private Dictionary<string, ColumnIndex> BuildIndexMap(JArray columns)
        {
            if (columns == null)
                throw new ArgumentNullException(nameof(columns));

            var map = new Dictionary<string, ColumnIndex>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < columns.Count; i++)
            {
                var col = columns[i];

                // flat column
                if (col.Type == JTokenType.String)
                {
                    map[col.ToString()] = new ColumnIndex(i);
                }
                // nested column (dev stream)
                else if (col.Type == JTokenType.Array)
                {
                    var arr = (JArray)col;

                    for (int j = 0; j < arr.Count; j++)
                    {
                        map[arr[j].ToString()] = new ColumnIndex(i, j);
                    }
                }
            }

            return map;
        }

        // =============================
        // Helper methods
        // =============================

        public int GetIndex(string key)
        {
            return _indexMap.TryGetValue(key, out var idx)
                ? idx.Index
                : -1;
        }

        public bool GetBool(JArray values, string key)
        {
            if (!_indexMap.TryGetValue(key, out var idx))
                return false;

            var token = values[idx.Index];

            if (token.Type == JTokenType.Null)
                return false;

            return token.Value<bool>();
        }

        public float GetFloat(JArray values, string key)
        {
            if (!_indexMap.TryGetValue(key, out var idx))
                return 0f;

            var token = values[idx.Index];

            if (!idx.IsNested)
            {
                if (token.Type == JTokenType.Null) return 0f;
                return token.Value<float>();
            }

            var arr = token as JArray;
            if (arr == null || idx.SubIndex >= arr.Count)
                return 0f;

            var sub = arr[idx.SubIndex];
            return sub.Type == JTokenType.Null ? 0f : sub.Value<float>();
        }

        public float? GetNullableFloat(JArray values, string key)
        {
            if (!_indexMap.TryGetValue(key, out var idx))
                return null;

            var token = values[idx.Index];

            if (!idx.IsNested)
            {
                return token.Type == JTokenType.Null ? null : token.Value<float>();
            }

            var arr = token as JArray;
            if (arr == null || idx.SubIndex >= arr.Count)
                return null;

            var sub = arr[idx.SubIndex];
            return sub.Type == JTokenType.Null ? null : sub.Value<float>();
        }
    }
}
