using System;

namespace Emotiv.Cortex.API
{
    public interface ICortexRuntimeManager : IDisposable
    {
        IAuthService Auth { get; }
        IHeadsetService Headset { get; }
        IVirtualHeadsetService VirtualHeadset { get; }
        ISimpleBCIService SimpleBCI { get; }
        IRecordService Record { get; }
    }
}
