using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DTOs;
using Network.Logging;
using Network.Results;
using Newtonsoft.Json;
using UnityEngine.Networking;
using Random = UnityEngine.Random;

namespace Network.Client
{
    public sealed class ApiClient : IApiClient, IDisposable
    {
        private const int InitialRetryDelayMs = 1000;
        private const int MaxRetryDelayMs = 30000;
        private const int MaxJitterMs = 300;

        private readonly NetworkConfig _config;
        private readonly INetworkLogger _logger;
        private readonly string _baseUrl;

        private AuthResponse _session;
        private int _activeRequests;
        
        private readonly SemaphoreSlim _refreshLock = new(1, 1);
        
        private bool _isDisposed;

        public ApiClient(NetworkConfig config, INetworkLogger logger)
        {
            _config = config;
            _logger = logger;
            _baseUrl = config.baseUrl.TrimEnd('/');
        }

        public async UniTask<NetworkResult<AuthResponse>> LoginAsync(CancellationToken cancellationToken)
        {
            NetworkResult<AuthResponse> result = await SendAsync<AuthResponse>(
                () => CreatePostRequest(NetworkConfig.LoginPath), cancellationToken, requiresAuthorization: false);

            if (result.IsSuccess)
            {
                _session = result.Data;
                _logger.Log("Login successful");
            }

            return result;
        }

        public UniTask<NetworkResult<PlayerStateDto>> GetPlayerStateAsync(CancellationToken cancellationToken)
        {
            string url = _baseUrl + NetworkConfig.PlayerStatePath;

            return SendAsync<PlayerStateDto>(() => UnityWebRequest.Get(url), cancellationToken);
        }

        public UniTask<NetworkResult<PlayerStateDto>> BuyAsync(BuyRequest request, string idempotencyKey,
            CancellationToken cancellationToken)
        {
            return SendAsync<PlayerStateDto>(
                () => CreatePostRequest(NetworkConfig.PurchasePath, request, idempotencyKey), cancellationToken);
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;

            if (_activeRequests == 0)
                _refreshLock.Dispose();
        }

        private UnityWebRequest CreatePostRequest(string path, object body = null, string idempotencyKey = null)
        {
            string json = body == null ? string.Empty : JsonConvert.SerializeObject(body);
            UnityWebRequest request = UnityWebRequest.Post(_baseUrl + path, json, "application/json");

            if (!string.IsNullOrEmpty(idempotencyKey))
                request.SetRequestHeader("Idempotency-Key", idempotencyKey);

            return request;
        }

        private async UniTask<NetworkResult<T>> SendAsync<T>(Func<UnityWebRequest> createRequest,
            CancellationToken cancellationToken, bool requiresAuthorization = true)
        {
            if (cancellationToken.IsCancellationRequested)
                return NetworkResult<T>.Cancelled();

            if (_isDisposed)
                return Fail<T>(new NetworkError(NetworkErrorType.ClientDisposed, 0, "ApiClient is already disposed."));

            _activeRequests++;

            try
            {
                string accessToken = requiresAuthorization ? _session.AccessToken : null;
                NetworkResult<T> result = await SendWithRetriesAsync<T>(createRequest, accessToken, cancellationToken);

                if (requiresAuthorization && result.Error.Type == NetworkErrorType.Unauthorized &&
                    !string.IsNullOrEmpty(_session.RefreshToken))
                {
                    NetworkResult<AuthResponse> refresh = await RefreshAccessTokenAsync(accessToken, cancellationToken);

                    if (!refresh.IsSuccess)
                        return Fail<T>(refresh.Error);

                    result = await SendWithRetriesAsync<T>(createRequest, refresh.Data.AccessToken, cancellationToken);
                }

                return result.IsSuccess ? result : Fail<T>(result.Error);
            }
            catch (Exception exception)
            {
                return Fail<T>(NetworkError.FromException(exception));
            }
            finally
            {
                _activeRequests--;

                if (_isDisposed && _activeRequests == 0)
                    _refreshLock.Dispose();
            }
        }

        private async UniTask<NetworkResult<AuthResponse>> RefreshAccessTokenAsync(string failedAccessToken,
            CancellationToken cancellationToken)
        {
            await _refreshLock.WaitAsync(cancellationToken);

            try
            {
                if (_session.AccessToken != failedAccessToken)
                    return NetworkResult<AuthResponse>.Success(_session);

                RefreshRequest refreshRequest = new(_session.RefreshToken);
                NetworkResult<AuthResponse> result = await SendWithRetriesAsync<AuthResponse>(
                    () => CreatePostRequest(NetworkConfig.RefreshPath, refreshRequest), null, cancellationToken);

                if (result.IsSuccess)
                {
                    _session = result.Data;
                    _logger.Log("Access token refreshed");
                }

                return result;
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private async UniTask<NetworkResult<T>> SendWithRetriesAsync<T>(Func<UnityWebRequest> createRequest,
            string accessToken, CancellationToken cancellationToken)
        {
            int retryDelay = InitialRetryDelayMs;
            int retryCount = 0;

            while (true)
            {
                if (_isDisposed || cancellationToken.IsCancellationRequested)
                    return NetworkResult<T>.Cancelled();

                try
                {
                    using UnityWebRequest request = createRequest();
                    request.timeout = _config.timeoutSeconds;

                    if (!string.IsNullOrEmpty(accessToken))
                        request.SetRequestHeader("Authorization", $"Bearer {accessToken}");

                    await request.SendWebRequest().ToUniTask(cancellationToken: cancellationToken);

                    T result = JsonConvert.DeserializeObject<T>(request.downloadHandler.text);

                    return NetworkResult<T>.Success(result);
                }
                catch (UnityWebRequestException exception)
                {
                    NetworkError error = NetworkError.FromException(exception);

                    if (!error.CanRetry || retryCount >= _config.maxRetries)
                        return NetworkResult<T>.Fail(error);

                    retryCount++;

                    int delay = retryDelay + Random.Range(0, MaxJitterMs + 1);

                    _logger.LogWarning($"{error}. Retry {retryCount}/{_config.maxRetries} in {delay} ms.");

                    await UniTask.Delay(delay, ignoreTimeScale: true, cancellationToken: cancellationToken);

                    retryDelay = Math.Min(retryDelay * 2, MaxRetryDelayMs);
                }
            }
        }

        private NetworkResult<T> Fail<T>(NetworkError error)
        {
            if (error.Type != NetworkErrorType.Cancelled)
                _logger.LogError(error.ToString());

            return NetworkResult<T>.Fail(error);
        }
    }
}
