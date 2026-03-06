using System;

namespace EmotivUnityPlugin.Core.Logging
{
    public interface ICortexLogger
    {
        void Log(CortexLogLevel level, string tag, string message, Exception? ex = null);
    }
}
