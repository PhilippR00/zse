using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative locked high-tier loot chest at the active Raider Outpost.
    /// Consumes <c>key_raider_outpost</c> (dropped by the Outpost Leader) to grant
    /// sector- and night-scaled rewards via <see cref="RaiderOutpostChestLootPlanner"/>.
    /// Any overflow that does not fit in the player's backpack is dropped as a real 3D
    /// <c>Prop_Raider_LootBag</c> right in front of the chest so nothing is ever lost.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class RaiderOutpostChestInteractable : MonoBehaviour
    {
        [SerializeField] private float _interactRangeMeters = 3.0f;
        [SerializeField] private Renderer[] _highlightRenderers;

        private Transform _lidTransform;
        private Transform _padlockTransform;
        private Quaternion _initialLidLocalRot = Quaternion.identity;
        private Material _runtimeFallbackBagMat;
        private Material _runtimeFallbackStrapMat;
        private Material _runtimeFallbackAccentMat;
        private readonly RaycastHit[] _groundHits = new RaycastHit[8];
        private readonly RaycastHit[] _losHits = new RaycastHit[32];
        private RaidGameCoordinator _cachedCoordinator;

        public bool IsOpened { get; private set; }
        public bool IsLocked => !IsOpened;
        public string BuildingId { get; private set; } = string.Empty;
        public int SectorRiskTier { get; private set; } = 1;
        public bool IsNightRaid { get; private set; }
        public int RaidSeed { get; private set; } = 1;
        public float InteractRangeMeters => _interactRangeMeters;
        public string LastOpenedLootSummary { get; private set; } = string.Empty;

        private bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        private void Awake()
        {
            ResolveVisualReferences();
            ApplyVisualState();
        }

        public void Configure(string buildingId, int sectorRiskTier, bool isNightRaid, int raidSeed)
        {
            BuildingId = buildingId ?? string.Empty;
            SectorRiskTier = Mathf.Clamp(sectorRiskTier, 1, 6);
            IsNightRaid = isNightRaid;
            RaidSeed = raidSeed == 0 ? 1 : raidSeed;
            IsOpened = false;
            LastOpenedLootSummary = string.Empty;
            ResolveVisualReferences();
            ApplyVisualState();
        }

        public void SetIsNightRaid(bool isNightRaid)
        {
            IsNightRaid = isNightRaid;
        }

        public bool IsPlayerInRange(Vector3 playerPosition)
        {
            Vector3 delta = transform.position - playerPosition;
            if (Mathf.Abs(delta.y) > 2.4f)
            {
                return false;
            }

            delta.y = 0f;
            return delta.sqrMagnitude <= (_interactRangeMeters * _interactRangeMeters);
        }

        public bool HasLineOfSight(Vector3 playerEyePosition, Transform ignoredPlayerRoot = null)
        {
            return LootContainerInteractable.HasLineOfSightToTarget(playerEyePosition, transform, ignoredPlayerRoot, _losHits);
        }

        public string GetInteractionPrompt(bool playerHasKey)
        {
            if (IsOpened)
            {
                return string.Empty;
            }

            return playerHasKey
                ? "Außenposten-Truhe öffnen [E]"
                : "Verschlossene Raider-Truhe (Schlüssel benötigt)";
        }

        public bool TryOpenOnHost(RaidGameCoordinator coordinator, out string feedbackMessage)
        {
            if (!IsAuthority)
            {
                feedbackMessage = "Nur der Host kann die Truhe öffnen.";
                return false;
            }

            if (IsOpened)
            {
                feedbackMessage = "Diese Außenposten-Truhe ist bereits geöffnet.";
                return false;
            }

            if (coordinator == null || coordinator.Session == null || coordinator.Session.CurrentRaid == null)
            {
                feedbackMessage = "Kein aktiver Raid gefunden.";
                return false;
            }

            ActiveRaidLoadout loadout = coordinator.Session.CurrentRaid;
            string keyId = RaiderLootPlanner.OutpostKeyItemId;
            if (!HasItemInLoadout(loadout, keyId))
            {
                feedbackMessage = "Schlüssel benötigt: Besiege den Außenposten-Anführer.";
                return false;
            }

            if (!coordinator.Session.TryConsumeRaidItem(keyId, 1))
            {
                feedbackMessage = "Schlüssel konnte nicht verwendet werden.";
                return false;
            }

            IsOpened = true;
            _cachedCoordinator = coordinator;
            ApplyVisualState();

            ZseProceduralAudio audio = coordinator.ProceduralAudio != null
                ? coordinator.ProceduralAudio
                : FindAnyObjectByType<ZseProceduralAudio>();
            audio?.PlayChestUnlock(transform.position);

            ItemsAndLoadoutsConfig itemsCfg = coordinator.Session.Config;
            List<OutpostLootStackSpec> loot = RaiderOutpostChestLootPlanner.RollChestLoot(SectorRiskTier, IsNightRaid, RaidSeed);
            var addedStacks = new List<OutpostLootStackSpec>(loot.Count);
            var overflowStacks = new List<OutpostLootStackSpec>(loot.Count);
            int overflowDropped = 0;
            for (int i = 0; i < loot.Count; i++)
            {
                OutpostLootStackSpec stack = loot[i];
                int secBefore = stack.PreferSecure ? loadout.SecureGrid.GetCount(stack.ItemId) : 0;
                bool added = coordinator.RequestAddRaidLoot(stack.ItemId, stack.Quantity, stack.PreferSecure);
                if (added)
                {
                    bool placedInSecure = stack.PreferSecure && loadout.SecureGrid.GetCount(stack.ItemId) > secBefore;
                    addedStacks.Add(new OutpostLootStackSpec(stack.ItemId, stack.Quantity, placedInSecure));
                }
                else
                {
                    SpawnOverflowLootBag(stack, overflowDropped, coordinator);
                    overflowStacks.Add(stack);
                    overflowDropped++;
                }
            }

            coordinator.NotifyOutpostChestOpenedOnHost(BuildingId, loot.Count, IsNightRaid);
            feedbackMessage = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(addedStacks, overflowStacks, itemsCfg.GetDisplayName);
            LastOpenedLootSummary = feedbackMessage;
            return true;
        }

        public bool TryOpenForRemoteClient(
            CoopRaidParticipantState participant,
            RaidGameCoordinator coordinator,
            out List<OutpostLootStackSpec> grantedLoot,
            out string feedbackMessage)
        {
            grantedLoot = new List<OutpostLootStackSpec>();
            if (!IsAuthority)
            {
                feedbackMessage = "Nur der Host kann die Truhe öffnen.";
                return false;
            }

            if (IsOpened)
            {
                feedbackMessage = "Diese Außenposten-Truhe ist bereits geöffnet.";
                return false;
            }

            if (participant == null || participant.Loadout == null)
            {
                feedbackMessage = "Spieler-Inventar nicht verfügbar.";
                return false;
            }

            Vector3 participantEyePos = new Vector3(
                participant.Position.X,
                participant.Position.Y + 1.52f,
                participant.Position.Z);
            if (!IsPlayerInRange(new Vector3(participant.Position.X, participant.Position.Y, participant.Position.Z)) ||
                !HasLineOfSight(participantEyePos))
            {
                feedbackMessage = "Kein freier Blick auf die Außenposten-Truhe.";
                return false;
            }

            string keyId = RaiderLootPlanner.OutpostKeyItemId;
            if (!HasItemInLoadout(participant.Loadout, keyId))
            {
                feedbackMessage = "Schlüssel benötigt: Besiege den Außenposten-Anführer.";
                return false;
            }

            if (!participant.Loadout.TryConsumeItemFromAnyContainer(keyId, 1))
            {
                feedbackMessage = "Schlüssel konnte nicht verwendet werden.";
                return false;
            }

            IsOpened = true;
            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            ApplyVisualState();

            RaidGameCoordinator coord = ResolveCoordinator();
            ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
            audio?.PlayChestUnlock(transform.position);

            ItemsAndLoadoutsConfig itemsCfg = coord != null && coord.Session != null
                ? coord.Session.Config
                : ItemsAndLoadoutsConfig.Default();
            List<OutpostLootStackSpec> rolledLoot = RaiderOutpostChestLootPlanner.RollChestLoot(SectorRiskTier, IsNightRaid, RaidSeed);
            var overflowStacks = new List<OutpostLootStackSpec>(rolledLoot.Count);
            int overflowDropped = 0;
            for (int i = 0; i < rolledLoot.Count; i++)
            {
                OutpostLootStackSpec stack = rolledLoot[i];
                bool isActiveAmmo = string.Equals(stack.ItemId, participant.Loadout.AmmoItemId, StringComparison.Ordinal);
                int bpBefore = isActiveAmmo ? participant.Loadout.BackpackGrid.GetCount(stack.ItemId) : 0;
                int secBefore = stack.PreferSecure ? participant.Loadout.SecureGrid.GetCount(stack.ItemId) : 0;

                if (participant.Loadout.TryAddFoundLoot(stack.ItemId, stack.Quantity, stack.PreferSecure))
                {
                    bool placedInSecure = stack.PreferSecure && participant.Loadout.SecureGrid.GetCount(stack.ItemId) > secBefore;
                    grantedLoot.Add(new OutpostLootStackSpec(stack.ItemId, stack.Quantity, placedInSecure));
                    if (isActiveAmmo)
                    {
                        int addedAmmo = participant.Loadout.BackpackGrid.GetCount(stack.ItemId) - bpBefore;
                        if (addedAmmo > 0)
                        {
                            coord?.ParticipantSystem?.UpdateAmmoAndSurvival(
                                participant.ClientId,
                                participant.AmmoInMag,
                                participant.AmmoReserve + addedAmmo,
                                participant.LegStamina,
                                participant.ArmStamina);
                        }
                    }
                }
                else
                {
                    SpawnOverflowLootBag(stack, overflowDropped, coord);
                    overflowStacks.Add(stack);
                    overflowDropped++;
                }
            }

            participant.SyncLegacySlotViews(coord?.WeaponCatalog);
            coord?.NotifyOutpostChestOpenedOnHost(BuildingId, rolledLoot.Count, IsNightRaid);
            feedbackMessage = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(grantedLoot, overflowStacks, itemsCfg.GetDisplayName);
            LastOpenedLootSummary = feedbackMessage;
            return true;
        }

        public void ApplyClientReplicatedOpenedState(bool opened)
        {
            bool newlyOpened = opened && !IsOpened;
            IsOpened = opened;
            ApplyVisualState();

            if (newlyOpened && !IsAuthority)
            {
                RaidGameCoordinator coord = ResolveCoordinator();
                ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                audio?.PlayChestUnlock(transform.position);
            }
        }

        private static bool HasItemInLoadout(ActiveRaidLoadout loadout, string itemId)
        {
            if (loadout == null || string.IsNullOrWhiteSpace(itemId))
            {
                return false;
            }

            return loadout.BackpackGrid.GetCount(itemId) > 0 || loadout.SecureGrid.GetCount(itemId) > 0;
        }

        private void SpawnOverflowLootBag(OutpostLootStackSpec stack, int overflowIndex, RaidGameCoordinator coordinator)
        {
            float sideOffset = (overflowIndex % 2 == 0 ? 0.35f : -0.35f) * (1f + (overflowIndex / 2) * 0.45f);
            float forwardOffset = 0.90f + (overflowIndex / 2) * 0.38f;
            Vector3 desired = transform.position + (transform.forward * forwardOffset) + (transform.right * sideOffset);
            float groundY = ResolveGroundY(desired);
            Vector3 dropPos = new Vector3(desired.x, groundY, desired.z);

            var bagGo = new GameObject($"OutpostChestOverflow_{overflowIndex}_{stack.ItemId}");
            bagGo.transform.SetPositionAndRotation(dropPos, Quaternion.Euler(0f, transform.eulerAngles.y + (overflowIndex * 37f), 0f));

            Renderer highlight = AttachLootBagVisual(bagGo.transform, dropPos);
            ItemsAndLoadoutsConfig itemsCfg = coordinator != null && coordinator.Session != null
                ? coordinator.Session.Config
                : ItemsAndLoadoutsConfig.Default();
            string displayName = itemsCfg.GetDisplayName(stack.ItemId);
            string label = stack.Quantity > 1
                ? $"{displayName} (x{stack.Quantity})"
                : displayName;

            LootContainerInteractable interactable = bagGo.AddComponent<LootContainerInteractable>();
            int dropId = coordinator != null ? coordinator.AllocateNextDynamicDropId() : 0;
            interactable.ConfigureRuntimeDrop(
                label,
                stack.ItemId,
                stack.Quantity,
                preferSecure: stack.PreferSecure,
                highlightRenderer: highlight,
                destroyOnLoot: true,
                dynamicDropId: dropId);
            interactable.SetIsRaiderLootBag(true);
            coordinator?.RegisterDynamicLootContainer(interactable);
            coordinator?.NotifyDynamicDropSpawnedOnHost();
        }

        private Renderer AttachLootBagVisual(Transform parent, Vector3 groundedWorldPos)
        {
            GameObject prefab = Resources.Load<GameObject>("Props/Prop_Raider_LootBag");
            if (prefab != null)
            {
                GameObject vis = Instantiate(prefab, parent, false);
                vis.name = "LootBagVisual";
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                Collider[] cols = vis.GetComponentsInChildren<Collider>(includeInactive: true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                    {
                        Destroy(cols[i]);
                    }
                }

                Renderer[] renderers = vis.GetComponentsInChildren<Renderer>(includeInactive: false);
                ZseRenderingLayers.ApplyRendererLayerMask(renderers, ZseRenderingLayers.EnvironmentMask);

                // Issue #204 guard: replace any missing/error/default-white untextured material on the overflow bag.
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    bool matChanged = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (IsLootBagMaterialMissingOrDefaultWhite(mats[m]))
                        {
                            EnsureFallbackMaterials();
                            if (_runtimeFallbackBagMat != null)
                            {
                                mats[m] = _runtimeFallbackBagMat;
                                matChanged = true;
                            }
                        }
                    }

                    if (matChanged)
                    {
                        r.sharedMaterials = mats;
                    }
                }

                SeatFlushOnGround(vis.transform, renderers, groundedWorldPos.y + 0.004f);
                // Issue #204: Return null so LootContainerInteractable does NOT stamp a _BaseColor=white
                // MaterialPropertyBlock over Prop_Raider_LootBag (destroyOnLoot=true removes it on pickup).
                return null;
            }

            Debug.LogWarning("[RaiderOutpostChestInteractable] Missing 'Props/Prop_Raider_LootBag' resource; using procedural fallback.");
            BuildProceduralLootBagFallback(parent);
            return null;
        }

        private static bool IsLootBagMaterialMissingOrDefaultWhite(Material mat)
        {
            if (mat == null || mat.shader == null)
            {
                return true;
            }

            string shaderName = mat.shader.name;
            if (string.IsNullOrEmpty(shaderName) ||
                string.Equals(shaderName, "Hidden/InternalErrorShader", StringComparison.Ordinal))
            {
                return true;
            }

            Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            if (baseMap == null && mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                if (c.r > 0.90f && c.g > 0.90f && c.b > 0.90f)
                {
                    return true;
                }
            }

            return false;
        }

        private Renderer BuildProceduralLootBagFallback(Transform parent)
        {
            EnsureFallbackMaterials();

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "BagBody";
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body.transform.localScale = new Vector3(0.26f, 0.25f, 0.30f);
            StripCollider(body);
            Renderer bodyR = body.GetComponent<Renderer>();
            if (bodyR != null && _runtimeFallbackBagMat != null) bodyR.sharedMaterial = _runtimeFallbackBagMat;

            for (int s = -1; s <= 1; s += 2)
            {
                var strap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                strap.name = s < 0 ? "Strap_L" : "Strap_R";
                strap.transform.SetParent(parent, false);
                strap.transform.localPosition = new Vector3(s * 0.12f, 0.14f, 0f);
                strap.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                strap.transform.localScale = new Vector3(0.275f, 0.018f, 0.315f);
                StripCollider(strap);
                Renderer strapR = strap.GetComponent<Renderer>();
                if (strapR != null && _runtimeFallbackStrapMat != null) strapR.sharedMaterial = _runtimeFallbackStrapMat;
            }

            var tag = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tag.name = "LootTag";
            tag.transform.SetParent(parent, false);
            tag.transform.localPosition = new Vector3(0f, 0.24f, 0.11f);
            tag.transform.localScale = new Vector3(0.08f, 0.05f, 0.05f);
            StripCollider(tag);
            Renderer tagR = tag.GetComponent<Renderer>();
            if (tagR != null && _runtimeFallbackAccentMat != null) tagR.sharedMaterial = _runtimeFallbackAccentMat;

            ZseRenderingLayers.ApplyRendererLayerMask(parent, ZseRenderingLayers.EnvironmentMask);
            return bodyR;
        }

        private void EnsureFallbackMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                return;
            }

            if (_runtimeFallbackBagMat == null)
            {
                _runtimeFallbackBagMat = new Material(urpLit);
                _runtimeFallbackBagMat.SetColor("_BaseColor", new Color(0.46f, 0.42f, 0.34f, 1f));
                _runtimeFallbackBagMat.SetFloat("_Smoothness", 0.18f);
            }

            if (_runtimeFallbackStrapMat == null)
            {
                _runtimeFallbackStrapMat = new Material(urpLit);
                _runtimeFallbackStrapMat.SetColor("_BaseColor", new Color(0.14f, 0.15f, 0.16f, 1f));
                _runtimeFallbackStrapMat.SetFloat("_Smoothness", 0.22f);
            }

            if (_runtimeFallbackAccentMat == null)
            {
                _runtimeFallbackAccentMat = new Material(urpLit);
                _runtimeFallbackAccentMat.SetColor("_BaseColor", ZseArtPalette.QuarantineAmber);
                _runtimeFallbackAccentMat.SetFloat("_Smoothness", 0.35f);
            }
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                Destroy(c);
            }
        }

        private float ResolveGroundY(Vector3 worldPos)
        {
            int hitCount = Physics.RaycastNonAlloc(
                worldPos + Vector3.up * 1.4f,
                Vector3.down,
                _groundHits,
                4.5f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _groundHits[i];
                if (h.collider == null || h.transform.IsChildOf(transform) || h.collider.isTrigger)
                {
                    continue;
                }

                if (h.collider.GetComponentInParent<ZombieEnemyController>() != null ||
                    h.collider.GetComponentInParent<RaiderEnemyController>() != null ||
                    h.collider.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            if (found)
            {
                return bestY;
            }

            Terrain activeTerrain = Terrain.activeTerrain;
            if (activeTerrain != null)
            {
                return activeTerrain.SampleHeight(worldPos) + activeTerrain.transform.position.y;
            }

            return transform.position.y;
        }

        private static void SeatFlushOnGround(Transform visual, Renderer[] renderers, float targetBottomY)
        {
            if (visual == null || renderers == null || renderers.Length == 0)
            {
                return;
            }

            bool hasBounds = false;
            Bounds combined = default;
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

            if (hasBounds)
            {
                visual.position += new Vector3(0f, targetBottomY - combined.min.y, 0f);
            }
        }

        private void ResolveVisualReferences()
        {
            if (_highlightRenderers == null || _highlightRenderers.Length == 0)
            {
                _highlightRenderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            }

            if (_lidTransform == null || _padlockTransform == null)
            {
                Transform[] children = GetComponentsInChildren<Transform>(includeInactive: true);

                if (_lidTransform == null)
                {
                    Transform fallbackLid = null;
                    for (int i = 0; i < children.Length; i++)
                    {
                        string n = children[i].name;
                        if (string.Equals(n, "ChestLid", StringComparison.OrdinalIgnoreCase))
                        {
                            _lidTransform = children[i];
                            break;
                        }

                        if (fallbackLid == null &&
                            (n.IndexOf("Lid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             n.IndexOf("Deckel", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            fallbackLid = children[i];
                        }
                    }

                    if (_lidTransform == null)
                    {
                        _lidTransform = fallbackLid;
                    }

                    if (_lidTransform != null)
                    {
                        _initialLidLocalRot = _lidTransform.localRotation;
                    }
                }

                if (_padlockTransform == null)
                {
                    Transform fallbackLock = null;
                    for (int i = 0; i < children.Length; i++)
                    {
                        string n = children[i].name;
                        if (string.Equals(n, "ChestPadlock", StringComparison.OrdinalIgnoreCase))
                        {
                            _padlockTransform = children[i];
                            break;
                        }

                        if (fallbackLock == null && n.IndexOf("Padlock", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            fallbackLock = children[i];
                        }
                    }

                    if (_padlockTransform == null)
                    {
                        _padlockTransform = fallbackLock;
                    }
                }
            }
        }

        private void ApplyVisualState()
        {
            if (_lidTransform != null)
            {
                _lidTransform.localRotation = IsOpened
                    ? _initialLidLocalRot * Quaternion.Euler(-58f, 0f, 0f)
                    : _initialLidLocalRot;
            }

            if (_padlockTransform != null)
            {
                _padlockTransform.gameObject.SetActive(!IsOpened);
            }

            if (_highlightRenderers == null || _highlightRenderers.Length == 0)
            {
                return;
            }

            for (int i = 0; i < _highlightRenderers.Length; i++)
            {
                Renderer r = _highlightRenderers[i];
                if (r == null)
                {
                    continue;
                }

                r.SetPropertyBlock(null);
            }
        }

        private RaidGameCoordinator ResolveCoordinator()
        {
            if (_cachedCoordinator == null)
            {
                _cachedCoordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            return _cachedCoordinator;
        }

        private void OnDestroy()
        {
            if (_runtimeFallbackBagMat != null) Destroy(_runtimeFallbackBagMat);
            if (_runtimeFallbackStrapMat != null) Destroy(_runtimeFallbackStrapMat);
            if (_runtimeFallbackAccentMat != null) Destroy(_runtimeFallbackAccentMat);
        }
    }
}
