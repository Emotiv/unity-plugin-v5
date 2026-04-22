using System;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public static class CortexLog
    {
        private static readonly object Locker = new object();

        public static CortexLogLevel Level { get; private set; } = CortexLogLevel.Warning;

        public static ICortexLogger Logger { get; private set; } = new UnityCortexLogger();

        public static void Configure(CortexLogLevel level, ICortexLogger? logger = null)
        {
            lock (Locker)
            {
                Level = level;
                if (logger != null) Logger = logger;
            }
        }

        public static bool IsEnabled(CortexLogLevel level)
        {
            return Level >= level;
        }

        public static void Error(string tag, Func<string> messageFactory, Exception? ex = null)
        {
            if (!IsEnabled(CortexLogLevel.Error)) return;
            Logger.Log(CortexLogLevel.Error, tag, messageFactory(), ex);
        }

        public static void Warn(string tag, Func<string> messageFactory)
        {
            if (!IsEnabled(CortexLogLevel.Warning)) return;
            Logger.Log(CortexLogLevel.Warning, tag, messageFactory());
        }

        public static void Info(string tag, Func<string> messageFactory)
        {
            if (!IsEnabled(CortexLogLevel.Info)) return;
            Logger.Log(CortexLogLevel.Info, tag, messageFactory());
        }
    }
}
