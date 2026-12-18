using System;

namespace Network.Client
{
    [Serializable]
    public sealed class NetworkConfig
    {
        public string baseUrl = "http://localhost:5000";
        public int timeoutSeconds = 5;
        public int maxRetries = 3;

        public const string LoginPath = "/auth/login";
        public const string RefreshPath = "/auth/refresh";
        public const string PlayerStatePath = "/player/state";
        public const string PurchasePath = "/shop/buy";
    }
}
