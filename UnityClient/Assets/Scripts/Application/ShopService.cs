using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DTOs;
using Network.Client;
using Network.Logging;
using Network.Results;

namespace Application
{
    public sealed class ShopService
    {
        public event Action<string> OnStatusChanged;

        private readonly IApiClient _apiClient;
        private readonly PlayerStateModel _playerState;
        private readonly INetworkLogger _logger;
        
        private readonly CancellationToken _token;
        
        private bool _isProcessingQueue;

        public bool CanRetryLoad { get; private set; }

        public ShopService(IApiClient apiClient, PlayerStateModel playerState, INetworkLogger logger,
            CancellationToken cancellationToken = default)
        {
            _apiClient = apiClient;
            _playerState = playerState;
            _logger = logger;
            _token = cancellationToken;
        }

        public async UniTask LoadAsync()
        {
            CanRetryLoad = false;

            try
            {
                OnStatusChanged?.Invoke("Logging in...");
                NetworkResult<AuthResponse> login = await _apiClient.LoginAsync(_token);

                if (!CheckLoadResult(login, "Login failed"))
                    return;

                OnStatusChanged?.Invoke("Loading player state...");
                NetworkResult<PlayerStateDto> result = await _apiClient.GetPlayerStateAsync(_token);

                if (!CheckLoadResult(result, "Could not load player state"))
                    return;

                _playerState.ApplyServerState(result.Data);
                OnStatusChanged?.Invoke("Player state loaded");
            }
            catch (Exception exception)
            {
                NetworkError error = HandleException(exception);
                ShowLoadError("Could not load shop", error);
            }
        }

        public bool CanBuy(ShopItem item)
        {
            return !_token.IsCancellationRequested && item.IsValid && _playerState.Gold >= item.price;
        }

        public void Buy(ShopItem item)
        {
            if (!CanBuy(item))
                return;

            string idempotencyKey = Guid.NewGuid().ToString();
            _playerState.AddPurchase(new PendingPurchase(item, idempotencyKey));

            if (!_isProcessingQueue)
                ProcessQueueAsync().Forget();
        }

        private async UniTask ProcessQueueAsync()
        {
            _isProcessingQueue = true;

            try
            {
                while (_playerState.PendingCount > 0)
                {
                    PendingPurchase purchase = _playerState.NextPurchase;
                    NetworkResult<PlayerStateDto> result = await BuyAsync(purchase);

                    if (_token.IsCancellationRequested || result.IsCancelled)
                    {
                        _playerState.CancelPendingPurchases();
                        return;
                    }

                    if (_playerState.NextPurchase != purchase)
                        continue;

                    if (!result.IsSuccess)
                    {
                        _playerState.RollbackPurchase();
                        OnStatusChanged?.Invoke($"Purchase failed. {result.Error}");
                        continue;
                    }

                    StateUpdate update = _playerState.ConfirmPurchase(result.Data);
                    OnStatusChanged?.Invoke(update switch
                    {
                        StateUpdate.Resynced => "Synced with server. Pending purchases cancelled.",
                        StateUpdate.Ignored => "Ignored an outdated server response",
                        _ => "Purchase successful"
                    });
                }
            }
            finally
            {
                _isProcessingQueue = false;
            }
        }

        private async UniTask<NetworkResult<PlayerStateDto>> BuyAsync(PendingPurchase purchase)
        {
            try
            {
                BuyRequest request = new(purchase.Item.id);
                return await _apiClient.BuyAsync(request, purchase.IdempotencyKey, _token);
            }
            catch (Exception exception)
            {
                return NetworkResult<PlayerStateDto>.Fail(HandleException(exception));
            }
        }

        private bool CheckLoadResult<T>(NetworkResult<T> result, string message)
        {
            if (!result.IsSuccess)
                ShowLoadError(message, result.Error);

            return result.IsSuccess && !_token.IsCancellationRequested;
        }

        private void ShowLoadError(string message, NetworkError error)
        {
            if (_token.IsCancellationRequested || error.Type == NetworkErrorType.Cancelled)
                return;

            CanRetryLoad = true;
            OnStatusChanged?.Invoke($"{message}. {error}");
        }

        private NetworkError HandleException(Exception exception)
        {
            NetworkError error = NetworkError.FromException(exception);

            if (!_token.IsCancellationRequested && error.Type != NetworkErrorType.Cancelled)
                _logger.LogError(error.ToString());

            return error;
        }
    }
}
