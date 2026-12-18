using System;
using System.Collections.Generic;
using Application;
using DTOs;
using Network.Logging;
using NUnit.Framework;

namespace Tests.EditMode
{
    public sealed class ShopServiceTests
    {
        private readonly ShopItem _sword = new() { id = "sword", price = 100 };

        private FakeApiClient _apiClient;
        private PlayerStateModel _playerState;
        private ShopService _shopService;

        [SetUp]
        public void SetUp()
        {
            _apiClient = new FakeApiClient(State(300, 1, "potion"));
            _playerState = new PlayerStateModel();
            _shopService = new ShopService(_apiClient, _playerState, new NetworkLogger());

            _shopService.LoadAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void Purchase_ConfirmsServerSnapshotWithoutCountingSwordTwice()
        {
            List<int> balances = new();
            _playerState.OnStateChanged += () => balances.Add(_playerState.Gold);

            _shopService.Buy(_sword);

            Assert.That(_playerState.ServerGold, Is.EqualTo(300));
            Assert.That(_playerState.Gold, Is.EqualTo(200));
            Assert.That(_playerState.ServerInventory, Is.EqualTo(new[] { "potion" }));
            Assert.That(_playerState.Inventory, Is.EqualTo(new[] { "potion", "sword" }));
            Assert.That(_playerState.PendingCount, Is.EqualTo(1));
            Assert.That(_apiClient.ItemIds, Is.EqualTo(new[] { "sword" }));

            _apiClient.Reply(State(200, 2, "potion", "sword"));

            Assert.That(_playerState.ServerRevision, Is.EqualTo(2));
            Assert.That(_playerState.ServerGold, Is.EqualTo(200));
            Assert.That(_playerState.ServerInventory, Is.EqualTo(new[] { "potion", "sword" }));
            Assert.That(_playerState.Inventory, Is.EqualTo(_playerState.ServerInventory));
            Assert.That(_playerState.PendingCount, Is.Zero);
            Assert.That(balances, Is.EqualTo(new[] { 200, 200 }));
        }

        [Test]
        public void ServerError500_RollsBackOnlyFailedPurchaseAndContinuesQueue()
        {
            ShopItem shield = new() { id = "shield", price = 150 };

            _shopService.Buy(_sword);
            _shopService.Buy(shield);

            Assert.That(_playerState.Gold, Is.EqualTo(50));
            Assert.That(_playerState.Inventory, Is.EqualTo(new[] { "potion", "sword", "shield" }));

            _apiClient.Fail(500);

            Assert.That(_playerState.Gold, Is.EqualTo(150));
            Assert.That(_playerState.Inventory, Is.EqualTo(new[] { "potion", "shield" }));
            Assert.That(_playerState.PendingCount, Is.EqualTo(1));
            Assert.That(_playerState.ServerRevision, Is.EqualTo(1));
            Assert.That(_apiClient.ItemIds, Is.EqualTo(new[] { "sword", "shield" }));

            _apiClient.Reply(State(150, 2, "potion", "shield"));

            Assert.That(_playerState.PendingCount, Is.Zero);
            Assert.That(_playerState.ServerGold, Is.EqualTo(150));
            Assert.That(_playerState.ServerInventory, Is.EqualTo(new[] { "potion", "shield" }));
        }

        [Test]
        public void OlderRevision_DoesNotChangeStateOrNotifyView()
        {
            _playerState.ApplyServerState(State(200, 2, "shield"));
            int changes = 0;
            _playerState.OnStateChanged += () => changes++;

            StateUpdate update = _playerState.ApplyServerState(State(900, 1, "sword"));

            Assert.That(update, Is.EqualTo(StateUpdate.Ignored));
            Assert.That(_playerState.ServerRevision, Is.EqualTo(2));
            Assert.That(_playerState.Gold, Is.EqualTo(200));
            Assert.That(_playerState.Inventory, Is.EqualTo(new[] { "shield" }));
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void RevisionGap_ReplacesOptimisticStateAndDiscardsUnsentPurchases()
        {
            _shopService.Buy(_sword);
            _shopService.Buy(_sword);
            Assert.That(_playerState.PendingCount, Is.EqualTo(2));

            _apiClient.Reply(State(150, 5, "shield", "sword"));

            Assert.That(_playerState.ServerRevision, Is.EqualTo(5));
            Assert.That(_playerState.ServerGold, Is.EqualTo(150));
            Assert.That(_playerState.Gold, Is.EqualTo(_playerState.ServerGold));
            Assert.That(_playerState.Inventory, Is.EqualTo(new[] { "shield", "sword" }));
            Assert.That(_playerState.PendingCount, Is.Zero);
            Assert.That(_apiClient.PurchaseKeys, Has.Count.EqualTo(1));
            Assert.That(_apiClient.InFlight, Is.Zero);
        }

        [Test]
        public void ThreeRapidPurchases_SendOneAtATimeWithDistinctKeys()
        {
            _shopService.Buy(_sword);
            _shopService.Buy(_sword);
            _shopService.Buy(_sword);

            Assert.That(_playerState.Gold, Is.Zero);
            Assert.That(_playerState.PendingCount, Is.EqualTo(3));
            Assert.That(_apiClient.PurchaseKeys, Has.Count.EqualTo(1));
            Assert.That(_apiClient.InFlight, Is.EqualTo(1));

            _apiClient.Reply(State(200, 2, "potion", "sword"));
            Assert.That(_apiClient.PurchaseKeys, Has.Count.EqualTo(2));
            Assert.That(_apiClient.InFlight, Is.EqualTo(1));
            Assert.That(_playerState.Gold, Is.Zero);

            _apiClient.Reply(State(100, 3, "potion", "sword", "sword"));
            Assert.That(_apiClient.PurchaseKeys, Has.Count.EqualTo(3));
            Assert.That(_apiClient.InFlight, Is.EqualTo(1));

            _apiClient.Reply(State(0, 4, "potion", "sword", "sword", "sword"));
            Assert.That(_apiClient.InFlight, Is.Zero);
            Assert.That(_playerState.PendingCount, Is.Zero);
            Assert.That(_playerState.ServerRevision, Is.EqualTo(4));
            Assert.That(_playerState.Inventory, Has.Count.EqualTo(4));
            Assert.That(_apiClient.PurchaseKeys, Is.Unique);

            foreach (string key in _apiClient.PurchaseKeys)
                Assert.That(Guid.TryParse(key, out _), Is.True);
        }

        [Test]
        public void InsufficientOptimisticGold_RejectsExtraClickUntilRollback()
        {
            _playerState.ApplyServerState(State(100, 2));
            _shopService.Buy(_sword);
            Assert.That(_shopService.CanBuy(_sword), Is.False);

            _shopService.Buy(_sword);
            Assert.That(_playerState.PendingCount, Is.EqualTo(1));
            Assert.That(_playerState.Gold, Is.Zero);

            _apiClient.Fail(500);
            Assert.That(_shopService.CanBuy(_sword), Is.True);
            Assert.That(_apiClient.PurchaseKeys, Has.Count.EqualTo(1));
            Assert.That(_apiClient.InFlight, Is.Zero);
        }

        private static PlayerStateDto State(int gold, int revision, params string[] inventory)
        {
            return new PlayerStateDto(gold, new List<string>(inventory), revision);
        }
    }
}
