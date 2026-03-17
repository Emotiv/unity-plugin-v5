using System;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.SDK.Core
{
    internal static class CortexErrorMapper
    {
        public static CortexErrorCode FromException(Exception ex)
        {
            if (ex is OperationCanceledException) return CortexErrorCode.Canceled;
            if (ex is TimeoutException) return CortexErrorCode.Timeout;
            return CortexErrorCode.UnknownError;
        }

        public static CortexErrorCode FromCortexError(JObject response)
        {
            // For this SDK layer, we keep a unified enum.
            // Raw Cortex error code is still accessible via response["error"]["code"].
            var code = CortexJson.TryGetErrorCode(response);
            return code.HasValue ? CortexErrorCode.CortexError : CortexErrorCode.UnknownError;
        }
    }
}
