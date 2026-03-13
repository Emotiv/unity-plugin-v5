using System;

namespace Emotiv.Cortex.SDK.Core
{
    public readonly struct CortexResult<T>
    {
        public CortexErrorCode Code { get; }
        public T? Data { get; }
        public string? Message { get; }

        public bool IsOk => Code == CortexErrorCode.OK;

        public CortexResult(CortexErrorCode code, T? data = default, string? message = null)
        {
            Code = code;
            Data = data;
            Message = message;
        }

        public static CortexResult<T> Ok(T? data = default) => new CortexResult<T>(CortexErrorCode.OK, data);
        public static CortexResult<T> Fail(CortexErrorCode code, string? message = null) => new CortexResult<T>(code, default, message);

        public override string ToString() => $"{Code}: {Message ?? string.Empty}";
    }
}
