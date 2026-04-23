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

        public static bool isValidLogLevel(CortexLogLevel level)
        {
            if (Level == CortexLogLevel.Info) return true;
            if (Level == CortexLogLevel.Warning && level == CortexLogLevel.Info) return false;
            if (Level == CortexLogLevel.Error && (level == CortexLogLevel.Info || level == CortexLogLevel.Warning)) return false;
            return true;
        }

        /// <summary>
        /// Detects log level from native log message format.
        /// Format: [timestamp][level][other info]...
        /// Example: [2026-04-23T17:27:39.236+07:00][info   ][...]
        /// </summary>
        /// <param name="logMessage">The native log message string</param>
        /// <returns>Detected CortexLogLevel (Info, Warning, or Error)</returns>
        /// <exception cref="FormatException">Thrown if message doesn't match expected format</exception>
        private static CortexLogLevel DetectLogLevelFromMessage(string logMessage)
        {
            if (string.IsNullOrEmpty(logMessage))
                throw new FormatException("Log message cannot be null or empty.");

            // Find first closing bracket (end of timestamp)
            int firstClose = logMessage.IndexOf(']');
            if (firstClose < 0)
                throw new FormatException("Log message missing closing bracket for timestamp section.");

            // Find second opening bracket (start of level)
            int secondOpen = logMessage.IndexOf('[', firstClose);
            if (secondOpen < 0)
                throw new FormatException("Log message missing opening bracket for level section.");

            // Find second closing bracket (end of level)
            int secondClose = logMessage.IndexOf(']', secondOpen);
            if (secondClose < 0)
                throw new FormatException("Log message missing closing bracket for level section.");

            // Extract and parse level
            string levelStr = logMessage.Substring(secondOpen + 1, secondClose - secondOpen - 1).Trim().ToLower();

            if (string.IsNullOrEmpty(levelStr))
                throw new FormatException("Log message level section is empty.");

            if (levelStr.Contains("info") || levelStr.Contains("debug"))
                return CortexLogLevel.Info;
            if (levelStr.Contains("warning"))
                return CortexLogLevel.Warning;

            return CortexLogLevel.Error;
        }

        public static void Error(string tag, Func<string> messageFactory)
        {
            if (!isValidLogLevel(CortexLogLevel.Error)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.LogError(full);
        }

        public static void Warn(string tag, Func<string> messageFactory)
        {
            if (!isValidLogLevel(CortexLogLevel.Warning)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.LogWarning(full);
        }

        public static void Info(string tag, Func<string> messageFactory)
        {
            if (!isValidLogLevel(CortexLogLevel.Info)) return;
            var full = string.IsNullOrEmpty(tag) ? messageFactory() : $"{tag} {messageFactory()}";
            Debug.Log(full);
        }

        /// <summary>
        /// Prints a native Cortex library log message at the appropriate level.
        /// Detects the log level from the message format and calls the corresponding logging function.
        /// </summary>
        /// <param name="logMessage">The raw native log message from Cortex</param>
        /// <exception cref="FormatException">Thrown if message doesn't match expected format</exception>
        public static void PrintNativeLog(string logMessage)
        {
            var detectedLevel = DetectLogLevelFromMessage(logMessage);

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
