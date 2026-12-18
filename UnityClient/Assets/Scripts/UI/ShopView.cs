using System.Linq;
using Application;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    public sealed class ShopView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TextMeshProUGUI balanceText;
        [SerializeField] private TextMeshProUGUI inventoryText;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private TextMeshProUGUI revisionText;
        [SerializeField] private Button buySwordButton;
        [SerializeField] private TextMeshProUGUI buttonText;

        [Header("Item")]
        [SerializeField] private ShopItem sword;

        private PlayerStateModel _playerState;
        private ShopService _shopService;

        public void Initialize(PlayerStateModel playerState, ShopService shopService)
        {
            _playerState = playerState;
            _shopService = shopService;

            buySwordButton.onClick.AddListener(OnButtonClicked);
            _playerState.OnStateChanged += UpdateUI;
            _shopService.OnStatusChanged += UpdateStatus;

            UpdateUI();
        }

        private void OnDestroy()
        {
            if (_shopService == null)
                return;

            buySwordButton.onClick.RemoveListener(OnButtonClicked);
            _playerState.OnStateChanged -= UpdateUI;
            _shopService.OnStatusChanged -= UpdateStatus;
        }

        private void OnButtonClicked()
        {
            if (_shopService.CanRetryLoad)
                _shopService.LoadAsync().Forget();
            else
                _shopService.Buy(sword);
        }

        private void UpdateUI()
        {
            balanceText.text = _playerState.Gold.ToString("N0");
            inventoryText.text = FormatInventory();
            revisionText.text = $"Revision {_playerState.ServerRevision}";

            if (_playerState.PendingCount > 0)
                revisionText.text += $"   /   Pending {_playerState.PendingCount}";

            UpdateButton();
        }

        private string FormatInventory()
        {
            if (_playerState.Inventory.Count == 0)
                return "Empty";

            return string.Join(", ", _playerState.Inventory
                .GroupBy(item => item)
                .Select(group => $"{group.Key} × {group.Count()}"));
        }

        private void UpdateButton()
        {
            buttonText.text = _shopService.CanRetryLoad ? "Retry" : $"Buy for {sword.price} gold";
            buySwordButton.interactable = _shopService.CanRetryLoad || _shopService.CanBuy(sword);
        }

        private void UpdateStatus(string message)
        {
            statusText.text = message;
            UpdateButton();
        }
    }
}
