namespace Emotiv.Cortex.SDK.Core
{
    /// <summary>
    /// Result code for the SDK wrapper.
    /// This SDK uses a unified failure code: <see cref="CortexErrorCode.CortexError"/>.
    /// Error details are carried in <c>CortexResult.Message</c> and optional <c>CortexResult&lt;T&gt;.Data</c>.
    /// </summary>
    public enum CortexErrorCode
    {
        OK = 0,
        CortexError = 1,
    }
}
