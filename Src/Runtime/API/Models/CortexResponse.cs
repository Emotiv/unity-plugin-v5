namespace Emotiv.Cortex.API.Models
{
    public class CortexResponse
    {
        public bool IsSuccess { get; }
        public ApiError? Error { get; }

        protected CortexResponse(bool isSuccess, ApiError? error)
        {
            IsSuccess = isSuccess;
            Error = error;
        }

        public static CortexResponse Success()
            => new CortexResponse(true, null);

        public static CortexResponse Fail(ApiError error)
            => new CortexResponse(false, error);
    }

    public sealed class CortexResponse<T> : CortexResponse
    {
        public T? Data { get; }

        private CortexResponse(bool isSuccess, ApiError? error, T? data)
            : base(isSuccess, error)
        {
            Data = data;
        }

        public static new CortexResponse<T> Success(T data)
            => new CortexResponse<T>(true, null, data);

        public static new CortexResponse<T> Fail(ApiError error)
            => new CortexResponse<T>(false, error, default);
    }
}
