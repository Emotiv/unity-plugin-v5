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

        /// <summary>
        /// Attempts to detect log level from native log message format.
        /// Format: [timestamp][level][other info]...
        /// Example: [2026-04-23T17:27:39.236+07:00][info   ][...]
        /// </summary>
        /// <param name="logMessage">The native log message string</param>
        /// <param name="detectedLevel">Output: the detected CortexLogLevel (Info, Warning, or Error)</param>
        /// <returns>True if level was successfully detected; false if message format is unexpected</returns>
        private static bool TryDetectLogLevelFromMessage(string logMessage, out CortexLogLevel detectedLevel)
        {
            detectedLevel = CortexLogLevel.Error; // safe default
            
            if (string.IsNullOrEmpty(logMessage))
                return false;

            try
            {
                // Find first closing bracket (end of timestamp)
                int firstClose = logMessage.IndexOf(']');
                if (firstClose < 0)
                    return false;

                // Find second opening bracket (start of level)
                int secondOpen = logMessage.IndexOf('[', firstClose);
                if (secondOpen < 0)
                    return false;

                // Find second closing bracket (end of level)
                int secondClose = logMessage.IndexOf(']', secondOpen);
                if (secondClose < 0)
                    return false;

                // Extract and parse level
                string levelStr = logMessage.Substring(secondOpen + 1, secondClose - secondOpen - 1).Trim().ToLower();

                if (string.IsNullOrEmpty(levelStr))
                    return false;

                if (levelStr.Contains("info") || levelStr.Contains("debug"))
                    detectedLevel = CortexLogLevel.Info;
                else if (levelStr.Contains("warning"))
                    detectedLevel = CortexLogLevel.Warning;
                else
                    detectedLevel = CortexLogLevel.Error;

                return true;
            }
            catch
            {
                return false;
            }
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
        /// Handles a native Cortex library log message at the appropriate level.
        /// Attempts to detect the log level from the message format and routes to the corresponding logging function.
        /// If level detection fails (unexpected format), logs a warning and falls back to Error level without throwing.
        /// </summary>
        /// <param name="logMessage">The raw native log message from Cortex</param>
        public static void HandleCortexLibLog(string logMessage)
        {
            if (string.IsNullOrEmpty(logMessage))
                return;

            CortexLogLevel detectedLevel;
            if (!TryDetectLogLevelFromMessage(logMessage, out detectedLevel))
            {
                // Fallback: log a warning about detection failure, then treat as Error
                Warn(CortexLibTag, () => $"Failed to detect log level from native message; treating as Error: {logMessage}");
                detectedLevel = CortexLogLevel.Error;
            }

            // Call appropriate logging function based on detected level
            switch (detectedLevel)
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
