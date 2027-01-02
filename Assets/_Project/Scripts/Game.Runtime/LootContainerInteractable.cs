using System.Globalization;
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
        [SerializeField] private Color _activeColor = Color.white;
        [SerializeField] private Color _lootedColor = new Color(0.35f, 0.37f, 0.39f, 1f);

        private MaterialPropertyBlock _propBlock;
        private readonly RaycastHit[] _losHits = new RaycastHit[32];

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
        public bool IsRaiderLootBag { get; private set; }
        public bool IsSearchableContainer { get; private set; }
        public int ContainerSlotId { get; private set; }
        public ZSE.Core.Simulation.LootContainerVisualKind VisualKind { get; private set; }
        public string ContainerSubtitle { get; private set; } = string.Empty;
        public LootContainerRuntimeState RuntimeState { get; private set; }
        public bool IsFullyLooted => IsSearchableContainer
            ? (RuntimeState != null && RuntimeState.IsFullyLooted)
            : IsLooted;

        public void SetIsRaiderLootBag(bool value)
        {
            IsRaiderLootBag = value;
        }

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

        /// <summary>
        /// Issue #155: Verifies unobstructed line of sight from player eye/camera position to this container
        /// so players cannot loot crates or drops through walls or closed solid obstacles.
        /// </summary>
        public bool HasLineOfSight(Vector3 playerEyePosition, Transform ignoredPlayerRoot = null)
        {
            return HasLineOfSightToTarget(playerEyePosition, transform, ignoredPlayerRoot, _losHits);
        }

        /// <summary>
        /// Zero-GC multi-point line-of-sight check shared by loot containers and outpost chests.
        /// Uses a caller-owned instance RaycastHit buffer (no static mutable state, UAL0010/UAL0013 safe).
        /// </summary>
        public static bool HasLineOfSightToTarget(
            Vector3 playerEyePosition,
            Transform targetTransform,
            Transform ignoredPlayerRoot,
            RaycastHit[] hitBuffer)
        {
            if (targetTransform == null)
            {
                return false;
            }

            if (hitBuffer == null || hitBuffer.Length == 0)
            {
                return true;
            }

            bool hasBounds = false;
            Bounds combined = default;
            Renderer[] renderers = targetTransform.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds)
            {
                Collider[] cols = targetTransform.GetComponentsInChildren<Collider>(includeInactive: false);
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider c = cols[i];
                    if (c == null || !c.enabled || c.isTrigger) continue;
                    if (!hasBounds)
                    {
                        combined = c.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(c.bounds);
                    }
                }
            }

            Vector3 ptCenter;
            Vector3 ptTop;
            Vector3 ptLift;
            if (hasBounds)
            {
                ptCenter = combined.center;
                float topY = Mathf.Max(combined.min.y + 0.05f, combined.max.y - Mathf.Min(0.06f, combined.extents.y * 0.25f));
                ptTop = new Vector3(combined.center.x, topY, combined.center.z);
                float liftY = Mathf.Clamp(targetTransform.position.y + 0.35f, combined.min.y + 0.05f, combined.max.y + 0.04f);
                ptLift = new Vector3(combined.center.x, liftY, combined.center.z);
            }
            else
            {
                ptCenter = targetTransform.position + Vector3.up * 0.25f;
                ptTop = targetTransform.position + Vector3.up * 0.55f;
                ptLift = targetTransform.position + Vector3.up * 0.12f;
            }

            if (IsRayClearToPoint(playerEyePosition, ptCenter, targetTransform, ignoredPlayerRoot, hitBuffer))
            {
                return true;
            }

            if ((ptTop - ptCenter).sqrMagnitude > 0.0004f &&
                IsRayClearToPoint(playerEyePosition, ptTop, targetTransform, ignoredPlayerRoot, hitBuffer))
            {
                return true;
            }

            if ((ptLift - ptCenter).sqrMagnitude > 0.0004f && (ptLift - ptTop).sqrMagnitude > 0.0004f &&
                IsRayClearToPoint(playerEyePosition, ptLift, targetTransform, ignoredPlayerRoot, hitBuffer))
            {
                return true;
            }

            return false;
        }

        private static bool IsRayClearToPoint(
            Vector3 origin,
            Vector3 targetPoint,
            Transform targetTransform,
            Transform ignoredPlayerRoot,
            RaycastHit[] hitBuffer)
        {
            Vector3 delta = targetPoint - origin;
            float dist = delta.magnitude;
            if (dist <= 0.06f)
            {
                return true;
            }

            Vector3 dir = delta / dist;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                dir,
                hitBuffer,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float stopDist = dist - 0.04f;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hitBuffer[i];
                Collider col = hit.collider;
                if (col == null || col.isTrigger || hit.distance >= stopDist)
                {
                    continue;
                }

                Transform ht = col.transform;
                if (ht == targetTransform || ht.IsChildOf(targetTransform))
                {
                    continue;
                }

                if (ignoredPlayerRoot != null && (ht == ignoredPlayerRoot || ht.IsChildOf(ignoredPlayerRoot)))
                {
                    continue;
                }

                // Ignore character capsules & living entities so standing next to a crate/teammate doesn't falsely occlude it
                if (col is CharacterController ||
                    col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                    col.GetComponentInParent<CoopRemotePlayerAvatar>() != null ||
                    col.GetComponentInParent<ZombieEnemyController>() != null ||
                    col.GetComponentInParent<RaiderEnemyController>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        public bool TryLoot(RaidGameCoordinator coordinator)
        {
            if (IsSearchableContainer || IsLooted || coordinator == null)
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
            if (IsSearchableContainer || IsLooted)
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
            if (IsSearchableContainer && RuntimeState != null)
            {
                IsLooted = RuntimeState.IsFullyLooted;
                ApplyVisualState();
                return;
            }

            IsLooted = false;
            ApplyVisualState();
        }

        public void ApplyClientReplicatedLootedState(bool looted)
        {
            if (IsSearchableContainer)
            {
                return;
            }

            if (IsLooted == looted)
            {
                return;
            }

            IsLooted = looted;
            ApplyVisualState();
        }

        public void ConfigureSeededContainer(PlannedContainerSpawn planned, Renderer highlightRenderer)
        {
            if (planned == null)
            {
                return;
            }

            ClearHighlightTintIfChanged(highlightRenderer);
            IsSearchableContainer = true;
            ContainerSlotId = planned.SlotId;
            WorldLootSlotId = planned.SlotId;
            DynamicDropId = 0;
            VisualKind = planned.VisualKind;
            _containerLabel = string.IsNullOrWhiteSpace(planned.DisplayLabel) ? "Container" : planned.DisplayLabel.Trim();
            ContainerSubtitle = planned.SubtitleLabel ?? string.Empty;
            RuntimeState = new LootContainerRuntimeState(planned);
            _highlightRenderer = highlightRenderer;
            DestroyOnLoot = false;
            IsRaiderLootBag = false;
            IsLooted = false;
            ApplyVisualState();
        }

        public void ApplyReplicatedContainerState(bool isSearched, byte takenMask)
        {
            if (!IsSearchableContainer || RuntimeState == null)
            {
                return;
            }

            RuntimeState.ApplyReplicatedState(isSearched, takenMask);
            IsLooted = IsFullyLooted;
            ApplyVisualState();
        }

        public void SyncLootedFlagFromRuntimeState()
        {
            if (!IsSearchableContainer || RuntimeState == null)
            {
                return;
            }

            IsLooted = RuntimeState.IsFullyLooted;
            ApplyVisualState();
        }

        public string FormatInteractionPrompt()
        {
            if (IsSearchableContainer && RuntimeState != null)
            {
                if (!RuntimeState.IsSearched)
                {
                    return "[E] Durchsuchen: " + _containerLabel;
                }

                int remaining = RuntimeState.RemainingItemCount;
                if (remaining > 0)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "[E] Öffnen: {0} ({1})",
                        _containerLabel,
                        remaining);
                }

                return _containerLabel + " (Leer)";
            }

            return DestroyOnLoot
                ? $"[E] Aufheben: {_containerLabel}"
                : $"[E] Durchsuchen: {_containerLabel}";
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
            IsRaiderLootBag = false;
            IsSearchableContainer = false;
            ContainerSlotId = 0;
            ContainerSubtitle = string.Empty;
            RuntimeState = null;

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
            IsRaiderLootBag = false;
            IsSearchableContainer = false;
            ContainerSlotId = 0;
            ContainerSubtitle = string.Empty;
            RuntimeState = null;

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
            _propBlock.SetColor("_BaseColor", IsFullyLooted ? _lootedColor : _activeColor);
            _highlightRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
