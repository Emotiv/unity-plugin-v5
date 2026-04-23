using System;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public interface ICortexLogger
    {
        void Log(CortexLogLevel level, string tag, string message, Exception? ex = null);
    }
}
