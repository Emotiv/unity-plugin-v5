using Newtonsoft.Json;

namespace Emotiv.Cortex.API.Models
{
    /// <summary>
    /// Error object representing error information from Cortex API responses.
    /// This class encapsulates all error details returned by the Cortex backend service.
    /// Properties directly map to the Cortex API error response JSON structure.
    /// Used to communicate API errors back to callers via CortexResponse failure results.
    /// </summary>
    public class ApiError
    {
        /// <summary>
        /// Human-readable error message from the Cortex API.
        /// Describes what went wrong in the failed operation.
        /// </summary>
        [JsonProperty("message")]
        public string Message { get; set; }

        /// <summary>
        /// Error code returned by Cortex API server.
        /// This is the official Cortex error code from the backend service.
        /// Prefixed with "Cortex" to distinguish from internal SDK error codes (see ErrorCode class).
        /// </summary>
        [JsonProperty("code")]
        public int? CortexCode { get; set; }

        /// <summary>
        /// Additional internal error code from Cortex backend.
        /// Provides more granular error information beyond the standard error code.
        /// It is optional and may not be present in all error responses, but can be useful for debugging.
        /// </summary>
        [JsonProperty("internalCode")]
        public int? InternalCode { get; set; }

        /// <summary>
        /// Error label or category identifier from Cortex API.
        /// </summary>
        [JsonProperty("label")]
        public string Label { get; set; }

        public ApiError()
        {
            Message = string.Empty;
            Label = string.Empty;
        }

        public ApiError(
            string message,
            int? code = null,
            int? internalCode = null,
            string? label = null)
        {
            Message = message;
            CortexCode = code;
            InternalCode = internalCode;
            Label = label ?? string.Empty;
        }
    }
}
