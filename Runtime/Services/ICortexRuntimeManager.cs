using System;

namespace Emotiv.Cortex.Service
{
    public interface ICortexRuntimeManager : IDisposable
    {
        IAuthService Auth { get; }
        IHeadsetService Headset { get; }
        ISimpleBCIService SimpleBCI { get; }
    }
}
