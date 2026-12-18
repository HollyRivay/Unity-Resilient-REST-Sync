using System;

namespace Application
{
    [Serializable]
    public struct ShopItem
    {
        public string id;
        public int price;

        public bool IsValid => !string.IsNullOrWhiteSpace(id) && price > 0;
    }

    public sealed class PendingPurchase
    {
        public readonly ShopItem Item;
        public readonly string IdempotencyKey;

        public PendingPurchase(ShopItem item, string idempotencyKey)
        {
            Item = item;
            IdempotencyKey = idempotencyKey;
        }
    }
}
