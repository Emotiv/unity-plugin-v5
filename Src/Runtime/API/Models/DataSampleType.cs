namespace Emotiv.Cortex.API.Models
{
    public enum DataSampleType
    {
        ContactQuality, // for contact quality data stream (contains contact quality, battery level, etc.)
        MentalCommand, // for Mental Command data stream
        EEG, // for raw EEG data stream
        PerformanceMetrics, // for performance metrics data stream
        Motion, // for motion data stream
        EEGQuality, // for EEG quality data stream (contains EEG quality, battery level, sample rate quality, etc.),
        BandPower, // for band power data stream
        FacialExpression, // for facial expression data stream
    }
}
