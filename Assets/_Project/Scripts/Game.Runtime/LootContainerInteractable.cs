using UnityEngine;
using ZSE.Core.Simulation;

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
        [SerializeField] private WeaponAttachmentFlags _attachments = WeaponAttachmentFlags.None;
        [SerializeField] private float _interactRangeMeters = 2.8f;
        [SerializeField] private Renderer _highlightRenderer;
        [SerializeField] private Color _activeColor = new Color(0.85f, 0.64f, 0.15f, 1f);
        [SerializeField] private Color _lootedColor = new Color(0.22f, 0.24f, 0.26f, 1f);

        private MaterialPropertyBlock _propBlock;

        public string ContainerLabel => _containerLabel;
        public string ItemId => _itemId;
        public int Quantity => _quantity;
        public bool PreferSecureContainer => _preferSecureContainer;
        public WeaponAttachmentFlags Attachments => _attachments;
        public float InteractRangeMeters => _interactRangeMeters;
        public Renderer HighlightRenderer => _highlightRenderer;
        public bool IsLooted { get; private set; }
        public bool DestroyOnLoot { get; private set; }
        public int DynamicDropId { get; private set; }
        public int WorldLootSlotId { get; private set; }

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

            bool added = coordinator.RequestAddRaidLoot(_itemId, _quantity, _preferSecureContainer, _attachments);
            if (!added)
            {
                return false;
            }

            ConsumeAndCleanup(coordinator);
            return true;
        }

        /// <summary>
        /// Marks this container/drop as picked up by a remote Co-op client on Host without inserting the item into Host's own backpack.
        /// </summary>
        public bool TryConsumeForRemoteClient(RaidGameCoordinator coordinator)
        {
            if (IsLooted)
            {
                return false;
            }

            ConsumeAndCleanup(coordinator);
            return true;
        }

        private void ConsumeAndCleanup(RaidGameCoordinator coordinator)
        {
            IsLooted = true;
            if (WorldLootSlotId > 0)
            {
                coordinator?.NotifyWorldSeedLootCollected(this);
                if (DestroyOnLoot)
                {
                    Destroy(gameObject);
                    return;
                }

                ApplyVisualState();
                return;
            }

            if (DestroyOnLoot)
            {
                coordinator?.NotifyDynamicDropPickedUp(this);
                Destroy(gameObject);
                return;
            }

            ApplyVisualState();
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
            Renderer highlightRenderer = null,
            bool destroyOnLoot = false,
            int dynamicDropId = 0,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            ClearHighlightTintIfChanged(highlightRenderer);
            _containerLabel = string.IsNullOrWhiteSpace(containerLabel) ? "Plünderer-Tasche" : containerLabel.Trim();
            _itemId = string.IsNullOrWhiteSpace(itemId) ? "ammo_9mm" : itemId.Trim();
            _quantity = Mathf.Max(1, quantity);
            _preferSecureContainer = preferSecure;
            _attachments = attachments;
            _highlightRenderer = highlightRenderer;
            DestroyOnLoot = destroyOnLoot;
            DynamicDropId = dynamicDropId;
            WorldLootSlotId = 0;

            IsLooted = false;
            ApplyVisualState();
        }

        public void ConfigureSeededWorldLoot(
            string containerLabel,
            string itemId,
            int quantity,
            bool preferSecure = false,
            Renderer highlightRenderer = null,
            bool destroyOnLoot = false,
            int worldLootSlotId = 0,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            ClearHighlightTintIfChanged(highlightRenderer);
            _containerLabel = string.IsNullOrWhiteSpace(containerLabel) ? "Vorratskiste" : containerLabel.Trim();
            _itemId = string.IsNullOrWhiteSpace(itemId) ? "loot_canned_food" : itemId.Trim();
            _quantity = Mathf.Max(1, quantity);
            _preferSecureContainer = preferSecure;
            _attachments = attachments;
            _highlightRenderer = highlightRenderer;
            DestroyOnLoot = destroyOnLoot;
            DynamicDropId = 0;
            WorldLootSlotId = worldLootSlotId;

            IsLooted = false;
            ApplyVisualState();
        }

        private void ClearHighlightTintIfChanged(Renderer nextRenderer)
        {
            if (_highlightRenderer != null && _highlightRenderer != nextRenderer)
            {
                // Avoid leaving an Awake()-applied _BaseColor property block tint on real 3D pickup meshes.
                _highlightRenderer.SetPropertyBlock(null);
            }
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
