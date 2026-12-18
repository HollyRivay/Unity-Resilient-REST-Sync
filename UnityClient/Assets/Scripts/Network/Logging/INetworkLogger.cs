namespace Network.Logging
{
    public interface INetworkLogger
    {
        void Log(string message);
        void LogWarning(string message);
        void LogError(string message);
    }
}
