namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// Cortex API event codes.
    /// </summary>
    public static class ApiEventCode
    {
        /// <summary>Headset disconnected event code.</summary>
        public const int HeadsetDisconnected = 12;

        /// <summary>Headset list updated event code.</summary>
        public const int HeadsetListUpdated = 10;

        

        /// <summary>EEG data stream event code.</summary>
        public const int EEGReceived = 100;
        // <summary>Motion data stream event code.</summary>
        public const int MotionReceived = 101;
        /// <summary>Contact quality data stream event code.</summary>
        public const int ContactQualityReceived = 102;
        /// <summary> EEG quality data stream event code.</summary>
        public const int EEGQualityReceived = 103;
        /// <summary>Band power data stream event code.</summary>
        public const int BandPowerReceived = 104;
        /// <summary>Performance metrics data stream event code.</summary>
        public const int PerformanceMetricsReceived = 105;
        /// <summary>Mental command data stream event code.</summary>
        public const int MentalCommandReceived = 106;
        /// <summary>Facial expression data stream event code.</summary>
        public const int FacialExpressionReceived = 107;

        
    }
}
