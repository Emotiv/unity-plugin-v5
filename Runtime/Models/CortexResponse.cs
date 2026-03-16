namespace Emotiv.Cortex.Models
{

    public readonly struct CortexResponse<T>
    {
        public bool IsSuccess { get; }
        public ApiError? Error { get; }
        public T? Data { get; }

        private CortexResponse(bool isSuccess, ApiError? error, T? data)
        {
            IsSuccess = isSuccess;
            Error = error;
            Data = data;
        }

        public static CortexResponse<T> Success(T data)
            => new CortexResponse<T>(true, null, data);

        public static CortexResponse<T> Fail(ApiError error)
            => new CortexResponse<T>(false, error, default);
    }

    public readonly struct CortexResponse
    {
        public bool IsSuccess { get; }
        public ApiError? Error { get; }

        private CortexResponse(bool isSuccess, ApiError? error)
        {
            IsSuccess = isSuccess;
            Error = error;
        }

        public static CortexResponse Success()
            => new CortexResponse(true, null);

        public static CortexResponse Fail(ApiError error)
            => new CortexResponse(false, error);
    }
}
