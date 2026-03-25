namespace Emotiv.Cortex.Models
{

    public readonly struct CortexResponse<T>
    {
        public bool IsSuccess { get; }
        public CortexError? Error { get; }
        public T? Data { get; }

        private CortexResponse(bool isSuccess, CortexError? error, T? data)
        {
            IsSuccess = isSuccess;
            Error = error;
            Data = data;
        }

        public static CortexResponse<T> Success(T data)
            => new CortexResponse<T>(true, null, data);

        public static CortexResponse<T> Fail(CortexError error)
            => new CortexResponse<T>(false, error, default);
    }
}
