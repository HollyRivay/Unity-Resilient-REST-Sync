namespace DTOs
{
    public readonly struct BuyRequest
    {
        public string ItemId { get; }
    
        public BuyRequest(string itemId)
        {
            ItemId = itemId;
        }
    }
}
