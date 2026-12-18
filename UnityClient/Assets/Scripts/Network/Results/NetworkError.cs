using System;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine.Networking;

namespace Network.Results
{
    public readonly struct NetworkError
    {
        public readonly NetworkErrorType Type;
        public readonly long StatusCode;
        public readonly string Message;

        public NetworkError(NetworkErrorType type, long statusCode, string message)
        {
            Type = type;
            StatusCode = statusCode;
            Message = message;
        }
        
        public static NetworkError Cancelled => new(NetworkErrorType.Cancelled, 0, "Request cancelled");

        public bool CanRetry => Type is NetworkErrorType.ServerError or NetworkErrorType.Timeout;

        public static NetworkError FromException(Exception exception)
        {
            if (exception is OperationCanceledException)
                return Cancelled;

            if (exception is UnityWebRequestException requestError)
                return new NetworkError(FromUnityWebRequestException(requestError), requestError.ResponseCode, requestError.Error);

            NetworkErrorType type = exception is JsonException
                ? NetworkErrorType.DeserializationError
                : NetworkErrorType.Unknown;

            return new NetworkError(type, 0, exception.Message);
        }

        public static NetworkErrorType FromUnityWebRequestException(UnityWebRequestException exception)
        {
            string error = exception.Error ?? string.Empty;

            if (error.Contains("timeout", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("timed out", StringComparison.OrdinalIgnoreCase))
                return NetworkErrorType.Timeout;

            if (exception.Result == UnityWebRequest.Result.ConnectionError)
                return NetworkErrorType.NoInternet;

            return exception.ResponseCode switch
            {
                401 => NetworkErrorType.Unauthorized,
                >= 400 and < 500 => NetworkErrorType.ClientError,
                >= 500 => NetworkErrorType.ServerError,
                _ => NetworkErrorType.Unknown
            };
        }

        public override string ToString()
        {
            return $"[Error Type: {Type}; StatusCode: {StatusCode}; Message: {Message}]";
        }
    }
}
