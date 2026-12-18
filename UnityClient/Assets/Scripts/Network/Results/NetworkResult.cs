namespace Network.Results
{
    public readonly struct NetworkResult<T>
    {
        public readonly bool IsSuccess;
        public readonly T Data;
        public readonly NetworkError Error;

        private NetworkResult(bool isSuccess, T data, NetworkError error)
        {
            IsSuccess = isSuccess;
            Data = data;
            Error = error;
        }
    
        public bool IsCancelled => Error.Type == NetworkErrorType.Cancelled;

        public static NetworkResult<T> Success(T data)
        {
            return new NetworkResult<T>(true, data, default);
        }

        public static NetworkResult<T> Cancelled()
        {
            return Fail(NetworkError.Cancelled);
        }

        public static NetworkResult<T> Fail(NetworkError error)
        {
            return new NetworkResult<T>(false, default, error);
        }
    }
}
