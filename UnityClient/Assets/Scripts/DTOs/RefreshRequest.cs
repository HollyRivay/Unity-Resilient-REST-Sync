namespace DTOs
{
    public readonly struct RefreshRequest
    {
        public string RefreshToken { get; }

        public RefreshRequest(string refreshToken)
        {
            RefreshToken = refreshToken;
        }
    }
}
