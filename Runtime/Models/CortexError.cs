using Newtonsoft.Json;
namespace Emotiv.Cortex.Models
{
    public class CortexError
    {
        public CortexErrorCode Code { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        [JsonProperty("code")]
        public int? RawCortexCode { get; set; }

        [JsonProperty("internalCode")]
        public int? InternalCode { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }

        public CortexError()
        {
            Message = string.Empty;
            Label = string.Empty;
        }

        public CortexError(
            CortexErrorCode code,
            string message,
            int? rawCortexCode = null,
            int? internalCode = null,
            string? label = null)
        {
            Code = code;
            Message = message;
            RawCortexCode = rawCortexCode;
            InternalCode = internalCode;
            Label = label ?? string.Empty;
        }
    }
}
