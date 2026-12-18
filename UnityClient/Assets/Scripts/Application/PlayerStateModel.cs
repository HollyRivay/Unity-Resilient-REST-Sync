using System;
using System.Collections.Generic;
using DTOs;

namespace Application
{
    public sealed class PlayerStateModel
    {
        public event Action OnStateChanged;

        private readonly Queue<PendingPurchase> _purchaseQueue = new();
        private readonly List<string> _inventory = new();
        private bool _hasServerState;

        public int ServerGold { get; private set; }
        public int ServerRevision { get; private set; }
        public IReadOnlyList<string> ServerInventory { get; private set; } = Array.Empty<string>();

        public int Gold { get; private set; }
        public IReadOnlyList<string> Inventory => _inventory;
        public int PendingCount => _purchaseQueue.Count;
        public PendingPurchase NextPurchase => PendingCount > 0 ? _purchaseQueue.Peek() : null;

        public StateUpdate ApplyServerState(PlayerStateDto state)
        {
            if (_hasServerState && state.Revision <= ServerRevision)
                return StateUpdate.Ignored;

            bool isDesync = _hasServerState && state.Revision > ServerRevision + 1;

            if (isDesync)
                _purchaseQueue.Clear();

            _hasServerState = true;
            ServerGold = state.Gold;
            ServerRevision = state.Revision;
            ServerInventory = state.Inventory?.ToArray() ?? Array.Empty<string>();

            UpdateLocalState();
            return isDesync ? StateUpdate.Resynced : StateUpdate.Applied;
        }

        public void AddPurchase(PendingPurchase purchase)
        {
            _purchaseQueue.Enqueue(purchase);
            UpdateLocalState();
        }

        public StateUpdate ConfirmPurchase(PlayerStateDto state)
        {
            _purchaseQueue.TryDequeue(out _);
            StateUpdate update = ApplyServerState(state);

            if (update == StateUpdate.Ignored)
                UpdateLocalState();

            return update;
        }

        public void RollbackPurchase()
        {
            if (_purchaseQueue.TryDequeue(out _))
                UpdateLocalState();
        }

        public void CancelPendingPurchases()
        {
            _purchaseQueue.Clear();
            UpdateLocalState();
        }

        private void UpdateLocalState()
        {
            Gold = ServerGold;
            _inventory.Clear();
            _inventory.AddRange(ServerInventory);

            foreach (PendingPurchase purchase in _purchaseQueue)
            {
                Gold -= purchase.Item.price;
                _inventory.Add(purchase.Item.id);
            }

            OnStateChanged?.Invoke();
        }
    }

    public enum StateUpdate
    {
        Applied,
        Ignored,
        Resynced
    }
}
