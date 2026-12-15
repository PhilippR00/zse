using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Simple greybox loot container cube in the raid arena (press E nearby to collect).
    /// </summary>
    public sealed class LootContainerInteractable : MonoBehaviour
    {
        [SerializeField] private string _containerLabel = "Vorratskiste";
        [SerializeField] private string _itemId = "loot_canned_food";
        [SerializeField] private int _quantity = 1;
        [SerializeField] private bool _preferSecureContainer;
        [SerializeField] private float _interactRangeMeters = 2.8f;
        [SerializeField] private Renderer _highlightRenderer;
        [SerializeField] private Color _activeColor = new Color(0.85f, 0.64f, 0.15f, 1f);
        [SerializeField] private Color _lootedColor = new Color(0.22f, 0.24f, 0.26f, 1f);

        private MaterialPropertyBlock _propBlock;

        public string ContainerLabel => _containerLabel;
        public string ItemId => _itemId;
        public int Quantity => _quantity;
        public bool PreferSecureContainer => _preferSecureContainer;
        public float InteractRangeMeters => _interactRangeMeters;
        public bool IsLooted { get; private set; }

        private void Awake()
        {
            if (_highlightRenderer == null)
            {
                _highlightRenderer = GetComponentInChildren<Renderer>();
            }

            _propBlock = new MaterialPropertyBlock();
            ApplyVisualState();
        }

        public bool IsPlayerInRange(Vector3 playerPosition)
        {
            Vector3 delta = transform.position - playerPosition;
            if (Mathf.Abs(delta.y) > 2.2f)
            {
                return false;
            }

            delta.y = 0f;
            return delta.sqrMagnitude <= (_interactRangeMeters * _interactRangeMeters);
        }

        public bool TryLoot(RaidGameCoordinator coordinator)
        {
            if (IsLooted || coordinator == null)
            {
                return false;
            }

            bool added = coordinator.RequestAddRaidLoot(_itemId, _quantity, _preferSecureContainer);
            if (!added)
            {
                return false;
            }

            IsLooted = true;
            ApplyVisualState();
            return true;
        }

        public void ResetForNewRaid()
        {
            IsLooted = false;
            ApplyVisualState();
        }

        public void ApplyClientReplicatedLootedState(bool looted)
        {
            if (IsLooted == looted)
            {
                return;
            }

            IsLooted = looted;
            ApplyVisualState();
        }

        public void ConfigureRuntimeDrop(
            string containerLabel,
            string itemId,
            int quantity,
            bool preferSecure = false,
            Renderer highlightRenderer = null)
        {
            _containerLabel = string.IsNullOrWhiteSpace(containerLabel) ? "Plünderer-Tasche" : containerLabel.Trim();
            _itemId = string.IsNullOrWhiteSpace(itemId) ? "ammo_9mm" : itemId.Trim();
            _quantity = Mathf.Max(1, quantity);
            _preferSecureContainer = preferSecure;
            if (highlightRenderer != null)
            {
                _highlightRenderer = highlightRenderer;
            }

            IsLooted = false;
            ApplyVisualState();
        }

        private void ApplyVisualState()
        {
            if (_highlightRenderer == null)
            {
                return;
            }

            if (_propBlock == null)
            {
                _propBlock = new MaterialPropertyBlock();
            }

            _highlightRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor("_BaseColor", IsLooted ? _lootedColor : _activeColor);
            _highlightRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
