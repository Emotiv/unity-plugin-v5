using Newtonsoft.Json;

namespace EmotivUnityPlugin.Core.V5
{
    public class CortexError
    {
        [JsonProperty("message")]
        public string Message { get; set; }

        [JsonProperty("code")]
        public int? CortexCode { get; set; }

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
