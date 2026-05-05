namespace Emotiv.Cortex.API.Models
{
    public enum DataSampleType
    {
        DeviceInfo, // for device information data stream (contains contact quality, battery level, etc.)
        MentalCommand, // for Mental Command data stream
        EEG, // for raw EEG data stream
        PerformanceMetrics, // for performance metrics data stream
        Motion // for motion data stream
    }
}
