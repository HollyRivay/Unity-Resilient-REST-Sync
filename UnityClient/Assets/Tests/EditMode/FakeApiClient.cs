using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DTOs;
using Network.Client;
using Network.Results;

namespace Tests.EditMode
{
    public sealed class FakeApiClient : IApiClient
    {
        private readonly PlayerStateDto _initialState;
        private readonly Queue<UniTaskCompletionSource<NetworkResult<PlayerStateDto>>> _pendingRequests = new();

        public readonly List<string> PurchaseKeys = new();
        public readonly List<string> ItemIds = new();

        public int InFlight => _pendingRequests.Count;

        public FakeApiClient(PlayerStateDto initialState)
        {
            _initialState = initialState;
        }

        public UniTask<NetworkResult<AuthResponse>> LoginAsync(CancellationToken cancellationToken)
        {
            AuthResponse authResponse = new("access", "refresh", 20);

            return UniTask.FromResult(NetworkResult<AuthResponse>.Success(authResponse));
        }

        public UniTask<NetworkResult<PlayerStateDto>> GetPlayerStateAsync(CancellationToken cancellationToken)
        {
            return UniTask.FromResult(NetworkResult<PlayerStateDto>.Success(_initialState));
        }

        public UniTask<NetworkResult<PlayerStateDto>> BuyAsync(BuyRequest request, string idempotencyKey,
            CancellationToken cancellationToken)
        {
            ItemIds.Add(request.ItemId);
            PurchaseKeys.Add(idempotencyKey);

            UniTaskCompletionSource<NetworkResult<PlayerStateDto>> pendingRequest = new();
            _pendingRequests.Enqueue(pendingRequest);

            return pendingRequest.Task;
        }

        public void Reply(PlayerStateDto playerState)
        {
            NetworkResult<PlayerStateDto> result = NetworkResult<PlayerStateDto>.Success(playerState);
            _pendingRequests.Dequeue().TrySetResult(result);
        }

        public void Fail(int statusCode)
        {
            NetworkError error = new(NetworkErrorType.ServerError, statusCode, "Server error");
            NetworkResult<PlayerStateDto> result = NetworkResult<PlayerStateDto>.Fail(error);
            _pendingRequests.Dequeue().TrySetResult(result);
        }
    }
}
