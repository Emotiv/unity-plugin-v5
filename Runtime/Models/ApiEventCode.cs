namespace Emotiv.Cortex.Models
{
    /// <summary>
    /// Cortex API event codes.
    /// </summary>
    public static class ApiEventCode
    {
        /// <summary>Stream stop event code.</summary>
        public const int StreamStop = 3;

        /// <summary>Cortex ready event code.</summary>
        public const int CortexReady = 7; 

        /// <summary>Headset connected event code.</summary>
        public const int HeadsetConnected = 9;

        /// <summary>Headset disconnected event code.</summary>
        public const int HeadsetDisconnected = 10;

        /// <summary>Headset list updated event code.</summary>
        public const int HeadsetListUpdated = 11;
        /// <summary>Data stream started event code.</summary>
        public const int DataStreamStarted = 100;

    }
}
