using System.Threading;
using Cysharp.Threading.Tasks;
using DTOs;
using Network.Results;

namespace Network.Client
{
    public interface IApiClient
    {
        UniTask<NetworkResult<AuthResponse>> LoginAsync(CancellationToken cancellationToken);

        UniTask<NetworkResult<PlayerStateDto>> GetPlayerStateAsync(CancellationToken cancellationToken);

        UniTask<NetworkResult<PlayerStateDto>> BuyAsync(BuyRequest request, string idempotencyKey,
            CancellationToken cancellationToken);
    }
}
