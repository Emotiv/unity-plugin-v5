namespace Emotiv.Cortex.Models
{
    public enum CortexErrorCode
    {
        OK = 0,
        Canceled = 1000,
        Timeout = 1001,
        NotInitialized = 1002,
        InvalidState = 1003,
        CortexError = 1004,
        NoApiInfoData = 1005, // Indicates that there is no API info data available.
        AuthorizationFailed = 1006, // Indicates that the authorization process failed overall.
        LicenseError = 1007, // Indicates that there is an issue with the license (e.g., invalid or expired license).
        HeadsetNotFound = 1008, // Indicates that the specified headset could not be found.
        CannotConnectToHeadset = 1009, // Indicates that the connection to the headset could not be established.
        SubscriptionFailed = 1010, // Indicates that the subscription process failed.
        NoConnectedHeadset = 1011, // Indicates that there is no connected headset.
        TrainingFailed = 1012, // Indicates that the training process failed.
        UnknownError = 2000
    }
}
