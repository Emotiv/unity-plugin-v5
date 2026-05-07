using System;
using UnityEngine;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public static class CortexLog
    {
        private const string CortexLibTag = "[CortexLib]";
        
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

        public static void Error(string tag, Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Error)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.LogError(full);
        }

        public static void Warn(string tag, Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Warning)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.LogWarning(full);
        }

        public static void Info(string tag, Func<string> messageFactory)
        {
            if (!IsValidLogLevel(CortexLogLevel.Info)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.Log(full);
        }

        /// <summary>
        /// Handles a native Cortex library log message using the current log level.
        /// Routes the message to the appropriate logging function based on the configured Level.
        /// </summary>
        /// <param name="logMessage">The raw native log message from Cortex</param>
        public static void HandleCortexLibLog(string logMessage)
        {
            if (string.IsNullOrEmpty(logMessage))
                return;

            // Use current Level to determine which logging function to call
            switch (Level)
            {
                case CortexLogLevel.Error:
                    Error(CortexLibTag, () => logMessage);
                    break;
                case CortexLogLevel.Warning:
                    Warn(CortexLibTag, () => logMessage);
                    break;
                case CortexLogLevel.Info:
                    Info(CortexLibTag, () => logMessage);
                    break;
            }
        }
    }
}
