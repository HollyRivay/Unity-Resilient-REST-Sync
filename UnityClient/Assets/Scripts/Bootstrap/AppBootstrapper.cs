using Application;
using Cysharp.Threading.Tasks;
using Network.Client;
using Network.Logging;
using UI;
using UnityEngine;

namespace Bootstrap
{
    public sealed class AppBootstrapper : MonoBehaviour
    {
        [SerializeField] private ShopView shopView;
        [SerializeField] private NetworkConfig networkConfig = new();

        private ApiClient _apiClient;

        private void Awake()
        {
            NetworkLogger logger = new();

            if (!shopView)
            {
                logger.LogError("ShopView is missing in AppBootstrapper.");
                return;
            }

            _apiClient = new ApiClient(networkConfig, logger);

            PlayerStateModel playerState = new();
            ShopService shopService = new(_apiClient, playerState, logger, destroyCancellationToken);

            shopView.Initialize(playerState, shopService);
            shopService.LoadAsync().Forget();
        }

        private void OnDestroy()
        {
            _apiClient?.Dispose();
        }
    }
}
