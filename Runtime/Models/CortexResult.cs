namespace Emotiv.Cortex.Models
{

    public readonly struct CortexResult<T>
    {
        public bool IsSuccess { get; }
        public CortexError? Error { get; }
        public T? Data { get; }

        private CortexResult(bool isSuccess, CortexError? error, T? data)
        {
            IsSuccess = isSuccess;
            Error = error;
            Data = data;
        }

        public static CortexResult<T> Success(T data)
            => new CortexResult<T>(true, null, data);

        public static CortexResult<T> Fail(CortexError error)
            => new CortexResult<T>(false, error, default);
    }
}