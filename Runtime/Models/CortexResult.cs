using Emotiv.Cortex.SDK.Core;

namespace Emotiv.Cortex.Models
{
    public readonly struct CortexResult
    {
        public bool IsSuccess { get; }
        public CortexErrorCode Code { get; }
        public string Message { get; }

        private CortexResult(bool isSuccess, CortexErrorCode code, string message)
        {
            IsSuccess = isSuccess;
            Code = code;
            Message = message ?? string.Empty;
        }

        public static CortexResult Success()
            => new CortexResult(true, CortexErrorCode.OK, string.Empty);

        public static CortexResult Fail(CortexErrorCode code, string message)
            => new CortexResult(false, code, message);
    }

    public readonly struct CortexResult<T>
    {
        public bool IsSuccess { get; }
        public CortexErrorCode Code { get; }
        public string Message { get; }
        public T? Data { get; }

        private CortexResult(bool isSuccess, CortexErrorCode code, string message, T? data)
        {
            IsSuccess = isSuccess;
            Code = code;
            Message = message ?? string.Empty;
            Data = data;
        }

        public static CortexResult<T> Success(T data)
            => new CortexResult<T>(true, CortexErrorCode.OK, string.Empty, data);

        public static CortexResult<T> Fail(CortexErrorCode code, string message, T? data = default)
            => new CortexResult<T>(false, code, message, data);
    }
}