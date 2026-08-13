using System;
using UnityEngine;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public static class CortexLog
    {
        /// <summary>
        /// Single tag shared by every log emitted from the Cortex Unity Plugin (runtime, editor, and
        /// third-party wrappers), so developers can filter all plugin logs using this one string.
        /// </summary>
        public const string PluginTag = "[CortexUnity]";

        /// <summary>Tag for log lines forwarded from the native CortexLib, kept distinct from <see cref="PluginTag"/>.</summary>
        private const string NativeLibTag = "[CortexLib]";

        public static CortexLogLevel Level { get; private set; } = CortexLogLevel.Error;

        public static void Configure(CortexLogLevel level, bool enableDebugLog = true)
        {
            // If debug logging is disabled, force Error level
            Level = enableDebugLog ? level : CortexLogLevel.Error;
        }

        /// <summary>
        /// Determines whether a log message at the given level should be output based on the current log level threshold.
        /// Uses numeric comparison: messages are shown if their priority level >= current threshold level.
        /// Priority order (ascending): Info (1) &lt; Warning (2) &lt; Error (3).
        /// For example, if Level is Warning, only Warning and Error messages are shown.
        /// </summary>
        /// <param name="level">The log level to validate</param>
        /// <returns>True if the message should be logged; false if it falls below the current threshold</returns>
        private static bool IsValidLogLevel(CortexLogLevel level)
        {
            return level >= Level;
        }

        private static string FormatTimestamp() => DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz");

        private static string FormatLevel(CortexLogLevel level)
        {
            var text = level switch
            {
                CortexLogLevel.Error => "ERROR",
                CortexLogLevel.Warning => "WARNING",
                _ => "info",
            };
            return text.PadRight(7);
        }

        /// <summary>
        /// Builds the standard "[CortexUnity] [timestamp][level  ] " prefix used by every managed log line.
        /// </summary>
        private static string FormatPrefix(CortexLogLevel level) => $"{PluginTag} [{FormatTimestamp()}][{FormatLevel(level)}]";

        public static void Error(Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Error)) return;
            Debug.LogError($"{FormatPrefix(CortexLogLevel.Error)} {messageFactory()}");
        }

        public static void Warn(Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Warning)) return;
            Debug.LogWarning($"{FormatPrefix(CortexLogLevel.Warning)} {messageFactory()}");
        }

        public static void Info(Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Info)) return;
            Debug.Log($"{FormatPrefix(CortexLogLevel.Info)} {messageFactory()}");
        }

        /// <summary>
        /// Handles a native Cortex library log message using the current log level.
        /// Routes the message to the appropriate logging function based on the configured Level.
        /// The native payload already contains its own "[timestamp][level]" section, so only the
        /// <see cref="NativeLibTag"/> is prepended here to avoid a duplicated timestamp/level.
        /// </summary>
        /// <param name="logMessage">The raw native log message from Cortex</param>
        public static void HandleCortexLibLog(string logMessage)
        {
            if (string.IsNullOrEmpty(logMessage))
                return;

            var full = $"{NativeLibTag} {logMessage}";

            // Use current Level to determine which logging function to call
            switch (Level)
            {
                case CortexLogLevel.Error:
                    Debug.LogError(full);
                    break;
                case CortexLogLevel.Warning:
                    Debug.LogWarning(full);
                    break;
                case CortexLogLevel.Info:
                    Debug.Log(full);
                    break;
            }
        }
    }
}
