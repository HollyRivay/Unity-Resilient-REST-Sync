namespace DTOs
{
    public readonly struct AuthResponse
    {
        public string AccessToken { get; }
        public string RefreshToken { get; }
        public int ExpiresInSeconds { get; }
        
        public AuthResponse(string accessToken, string refreshToken, int expiresInSeconds)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
            ExpiresInSeconds = expiresInSeconds;
        }
    }
}
