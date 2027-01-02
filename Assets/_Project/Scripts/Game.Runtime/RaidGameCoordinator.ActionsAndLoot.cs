using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed partial class RaidGameCoordinator
    {
        private RaiderOutpostRuntime ResolveOutpostRuntime()
        {
            if (_largeMapRuntime == null)
            {
                _largeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            return _largeMapRuntime != null ? _largeMapRuntime.OutpostRuntime : null;
        }

        private bool PlayerHasOutpostKeyLocal()
        {
            return _session != null &&
                   _session.CurrentRaid != null &&
                   _session.CurrentRaid.GetTotalCount(RaiderLootPlanner.OutpostKeyItemId) > 0;
        }

        public RaiderTripwireInteractable FindNearestDisarmableTripwire(Vector3 playerPosition)
        {
            RaiderOutpostRuntime outpost = ResolveOutpostRuntime();
            if (outpost == null || outpost.Tripwires == null)
            {
                return null;
            }

            RaiderTripwireInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < outpost.Tripwires.Count; i++)
            {
                RaiderTripwireInteractable tw = outpost.Tripwires[i];
                if (tw == null || !tw.IsArmed || !tw.IsPlayerInDisarmRange(playerPosition))
                {
                    continue;
                }

                float dSq = (tw.transform.position - playerPosition).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = tw;
                }
            }

            return best;
        }

        public RaiderOutpostChestInteractable FindAvailableOutpostChest(Vector3 playerPosition)
        {
            Vector3 eyePos = ResolveEyePositionForInteraction(playerPosition, out Transform ignoredRoot);
            return FindAvailableOutpostChest(playerPosition, eyePos, ignoredRoot);
        }

        public RaiderOutpostChestInteractable FindAvailableOutpostChest(
            Vector3 playerPosition,
            Vector3 eyePosition,
            Transform ignoredPlayerRoot)
        {
            RaiderOutpostRuntime outpost = ResolveOutpostRuntime();
            if (outpost == null)
            {
                return null;
            }

            RaiderOutpostChestInteractable chest = outpost.OutpostChest;
            if (chest != null &&
                chest.IsLocked &&
                chest.IsPlayerInRange(playerPosition) &&
                chest.HasLineOfSight(eyePosition, ignoredPlayerRoot))
            {
                return chest;
            }

            return null;
        }

        private Vector3 ResolveLocalPlayerEyePosition()
        {
            if (_playerController == null)
            {
                return Vector3.zero;
            }

            Vector3 camLocal = _playerController.CurrentCameraTargetLocalPosition;
            if (camLocal.sqrMagnitude > 0.0001f)
            {
                return _playerController.transform.TransformPoint(camLocal);
            }

            return _playerController.FootWorldPosition + Vector3.up * 1.55f;
        }

        private Vector3 ResolveEyePositionForInteraction(Vector3 worldPosition, out Transform ignoredPlayerRoot)
        {
            ignoredPlayerRoot = null;
            if (_playerController != null)
            {
                Vector3 bodyPos = _playerController.transform.position;
                Vector3 footPos = _playerController.FootWorldPosition;
                if ((worldPosition - bodyPos).sqrMagnitude < 0.09f ||
                    (worldPosition - footPos).sqrMagnitude < 0.09f)
                {
                    ignoredPlayerRoot = _playerController.transform;
                    return ResolveLocalPlayerEyePosition();
                }
            }

            return worldPosition + Vector3.up * 0.52f;
        }

        private Vector3 ResolveEyePositionForClient(ulong clientId, Vector3 worldPosition)
        {
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                float dx = worldPosition.x - p.Position.X;
                float dz = worldPosition.z - p.Position.Z;
                if ((dx * dx) + (dz * dz) < 2.25f)
                {
                    return new Vector3(worldPosition.x, p.Position.Y + 1.52f, worldPosition.z);
                }
            }

            return worldPosition + Vector3.up * 0.52f;
        }

        private readonly HashSet<ulong> _participantsEnteredCombatOrLoot = new HashSet<ulong>();

        public void ApplyClientOutpostChestOpened(
            bool opened,
            IReadOnlyList<OutpostLootStackSpec> grantedLoot,
            string feedbackMessage)
        {
            if (IsAuthority)
            {
                return;
            }

            if (opened)
            {
                int overflowCount = 0;
                if (_session != null && _session.CurrentRaid != null)
                {
                    _session.TryConsumeRaidItem(RaiderLootPlanner.OutpostKeyItemId, 1);
                    if (grantedLoot != null)
                    {
                        for (int i = 0; i < grantedLoot.Count; i++)
                        {
                            OutpostLootStackSpec stack = grantedLoot[i];
                            if (!string.IsNullOrWhiteSpace(stack.ItemId) && stack.Quantity > 0)
                            {
                                bool added = _session.TryAddRaidLoot(stack.ItemId, stack.Quantity, stack.PreferSecure);
                                if (!added)
                                {
                                    added = _session.TryAddRaidLoot(stack.ItemId, stack.Quantity, !stack.PreferSecure);
                                }
                                if (!added)
                                {
                                    overflowCount++;
                                    DispatchWorldDropForPlayer(stack.ItemId, stack.Quantity, WeaponAttachmentFlags.None);
                                }
                            }
                        }
                    }
                }

                RaiderOutpostRuntime outpost = ResolveOutpostRuntime();
                if (outpost != null && outpost.OutpostChest != null)
                {
                    // BUG-5.7: ApplyClientReplicatedOpenedState already plays PlayChestUnlock once.
                    outpost.OutpostChest.ApplyClientReplicatedOpenedState(true);
                }
                else if (_playerController != null)
                {
                    _proceduralAudio?.PlayChestUnlock(_playerController.transform.position);
                }

                if (overflowCount > 0)
                {
                    ShowToast("Inventar voll — überschüssige Beute abgelegt!", 3.2f);
                }

                RefreshInventoryOverlay();
            }

            if (!string.IsNullOrEmpty(feedbackMessage))
            {
                if (opened)
                {
                    _inventoryOverlay?.SetFeedback(feedbackMessage);
                }

                ShowToast(feedbackMessage, opened ? 6.5f : 3.2f);
            }
        }

        public bool TryLootNearestContainer()
        {
            if (IsLootContainerPopupOpen && _activePopupContainer != null)
            {
                return TryTakeAllContainerItemsLocal(_activePopupContainer.ContainerSlotId);
            }

            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _playerController != null)
                {
                    Vector3 checkPos = _playerController.transform.position;
                    Vector3 eyePos = ResolveLocalPlayerEyePosition();
                    RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(checkPos);
                    if (nearTripwire != null)
                    {
                        _cachedNetAuth.RequestClientDisarmTripwireServerRpc(nearTripwire.TripwireIndex, _playerController.FootWorldPosition);
                        return true;
                    }

                    RaiderOutpostChestInteractable nearChest = FindAvailableOutpostChest(checkPos, eyePos, _playerController.transform);
                    if (nearChest != null)
                    {
                        _cachedNetAuth.RequestClientOpenOutpostChestServerRpc(_playerController.FootWorldPosition);
                        return true;
                    }

                    LootContainerInteractable nearLoot = FindNearestAvailableLoot(checkPos, eyePos, _playerController.transform);
                    if (nearLoot != null && nearLoot.IsSearchableContainer)
                    {
                        return TryStartOrOpenSearchableContainer(nearLoot);
                    }

                    // Always forward to Host so dynamically spawned world drops are resolved authoritatively;
                    // Host enforces full distance + wall Line-of-Sight validation in TryLootNearestContainerForClientOnHost.
                    _cachedNetAuth.RequestClientLootNearestServerRpc(_playerController.FootWorldPosition);
                }

                return false;
            }

            if (_playerController == null)
            {
                return false;
            }

            return TryLootNearestContainerAtPosition(_playerController.transform.position);
        }

        public bool TryLootNearestContainerAtPosition(Vector3 worldPosition)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            Vector3 eyePos = ResolveEyePositionForInteraction(worldPosition, out Transform ignoredRoot);

            RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(worldPosition);
            if (nearTripwire != null)
            {
                return nearTripwire.TryDisarmOnHost(this);
            }

            RaiderOutpostChestInteractable nearChest = FindAvailableOutpostChest(worldPosition, eyePos, ignoredRoot);
            if (nearChest != null)
            {
                bool opened = nearChest.TryOpenOnHost(this, out string feedbackMessage);
                if (!string.IsNullOrEmpty(feedbackMessage))
                {
                    if (opened)
                    {
                        _inventoryOverlay?.SetFeedback(feedbackMessage);
                    }

                    ShowToast(feedbackMessage, opened ? 6.5f : 3.2f);
                }

                RefreshRaidHud();
                RefreshInventoryOverlay();
                return opened;
            }

            LootContainerInteractable nearest = FindNearestAvailableLoot(worldPosition, eyePos, ignoredRoot);
            if (nearest == null)
            {
                return false;
            }

            if (nearest.IsSearchableContainer)
            {
                return TryStartOrOpenSearchableContainer(nearest);
            }

            if (!nearest.TryLoot(this))
            {
                return false;
            }

            // BUG-4.8: Immediately replicate static container looted state to connected Co-op clients.
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushEnemyAndLootSnapshot();
            }

            string itemName = _session.Config.GetDisplayName(nearest.ItemId);
            string modSuffix = nearest.Attachments != WeaponAttachmentFlags.None
                ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(nearest.Attachments)
                : string.Empty;
            string dest = nearest.PreferSecureContainer ? " (Secure)" : string.Empty;
            _proceduralAudio?.PlayLootPickup();
            ShowToast(string.Format(CultureInfo.InvariantCulture, "Gefunden: {0}{1} x{2}{3}", itemName, modSuffix, nearest.Quantity, dest), 2.5f);
            return true;
        }

        public bool TryLootNearestContainerForClientOnHost(
            ulong clientId,
            Vector3 worldPosition,
            out string itemId,
            out int quantity,
            out bool preferSecure)
        {
            return TryLootNearestContainerForClientOnHost(
                clientId,
                worldPosition,
                out itemId,
                out quantity,
                out preferSecure,
                out _);
        }

        public bool TryLootNearestContainerForClientOnHost(
            ulong clientId,
            Vector3 worldPosition,
            out string itemId,
            out int quantity,
            out bool preferSecure,
            out WeaponAttachmentFlags attachments)
        {
            itemId = string.Empty;
            quantity = 0;
            preferSecure = false;
            attachments = WeaponAttachmentFlags.None;
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            CoopRaidParticipantState p = null;
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out p) && !p.CanMoveAndAct)
            {
                return false;
            }

            // BUG-4.7: Lift client foot position by capsule center height (~1.08m) for vertical loot range parity with Host.
            Vector3 checkPos = worldPosition + (Vector3.up * 1.08f);
            Vector3 clientEyePos = ResolveEyePositionForClient(clientId, worldPosition);
            LootContainerInteractable nearest = FindNearestAvailableLoot(checkPos, clientEyePos, ignoredPlayerRoot: null, includeSearchable: false);
            if (nearest == null)
            {
                return false;
            }

            itemId = nearest.ItemId;
            quantity = nearest.Quantity;
            preferSecure = nearest.PreferSecureContainer;
            attachments = SanitizeDropAttachments(itemId, nearest.Attachments);

            // BUG-057 / A10-06: Snapshot loadout before adding loot so we roll back cleanly if TryConsumeForRemoteClient fails.
            List<GridPlacementSaveData> bpSnapshot = null;
            List<GridPlacementSaveData> secSnapshot = null;
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (p != null && p.Loadout != null)
            {
                bpSnapshot = p.Loadout.BackpackGrid.ExportPlacements();
                secSnapshot = p.Loadout.SecureGrid.ExportPlacements();
                if (!p.Loadout.TryAddFoundLoot(itemId, quantity, preferSecure, attachments))
                {
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        _cachedNetAuth.NotifyClientToastClientRpc(
                            "Rucksack voll!",
                            2.2f,
                            _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    }

                    return false;
                }
            }

            if (!nearest.TryConsumeForRemoteClient(this))
            {
                if (p != null && p.Loadout != null && bpSnapshot != null && secSnapshot != null)
                {
                    p.Loadout.BackpackGrid.ImportPlacements(bpSnapshot, null, iCfg);
                    p.Loadout.SecureGrid.ImportPlacements(secSnapshot, null, iCfg);
                }

                return false;
            }

            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem?.MarkParticipantEnteredCombatOrLoot(clientId);

            if (p != null && p.Loadout != null)
            {
                p.SyncLegacySlotViews(_weaponCatalog);
                if (string.Equals(itemId, p.Slot1AmmoItemId, StringComparison.Ordinal) ||
                    string.Equals(itemId, p.Slot2AmmoItemId, StringComparison.Ordinal) ||
                    string.Equals(itemId, p.Loadout.AmmoItemId, StringComparison.Ordinal))
                {
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    _cachedNetAuth?.PushAuthoritativeState();
                }
            }

            return true;
        }

        public void ApplyClientGrantedLootPickup(
            string itemId,
            int quantity,
            bool preferSecure,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (IsAuthority || _session == null || _session.CurrentRaid == null || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return;
            }

            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(itemId, attachments);
            bool added = _session.TryAddRaidLoot(itemId, quantity, preferSecure, effectiveAttachments);
            bool storedInAlt = false;
            if (!added && !preferSecure)
            {
                added = _session.TryAddRaidLoot(itemId, quantity, preferSecureContainer: true, effectiveAttachments);
                storedInAlt = added;
            }

            if (added)
            {
                string itemName = _session.Config.GetDisplayName(itemId);
                string modSuffix = effectiveAttachments != WeaponAttachmentFlags.None
                    ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(effectiveAttachments)
                    : string.Empty;
                string dest = (preferSecure || storedInAlt) ? " (Secure)" : string.Empty;
                _proceduralAudio?.PlayLootPickup();
                ShowToast(string.Format(CultureInfo.InvariantCulture, "Aufgehoben: {0}{1} x{2}{3}", itemName, modSuffix, quantity, dest), 2.5f);
                RefreshInventoryOverlay();
            }
            else
            {
                // BUG-4.3: Never silently delete loot if client grid drifted out of space — overflow-drop it!
                DispatchWorldDropForPlayer(itemId, quantity, effectiveAttachments);
                ShowToast("Inventar voll — Item als Drop abgelegt!", 2.8f);
            }
        }

        public void ApplyClientWeaponLoadoutSwapOnHost(
            ulong clientId,
            string meleeWeaponId,
            string firearmWeaponId,
            string ammoItemId,
            WeaponAttachmentFlags attachments,
            int totalAmmo,
            byte activeSlotIndex,
            bool previousWeaponPlacedInGrid = true)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            // A10-02: Reject legacy weapon swap while downed/dead/using item.
            if (!p.CanMoveAndAct || p.IsUsingItem)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponAttachmentFlags sanitizedNewAttachments = SanitizeDropAttachments(firearmWeaponId, attachments);
            byte normalizedSlot = activeSlotIndex == 1 ? (byte)1 : (byte)0;

            if (p.Loadout != null)
            {
                ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                string oldMeleeId = p.Loadout.HasMeleeWeapon ? p.Loadout.MeleeWeaponId : string.Empty;
                string oldFirearmId = p.Loadout.HasFirearm ? p.Loadout.FirearmWeaponId : string.Empty;
                WeaponAttachmentFlags oldFirearmAttachments = p.Loadout.HasFirearm ? p.Loadout.FirearmAttachments : WeaponAttachmentFlags.None;
                bool firearmChanged = !string.Equals(oldFirearmId, firearmWeaponId ?? string.Empty, StringComparison.Ordinal);
                bool meleeChanged = !string.Equals(oldMeleeId, meleeWeaponId ?? string.Empty, StringComparison.Ordinal);

                var tempBp = InventoryGrid.CreateUnlimitedList();
                var tempSec = InventoryGrid.CreateFixedEntryList(p.Loadout.SecureGrid.MaxEntries);
                tempBp.ImportPlacements(p.Loadout.BackpackGrid.ExportPlacements(), null, iCfg);
                tempSec.ImportPlacements(p.Loadout.SecureGrid.ExportPlacements(), null, iCfg);

                if (firearmChanged)
                {
                    if (!string.IsNullOrWhiteSpace(firearmWeaponId))
                    {
                        bool removedFromGrid =
                            tempBp.TryRemoveByItemIdWithAttachments(firearmWeaponId, 1, sanitizedNewAttachments, out WeaponAttachmentFlags removedMods) ||
                            tempSec.TryRemoveByItemIdWithAttachments(firearmWeaponId, 1, sanitizedNewAttachments, out removedMods);
                        if (!removedFromGrid)
                        {
                            // A10-02: Reject unowned weapon swap requests!
                            return;
                        }

                        sanitizedNewAttachments = SanitizeDropAttachments(firearmWeaponId, removedMods);
                    }

                    if (previousWeaponPlacedInGrid && !string.IsNullOrWhiteSpace(oldFirearmId))
                    {
                        if (!tempBp.TryAutoAdd(oldFirearmId, 1, iCfg, oldFirearmAttachments))
                        {
                            tempSec.TryAutoAdd(oldFirearmId, 1, iCfg, oldFirearmAttachments);
                        }
                    }
                }
                else if (meleeChanged)
                {
                    if (!string.IsNullOrWhiteSpace(meleeWeaponId))
                    {
                        bool removedMelee = tempBp.TryRemoveByItemId(meleeWeaponId, 1) ||
                                            tempSec.TryRemoveByItemId(meleeWeaponId, 1);
                        if (!removedMelee)
                        {
                            // A10-02: Reject unowned melee weapon swap requests!
                            return;
                        }
                    }

                    if (previousWeaponPlacedInGrid && !string.IsNullOrWhiteSpace(oldMeleeId))
                    {
                        if (!tempBp.TryAutoAdd(oldMeleeId, 1, iCfg))
                        {
                            tempSec.TryAutoAdd(oldMeleeId, 1, iCfg);
                        }
                    }
                }

                WeaponStatsSnapshot gunStats = wCfg.BuildWeaponStatsSnapshot(firearmWeaponId, sanitizedNewAttachments, p.ProgressionModifiers);
                string effectiveAmmoId = !string.IsNullOrWhiteSpace(gunStats.AmmoItemId)
                    ? gunStats.AmmoItemId
                    : (!string.IsNullOrWhiteSpace(ammoItemId) ? ammoItemId.Trim() : p.Loadout.AmmoItemId);
                int hostTotalAmmo = !string.IsNullOrWhiteSpace(effectiveAmmoId) ? tempBp.GetCount(effectiveAmmoId) : 0;
                int magCap = Math.Max(1, gunStats.MagazineCapacity);
                int inMag = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Min(hostTotalAmmo, magCap) : 0;
                int reserve = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Max(0, hostTotalAmmo - inMag) : 0;

                var updatedLoadout = new ActiveRaidLoadout(
                    meleeWeaponId,
                    firearmWeaponId,
                    p.Loadout.SecureContainer.MaxDistinctItems,
                    iCfg,
                    p.Loadout.BackpackGrid.Width,
                    p.Loadout.BackpackGrid.Height,
                    p.Loadout.SecureGrid.Width,
                    p.Loadout.SecureGrid.Height,
                    effectiveAmmoId,
                    sanitizedNewAttachments);
                updatedLoadout.BackpackGrid.ImportPlacements(tempBp.ExportPlacements(), null, iCfg);
                updatedLoadout.SecureGrid.ImportPlacements(tempSec.ExportPlacements(), null, iCfg);

                _participantSystem.ApplyParticipantLoadoutAndAmmo(
                    clientId,
                    p.DisplayName,
                    updatedLoadout,
                    inMag,
                    reserve,
                    normalizedSlot,
                    weaponCatalog: wCfg);
                _participantsEnteredCombatOrLoot.Add(clientId);
                _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);
            }
            else
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        public void ApplyClientDualSlotLoadoutUpdateOnHost(
            ulong clientId,
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Attachments,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Attachments,
            string activeAmmoItemId,
            int totalAmmo,
            byte activeSlotIndex,
            byte actionKind,
            int targetSlotIndex,
            bool toOrFromSecure,
            bool previousWeaponPlacedInGrid = true)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            string cleanS1 = string.IsNullOrWhiteSpace(slot1WeaponId) ? string.Empty : slot1WeaponId.Trim();
            string cleanS2 = string.IsNullOrWhiteSpace(slot2WeaponId) ? string.Empty : slot2WeaponId.Trim();
            WeaponAttachmentFlags sanS1 = SanitizeDropAttachments(cleanS1, slot1Attachments);
            WeaponAttachmentFlags sanS2 = SanitizeDropAttachments(cleanS2, slot2Attachments);
            byte normalizedSlot = activeSlotIndex <= 2 ? activeSlotIndex : (byte)0;

            if (p.Loadout == null || !p.CanMoveAndAct || p.IsUsingItem)
            {
                return;
            }

            bool validRequest = actionKind switch
            {
                0 => targetSlotIndex == 0 || targetSlotIndex == 1,
                1 => targetSlotIndex == 0 || targetSlotIndex == 1,
                2 => true,
                3 => targetSlotIndex == 0 || targetSlotIndex == 1,
                _ => false
            };
            if (!validRequest)
            {
                return;
            }

            var updated = ActiveRaidLoadout.CreateWithDualSlots(
                p.Loadout.Slot1WeaponId,
                p.Loadout.Slot1Attachments,
                p.Loadout.Slot2WeaponId,
                p.Loadout.Slot2Attachments,
                p.Loadout.SecureContainer.MaxDistinctItems,
                iCfg,
                p.Loadout.Slot1AmmoItemId,
                p.Loadout.Slot2AmmoItemId);
            updated.BackpackGrid.ImportPlacements(p.Loadout.BackpackGrid.ExportPlacements(), null, iCfg);
            updated.SecureGrid.ImportPlacements(p.Loadout.SecureGrid.ExportPlacements(), null, iCfg);

            string atomicDropWeaponId = string.Empty;
            WeaponAttachmentFlags atomicDropMods = WeaponAttachmentFlags.None;

            if (actionKind == 2)
            {
                // Swap Slot 1 <-> Slot 2
                if (!updated.TrySwapWeaponSlots(out _, wCfg))
                {
                    return;
                }
            }
            else if (actionKind == 1)
            {
                // Unequip target slot to Backpack or Secure Container (Host BackpackGrid is authoritative: never pass client totalAmmo).
                WeaponEquipSwapResult unequipRes = updated.TryUnequipWeaponSlotToGrid(targetSlotIndex, toOrFromSecure, currentTotalAmmoForFirearm: null, wCfg);
                if (!unequipRes.Succeeded)
                {
                    return;
                }
            }
            else if (actionKind == 3)
            {
                // A2-5: Atomically remove from exact slot and spawn 3D world drop on Host (zero double-delete).
                if (!updated.TryDropWeaponFromSlot(targetSlotIndex, out GridItemPlacement droppedSlotItem, currentTotalAmmoForFirearm: null, wCfg) ||
                    droppedSlotItem == null)
                {
                    return;
                }

                atomicDropWeaponId = droppedSlotItem.ItemId;
                atomicDropMods = SanitizeDropAttachments(atomicDropWeaponId, droppedSlotItem.Attachments);
            }
            else
            {
                // Equip target weapon from Host-owned Backpack/Secure into targetSlotIndex (reject unowned weapons/spoofed mods).
                string desiredId = targetSlotIndex == 0 ? cleanS1 : cleanS2;
                WeaponAttachmentFlags desiredAtt = targetSlotIndex == 0 ? sanS1 : sanS2;
                if (string.IsNullOrWhiteSpace(desiredId))
                {
                    return;
                }

                InventoryGrid srcGrid = toOrFromSecure ? updated.SecureGrid : updated.BackpackGrid;
                GridItemPlacement match = FindPlacementByItemAndMods(srcGrid, desiredId, desiredAtt);
                if (match == null)
                {
                    return;
                }

                WeaponEquipSwapResult equipRes = updated.TryEquipWeaponFromGridToSlot(
                    targetSlotIndex,
                    match.InstanceId,
                    toOrFromSecure,
                    wCfg,
                    out _,
                    currentTotalAmmoForPreviousFirearm: null,
                    allowOverflowPreviousWeaponDrop: !previousWeaponPlacedInGrid);
                if (!equipRes.Succeeded)
                {
                    return;
                }
            }

            byte clampedSlot;
            if (normalizedSlot == 0 && updated.HasSlot1Weapon)
            {
                clampedSlot = 0;
            }
            else if (normalizedSlot == 1 && updated.HasSlot2Weapon)
            {
                clampedSlot = 1;
            }
            else if (normalizedSlot == 2)
            {
                clampedSlot = 2;
            }
            else if (updated.HasSlot1Weapon)
            {
                clampedSlot = 0;
            }
            else if (updated.HasSlot2Weapon)
            {
                clampedSlot = 1;
            }
            else
            {
                clampedSlot = 2;
            }

            // Finding #3: Preserve Dual-Slot state, UsesLoadoutBackedAmmo, and both slots' ammo/fire modes.
            _participantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId,
                p.DisplayName,
                updated,
                clampedSlot,
                weaponCatalog: wCfg,
                isInitialRegistration: false);
            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (!string.IsNullOrWhiteSpace(atomicDropWeaponId))
            {
                Vector3 dropPos = new Vector3(p.PosX, p.PosY, p.PosZ);
                Vector3 dropFwd = Vector3.forward;
                if (_cachedNetAuth != null && _cachedNetAuth.ActiveRemoteAvatars.TryGetValue(clientId, out CoopRemotePlayerAvatar av) && av != null)
                {
                    dropFwd = av.transform.forward;
                }

                SpawnWorldDropItemOnHost(atomicDropWeaponId, 1, dropPos, dropFwd, atomicDropMods);
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushEnemyAndLootSnapshot();
                }
            }

            _cachedNetAuth?.PushAuthoritativeState();
        }

        public void ApplyClientInventoryTransferOnHost(
            ulong clientId,
            string itemId,
            int quantity,
            ushort attachmentFlags,
            bool fromSecure)
        {
            if (!IsAuthority || _participantSystem == null ||
                !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p) ||
                !p.CanMoveAndAct || p.IsUsingItem || p.Loadout == null ||
                string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }

            string trimmedId = itemId.Trim();
            InventoryGrid source = fromSecure ? p.Loadout.SecureGrid : p.Loadout.BackpackGrid;
            // Finding #2b: Prefer exact quantity match so post-split transfers move the exact requested stack!
            GridItemPlacement match = FindPlacementByItemAndMods(
                source,
                trimmedId,
                (WeaponAttachmentFlags)attachmentFlags,
                quantity);
            if (match == null)
            {
                return;
            }

            if (!p.Loadout.TryTransferBetweenGrids(match.InstanceId, fromSecure))
            {
                return;
            }

            // Finding #2a: Clamp matching firearm caliber magazine(s) against BackpackGrid immediately (#52 parity).
            _participantSystem.ReconcileParticipantAmmoWithBackpack(clientId, trimmedId, _weaponCatalog);
            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        public void ApplyClientInventorySplitOnHost(
            ulong clientId,
            string itemId,
            int splitAmount,
            bool inSecure,
            bool? targetInSecure = null)
        {
            if (!IsAuthority || _participantSystem == null ||
                !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p) ||
                !p.CanMoveAndAct || p.IsUsingItem || p.Loadout == null ||
                string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }

            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            InventoryGrid source = inSecure ? p.Loadout.SecureGrid : p.Loadout.BackpackGrid;
            GridItemPlacement match = null;
            string trimmed = itemId.Trim();
            for (int i = 0; i < source.Placements.Count; i++)
            {
                GridItemPlacement candidate = source.Placements[i];
                if (candidate != null &&
                    string.Equals(candidate.ItemId, trimmed, StringComparison.Ordinal) &&
                    candidate.Quantity >= 2)
                {
                    match = candidate;
                    break;
                }
            }

            if (match == null)
            {
                return;
            }

            int? explicitQty = splitAmount > 0 && splitAmount < match.Quantity ? splitAmount : (int?)null;
            bool destSecure = targetInSecure ?? inSecure;
            bool splitOk;
            if (destSecure != inSecure)
            {
                splitOk = p.Loadout.TrySplitInGrid(
                    inSecure,
                    match.InstanceId,
                    out _,
                    targetX: null,
                    targetY: null,
                    targetRotated: null,
                    targetInSecureContainer: destSecure,
                    explicitSplitQuantity: explicitQty);
            }
            else
            {
                splitOk = source.TrySplitStack(match.InstanceId, iCfg, out _, explicitSplitQuantity: explicitQty);
            }

            if (!splitOk)
            {
                return;
            }

            if (destSecure != inSecure)
            {
                _participantSystem.ReconcileParticipantAmmoWithBackpack(clientId, trimmed, _weaponCatalog);
            }

            p.SyncLegacySlotViews(_weaponCatalog);
            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        public void ApplyClientModifyWeaponAttachmentOnHost(
            ulong clientId,
            byte targetKind,
            string weaponPlacementId,
            string modItemId,
            bool attach,
            bool modInSecure,
            string targetWeaponId = "",
            WeaponAttachmentFlags targetPriorAttachments = WeaponAttachmentFlags.None)
        {
            if (!IsAuthority || _participantSystem == null || targetKind > 4 || string.IsNullOrWhiteSpace(modItemId))
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (_participantSystem.TryApplyClientModChangeAuthoritative(
                    clientId,
                    (RaidModWeaponTarget)targetKind,
                    weaponPlacementId ?? string.Empty,
                    modItemId.Trim(),
                    attach,
                    modInSecure,
                    wCfg,
                    iCfg,
                    out _,
                    targetWeaponId,
                    targetPriorAttachments))
            {
                _participantsEnteredCombatOrLoot.Add(clientId);
                _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
            }
        }

        private static GridItemPlacement FindPlacementByItemAndMods(
            InventoryGrid grid,
            string itemId,
            WeaponAttachmentFlags preferredAttachments,
            int preferredQuantity = -1)
        {
            if (grid == null || string.IsNullOrWhiteSpace(itemId))
            {
                return null;
            }

            GridItemPlacement bestSufficientModMatch = null;
            GridItemPlacement firstModMatch = null;
            GridItemPlacement fallback = null;
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p == null || !string.Equals(p.ItemId, itemId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (p.Attachments == preferredAttachments)
                {
                    if (preferredQuantity > 0 && p.Quantity == preferredQuantity)
                    {
                        return p;
                    }

                    if (preferredQuantity > 0 && p.Quantity >= preferredQuantity &&
                        (bestSufficientModMatch == null || p.Quantity < bestSufficientModMatch.Quantity))
                    {
                        bestSufficientModMatch = p;
                    }

                    firstModMatch ??= p;
                }

                fallback ??= p;
            }

            return bestSufficientModMatch ?? firstModMatch ?? fallback;
        }

        public void ApplyClientFirearmAttachmentsUpdateOnHost(
            ulong clientId,
            WeaponAttachmentFlags requestedAttachments,
            int reportedBackpackAmmoTotal)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            if (_participantSystem.TryApplyClientFirearmAttachmentsUpdate(
                    clientId,
                    requestedAttachments,
                    reportedBackpackAmmoTotal,
                    wCfg,
                    out _,
                    out _,
                    out _,
                    out _))
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
            }
        }

        private bool IsLocalPlayerDownedOrDead()
        {
            if (_combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.IsDead)
            {
                return true;
            }

            if (IsAuthority && _participantSystem != null)
            {
                CoopRaidParticipantState localP = _participantSystem.GetParticipant(LocalClientId);
                if (localP != null && localP.LifeState != PlayerLifeState.Alive)
                {
                    return true;
                }
            }
            else if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                    _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                    (PlayerLifeState)snap.LifeState != PlayerLifeState.Alive)
                {
                    return true;
                }
            }

            return false;
        }

        public RaidWeaponModdingActionResult RequestAttachRaidMod(
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            string modItemId,
            string preferredModInstanceId = null,
            bool? preferredModFromSecure = null)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "In-Raid-Modding ist nur während eines laufenden Raids verfügbar.",
                    string.Empty,
                    target,
                    targetWeaponInstanceId,
                    WeaponAttachmentFlags.None);
            }

            if (IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                string blockedMsg = IsLocalPlayerDownedOrDead()
                    ? "Am Boden oder gefallen — Modding nicht möglich."
                    : "Während der Gegenstandsnutzung nicht möglich.";
                _inventoryOverlay?.SetFeedback(blockedMsg);
                return new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    blockedMsg,
                    string.Empty,
                    target,
                    targetWeaponInstanceId,
                    WeaponAttachmentFlags.None);
            }

            if (target == RaidModWeaponTarget.EquippedFirearm ||
                target == RaidModWeaponTarget.EquippedSlot1 ||
                target == RaidModWeaponTarget.EquippedSlot2)
            {
                SyncAllLoadedFirearmAmmoToLoadout();
            }

            bool effectiveModInSecure = preferredModFromSecure ??
                (!string.IsNullOrWhiteSpace(modItemId) &&
                 _session.CurrentRaid.BackpackGrid.GetCount(modItemId) <= 0 &&
                 _session.CurrentRaid.SecureGrid.GetCount(modItemId) > 0);

            WeaponAttachmentFlags targetPriorAttachments = ResolveTargetWeaponPriorAttachments(
                _session.CurrentRaid,
                target,
                targetWeaponInstanceId);
            WeaponCatalogConfig wCfg = _weaponCatalog ?? _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            RaidWeaponModdingActionResult res = _session.TryAttachModInRaid(
                target,
                targetWeaponInstanceId,
                modItemId,
                _combatBridge != null ? _combatBridge.CombatState : null,
                _survival,
                IsLocalPlayerDownedOrDead(),
                preferredModInstanceId,
                preferredModFromSecure,
                wCfg);

            HandleRaidModdingResult(res, modItemId, isAttach: true, modInSecure: effectiveModInSecure, targetPriorAttachments);
            return res;
        }

        public RaidWeaponModdingActionResult RequestDetachRaidMod(
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            WeaponAttachmentFlags flag)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "In-Raid-Modding ist nur während eines laufenden Raids verfügbar.",
                    string.Empty,
                    target,
                    targetWeaponInstanceId,
                    WeaponAttachmentFlags.None);
            }

            if (IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                string blockedMsg = IsLocalPlayerDownedOrDead()
                    ? "Am Boden oder gefallen — Modding nicht möglich."
                    : "Während der Gegenstandsnutzung nicht möglich.";
                _inventoryOverlay?.SetFeedback(blockedMsg);
                return new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    blockedMsg,
                    string.Empty,
                    target,
                    targetWeaponInstanceId,
                    WeaponAttachmentFlags.None);
            }

            if (target == RaidModWeaponTarget.EquippedFirearm ||
                target == RaidModWeaponTarget.EquippedSlot1 ||
                target == RaidModWeaponTarget.EquippedSlot2)
            {
                SyncAllLoadedFirearmAmmoToLoadout();
            }

            WeaponAttachmentFlags targetPriorAttachments = ResolveTargetWeaponPriorAttachments(
                _session.CurrentRaid,
                target,
                targetWeaponInstanceId);
            WeaponCatalogConfig wCfg = _weaponCatalog ?? _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            string detachModItemId = wCfg.TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition attDef)
                ? attDef.ItemId
                : string.Empty;
            RaidWeaponModdingActionResult res = _session.TryDetachModInRaid(
                target,
                targetWeaponInstanceId,
                flag,
                _combatBridge != null ? _combatBridge.CombatState : null,
                _survival,
                IsLocalPlayerDownedOrDead(),
                wCfg);

            HandleRaidModdingResult(res, detachModItemId, isAttach: false, modInSecure: false, targetPriorAttachments);
            return res;
        }

        private static WeaponAttachmentFlags ResolveTargetWeaponPriorAttachments(
            ActiveRaidLoadout raid,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId)
        {
            if (raid == null)
            {
                return WeaponAttachmentFlags.None;
            }

            return target switch
            {
                RaidModWeaponTarget.EquippedSlot1 => raid.Slot1IsFirearm ? raid.Slot1Attachments : WeaponAttachmentFlags.None,
                RaidModWeaponTarget.EquippedSlot2 => raid.Slot2IsFirearm ? raid.Slot2Attachments : WeaponAttachmentFlags.None,
                RaidModWeaponTarget.EquippedFirearm => raid.HasFirearm ? raid.FirearmAttachments : WeaponAttachmentFlags.None,
                RaidModWeaponTarget.BackpackItem => raid.BackpackGrid.FindByInstanceId(targetWeaponInstanceId)?.Attachments ?? WeaponAttachmentFlags.None,
                RaidModWeaponTarget.SecureItem => raid.SecureGrid.FindByInstanceId(targetWeaponInstanceId)?.Attachments ?? WeaponAttachmentFlags.None,
                _ => WeaponAttachmentFlags.None
            };
        }

        private void HandleRaidModdingResult(
            RaidWeaponModdingActionResult res,
            string modItemId = "",
            bool isAttach = true,
            bool modInSecure = false,
            WeaponAttachmentFlags targetPriorAttachments = WeaponAttachmentFlags.None)
        {
            if (!res.Succeeded)
            {
                if (!string.IsNullOrEmpty(res.MessageDe))
                {
                    ShowToast(res.MessageDe, 2.2f);
                    _inventoryOverlay?.SetFeedback(res.MessageDe);
                }

                RefreshInventoryOverlay();
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            bool affectedEquippedSlot = res.AffectedActiveFirearm ||
                                        res.Target == RaidModWeaponTarget.EquippedSlot1 ||
                                        res.Target == RaidModWeaponTarget.EquippedSlot2 ||
                                        res.Target == RaidModWeaponTarget.EquippedFirearm;
            if (affectedEquippedSlot)
            {
                if (_combatBridge != null && _combatBridge.CombatState != null)
                {
                    int? explicitSlot = res.Target == RaidModWeaponTarget.EquippedSlot1
                        ? 0
                        : (res.Target == RaidModWeaponTarget.EquippedSlot2 ? 1 : (int?)null);
                    _combatBridge.CombatState.UpdateActiveFirearmAttachmentsInRaid(
                        _session.CurrentRaid,
                        wCfg,
                        out _,
                        out _,
                        explicitSlot);
                    _combatBridge.RefreshActiveFirearmAttachmentsAfterModding();
                }

                SyncTacticalLightToAtmosphere();

                if (IsAuthority)
                {
                    if (_participantSystem != null && _combatBridge != null && _combatBridge.CombatState != null)
                    {
                        // Finding #4a: Sync BOTH slots explicitly via RegisterOrUpdateParticipantDualSlots —
                        // NEVER overwrite Slot 1 with CurrentRaid.FirearmAttachments (which always returns Slot 2)!
                        ulong hostId = LocalClientId;
                        CoopRaidParticipantState hostP = _participantSystem.GetParticipant(hostId);
                        string hostName = hostP != null ? hostP.DisplayName : "Host";
                        byte activeHostSlot = (byte)Mathf.Clamp(_combatBridge.CombatState.ActiveSlotIndex, 0, 2);
                        _participantSystem.RegisterOrUpdateParticipantDualSlots(
                            hostId,
                            hostName,
                            _session.CurrentRaid,
                            activeHostSlot,
                            weaponCatalog: wCfg,
                            isInitialRegistration: false);
                        _participantSystem.UpdateAmmoAndSurvival(
                            hostId,
                            _combatBridge.CombatState.AmmoInMagazine,
                            _combatBridge.CombatState.AmmoInReserve,
                            _combatBridge.CombatState.CurrentMoveStamina,
                            _combatBridge.CombatState.CurrentCombatStamina);
                    }

                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    _cachedNetAuth?.PushAuthoritativeState();
                }
            }

            // A2-3 / A10-03 / Finding #4b: Clients forward ALL mod changes (incl. targetWeaponId & priorAttachments fallback for Host GUID matching).
            if (!IsAuthority && !string.IsNullOrWhiteSpace(modItemId))
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.RequestClientModifyWeaponAttachmentServerRpc(
                        (byte)res.Target,
                        res.TargetInstanceId ?? string.Empty,
                        modItemId,
                        isAttach,
                        modInSecure,
                        res.WeaponId ?? string.Empty,
                        (ushort)targetPriorAttachments);
                }
            }

            if (IsAuthority && _survival != null)
            {
                SurvivalTickResult r = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(r.MoveSpeedMultiplier);
            }

            _proceduralAudio?.PlayLootPickup();
            string feedback = res.MessageDe;
            if (res.MagOverflowRounds > 0)
            {
                feedback = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1} Schuss zurück in den Rucksack)",
                    feedback,
                    res.MagOverflowRounds);
            }

            if (res.ReloadCancelled)
            {
                feedback += " · Nachladen abgebrochen";
            }

            if (!string.IsNullOrEmpty(feedback))
            {
                ShowToast(feedback, 2.6f);
                _inventoryOverlay?.SetFeedback(feedback);
            }

            if (IsAuthority)
            {
                RefreshRaidHud();
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                RefreshClientRaidHudFromNetwork(_cachedNetAuth);
            }

            RefreshInventoryOverlay();
        }

        private void RefreshClientHudFromNetworkState()
        {
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                if (_playerController != null) _playerController.enabled = false;
                if (_combatBridge != null) _combatBridge.enabled = false;
                return;
            }

            if (_atmosphereController != null)
            {
                var replicatedTod = (RaidTimeOfDayPreset)_cachedNetAuth.TimeOfDayPreset.Value;
                if (_atmosphere != null && _atmosphere.TimeOfDay != replicatedTod)
                {
                    // BUG-6.2 / BUG-8.8 / MS2-02: Keep ProgressionModifiers & battery intact on late Night sync,
                    // and report resulting flashlight state immediately to Host.
                    _atmosphere.ResetForRaid(replicatedTod, preserveProgressionAndBattery: true);
                    _atmosphereController.ApplyPresetImmediate(replicatedTod);
                }
            }

            SyncClientFlashlightStateToHostIfChanged();

            // BUG-048: Keep client movement & gravity locked until authoritative SquadSpawnPosition is applied.
            if (!_cachedNetAuth.ClientHasAppliedSquadSpawn)
            {
                _cachedNetAuth.TryApplyClientSquadSpawnIfReady();
            }

            bool inRaid = (GameLoopPhase)_cachedNetAuth.LoopPhase.Value == GameLoopPhase.InRaid;
            if (!_cachedNetAuth.ClientHasAppliedSquadSpawn)
            {
                if (_playerController != null) _playerController.enabled = false;
                if (_combatBridge != null) _combatBridge.enabled = false;
                RefreshClientRaidHudFromNetwork(_cachedNetAuth);
                return;
            }

            if (!HasAppliedClientRaidInit)
            {
                Vector3 curPos = _playerController != null ? _playerController.transform.position : _cachedNetAuth.SquadSpawnPosition.Value;
                OnClientSquadSpawnApplied(curPos, _cachedNetAuth.SquadSpawnYawDegrees.Value);
            }

            if (_clientOutcomeRecorded)
            {
                if (_playerController != null)
                {
                    _playerController.enabled = false;
                    if (!_clientOutcomeCameraPoseApplied)
                    {
                        _clientOutcomeCameraPoseApplied = true;
                        _playerController.ApplyLifeStateCameraPose(
                            _session?.LastSummary?.Survived == true ? PlayerLifeState.Extracted : PlayerLifeState.Dead,
                            10f);
                    }
                }
                if (_combatBridge != null)
                {
                    _combatBridge.enabled = false;
                    _combatBridge.SetFirstPersonViewmodelsVisible(false);
                }

                EvaluateSpectatorLifecycleClient(_cachedNetAuth);
                bool hasActiveTeammates = HasActiveCoopTeammatesForClient();
                string waitHint = hasActiveTeammates
                    ? (_session?.LastSummary?.Survived == true
                        ? "EXTRAHIERT · Warte auf aktive Mitspieler … (Fortschritt gespeichert)"
                        : "GEFALLEN · Warte auf aktive Mitspieler … (Fortschritt gespeichert)")
                    : "Alle Mitspieler fertig · Stash & Profil aktualisiert";
                _hubOverlay?.SetCoopSpectateAvailability(hasActiveTeammates, waitHint);

                if (_clientViewingSpectatorInsteadOfSummary && !hasActiveTeammates)
                {
                    SwitchClientPostOutcomeToSummary();
                }

                if (_clientViewingSpectatorInsteadOfSummary)
                {
                    RefreshClientRaidHudFromNetwork(_cachedNetAuth);
                }
                else
                {
                    _raidHud?.SetHudVisible(false);
                    if (_hubOverlay != null && _session != null && !_hubOverlay.IsSummaryVisible)
                    {
                        _hubOverlay.SetSummaryTemporarilyHiddenForSpectator(false);
                        _hubOverlay.ApplySessionState(_session);
                    }

                    UnityEngine.Cursor.lockState = CursorLockMode.None;
                    UnityEngine.Cursor.visible = true;
                }

                return;
            }

            EvaluateSpectatorLifecycleClient(_cachedNetAuth);

            if (_raidCameraRig != null && !_spectatorState.IsSpectating)
            {
                if (_raidCameraRig.activeSelf != inRaid)
                {
                    _raidCameraRig.SetActive(inRaid);
                }
            }

            bool canMove = inRaid && !_spectatorState.IsSpectating;
            PlayerLifeState clientLifeState = PlayerLifeState.Alive;
            if (_cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                clientLifeState = (PlayerLifeState)snap.LifeState;
                canMove = canMove && clientLifeState.CanMoveAndAct();
            }

            bool modalOpen = IsAnyRaidModalOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing;
            if (_playerController != null)
            {
                _playerController.enabled = canMove && !modalOpen;
                // Issue #34: Drop first-person camera onto the ground while Downed/Dead!
                _playerController.ApplyLifeStateCameraPose(clientLifeState, Time.deltaTime);
            }
            if (_combatBridge != null)
            {
                _combatBridge.enabled = canMove && !modalOpen;
                _combatBridge.SetFirstPersonViewmodelsVisible(inRaid && clientLifeState == PlayerLifeState.Alive && !_spectatorState.IsSpectating);
            }

            RefreshClientRaidHudFromNetwork(_cachedNetAuth);
        }

        public void NotifyPlayerBitten(float infectionChance, EnemyArchetype sourceArchetype)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            BiteEventsReceived++;
            bool infectedTriggered = _infection != null && _infection.ApplyBiteDeterministic(infectionChance);
            bool bleedTriggered = _survival != null && _survival.ApplyBiteBleedDeterministic();

            if (infectedTriggered && bleedTriggered)
            {
                ShowToast("GEBISSEN! Infektion & BLUTUNG aktiv — [H] Gegenmittel · [B] Verband!", 3.8f);
            }
            else if (infectedTriggered)
            {
                ShowToast("GEBISSEN! Infektion aktiv — nutze [H] Gegenmittel oder extrahiere!", 3.5f);
            }
            else if (bleedTriggered)
            {
                ShowToast("BLUTUNG! Nutze [B] Verband oder [Tab] Inventar!", 3.2f);
            }

            if (_infection != null && _infection.IsZombified)
            {
                RequestCompleteDeath(RaidOutcome.DiedZombified);
                return;
            }

            if (infectedTriggered || bleedTriggered)
            {
                RefreshRaidHud();
            }

            PlayerBitten?.Invoke(infectionChance, sourceArchetype);
        }

        public bool RequestUseAntidote()
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            // BUG-053: Co-op clients route [H] / HUD antidote button through host-authoritative RequestUseRaidItem.
            if (!IsAuthority)
            {
                return RequestUseRaidItem(_session.Config.AntidoteItemId).Succeeded;
            }

            if (_infection == null)
            {
                return false;
            }

            if (!_infection.TryUseAntidote(_session))
            {
                return false;
            }

            ShowToast("Gegenmittel injiziert — Infektion geheilt!", 3.0f);
            RefreshRaidHud();
            return true;
        }

        public bool TickInfection(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _infection == null)
            {
                return false;
            }

            if (_infection.Tick(deltaSeconds))
            {
                RequestCompleteDeath(RaidOutcome.DiedZombified);
                return true;
            }

            return false;
        }

        public bool TickSurvival(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _survival == null)
            {
                return false;
            }

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            SurvivalTickResult res = _survival.Tick(deltaSeconds, _session, combat, _infection);
            _playerController?.SetMoveSpeedMultiplier(res.MoveSpeedMultiplier);

            if (res.CompletedItemUse)
            {
                ResolveAmbientAndFoleyController()?.NotifyItemUseCompleted();
                if (!string.IsNullOrEmpty(res.CompletedFeedbackDe))
                {
                    ShowToast(res.CompletedFeedbackDe, 2.8f);
                    _inventoryOverlay?.SetFeedback(res.CompletedFeedbackDe);
                    if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
                    {
                        RefreshInventoryOverlay();
                    }
                }
            }

            if (res.BleedDamageApplied > 0 && combat != null && combat.IsDead)
            {
                // BUG-7.1 / BUG-7.4: In Co-op with living teammates, route Host bleedout death through Downed instead of instant summary.
                if (_participantSystem != null && !_participantSystem.IsSoloSession)
                {
                    ulong hostId = LocalClientId;
                    CoopDamageResult dmgRes = _participantSystem.ApplyDamage(hostId, 9999f, causesBleed: false, causesInfection: false);
                    SyncHostDamageOutcomeToLocalCombat(dmgRes);
                    HandlePostDamageSquadOutcomes(hostId, dmgRes);
                    return dmgRes.TriggeredSquadWipe;
                }

                RequestCompleteDeath(RaidOutcome.Died);
                return true;
            }

            return false;
        }

        public void ToggleInventoryOverlay()
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            bool next = _inventoryOverlay == null || !_inventoryOverlay.IsOpen;
            SetInventoryOverlayOpen(next);
        }

        public void SetInventoryOverlayOpen(bool open)
        {
            bool effectiveOpen = open && _session != null && _session.Phase == GameLoopPhase.InRaid && !IsLocalPlayerDownedOrDead();
            if (effectiveOpen && _isHoldingRevive)
            {
                StopLocalReviveHold();
            }
            if (effectiveOpen && IsOptionsModalOpen)
            {
                _optionsModal.Close(notify: false);
            }
            if (effectiveOpen)
            {
                CancelActiveLootSearch(silent: true);
                CloseLootContainerPopup(syncCursor: false);
            }

            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.SetOpen(effectiveOpen);
                if (effectiveOpen)
                {
                    if (IsAuthority && _combatBridge != null && _session.CurrentRaid != null)
                    {
                        _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, GetActiveRaidAmmoItemId());
                    }

                    if (_survival != null && _session.CurrentRaid != null)
                    {
                        _survival.UpdateCarryWeight(_session.CurrentRaid.ComputeTotalCarriedWeightKg(_session.Config, _weaponCatalog ?? _session.WeaponCatalog));
                    }

                    RefreshInventoryOverlay();
                }
            }

            bool anyModalOpen = IsAnyRaidModalOpen;
            _playerController?.SetInventoryOverlayOpen(anyModalOpen);
            _raidHud?.SetCrosshairSuppressed(_spectatorState.IsSpectating || anyModalOpen);
        }

        public void SetOptionsModalOpen(bool open, bool directToOptions = false)
        {
            if (_optionsModal == null)
            {
                _optionsModal = FindAnyObjectByType<OptionsModalController>();
                if (_optionsModal != null)
                {
                    _optionsModal.DisplayModeSelected -= HandleRaidOptionsDisplayModeSelected;
                    _optionsModal.DisplayModeSelected += HandleRaidOptionsDisplayModeSelected;
                    _optionsModal.SettingsChanged -= HandleRaidOptionsSettingsChanged;
                    _optionsModal.SettingsChanged += HandleRaidOptionsSettingsChanged;
                    _optionsModal.Closed -= HandleRaidOptionsClosed;
                    _optionsModal.Closed += HandleRaidOptionsClosed;
                    _optionsModal.QuitGameRequested -= HandleRaidOptionsQuitGameRequested;
                    _optionsModal.QuitGameRequested += HandleRaidOptionsQuitGameRequested;
                    _optionsModal.UiClickFeedbackRequested -= HandleUiClickFeedback;
                    _optionsModal.UiClickFeedbackRequested += HandleUiClickFeedback;
                    _optionsModal.UiConfirmFeedbackRequested -= HandleUiConfirmFeedback;
                    _optionsModal.UiConfirmFeedbackRequested += HandleUiConfirmFeedback;
                    _optionsModal.UiErrorFeedbackRequested -= HandleUiErrorFeedback;
                    _optionsModal.UiErrorFeedbackRequested += HandleUiErrorFeedback;
                }
            }

            bool canOpenInRaid = !IsAuthority || (_session != null && _session.Phase == GameLoopPhase.InRaid);
            bool effectiveOpen = open && canOpenInRaid && _optionsModal != null;

            if (effectiveOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                CancelActiveLootSearch(silent: true);
                CloseLootContainerPopup(syncCursor: false);

                if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
                {
                    _inventoryOverlay.SetOpen(false);
                }

                GameSettingsState settings = ResolveCurrentGameSettings();
                if (directToOptions)
                {
                    _optionsModal.OpenOptions(settings, openedFromRaid: true);
                }
                else
                {
                    _optionsModal.OpenRaidPauseMenu(settings);
                }
            }
            else if (_optionsModal != null && _optionsModal.IsOpen)
            {
                _optionsModal.Close(notify: false);
            }

            bool anyModalOpen = IsAnyRaidModalOpen;
            _playerController?.SetInventoryOverlayOpen(anyModalOpen);
            _raidHud?.SetCrosshairSuppressed(_spectatorState.IsSpectating || anyModalOpen);
        }

        private GameSettingsState ResolveCurrentGameSettings()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.InitializeIfNeeded();
                return app.GameSettings;
            }

            var fallbackStore = new GameSettingsStore();
            return fallbackStore.Load();
        }

        private void HandleRaidOptionsDisplayModeSelected(GameDisplayMode mode)
        {
            ZseGameApp app = ZseGameApp.Instance;
            GameSettingsState updated;
            if (app != null)
            {
                app.InitializeIfNeeded();
                app.SetDisplayMode(mode);
                updated = app.GameSettings;
            }
            else
            {
                var fallbackStore = new GameSettingsStore();
                updated = fallbackStore.Load();
                updated.DisplayMode = mode;
                fallbackStore.Save(updated);
                DisplaySettingsApplier.Apply(updated);
            }

            if (_optionsModal != null)
            {
                string status = mode == GameDisplayMode.Windowed
                    ? "Fenstermodus übernommen und gespeichert."
                    : (mode == GameDisplayMode.ExclusiveFullscreen
                        ? "Exklusives Vollbild übernommen und gespeichert."
                        : "Vollbild (Randlos) übernommen und gespeichert.");
                _optionsModal.ApplySettingsState(updated, status);
            }
        }

        private void HandleRaidOptionsSettingsChanged(GameSettingsState updated, string statusMessage)
        {
            ZseGameApp app = ZseGameApp.Instance;
            GameSettingsState saved;
            if (app != null)
            {
                app.InitializeIfNeeded();
                app.ApplyAndSaveGameSettings(updated);
                saved = app.GameSettings;
            }
            else
            {
                saved = updated != null ? updated.Clone() : GameSettingsState.CreateDefault();
                saved.Normalize();
                try
                {
                    var fallbackStore = new GameSettingsStore();
                    fallbackStore.Save(saved);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ZSE] Failed to persist fallback raid settings: {ex.Message}");
                }
                DisplaySettingsApplier.Apply(saved);
                AudioSettingsApplier.Apply(saved);
                _proceduralAudio?.ApplyAudioSettings(saved);
                _playerController?.ApplyControlsAndGameplaySettings(saved);
                _combatBridge?.ApplyGameplayAndDisplaySettings(saved);
                _raidHud?.ApplySettings(saved);
            }

            if (_optionsModal != null)
            {
                _optionsModal.ApplySettingsState(saved, statusMessage);
            }
        }

        private void HandleRaidOptionsClosed()
        {
            bool anyModalOpen = IsAnyRaidModalOpen;
            _playerController?.SetInventoryOverlayOpen(anyModalOpen);
            _raidHud?.SetCrosshairSuppressed(_spectatorState.IsSpectating || anyModalOpen);
        }

        private void HandleRaidOptionsQuitGameRequested()
        {
            // R4-03 / CR-10 / MS1-08: Never quit mid-raid without finalizing first — preserve Secure Container items,
            // pending host exfil, Host kill/sector XP (even with living teammates), and Client death-safe contracts!
            if (_hostPendingFinishRecorded)
            {
                CompletePendingHostFinishIntoSummary();
            }
            else if (IsAuthority && _session != null && _session.Phase == GameLoopPhase.InRaid && _session.CurrentRaid != null)
            {
                RequestCompleteDeath(RaidOutcome.DiedMia);
                if (_hostPendingFinishRecorded && _session.Phase == GameLoopPhase.InRaid)
                {
                    CompletePendingHostFinishIntoSummary();
                }
            }
            else if (!IsAuthority && !_clientOutcomeRecorded && _session != null && _session.Phase == GameLoopPhase.InRaid && _session.CurrentRaid != null)
            {
                float sectorXpMul = ResolveActiveSectorXpMultiplier();
                bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: false, isNightRaid: isNightRaid);
                _session.CompleteDeath(
                    RaidOutcome.DiedMia,
                    _currentRaidElapsedSeconds,
                    _currentRaidKills,
                    0,
                    0,
                    0,
                    sectorXpMul,
                    contractSummaries);
                _clientOutcomeRecorded = true;
                if (_usingPersistentGameApp && ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.RecordRaidCompletedAndSave();
                }
            }

            if (ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RequestQuitApplication();
            }
            else
            {
                Application.Quit();
            }
        }

        public ItemUseResult RequestUseRaidItem(
            string itemId,
            string instanceId = null,
            bool fromSecureContainer = false,
            bool completeImmediately = false)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _survival == null)
            {
                return new ItemUseResult(false, false, itemId, "Nur im laufenden Raid nutzbar.");
            }

            if (IsLocalPlayerDownedOrDead())
            {
                return new ItemUseResult(false, false, itemId, "Am Boden oder gefallen — Gegenstände nicht nutzbar.");
            }

            if (!IsAuthority)
            {
                if (_session.CurrentRaid == null || string.IsNullOrWhiteSpace(itemId))
                {
                    return new ItemUseResult(false, false, itemId, "Gegenstand nicht verfügbar.");
                }

                // BUG-053: Verify locally that item exists before RPC, but NEVER delete optimistically until Host confirms!
                if (!string.IsNullOrWhiteSpace(instanceId))
                {
                    InventoryGrid grid = fromSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
                    GridItemPlacement placed = grid.FindByInstanceId(instanceId);
                    if (placed == null || !string.Equals(placed.ItemId, itemId, StringComparison.Ordinal))
                    {
                        string missingMsg = "Gegenstand nicht mehr im Slot.";
                        ShowToast(missingMsg, 2.0f);
                        _inventoryOverlay?.SetFeedback(missingMsg);
                        return new ItemUseResult(false, false, itemId, missingMsg);
                    }
                }
                else if (_session.CurrentRaid.GetTotalCount(itemId) <= 0)
                {
                    string itemName = _session.Config.GetDisplayName(itemId);
                    string missingMsg = $"Kein {itemName} im Inventar.";
                    ShowToast(missingMsg, 2.0f);
                    _inventoryOverlay?.SetFeedback(missingMsg);
                    return new ItemUseResult(false, false, itemId, missingMsg);
                }

                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.RequestClientUseItemServerRpc(itemId, instanceId ?? string.Empty, fromSecureContainer);
                    return new ItemUseResult(true, true, itemId, string.Empty);
                }

                return new ItemUseResult(false, false, itemId, "Keine Verbindung zum Host.");
            }

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            ItemUseResult result = _survival.TryUseItem(_session, combat, _infection, itemId, instanceId, fromSecureContainer, completeImmediately);
            if (!string.IsNullOrEmpty(result.FeedbackDe))
            {
                ShowToast(result.FeedbackDe, 2.5f);
                _inventoryOverlay?.SetFeedback(result.FeedbackDe);
            }

            RefreshRaidHud();
            RefreshInventoryOverlay();
            return result;
        }

        private void SyncAllLoadedFirearmAmmoToLoadout()
        {
            if (_combatBridge == null || _session == null || _session.CurrentRaid == null)
            {
                return;
            }

            ActiveRaidLoadout raid = _session.CurrentRaid;
            if (raid.IsSlotFirearm(0))
            {
                string ammo0 = raid.GetAmmoItemIdInSlot(0);
                if (!string.IsNullOrWhiteSpace(ammo0))
                {
                    _combatBridge.SyncRemainingAmmoToLoadout(raid, ammo0);
                }
            }

            if (raid.IsSlotFirearm(1))
            {
                string ammo1 = raid.GetAmmoItemIdInSlot(1);
                if (!string.IsNullOrWhiteSpace(ammo1) &&
                    !string.Equals(ammo1, raid.GetAmmoItemIdInSlot(0), StringComparison.Ordinal))
                {
                    _combatBridge.SyncRemainingAmmoToLoadout(raid, ammo1);
                }
            }
        }

        private byte ResolveCurrentCombatSlotIndexForRpc()
        {
            if (_combatBridge == null || _combatBridge.CombatState == null)
            {
                return 0;
            }

            // MS1-03: Send physical dual-slot index (0=Slot1, 1=Slot2, 2=Unarmed), never weapon category enum.
            return (byte)Mathf.Clamp(_combatBridge.CombatState.ActiveSlotIndex, 0, 2);
        }

        private void PushDualSlotStateAfterChange(
            byte actionKind,
            int targetSlotIndex,
            bool toOrFromSecure,
            bool previousWeaponPlacedInGrid,
            string feedbackDe,
            bool succeeded = true)
        {
            if (!succeeded)
            {
                if (!string.IsNullOrEmpty(feedbackDe))
                {
                    ShowToast(feedbackDe, 2.2f);
                    _inventoryOverlay?.SetFeedback(feedbackDe);
                }

                RefreshInventoryOverlay();
                return;
            }

            SyncTacticalLightToAtmosphere();

            if (IsAuthority && _survival != null)
            {
                SurvivalTickResult r = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(r.MoveSpeedMultiplier);
            }
            else if (!IsAuthority && _session != null && _session.CurrentRaid != null)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    ActiveRaidLoadout raid = _session.CurrentRaid;
                    int newTotalAmmo = _combatBridge != null && _combatBridge.CombatState != null && raid.HasFirearm
                        ? _combatBridge.CombatState.GetTotalAmmoForCaliber(raid.AmmoItemId)
                        : 0;
                    _cachedNetAuth.RequestClientUpdateDualWeaponSlotsServerRpc(
                        raid.Slot1WeaponId,
                        (ushort)raid.Slot1Attachments,
                        raid.Slot2WeaponId,
                        (ushort)raid.Slot2Attachments,
                        raid.AmmoItemId,
                        newTotalAmmo,
                        ResolveCurrentCombatSlotIndexForRpc(),
                        actionKind,
                        targetSlotIndex,
                        toOrFromSecure,
                        previousWeaponPlacedInGrid);
                }
            }

            _proceduralAudio?.PlayLootPickup();
            if (!string.IsNullOrEmpty(feedbackDe))
            {
                ShowToast(feedbackDe, 2.6f);
                _inventoryOverlay?.SetFeedback(feedbackDe);
            }

            if (IsAuthority)
            {
                RefreshRaidHud();
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                RefreshClientRaidHudFromNetwork(_cachedNetAuth);
            }

            RefreshInventoryOverlay();
        }

        public WeaponEquipSwapResult RequestEquipRaidWeapon(
            string instanceId,
            bool fromSecureContainer,
            bool allowOverflowDrop = true)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Aktion aktuell nicht möglich.");
            }

            SyncAllLoadedFirearmAmmoToLoadout();

            int? activeSlotHint = _combatBridge != null && _combatBridge.CombatState != null &&
                                  (_combatBridge.CombatState.ActiveSlotIndex == 0 || _combatBridge.CombatState.ActiveSlotIndex == 1)
                ? (int?)_combatBridge.CombatState.ActiveSlotIndex
                : null;
            int? prevTotalAmmo = null;
            if (_combatBridge != null && _combatBridge.CombatState != null)
            {
                string prevSlotAmmoId = _session.CurrentRaid.ResolveAutoEquipPreviousAmmoItemId(
                    instanceId,
                    fromSecureContainer,
                    activeSlotHint,
                    out _);
                if (!string.IsNullOrWhiteSpace(prevSlotAmmoId))
                {
                    prevTotalAmmo = _combatBridge.CombatState.GetTotalAmmoForCaliber(prevSlotAmmoId);
                }
            }

            WeaponEquipSwapResult swapRes = _session.TryEquipRaidWeapon(
                instanceId,
                fromSecureContainer,
                out GridItemPlacement overflowDrop,
                currentTotalAmmoForPreviousFirearm: prevTotalAmmo,
                allowOverflowPreviousWeaponDrop: allowOverflowDrop,
                preferredActiveSlotIndex: activeSlotHint);

            if (!swapRes.Succeeded)
            {
                PushDualSlotStateAfterChange(0, -1, fromSecureContainer, true, swapRes.FeedbackDe, succeeded: false);
                return swapRes;
            }

            // If previous weapon didn't fit in full backpack, drop it as a pickable World-Drop right in front of player (BUG-046, Issue #110: keep mods)!
            if (overflowDrop != null)
            {
                DispatchWorldDropForPlayer(overflowDrop.ItemId, overflowDrop.Quantity, overflowDrop.Attachments);
            }

            if (_combatBridge != null)
            {
                if (swapRes.SwappedSlotIndex == 0 || swapRes.SwappedSlotIndex == 1)
                {
                    _combatBridge.SwapWeaponInLoadoutSlot(_session.CurrentRaid, swapRes.SwappedSlotIndex, switchToSwappedSlot: true);
                }
                else
                {
                    _combatBridge.SwapActiveWeaponInRaid(_session.CurrentRaid, swapRes.SwappedSlot, switchToSwappedSlot: true);
                }
            }

            PushDualSlotStateAfterChange(
                actionKind: 0,
                targetSlotIndex: swapRes.SwappedSlotIndex,
                toOrFromSecure: fromSecureContainer,
                previousWeaponPlacedInGrid: swapRes.PreviousWeaponPlacedInGrid,
                feedbackDe: swapRes.FeedbackDe);
            return swapRes;
        }

        public WeaponEquipSwapResult RequestEquipRaidWeaponToSlot(
            int slotIndex,
            string instanceId,
            bool fromSecureContainer,
            bool allowOverflowDrop = true)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Aktion aktuell nicht möglich.");
            }

            SyncAllLoadedFirearmAmmoToLoadout();

            int? prevTotalAmmo = null;
            if (_combatBridge != null && _combatBridge.CombatState != null && _session.CurrentRaid.IsSlotFirearm(slotIndex))
            {
                string slotAmmo = _session.CurrentRaid.GetAmmoItemIdInSlot(slotIndex);
                prevTotalAmmo = _combatBridge.CombatState.GetTotalAmmoForCaliber(slotAmmo);
            }

            WeaponEquipSwapResult swapRes = _session.TryEquipRaidWeaponToSlot(
                slotIndex,
                instanceId,
                fromSecureContainer,
                out GridItemPlacement overflowDrop,
                currentTotalAmmoForPreviousFirearm: prevTotalAmmo,
                allowOverflowPreviousWeaponDrop: allowOverflowDrop);

            if (!swapRes.Succeeded)
            {
                PushDualSlotStateAfterChange(0, slotIndex, fromSecureContainer, true, swapRes.FeedbackDe, succeeded: false);
                return swapRes;
            }

            if (overflowDrop != null)
            {
                DispatchWorldDropForPlayer(overflowDrop.ItemId, overflowDrop.Quantity, overflowDrop.Attachments);
            }

            if (_combatBridge != null)
            {
                _combatBridge.SwapWeaponInLoadoutSlot(_session.CurrentRaid, slotIndex, switchToSwappedSlot: true);
            }

            PushDualSlotStateAfterChange(
                actionKind: 0,
                targetSlotIndex: slotIndex,
                toOrFromSecure: fromSecureContainer,
                previousWeaponPlacedInGrid: swapRes.PreviousWeaponPlacedInGrid,
                feedbackDe: swapRes.FeedbackDe);
            return swapRes;
        }

        public WeaponEquipSwapResult RequestUnequipRaidWeaponSlot(
            int slotIndex,
            bool toSecureContainer = false)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Aktion aktuell nicht möglich.");
            }

            SyncAllLoadedFirearmAmmoToLoadout();

            int? prevTotalAmmo = null;
            if (_combatBridge != null && _combatBridge.CombatState != null && _session.CurrentRaid.IsSlotFirearm(slotIndex))
            {
                string slotAmmo = _session.CurrentRaid.GetAmmoItemIdInSlot(slotIndex);
                prevTotalAmmo = _combatBridge.CombatState.GetTotalAmmoForCaliber(slotAmmo);
            }

            WeaponEquipSwapResult res = _session.TryUnequipRaidWeaponSlot(slotIndex, toSecureContainer, prevTotalAmmo);
            if (!res.Succeeded)
            {
                PushDualSlotStateAfterChange(1, slotIndex, toSecureContainer, false, res.FeedbackDe, succeeded: false);
                return res;
            }

            if (_combatBridge != null)
            {
                _combatBridge.SwapWeaponInLoadoutSlot(_session.CurrentRaid, slotIndex, switchToSwappedSlot: true);
            }

            PushDualSlotStateAfterChange(
                actionKind: 1,
                targetSlotIndex: slotIndex,
                toOrFromSecure: toSecureContainer,
                previousWeaponPlacedInGrid: true,
                feedbackDe: res.FeedbackDe);
            return res;
        }

        public bool RequestSwapRaidWeaponSlots()
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            SyncAllLoadedFirearmAmmoToLoadout();
            if (!_session.TrySwapRaidWeaponSlots(out string feedbackDe))
            {
                PushDualSlotStateAfterChange(2, -1, false, true, feedbackDe, succeeded: false);
                return false;
            }

            if (_combatBridge != null)
            {
                _combatBridge.SwapWeaponSlots(_session.CurrentRaid, followActiveWeapon: true);
            }

            PushDualSlotStateAfterChange(
                actionKind: 2,
                targetSlotIndex: -1,
                toOrFromSecure: false,
                previousWeaponPlacedInGrid: true,
                feedbackDe: feedbackDe);
            return true;
        }

        public bool RequestDropEquippedRaidWeaponSlot(int slotIndex)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            SyncAllLoadedFirearmAmmoToLoadout();
            int? prevTotalAmmo = null;
            if (_combatBridge != null && _combatBridge.CombatState != null && _session.CurrentRaid.IsSlotFirearm(slotIndex))
            {
                string slotAmmo = _session.CurrentRaid.GetAmmoItemIdInSlot(slotIndex);
                prevTotalAmmo = _combatBridge.CombatState.GetTotalAmmoForCaliber(slotAmmo);
            }

            if (!_session.TryDropEquippedRaidWeaponSlot(slotIndex, out GridItemPlacement dropped, prevTotalAmmo) || dropped == null)
            {
                return false;
            }

            WeaponAttachmentFlags droppedAttachments = SanitizeDropAttachments(dropped.ItemId, dropped.Attachments);
            if (IsAuthority)
            {
                DispatchWorldDropForPlayer(dropped.ItemId, dropped.Quantity, droppedAttachments);
            }

            if (_combatBridge != null)
            {
                _combatBridge.SwapWeaponInLoadoutSlot(_session.CurrentRaid, slotIndex, switchToSwappedSlot: true);
            }

            string name = _session.Config.GetDisplayName(dropped.ItemId);
            string modSuffix = droppedAttachments != WeaponAttachmentFlags.None
                ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(droppedAttachments)
                : string.Empty;
            string msg = string.Format(CultureInfo.InvariantCulture, "Abgelegt: {0}{1} ([E] zum Aufheben)", name, modSuffix);
            PushDualSlotStateAfterChange(
                actionKind: 3,
                targetSlotIndex: slotIndex,
                toOrFromSecure: false,
                previousWeaponPlacedInGrid: false,
                feedbackDe: msg);
            return true;
        }

        public bool RequestRotateRaidItem(bool inSecureContainer, string instanceId)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            bool rotated = _session.TryRotateRaidItem(inSecureContainer, instanceId);
            _inventoryOverlay?.SetFeedback(rotated ? "Gegenstand gedreht." : "Kein Platz zum Drehen an dieser Position.");
            RefreshInventoryOverlay();
            return rotated;
        }

        public bool RequestMoveRaidItem(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            bool moved = _session.TryMoveRaidItem(inSecureContainer, instanceId, targetX, targetY, targetRotated);
            if (!moved)
            {
                _inventoryOverlay?.SetFeedback("Zielzellen sind belegt oder außerhalb des Rasters.");
            }
            else
            {
                _inventoryOverlay?.SetFeedback(string.Empty);
            }

            RefreshInventoryOverlay();
            return moved;
        }

        private static bool IsEquippedFirearmCaliber(ActiveRaidLoadout raid, string itemId)
        {
            if (raid == null || string.IsNullOrWhiteSpace(itemId))
            {
                return false;
            }

            string normalized = itemId.Trim();
            if (raid.Slot1IsFirearm && string.Equals(raid.Slot1AmmoItemId, normalized, StringComparison.Ordinal))
            {
                return true;
            }

            if (raid.Slot2IsFirearm && string.Equals(raid.Slot2AmmoItemId, normalized, StringComparison.Ordinal))
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(raid.AmmoItemId) &&
                   string.Equals(raid.AmmoItemId, normalized, StringComparison.Ordinal);
        }

        public bool RequestTransferRaidItem(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            InventoryGrid sourceGrid = fromSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement movingItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsEquippedAmmo = _combatBridge != null &&
                                       movingItem != null &&
                                       IsEquippedFirearmCaliber(_session.CurrentRaid, movingItem.ItemId);
            if (affectsEquippedAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, movingItem.ItemId);
            }

            if (!fromSecureContainer &&
                movingItem != null &&
                _session.Config.TryGetItem(movingItem.ItemId, out ItemDefinition moveDef) &&
                moveDef.IsRaidOnlyItem)
            {
                _inventoryOverlay?.SetFeedback("Nur In-Raid — kann nicht im Secure Container verstaut werden!");
                RefreshInventoryOverlay();
                return false;
            }

            bool moved = _session.TryTransferRaidItem(instanceId, fromSecureContainer, targetX, targetY, targetRotated);
            if (moved && !IsAuthority && movingItem != null)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.RequestClientInventoryTransferServerRpc(
                        movingItem.ItemId,
                        movingItem.Quantity,
                        (ushort)movingItem.Attachments,
                        fromSecureContainer);
                }
            }
            if (moved && affectsEquippedAmmo && movingItem != null)
            {
                _combatBridge.ReconcileAllSlotsAmmoWithBackpack(_session.CurrentRaid, movingItem.ItemId);
            }

            string destName = fromSecureContainer ? "Rucksack" : "Secure Container";
            _inventoryOverlay?.SetFeedback(moved
                ? $"In {destName} verschoben."
                : $"Kein freier Platz im {destName}.");
            if (IsAuthority)
            {
                RefreshRaidHud();
            }
            RefreshInventoryOverlay();
            return moved;
        }

        public bool RequestDropRaidItem(string instanceId, bool fromSecureContainer)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            InventoryGrid sourceGrid = fromSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement droppingItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsEquippedAmmo = _combatBridge != null &&
                                       droppingItem != null &&
                                       IsEquippedFirearmCaliber(_session.CurrentRaid, droppingItem.ItemId);
            if (affectsEquippedAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, droppingItem.ItemId);
            }

            if (!_session.TryDropRaidItem(instanceId, fromSecureContainer, out GridItemPlacement dropped))
            {
                if (affectsEquippedAmmo)
                {
                    RefreshInventoryOverlay();
                }

                return false;
            }

            string name = _session.Config.GetDisplayName(dropped.ItemId);
            if (_combatBridge != null && IsEquippedFirearmCaliber(_session.CurrentRaid, dropped.ItemId))
            {
                _combatBridge.ReconcileAllSlotsAmmoWithBackpack(_session.CurrentRaid, dropped.ItemId);
            }

            // BUG-046 + Issue #110 + BUG-057: Spawn grounded, pickable World-Drop preserving weapon-bound attachments
            // (Host spawns directly; Clients dispatch RequestClientDropWorldItemServerRpc inside DispatchWorldDropForPlayer).
            WeaponAttachmentFlags droppedAttachments = SanitizeDropAttachments(dropped.ItemId, dropped.Attachments);
            DispatchWorldDropForPlayer(dropped.ItemId, dropped.Quantity, droppedAttachments);

            if (IsAuthority && _survival != null)
            {
                SurvivalTickResult r = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(r.MoveSpeedMultiplier);
            }

            string modSuffix = droppedAttachments != WeaponAttachmentFlags.None
                ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(droppedAttachments)
                : string.Empty;
            string msg = string.Format(CultureInfo.InvariantCulture, "Abgelegt: {0}{1} x{2} ([E] zum Aufheben)", name, modSuffix, dropped.Quantity);
            ShowToast(msg, 2.4f);
            _inventoryOverlay?.SetFeedback(msg);
            if (IsAuthority)
            {
                RefreshRaidHud();
            }
            RefreshInventoryOverlay();
            return true;
        }

        private void DispatchWorldDropForPlayer(
            string itemId,
            int quantity,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            Vector3 dropperPos = _playerController != null ? _playerController.FootWorldPosition : _raidSpawnPosition;
            Vector3 dropperForward = _playerController != null ? _playerController.transform.forward : Vector3.forward;
            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(itemId, attachments);

            if (IsAuthority)
            {
                SpawnWorldDropItemOnHost(itemId, quantity, dropperPos, dropperForward, effectiveAttachments);
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushEnemyAndLootSnapshot();
                }
            }
            else
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.RequestClientDropWorldItemServerRpc(itemId, quantity, dropperPos, dropperForward, (ushort)effectiveAttachments);
                }
            }
        }

        public LootContainerInteractable SpawnWorldDropItemOnHost(
            string itemId,
            int quantity,
            Vector3 dropperPos,
            Vector3 dropperForward,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return null;
            }

            Vector3 flatFwd = new Vector3(dropperForward.x, 0f, dropperForward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            // Deterministic gentle radial spread for multi-drops (~0.85m forward + lateral fan)
            int seq = _worldDropSequence++;
            float[] angleOffsets = { 0f, -26f, 26f, -48f, 48f };
            float spreadAngle = angleOffsets[seq % angleOffsets.Length];
            float forwardDist = 0.85f + ((seq / angleOffsets.Length) % 2) * 0.22f;
            Vector3 offsetDir = Quaternion.Euler(0f, spreadAngle, 0f) * flatFwd;
            Vector3 candidate = dropperPos + (offsetDir * forwardDist);

            float groundY = ResolveWorldDropGroundHeight(candidate, dropperPos.y);
            Vector3 groundedPos = new Vector3(candidate.x, groundY, candidate.z);
            float yaw = Mathf.Repeat(Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg + spreadAngle + 18f, 360f);

            int dropId = _nextDynamicDropId++;
            string trimmedId = itemId.Trim();
            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(trimmedId, attachments);
            return CreateWorldDropGameObject(dropId, trimmedId, quantity, groundedPos, yaw, effectiveAttachments);
        }

        public LootContainerInteractable SpawnClientReplicatedWorldDrop(
            int dropId,
            string itemId,
            int quantity,
            Vector3 worldPos,
            float yawDegrees,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            bool isRaiderLootBag = false)
        {
            if (dropId <= 0 || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return null;
            }

            string trimmedId = itemId.Trim();
            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(trimmedId, attachments);
            return CreateWorldDropGameObject(dropId, trimmedId, quantity, worldPos, yawDegrees, effectiveAttachments, isRaiderLootBag);
        }

        public void RegisterWorldSeedLootContainer(LootContainerInteractable container)
        {
            if (container != null && !_worldSeedLootContainers.Contains(container))
            {
                _worldSeedLootContainers.Add(container);
            }
        }

        public void ClearWorldSeedLootContainers()
        {
            if (_lastPromptContainer != null && _lastPromptContainer.WorldLootSlotId > 0)
            {
                _lastPromptContainer = null;
                _cachedContainerPrompt = string.Empty;
            }

            _worldSeedLootContainers.Clear();
            _lootedWorldSeedSlotIds.Clear();
        }

        public void NotifyWorldSeedLootCollected(LootContainerInteractable container)
        {
            if (container == null)
            {
                return;
            }

            if (container.WorldLootSlotId > 0)
            {
                _lootedWorldSeedSlotIds.Add(container.WorldLootSlotId);
            }

            if (container.DestroyOnLoot)
            {
                _worldSeedLootContainers.Remove(container);
            }

            if (_lastPromptContainer == container)
            {
                _lastPromptContainer = null;
                _cachedContainerPrompt = string.Empty;
            }

            if (IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushEnemyAndLootSnapshot();
                }
            }
        }

        public void FillLootedWorldSeedSlotIds(List<int> destination)
        {
            if (destination == null)
            {
                return;
            }

            foreach (int slotId in _lootedWorldSeedSlotIds)
            {
                destination.Add(slotId);
            }
        }

        public int[] GetLootedWorldSeedSlotIds()
        {
            if (_lootedWorldSeedSlotIds.Count == 0)
            {
                return Array.Empty<int>();
            }

            var result = new int[_lootedWorldSeedSlotIds.Count];
            _lootedWorldSeedSlotIds.CopyTo(result);
            return result;
        }

        public void ApplyClientReplicatedWorldSeedLootedIds(int[] lootedSlotIds)
        {
            if (lootedSlotIds == null || lootedSlotIds.Length == 0)
            {
                return;
            }

            for (int i = 0; i < lootedSlotIds.Length; i++)
            {
                if (lootedSlotIds[i] > 0)
                {
                    _lootedWorldSeedSlotIds.Add(lootedSlotIds[i]);
                }
            }

            for (int i = _worldSeedLootContainers.Count - 1; i >= 0; i--)
            {
                LootContainerInteractable c = _worldSeedLootContainers[i];
                if (c == null)
                {
                    _worldSeedLootContainers.RemoveAt(i);
                    continue;
                }

                if (c.WorldLootSlotId > 0 && _lootedWorldSeedSlotIds.Contains(c.WorldLootSlotId))
                {
                    if (c.DestroyOnLoot)
                    {
                        if (_lastPromptContainer == c)
                        {
                            _lastPromptContainer = null;
                            _cachedContainerPrompt = string.Empty;
                        }

                        _worldSeedLootContainers.RemoveAt(i);
                        Destroy(c.gameObject);
                    }
                    else
                    {
                        c.ApplyClientReplicatedLootedState(true);
                    }
                }
            }
        }

        public LootContainerInteractable CreateSeededLooseWorldItemGameObject(
            int worldLootSlotId,
            string itemId,
            int quantity,
            bool preferSecure,
            Vector3 groundedPos,
            float yawDegrees,
            Transform parent = null)
        {
            if (worldLootSlotId <= 0 || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return null;
            }

            string trimmedId = itemId.Trim();
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            string displayName = cfg.GetDisplayName(trimmedId);
            string label = quantity > 1
                ? string.Format(CultureInfo.InvariantCulture, "{0} (x{1})", displayName, quantity)
                : displayName;

            var root = new GameObject($"SeededItem_{worldLootSlotId}_{trimmedId}");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }
            root.transform.SetPositionAndRotation(groundedPos, Quaternion.Euler(0f, yawDegrees, 0f));

            TrySpawnWorldItemVisual(root.transform, trimmedId, groundedPos, out Renderer pouchHighlightRenderer);

            LootContainerInteractable interactable = root.AddComponent<LootContainerInteractable>();
            interactable.ConfigureSeededWorldLoot(
                label,
                trimmedId,
                quantity,
                preferSecure: preferSecure,
                highlightRenderer: pouchHighlightRenderer,
                destroyOnLoot: true,
                worldLootSlotId: worldLootSlotId);
            RegisterWorldSeedLootContainer(interactable);
            return interactable;
        }

        private LootContainerInteractable CreateWorldDropGameObject(
            int dropId,
            string itemId,
            int quantity,
            Vector3 groundedPos,
            float yawDegrees,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            bool isRaiderLootBag = false)
        {
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            string displayName = cfg.GetDisplayName(itemId);
            string modSuffix = attachments != WeaponAttachmentFlags.None
                ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(attachments)
                : string.Empty;
            string label = quantity > 1
                ? string.Format(CultureInfo.InvariantCulture, "{0}{1} (x{2})", displayName, modSuffix, quantity)
                : displayName + modSuffix;

            var dropRoot = new GameObject($"WorldDrop_{dropId}_{itemId}");
            dropRoot.transform.SetPositionAndRotation(groundedPos, Quaternion.Euler(0f, yawDegrees, 0f));

            TrySpawnWorldItemVisual(dropRoot.transform, itemId, groundedPos, out Renderer pouchHighlightRenderer, attachments, isRaiderLootBag);

            LootContainerInteractable interactable = dropRoot.AddComponent<LootContainerInteractable>();
            interactable.ConfigureRuntimeDrop(
                label,
                itemId,
                quantity,
                preferSecure: false,
                highlightRenderer: pouchHighlightRenderer,
                destroyOnLoot: true,
                dynamicDropId: dropId,
                attachments: attachments);
            if (isRaiderLootBag)
            {
                interactable.SetIsRaiderLootBag(true);
            }
            RegisterDynamicLootContainer(interactable);
            return interactable;
        }

        private bool TrySpawnWorldItemVisual(
            Transform parent,
            string itemId,
            Vector3 groundedPos,
            out Renderer pouchHighlightRenderer,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            bool isRaiderLootBag = false)
        {
            pouchHighlightRenderer = null;

            // BUG-5.6: Replicate Raider loot bags with authentic Prop_Raider_LootBag PBR prefab!
            if (isRaiderLootBag)
            {
                GameObject bagPrefab = Resources.Load<GameObject>("Props/Prop_Raider_LootBag");
                if (bagPrefab != null)
                {
                    GameObject bagVisual = Instantiate(bagPrefab, parent, false);
                    bagVisual.name = $"WorldDropRaiderBag_{itemId}";
                    StripDropVisualCollidersAndLights(bagVisual);
                    bagVisual.transform.localPosition = Vector3.zero;
                    bagVisual.transform.localRotation = Quaternion.identity;
                    if (TryComputeCombinedRendererBounds(bagVisual, out Bounds bb))
                    {
                        float liftY = groundedPos.y - bb.min.y;
                        bagVisual.transform.position += new Vector3(0f, liftY, 0f);
                    }

                    pouchHighlightRenderer = bagVisual.GetComponentInChildren<Renderer>();
                    return true;
                }
            }

            ItemVisualCatalog itemCatalog = ItemVisualCatalog.Shared;
            if (itemCatalog.TryGetWorldResourcePath(
                itemId,
                out string resPath,
                out Vector3 dropEuler,
                out float worldScale,
                out float groundLift,
                out bool isWeaponMod) &&
                !string.IsNullOrEmpty(resPath))
            {
                GameObject prefab = Resources.Load<GameObject>(resPath);
                if (prefab != null)
                {
                    GameObject visual = Instantiate(prefab, parent, false);
                    bool isWeapon = WeaponVisualCatalog.Shared.TryGetWeapon(itemId, out _);
                    visual.name = isWeapon ? $"WorldDropWeapon_{itemId}" : $"WorldDropItem_{itemId}";
                    StripDropVisualCollidersAndLights(visual);

                    if (isWeapon)
                    {
                        // A2-5: Mount weapon attachments & standard magazine visibility on 3D dropped firearms.
                        WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
                        visualCatalog.SyncStandardMagazineVisibility(visual.transform, itemId, attachments);
                        if (attachments != WeaponAttachmentFlags.None)
                        {
                            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
                            for (int fi = 0; fi < singleFlags.Length; fi++)
                            {
                                WeaponAttachmentFlags flag = singleFlags[fi];
                                if ((attachments & flag) == 0)
                                {
                                    continue;
                                }

                                GameObject modInst = visualCatalog.MountAttachmentOnWeapon(visual.transform, itemId, flag, null, "Mounted_");
                                if (modInst != null)
                                {
                                    StripDropVisualCollidersAndLights(modInst);
                                }
                            }
                        }
                    }

                    if (isWeaponMod)
                    {
                        Renderer[] modRenderers = visual.GetComponentsInChildren<Renderer>(includeInactive: true);
                        for (int i = 0; i < modRenderers.Length; i++)
                        {
                            if (modRenderers[i] != null)
                            {
                                modRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                                modRenderers[i].receiveShadows = true;
                            }
                        }
                    }

                    visual.transform.localPosition = Vector3.zero;
                    visual.transform.localRotation = Quaternion.Euler(dropEuler);
                    visual.transform.localScale = Vector3.one * worldScale;

                    if (TryComputeCombinedRendererBounds(visual, out Bounds wb))
                    {
                        float liftY = (groundedPos.y + groundLift) - wb.min.y;
                        visual.transform.position += new Vector3(0f, liftY, 0f);
                    }

                    return true;
                }
            }

            // Fallback pouch only if no 3D prefab exists in Resources.
            EnsureWorldDropPouchMaterials();

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "DropPouchBody";
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.095f, 0f);
            body.transform.localScale = new Vector3(0.34f, 0.19f, 0.24f);
            StripDropVisualCollidersAndLights(body);
            pouchHighlightRenderer = body.GetComponent<Renderer>();
            if (pouchHighlightRenderer != null && _worldDropPouchBodyMaterial != null)
            {
                pouchHighlightRenderer.sharedMaterial = _worldDropPouchBodyMaterial;
            }

            GameObject strap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strap.name = "DropPouchStrap";
            strap.transform.SetParent(parent, false);
            strap.transform.localPosition = new Vector3(0f, 0.105f, 0f);
            strap.transform.localScale = new Vector3(0.355f, 0.055f, 0.08f);
            StripDropVisualCollidersAndLights(strap);
            Renderer strapR = strap.GetComponent<Renderer>();
            if (strapR != null && _worldDropPouchTrimMaterial != null)
            {
                strapR.sharedMaterial = _worldDropPouchTrimMaterial;
            }

            return false;
        }

        private float ResolveWorldDropGroundHeight(Vector3 candidate, float fallbackY)
        {
            Terrain terrain = Terrain.activeTerrain;
            bool hasTerrain = false;
            float terrainY = fallbackY;
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 tSize = terrain.terrainData.size;
                if (candidate.x >= tPos.x && candidate.x <= tPos.x + tSize.x &&
                    candidate.z >= tPos.z && candidate.z <= tPos.z + tSize.z)
                {
                    terrainY = terrain.SampleHeight(candidate) + tPos.y;
                    hasTerrain = true;
                }
            }

            RaycastHit[] hits = new RaycastHit[12];
            Vector3 origin = new Vector3(candidate.x, Math.Max(fallbackY, terrainY) + 1.8f, candidate.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 8.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform playerRoot = _playerController != null ? _playerController.transform : null;
            float bestY = float.MinValue;
            bool foundHit = false;
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col is CharacterController) continue;
                if (playerRoot != null && (col.transform == playerRoot || col.transform.IsChildOf(playerRoot))) continue;
                if (col.GetComponentInParent<ZombieEnemyController>() != null ||
                    col.GetComponentInParent<RaiderEnemyController>() != null ||
                    col.GetComponentInParent<CoopRemotePlayerAvatar>() != null)
                {
                    continue;
                }
                float hy = hits[i].point.y;
                if (hasTerrain && hy < terrainY - 0.35f) continue;
                if (hy > fallbackY + 1.4f) continue;
                if (hy > bestY)
                {
                    bestY = hy;
                    foundHit = true;
                }
            }

            if (foundHit) return bestY;
            return hasTerrain ? terrainY : fallbackY;
        }

        private void EnsureWorldDropPouchMaterials()
        {
            if (_worldDropPouchBodyMaterial == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit != null)
                {
                    _worldDropPouchBodyMaterial = new Material(urpLit);
                    _worldDropPouchBodyMaterial.SetColor("_BaseColor", ZseArtPalette.QuarantineAmber);
                    _worldDropPouchBodyMaterial.SetFloat("_Smoothness", 0.25f);
                }
            }

            if (_worldDropPouchTrimMaterial == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit != null)
                {
                    _worldDropPouchTrimMaterial = new Material(urpLit);
                    _worldDropPouchTrimMaterial.SetColor("_BaseColor", new Color(0.16f, 0.18f, 0.20f, 1f));
                    _worldDropPouchTrimMaterial.SetFloat("_Smoothness", 0.30f);
                }
            }
        }

        private static void StripDropVisualCollidersAndLights(GameObject root)
        {
            if (root == null) return;
            Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) Destroy(cols[i]);
            }

            Light[] lights = root.GetComponentsInChildren<Light>(includeInactive: true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null) Destroy(lights[i]);
            }
        }

        private static bool TryComputeCombinedRendererBounds(GameObject root, out Bounds combined)
        {
            combined = default;
            if (root == null) return false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool any = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!any)
                {
                    combined = renderers[i].bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            return any;
        }

        public RaidTimerUpdateResult TickExtractionAndRaidTimer(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _extraction == null)
            {
                return RaidTimerUpdateResult.Running;
            }

            double simClock = _combatBridge != null && _combatBridge.CombatState != null
                ? _combatBridge.CombatState.ElapsedTimeSeconds
                : _currentRaidElapsedSeconds;

            ulong hostId = LocalClientId;
            bool hostAlreadyExtracted = _hostPendingFinishRecorded && _hostPendingFinishWasExtraction;
            bool hostCanExtract = !hostAlreadyExtracted &&
                                  !_spectatorState.IsSpectating &&
                                  (_participantSystem == null ||
                                   !_participantSystem.TryGetParticipant(hostId, out CoopRaidParticipantState hp) ||
                                   hp.CanMoveAndAct);

            RaidTimerUpdateResult result;
            if (_hostPendingFinishRecorded)
            {
                // BUG-7.7 / BUG-7.8 / MS1-06: Continue ticking squad raid timer so MIA still fires for remaining clients
                // without freezing LivingWorld/POI/exfil waves or returning Extracted prematurely!
                result = _extraction.TickSquadRaidTimerOnly(deltaSeconds);
            }
            else
            {
                ExtractionZoneBehaviour activeZone = hostCanExtract && _playerController != null
                    ? FindActiveExtractionZone(_playerController.transform.position)
                    : null;

                ExtractionZoneType? insideType = activeZone != null ? activeZone.ZoneType : (ExtractionZoneType?)null;
                SimVector3 zonePos = activeZone != null
                    ? new SimVector3(activeZone.transform.position.x, activeZone.transform.position.y, activeZone.transform.position.z)
                    : SimVector3.Zero;

                result = _extraction.Tick(deltaSeconds, insideType, zonePos, _noiseBus, simClock);
            }

            if (result == RaidTimerUpdateResult.ExpiredMia)
            {
                if (_participantSystem != null)
                {
                    for (int i = 0; i < _participantSystem.Participants.Count; i++)
                    {
                        CoopRaidParticipantState p = _participantSystem.Participants[i];
                        if (p == null || p.ClientId == hostId || p.IsFinished) continue;
                        _participantSystem.MarkDead(p.ClientId, RaidOutcome.DiedMia);
                        SendClientRaidOutcomeNotification(p.ClientId, extracted: false, isInfected: false, RaidOutcome.DiedMia);
                    }
                }

                if (_hostPendingFinishRecorded)
                {
                    // BUG-7.8 / MS1-06: NEVER overwrite an already-recorded Host outcome (Extracted OR Died/DiedZombified)
                    // or double-commit/double-rotate contracts when the remaining squad goes MIA!
                    CompletePendingHostFinishIntoSummary();
                }
                else
                {
                    RequestCompleteDeath(RaidOutcome.DiedMia);
                }
                return result;
            }

            if (result == RaidTimerUpdateResult.Extracted && hostCanExtract)
            {
                RequestCompleteExtraction();
                if (_session == null || _session.Phase != GameLoopPhase.InRaid)
                {
                    return result;
                }
            }

            if (result == RaidTimerUpdateResult.Running &&
                _largeMapRuntime != null &&
                _largeMapRuntime.ActiveLivingWorldConfig.Enabled)
            {
                while (_extraction.TryConsumeLoudSurgeTrigger(_largeMapRuntime.ActiveLivingWorldConfig.LoudExfilSurgeWaveTimestamps, out int hostWaveIdx))
                {
                    Vector3 exfilWorldPos = new Vector3(
                        _extraction.ActiveZonePosition.X,
                        _extraction.ActiveZonePosition.Y,
                        _extraction.ActiveZonePosition.Z);
                    Vector3? forwardXZ = _playerController != null ? (Vector3?)_playerController.transform.forward : null;
                    _largeMapRuntime.TriggerLoudExfilSurgeWave(exfilWorldPos, hostWaveIdx, forwardXZ, this);
                }
            }

            // BUG-058: Host-authoritative Per-Participant extraction for ALL living Co-op clients
            // (including Loud-Exfil alarm pulses on _noiseBus and personal HUD countdown replication).
            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                for (int i = 0; i < _participantSystem.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participantSystem.Participants[i];
                    if (p == null || p.ClientId == hostId || p.LifeState != PlayerLifeState.Alive)
                    {
                        continue;
                    }

                    if (p.ExtractionState == null)
                    {
                        p.ConfigureExtraction(_extraction.Config);
                    }

                    Vector3 pPos = new Vector3(p.PosX, p.PosY, p.PosZ);
                    ExtractionZoneBehaviour cZone = FindActiveExtractionZone(pPos);
                    ExtractionZoneType? cType = cZone != null ? cZone.ZoneType : (ExtractionZoneType?)null;
                    SimVector3 cZonePos = cZone != null
                        ? new SimVector3(cZone.transform.position.x, cZone.transform.position.y, cZone.transform.position.z)
                        : SimVector3.Zero;

                    RaidTimerUpdateResult cRes = p.ExtractionState.Tick(deltaSeconds, cType, cZonePos, _noiseBus, simClock);
                    if (cRes == RaidTimerUpdateResult.Extracted)
                    {
                        ApplyClientExtractOnHost(p.ClientId);
                    }
                    else if (cRes == RaidTimerUpdateResult.Running &&
                             _largeMapRuntime != null &&
                             _largeMapRuntime.ActiveLivingWorldConfig.Enabled)
                    {
                        while (p.ExtractionState.TryConsumeLoudSurgeTrigger(_largeMapRuntime.ActiveLivingWorldConfig.LoudExfilSurgeWaveTimestamps, out int clientWaveIdx))
                        {
                            Vector3 cExfilWorldPos = new Vector3(
                                p.ExtractionState.ActiveZonePosition.X,
                                p.ExtractionState.ActiveZonePosition.Y,
                                p.ExtractionState.ActiveZonePosition.Z);
                            _largeMapRuntime.TriggerLoudExfilSurgeWave(cExfilWorldPos, clientWaveIdx, null, this);
                        }
                    }
                }
            }

            return result;
        }

        public void RecordKill()
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            _currentRaidKills++;
        }


        private void HandleSpectatorEscapeInput()
        {
            if (AlphaBugReportController.IsAnyModalOpenOrCapturing || AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            SetOptionsModalOpen(!IsOptionsModalOpen);
        }

        private void HandleInteractionInput()
        {
            if (AlphaBugReportController.IsAnyModalOpenOrCapturing || AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (IsOptionsModalOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetOptionsModalOpen(false);
                }

                return;
            }

            bool hostCanAct = !_spectatorState.IsSpectating && !IsLocalPlayerDownedOrDead();

            if (IsLootContainerPopupOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                _playerController?.SetInteractableTargetInRange(true);
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
                {
                    CloseLootContainerPopup();
                    return;
                }

                if (kb.eKey.wasPressedThisFrame && _activePopupContainer != null)
                {
                    TryTakeAllContainerItemsLocal(_activePopupContainer.ContainerSlotId);
                    _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    return;
                }

                return;
            }

            if (_lootSearchSession.IsActive)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                _playerController?.SetInteractableTargetInRange(true);
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
                {
                    CancelActiveLootSearch(silent: false);
                    return;
                }
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (invOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
                {
                    SetInventoryOverlayOpen(false);
                }

                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetOptionsModalOpen(true);
                return;
            }

            if (!hostCanAct)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                ToggleInventoryOverlay();
                return;
            }

            bool isAds = _combatBridge != null && _combatBridge.IsAimingDownSights;
            bool hasInteractable = HasAnyInteractableInRange();
            _playerController?.SetSpectatorModeActive(IsSpectating);
            _playerController?.SetInteractableTargetInRange(hasInteractable);

            if (isAds)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
            }
            else
            {
                if (kb.eKey.isPressed && TryHandleReviveHoldInput(Time.deltaTime))
                {
                    _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    return;
                }

                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                if (kb.eKey.wasPressedThisFrame)
                {
                    bool lootTriggered = TryLootNearestContainer();
                    if (lootTriggered || hasInteractable)
                    {
                        _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    }
                }
            }

            if (kb.hKey.wasPressedThisFrame)
            {
                RequestUseAntidote();
            }

            if (kb.bKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.BandageItemId);
            }

            if (kb.vKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.MedkitItemId);
            }

            if (kb.fKey.wasPressedThisFrame)
            {
                RequestToggleFlashlight();
            }

            if (kb.nKey.wasPressedThisFrame)
            {
                RequestToggleTimeOfDay();
            }
        }

        private bool? _lastSyncedClientFlashlightOn;

        private void SyncClientFlashlightStateToHostIfChanged()
        {
            if (IsAuthority || _atmosphere == null)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                return;
            }

            bool currentOn = _atmosphere.IsFlashlightOn;
            if (_lastSyncedClientFlashlightOn.HasValue && _lastSyncedClientFlashlightOn.Value == currentOn)
            {
                return;
            }

            _lastSyncedClientFlashlightOn = currentOn;
            _cachedNetAuth.RequestClientSetFlashlightServerRpc(currentOn);
        }

        public bool RequestToggleFlashlight()
        {
            // BUG-058 / BUG-6.1 / MS2-02: Sync local flashlight toggle to Host so AI sight & 3P avatar cones match.
            if (_atmosphere == null) return false;
            bool isOn = _atmosphere.ToggleFlashlight();
            _proceduralAudio?.PlayFlashlightClick();
            ShowToast(isOn ? "Taschenlampe EIN (Achtung: Sichtbarkeit erhöht)" : "Taschenlampe AUS", 1.8f);
            if (IsAuthority)
            {
                _participantSystem?.SetParticipantFlashlight(LocalClientId, isOn);
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
                RefreshRaidHud();
            }
            else
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _lastSyncedClientFlashlightOn = isOn;
                    _cachedNetAuth.RequestClientSetFlashlightServerRpc(isOn);
                    RefreshClientRaidHudFromNetwork(_cachedNetAuth);
                }
            }

            return isOn;
        }

        public void ApplyClientSetFlashlightOnHost(ulong clientId, bool isOn)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            _participantSystem.SetParticipantFlashlight(clientId, isOn);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        public RaidTimeOfDayPreset RequestToggleTimeOfDay()
        {
            if (!IsAuthority || _atmosphere == null) return RaidTimeOfDayPreset.LateAutumnDay;
            RaidTimeOfDayPreset next = _atmosphere.ToggleTimeOfDay();
            if (next == RaidTimeOfDayPreset.QuarantineNight && !_atmosphere.IsFlashlightOn && _atmosphere.HasBattery)
            {
                _atmosphere.SetFlashlight(true);
            }

            _atmosphereController?.ApplyPresetImmediate(next);
            _participantSystem?.SetParticipantFlashlight(LocalClientId, _atmosphere.IsFlashlightOn);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();

            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                ShowToast(next == RaidTimeOfDayPreset.QuarantineNight ? "QUARANTÄNE-NACHT · Taschenlampe [F]" : "SPÄTHERBST-TAG", 2.0f);
                RefreshRaidHud();
            }

            return next;
        }

        private LootContainerInteractable FindNearestAvailableLoot(Vector3 playerPos)
        {
            Vector3 eyePos = ResolveEyePositionForInteraction(playerPos, out Transform ignoredRoot);
            return FindNearestAvailableLoot(playerPos, eyePos, ignoredRoot, includeSearchable: true);
        }

        private LootContainerInteractable FindNearestAvailableLoot(
            Vector3 playerPos,
            Vector3 eyePos,
            Transform ignoredPlayerRoot,
            bool includeSearchable = true)
        {
            LootContainerInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _lootContainers.Length; i++)
            {
                LootContainerInteractable c = _lootContainers[i];
                if (c == null || (!includeSearchable && c.IsSearchableContainer) || c.IsFullyLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
                {
                    continue;
                }

                float dSq = (c.transform.position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            for (int i = 0; i < _dynamicLootContainers.Count; i++)
            {
                LootContainerInteractable c = _dynamicLootContainers[i];
                if (c == null || (!includeSearchable && c.IsSearchableContainer) || c.IsFullyLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
                {
                    continue;
                }

                float dSq = (c.transform.position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            for (int i = 0; i < _worldSeedLootContainers.Count; i++)
            {
                LootContainerInteractable c = _worldSeedLootContainers[i];
                if (c == null || (!includeSearchable && c.IsSearchableContainer) || c.IsFullyLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
                {
                    continue;
                }

                float dSq = (c.transform.position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            if (includeSearchable)
            {
                for (int i = 0; i < _searchableLootContainers.Count; i++)
                {
                    LootContainerInteractable c = _searchableLootContainers[i];
                    if (c == null || c.IsFullyLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
                    {
                        continue;
                    }

                    float dSq = (c.transform.position - playerPos).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = c;
                    }
                }
            }

            return best;
        }

        private LootContainerInteractable FindNearestEmptySearchedContainer(
            Vector3 playerPos,
            Vector3 eyePos,
            Transform ignoredPlayerRoot)
        {
            LootContainerInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _searchableLootContainers.Count; i++)
            {
                LootContainerInteractable c = _searchableLootContainers[i];
                if (c == null ||
                    !c.IsSearchableContainer ||
                    c.RuntimeState == null ||
                    !c.RuntimeState.IsSearched ||
                    c.RuntimeState.RemainingItemCount > 0 ||
                    !c.IsPlayerInRange(playerPos) ||
                    !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
                {
                    continue;
                }

                float dSq = (c.transform.position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            return best;
        }

        private void EnsureLootContainerOverlay()
        {
            if (_lootContainerOverlay == null)
            {
                _lootContainerOverlay = FindAnyObjectByType<LootContainerOverlayController>(FindObjectsInactive.Include);
            }

            if (_lootContainerOverlay == null)
            {
                var go = new GameObject("LootContainerOverlay");
                go.transform.SetParent(transform, false);
                PanelRenderer pr = go.AddComponent<PanelRenderer>();
                PanelSettings panelSettings = ResolveOverlayPanelSettings();
                if (panelSettings != null)
                {
                    pr.panelSettings = panelSettings;
                }
                pr.sortingOrder = 35;
                _lootContainerOverlay = go.AddComponent<LootContainerOverlayController>();
                _lootContainerOverlay.EnsureVisualTreeBound();
            }
            else if (_lootContainerOverlay.PanelRendererComponent == null)
            {
                _lootContainerOverlay.EnsureVisualTreeBound();
            }

            if (_subscribedLootContainerOverlay != _lootContainerOverlay)
            {
                DetachLootContainerOverlaySubscription();
                if (_lootContainerOverlay != null)
                {
                    _lootContainerOverlay.OnTakeSlotRequested += HandleLootContainerTakeSlotRequested;
                    _lootContainerOverlay.OnTakeAllRequested += HandleLootContainerTakeAllRequested;
                    _lootContainerOverlay.OnCloseRequested += HandleLootContainerCloseRequested;
                    _subscribedLootContainerOverlay = _lootContainerOverlay;
                }
            }
        }

        private void DetachLootContainerOverlaySubscription()
        {
            if (_subscribedLootContainerOverlay != null)
            {
                _subscribedLootContainerOverlay.OnTakeSlotRequested -= HandleLootContainerTakeSlotRequested;
                _subscribedLootContainerOverlay.OnTakeAllRequested -= HandleLootContainerTakeAllRequested;
                _subscribedLootContainerOverlay.OnCloseRequested -= HandleLootContainerCloseRequested;
                _subscribedLootContainerOverlay = null;
            }
        }

        private PanelSettings ResolveOverlayPanelSettings()
        {
            if (_raidHud != null)
            {
                PanelRenderer hudPr = _raidHud.GetComponent<PanelRenderer>();
                if (hudPr != null && hudPr.panelSettings != null) return hudPr.panelSettings;
            }

            if (_inventoryOverlay != null)
            {
                PanelRenderer invPr = _inventoryOverlay.GetComponent<PanelRenderer>();
                if (invPr != null && invPr.panelSettings != null) return invPr.panelSettings;
            }

            PanelRenderer anyPr = FindAnyObjectByType<PanelRenderer>(FindObjectsInactive.Include);
            return anyPr != null ? anyPr.panelSettings : null;
        }

        private void HandleLootContainerTakeSlotRequested(int containerSlotId, int itemSlotIndex, bool toSecure)
        {
            TryTakeContainerItemSlotLocal(containerSlotId, itemSlotIndex, toSecure);
        }

        private void HandleLootContainerTakeAllRequested(int containerSlotId)
        {
            TryTakeAllContainerItemsLocal(containerSlotId);
        }

        private void HandleLootContainerCloseRequested()
        {
            CloseLootContainerPopup();
        }

        public void RegisterSeededSearchableContainer(LootContainerInteractable container)
        {
            if (container == null || !container.IsSearchableContainer || container.ContainerSlotId <= 0)
            {
                return;
            }

            if (!_searchableLootContainers.Contains(container))
            {
                _searchableLootContainers.Add(container);
            }

            _searchableContainersBySlotId[container.ContainerSlotId] = container;
        }

        public void ClearSeededSearchableContainers()
        {
            CancelActiveLootSearch(silent: true);
            CloseLootContainerPopup(syncCursor: true);
            if (_lastPromptContainer != null && _lastPromptContainer.IsSearchableContainer)
            {
                _lastPromptContainer = null;
                _cachedContainerPrompt = string.Empty;
            }

            _searchableLootContainers.Clear();
            _searchableContainersBySlotId.Clear();
        }

        public bool TryGetSeededSearchableContainer(int slotId, out LootContainerInteractable container)
        {
            if (slotId > 0 && _searchableContainersBySlotId.TryGetValue(slotId, out container) && container != null)
            {
                return true;
            }

            container = null;
            return false;
        }

        public bool TryStartOrOpenSearchableContainer(LootContainerInteractable container)
        {
            if (container == null || !container.IsSearchableContainer || container.RuntimeState == null)
            {
                return false;
            }

            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _spectatorState.IsSpectating || IsLocalPlayerDownedOrDead())
            {
                return false;
            }

            EnsureLootContainerOverlay();

            if (container.RuntimeState.IsSearched)
            {
                CancelActiveLootSearch(silent: true);
                OpenSearchableContainerPopup(container);
                return true;
            }

            Vector3 startFootPos = _playerController != null ? _playerController.FootWorldPosition : container.transform.position;
            _weaponActionSinceLastSearchTick = false;
            bool started = _lootSearchSession.Start(
                container.ContainerSlotId,
                container.ContainerLabel,
                container.RuntimeState.SearchDurationSeconds,
                new SimVector3(startFootPos.x, startFootPos.y, startFootPos.z));
            if (!started)
            {
                return false;
            }

            _activeSearchContainer = container;
            _lootContainerOverlay?.ShowSearchProgress(
                container.ContainerLabel,
                0f,
                container.RuntimeState.SearchDurationSeconds);

            PlayQuietContainerSearchFoley();
            if (IsAuthority && _noiseBus != null)
            {
                _noiseBus.Emit(
                    new SimVector3(container.transform.position.x, container.transform.position.y, container.transform.position.z),
                    LootSearchSessionState.SearchNoiseRadiusMeters,
                    0.30f,
                    NoiseSourceType.FootstepWalk,
                    _currentRaidElapsedSeconds,
                    (long)(_currentRaidElapsedSeconds * 60.0));
            }

            return true;
        }

        private void PlayQuietContainerSearchFoley()
        {
            ZseAmbientAndFoleyController foley = ResolveAmbientAndFoleyController();
            if (foley != null)
            {
                foley.PlayWeaponEquip(heavy: false);
                return;
            }

            _proceduralAudio?.PlayLootPickup();
        }

        private void CancelActiveLootSearch(bool silent)
        {
            bool wasActive = _lootSearchSession.IsActive || _activeSearchContainer != null;
            _lootSearchSession.Cancel(LootSearchCancelReason.PlayerCancelled);
            _activeSearchContainer = null;
            _weaponActionSinceLastSearchTick = false;
            _lootContainerOverlay?.HideSearchProgress();
            if (!silent && wasActive)
            {
                ShowToast("Durchsuchen abgebrochen", 1.6f);
            }
        }

        private void TickLootSearch(float deltaTime)
        {
            if (!_lootSearchSession.IsActive)
            {
                return;
            }

            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (!inRaid || _playerController == null || _activeSearchContainer == null || !_activeSearchContainer.IsSearchableContainer)
            {
                CancelActiveLootSearch(silent: true);
                return;
            }

            Keyboard kb = Keyboard.current;
            bool weaponSwitchedKey = kb != null && (kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.digit3Key.wasPressedThisFrame);
            bool weaponAction = _weaponActionSinceLastSearchTick || weaponSwitchedKey;
            _weaponActionSinceLastSearchTick = false;

            Vector3 footPos = _playerController.FootWorldPosition;
            Vector3 eyePos = ResolveLocalPlayerEyePosition();
            Vector3 cPos = _activeSearchContainer.transform.position;
            bool hasLos = _activeSearchContainer.HasLineOfSight(eyePos, _playerController.transform);

            LootSearchTickOutcome outcome = _lootSearchSession.Tick(
                deltaTime,
                new SimVector3(footPos.x, footPos.y, footPos.z),
                new SimVector3(cPos.x, cPos.y, cPos.z),
                isSprinting: _playerController.IsSprinting,
                weaponFiredOrSwitched: weaponAction,
                isDownedOrDead: IsLocalPlayerDownedOrDead() || _spectatorState.IsSpectating,
                hasLineOfSight: hasLos,
                cancelRequested: false);

            if (outcome == LootSearchTickOutcome.InProgress)
            {
                float remaining = Mathf.Max(0f, _lootSearchSession.DurationSeconds - _lootSearchSession.ElapsedSeconds);
                _lootContainerOverlay?.ShowSearchProgress(
                    _lootSearchSession.ActiveContainerLabel,
                    _lootSearchSession.Progress01,
                    remaining);
                return;
            }

            if (outcome == LootSearchTickOutcome.Cancelled)
            {
                _activeSearchContainer = null;
                _lootContainerOverlay?.HideSearchProgress();
                ShowToast("Durchsuchen abgebrochen", 1.6f);
                return;
            }

            if (outcome == LootSearchTickOutcome.Completed)
            {
                LootContainerInteractable completed = _activeSearchContainer;
                _activeSearchContainer = null;
                _lootContainerOverlay?.HideSearchProgress();
                if (completed == null)
                {
                    return;
                }

                if (IsAuthority)
                {
                    CompleteSearchableContainerOnHost(completed);
                }
                else
                {
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        _cachedNetAuth.RequestClientCompleteSearchContainerServerRpc(completed.ContainerSlotId, _playerController.FootWorldPosition);
                    }
                }
            }
        }

        private void CompleteSearchableContainerOnHost(LootContainerInteractable container)
        {
            if (!IsAuthority || container == null || !container.IsSearchableContainer || container.RuntimeState == null)
            {
                return;
            }

            container.RuntimeState.MarkSearched();
            container.SyncLootedFlagFromRuntimeState();

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushEnemyAndLootSnapshot();
            }

            OpenSearchableContainerPopup(container);
        }

        private void OpenSearchableContainerPopup(LootContainerInteractable container, string feedbackMessage = null)
        {
            if (container == null || !container.IsSearchableContainer || container.RuntimeState == null)
            {
                return;
            }

            EnsureLootContainerOverlay();
            if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
            {
                _inventoryOverlay.SetOpen(false);
            }

            if (IsOptionsModalOpen)
            {
                _optionsModal.Close(notify: false);
            }

            if (_isHoldingRevive)
            {
                StopLocalReviveHold();
            }

            _activePopupContainer = container;
            ComputeLocalContainerHudStats(out ItemsAndLoadoutsConfig iCfg, out float weightKg, out float softCapKg, out int secUsed, out int secMax);
            _lootContainerOverlay?.OpenContainer(
                container.RuntimeState,
                iCfg,
                weightKg,
                softCapKg,
                secUsed,
                secMax,
                feedbackMessage);
            SyncLootModalCursorAndInput();
        }

        private void RefreshActiveLootContainerPopup(string feedbackMessage = null)
        {
            if (!IsLootContainerPopupOpen || _activePopupContainer == null || _activePopupContainer.RuntimeState == null)
            {
                return;
            }

            ComputeLocalContainerHudStats(out ItemsAndLoadoutsConfig iCfg, out float weightKg, out float softCapKg, out int secUsed, out int secMax);
            _lootContainerOverlay?.RefreshContainer(
                _activePopupContainer.RuntimeState,
                iCfg,
                weightKg,
                softCapKg,
                secUsed,
                secMax,
                feedbackMessage);
        }

        private void ComputeLocalContainerHudStats(
            out ItemsAndLoadoutsConfig itemsCfg,
            out float currentWeightKg,
            out float softCapKg,
            out int secureUsed,
            out int secureMax)
        {
            itemsCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            currentWeightKg = _session != null && _session.CurrentRaid != null
                ? _session.CurrentRaid.ComputeTotalCarriedWeightKg(itemsCfg, wCfg)
                : (_survival != null ? _survival.CurrentCarryWeightKg : 0f);
            softCapKg = _survival != null ? _survival.EffectiveOverweightMaxKg : 28.0f;
            secureUsed = _session != null && _session.CurrentRaid != null ? _session.CurrentRaid.SecureGrid.EntryCount : 0;
            secureMax = _session != null && _session.CurrentRaid != null ? _session.CurrentRaid.SecureGrid.MaxEntries : 3;
        }

        private void TickLootContainerPopup()
        {
            if (!IsLootContainerPopupOpen)
            {
                return;
            }

            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (!inRaid ||
                IsLocalPlayerDownedOrDead() ||
                _spectatorState.IsSpectating ||
                _playerController == null ||
                _activePopupContainer == null ||
                !_activePopupContainer.IsSearchableContainer)
            {
                CloseLootContainerPopup();
                return;
            }

            Vector3 delta = _activePopupContainer.transform.position - _playerController.FootWorldPosition;
            if (Mathf.Abs(delta.y) > 2.4f)
            {
                CloseLootContainerPopup();
                return;
            }

            delta.y = 0f;
            if (delta.sqrMagnitude > 3.4f * 3.4f)
            {
                CloseLootContainerPopup();
            }
        }

        public void CloseLootContainerPopup()
        {
            CloseLootContainerPopup(syncCursor: true);
        }

        private void CloseLootContainerPopup(bool syncCursor)
        {
            _activePopupContainer = null;
            if (_lootContainerOverlay != null && _lootContainerOverlay.IsOpen)
            {
                _lootContainerOverlay.Close();
            }

            if (syncCursor)
            {
                SyncLootModalCursorAndInput();
            }
        }

        private void SyncLootModalCursorAndInput()
        {
            bool anyModalOpen = IsAnyRaidModalOpen;
            _playerController?.SetInventoryOverlayOpen(anyModalOpen);
            _raidHud?.SetCrosshairSuppressed(_spectatorState.IsSpectating || anyModalOpen);
        }

        private bool IsWithinPopupInteractRangeAndLos(LootContainerInteractable container, Vector3 bodyPos, Vector3 eyePos, Transform ignoredRoot)
        {
            if (container == null)
            {
                return false;
            }

            Vector3 delta = container.transform.position - bodyPos;
            if (Mathf.Abs(delta.y) > 2.6f)
            {
                return false;
            }

            delta.y = 0f;
            if (delta.sqrMagnitude > 3.4f * 3.4f)
            {
                return false;
            }

            return container.HasLineOfSight(eyePos, ignoredRoot);
        }

        public bool TryTakeContainerItemSlotLocal(int containerSlotId, int itemSlotIndex, bool toSecure)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null || IsLocalPlayerDownedOrDead())
            {
                return false;
            }

            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _playerController != null)
                {
                    _cachedNetAuth.RequestClientTakeContainerItemServerRpc(
                        containerSlotId,
                        itemSlotIndex,
                        toSecure,
                        _playerController.FootWorldPosition);
                    return true;
                }

                return false;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container) ||
                container.RuntimeState == null ||
                !container.RuntimeState.IsSearched)
            {
                return false;
            }

            if (_playerController != null &&
                !IsWithinPopupInteractRangeAndLos(container, _playerController.transform.position, ResolveLocalPlayerEyePosition(), _playerController.transform))
            {
                CloseLootContainerPopup();
                return false;
            }

            if (!container.RuntimeState.TryTakeSlot(itemSlotIndex, out LootContainerSlotItem item))
            {
                RefreshActiveLootContainerPopup("Item nicht mehr verfügbar.");
                return false;
            }

            WeaponAttachmentFlags sanitizedMods = SanitizeDropAttachments(item.ItemId, item.Attachments);
            if (toSecure)
            {
                bool isRaidOnly = _session.Config.TryGetItem(item.ItemId, out ItemDefinition def) && def.IsRaidOnlyItem;
                if (isRaidOnly)
                {
                    container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                    RefreshActiveLootContainerPopup("Nur In-Raid — kann nicht im Secure-Container verstaut werden!");
                    return false;
                }

                InventoryGrid secGrid = _session.CurrentRaid.SecureGrid;
                if (!secGrid.CanAutoAdd(item.ItemId, item.Quantity, _session.Config, sanitizedMods))
                {
                    container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                    RefreshActiveLootContainerPopup(string.Format(
                        CultureInfo.InvariantCulture,
                        "Secure-Container voll ({0}/{1})!",
                        secGrid.EntryCount,
                        secGrid.MaxEntries));
                    return false;
                }
            }

            bool added = RequestAddRaidLoot(item.ItemId, item.Quantity, preferSecureContainer: toSecure, sanitizedMods);
            if (!added)
            {
                container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                InventoryGrid secGrid = _session.CurrentRaid.SecureGrid;
                string err = toSecure
                    ? string.Format(CultureInfo.InvariantCulture, "Secure-Container voll ({0}/{1})!", secGrid.EntryCount, secGrid.MaxEntries)
                    : "Rucksack voll!";
                RefreshActiveLootContainerPopup(err);
                return false;
            }

            container.SyncLootedFlagFromRuntimeState();
            _proceduralAudio?.PlayLootPickup();
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushEnemyAndLootSnapshot();
            }

            RefreshRaidHud();
            RefreshInventoryOverlay();
            RefreshActiveLootContainerPopup(string.Empty);
            return true;
        }

        public bool TryTakeAllContainerItemsLocal(int containerSlotId)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null || IsLocalPlayerDownedOrDead())
            {
                return false;
            }

            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _playerController != null)
                {
                    _cachedNetAuth.RequestClientTakeAllContainerItemsServerRpc(
                        containerSlotId,
                        _playerController.FootWorldPosition);
                    return true;
                }

                return false;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container) ||
                container.RuntimeState == null ||
                !container.RuntimeState.IsSearched)
            {
                return false;
            }

            if (_playerController != null &&
                !IsWithinPopupInteractRangeAndLos(container, _playerController.transform.position, ResolveLocalPlayerEyePosition(), _playerController.transform))
            {
                CloseLootContainerPopup();
                return false;
            }

            int takenCount = 0;
            bool anyFailed = false;
            int slotCount = container.RuntimeState.Slots.Count;
            for (int i = 0; i < slotCount; i++)
            {
                if (container.RuntimeState.Slots[i].IsTaken)
                {
                    continue;
                }

                if (!container.RuntimeState.TryTakeSlot(i, out LootContainerSlotItem item))
                {
                    continue;
                }

                WeaponAttachmentFlags sanitizedMods = SanitizeDropAttachments(item.ItemId, item.Attachments);
                if (!RequestAddRaidLoot(item.ItemId, item.Quantity, preferSecureContainer: false, sanitizedMods))
                {
                    container.RuntimeState.TryRollbackSlot(i);
                    anyFailed = true;
                    continue;
                }

                takenCount++;
            }

            if (takenCount > 0)
            {
                container.SyncLootedFlagFromRuntimeState();
                _proceduralAudio?.PlayLootPickup();
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushEnemyAndLootSnapshot();
                }

                RefreshRaidHud();
                RefreshInventoryOverlay();
            }

            if (container.RuntimeState.RemainingItemCount == 0)
            {
                CloseLootContainerPopup();
            }
            else if (anyFailed)
            {
                RefreshActiveLootContainerPopup("Rucksack voll — restliche Items bleiben im Container.");
            }
            else
            {
                RefreshActiveLootContainerPopup();
            }

            return takenCount > 0;
        }

        public void FillReplicatedContainerStates(List<CoopContainerStateNetEntry> destination)
        {
            if (destination == null)
            {
                return;
            }

            for (int i = 0; i < _searchableLootContainers.Count; i++)
            {
                LootContainerInteractable c = _searchableLootContainers[i];
                if (c == null || !c.IsSearchableContainer || c.RuntimeState == null)
                {
                    continue;
                }

                bool searched = c.RuntimeState.IsSearched;
                byte mask = c.RuntimeState.TakenMask;
                if (!searched && mask == 0)
                {
                    continue;
                }

                destination.Add(new CoopContainerStateNetEntry
                {
                    SlotId = c.ContainerSlotId,
                    Flags = CoopContainerStateNetEntry.PackFlags(searched, mask)
                });
            }
        }

        public void ApplyClientReplicatedContainerStates(CoopContainerStateNetEntry[] states)
        {
            if (states == null || states.Length == 0)
            {
                return;
            }

            for (int i = 0; i < states.Length; i++)
            {
                CoopContainerStateNetEntry entry = states[i];
                if (TryGetSeededSearchableContainer(entry.SlotId, out LootContainerInteractable c))
                {
                    c.ApplyReplicatedContainerState(entry.IsSearched, entry.TakenMask);
                    if (IsLootContainerPopupOpen && _activePopupContainer == c)
                    {
                        RefreshActiveLootContainerPopup();
                    }
                }
            }
        }

        public bool TryCompleteSearchContainerForClientOnHost(
            ulong clientId,
            int containerSlotId,
            Vector3 playerFootPos,
            out byte takenMask,
            out string feedbackMessage)
        {
            takenMask = 0;
            feedbackMessage = string.Empty;
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p) && !p.CanMoveAndAct)
            {
                return false;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container) ||
                container.RuntimeState == null)
            {
                return false;
            }

            Vector3 checkPos = playerFootPos + (Vector3.up * 1.08f);
            Vector3 eyePos = ResolveEyePositionForClient(clientId, playerFootPos);
            if (!IsWithinPopupInteractRangeAndLos(container, checkPos, eyePos, ignoredRoot: null))
            {
                return false;
            }

            bool wasSearched = container.RuntimeState.IsSearched;
            container.RuntimeState.MarkSearched();
            container.SyncLootedFlagFromRuntimeState();
            takenMask = container.RuntimeState.TakenMask;

            if (!wasSearched && _noiseBus != null)
            {
                _noiseBus.Emit(
                    new SimVector3(container.transform.position.x, container.transform.position.y, container.transform.position.z),
                    LootSearchSessionState.SearchNoiseRadiusMeters,
                    0.30f,
                    NoiseSourceType.FootstepWalk,
                    _currentRaidElapsedSeconds,
                    (long)(_currentRaidElapsedSeconds * 60.0));
            }

            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem?.MarkParticipantEnteredCombatOrLoot(clientId);
            return true;
        }

        public bool TryTakeContainerItemForClientOnHost(
            ulong clientId,
            int containerSlotId,
            int itemSlotIndex,
            bool toSecure,
            Vector3 playerFootPos,
            out LootContainerSlotItem takenItem,
            out byte takenMask,
            out string feedbackMessage,
            out bool needsAuthStatePush)
        {
            takenItem = null;
            takenMask = 0;
            feedbackMessage = string.Empty;
            needsAuthStatePush = false;
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            CoopRaidParticipantState p = null;
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out p) && !p.CanMoveAndAct)
            {
                return false;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container) ||
                container.RuntimeState == null ||
                !container.RuntimeState.IsSearched)
            {
                return false;
            }

            takenMask = container.RuntimeState.TakenMask;
            Vector3 checkPos = playerFootPos + (Vector3.up * 1.08f);
            Vector3 eyePos = ResolveEyePositionForClient(clientId, playerFootPos);
            if (!IsWithinPopupInteractRangeAndLos(container, checkPos, eyePos, ignoredRoot: null))
            {
                return false;
            }

            if (!container.RuntimeState.TryTakeSlot(itemSlotIndex, out LootContainerSlotItem item))
            {
                feedbackMessage = "Item wurde bereits genommen.";
                return false;
            }

            WeaponAttachmentFlags sanitizedMods = SanitizeDropAttachments(item.ItemId, item.Attachments);
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (p != null && p.Loadout != null)
            {
                if (toSecure)
                {
                    bool isRaidOnly = iCfg.TryGetItem(item.ItemId, out ItemDefinition def) && def.IsRaidOnlyItem;
                    if (isRaidOnly)
                    {
                        container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                        takenMask = container.RuntimeState.TakenMask;
                        feedbackMessage = "Nur In-Raid — kann nicht im Secure-Container verstaut werden!";
                        return false;
                    }

                    InventoryGrid secGrid = p.Loadout.SecureGrid;
                    if (!secGrid.CanAutoAdd(item.ItemId, item.Quantity, iCfg, sanitizedMods))
                    {
                        container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                        takenMask = container.RuntimeState.TakenMask;
                        feedbackMessage = string.Format(
                            CultureInfo.InvariantCulture,
                            "Secure-Container voll ({0}/{1})!",
                            secGrid.EntryCount,
                            secGrid.MaxEntries);
                        return false;
                    }
                }

                bool added = p.Loadout.TryAddFoundLoot(item.ItemId, item.Quantity, preferSecureContainer: toSecure, sanitizedMods);
                if (!added)
                {
                    container.RuntimeState.TryRollbackSlot(itemSlotIndex);
                    takenMask = container.RuntimeState.TakenMask;
                    feedbackMessage = toSecure
                        ? string.Format(
                            CultureInfo.InvariantCulture,
                            "Secure-Container voll ({0}/{1})!",
                            p.Loadout.SecureGrid.EntryCount,
                            p.Loadout.SecureGrid.MaxEntries)
                        : "Rucksack voll!";
                    return false;
                }

                p.SyncLegacySlotViews(_weaponCatalog);
                if (string.Equals(item.ItemId, p.Slot1AmmoItemId, StringComparison.Ordinal) ||
                    string.Equals(item.ItemId, p.Slot2AmmoItemId, StringComparison.Ordinal) ||
                    string.Equals(item.ItemId, p.Loadout.AmmoItemId, StringComparison.Ordinal))
                {
                    needsAuthStatePush = true;
                }
            }

            container.SyncLootedFlagFromRuntimeState();
            takenMask = container.RuntimeState.TakenMask;
            takenItem = new LootContainerSlotItem(itemSlotIndex, item.ItemId, item.Quantity, toSecure, sanitizedMods, isTaken: true);
            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem?.MarkParticipantEnteredCombatOrLoot(clientId);
            return true;
        }

        public bool TryTakeAllContainerItemsForClientOnHost(
            ulong clientId,
            int containerSlotId,
            Vector3 playerFootPos,
            out List<LootContainerSlotItem> grantedItems,
            out byte takenMask,
            out string feedbackMessage,
            out bool needsAuthStatePush)
        {
            grantedItems = new List<LootContainerSlotItem>(3);
            takenMask = 0;
            feedbackMessage = string.Empty;
            needsAuthStatePush = false;
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            CoopRaidParticipantState p = null;
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out p) && !p.CanMoveAndAct)
            {
                return false;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container) ||
                container.RuntimeState == null ||
                !container.RuntimeState.IsSearched)
            {
                return false;
            }

            takenMask = container.RuntimeState.TakenMask;
            Vector3 checkPos = playerFootPos + (Vector3.up * 1.08f);
            Vector3 eyePos = ResolveEyePositionForClient(clientId, playerFootPos);
            if (!IsWithinPopupInteractRangeAndLos(container, checkPos, eyePos, ignoredRoot: null))
            {
                return false;
            }

            bool anyFailed = false;
            int slotCount = container.RuntimeState.Slots.Count;
            for (int i = 0; i < slotCount; i++)
            {
                if (container.RuntimeState.Slots[i].IsTaken)
                {
                    continue;
                }

                if (!container.RuntimeState.TryTakeSlot(i, out LootContainerSlotItem item))
                {
                    continue;
                }

                WeaponAttachmentFlags sanitizedMods = SanitizeDropAttachments(item.ItemId, item.Attachments);
                if (p != null && p.Loadout != null)
                {
                    if (!p.Loadout.TryAddFoundLoot(item.ItemId, item.Quantity, preferSecureContainer: false, sanitizedMods))
                    {
                        container.RuntimeState.TryRollbackSlot(i);
                        anyFailed = true;
                        continue;
                    }

                    if (string.Equals(item.ItemId, p.Slot1AmmoItemId, StringComparison.Ordinal) ||
                        string.Equals(item.ItemId, p.Slot2AmmoItemId, StringComparison.Ordinal) ||
                        string.Equals(item.ItemId, p.Loadout.AmmoItemId, StringComparison.Ordinal))
                    {
                        needsAuthStatePush = true;
                    }
                }

                grantedItems.Add(new LootContainerSlotItem(i, item.ItemId, item.Quantity, preferSecure: false, sanitizedMods, isTaken: true));
            }

            if (grantedItems.Count > 0)
            {
                p?.SyncLegacySlotViews(_weaponCatalog);
                container.SyncLootedFlagFromRuntimeState();
                _participantsEnteredCombatOrLoot.Add(clientId);
                _participantSystem?.MarkParticipantEnteredCombatOrLoot(clientId);
            }

            takenMask = container.RuntimeState.TakenMask;
            if (anyFailed)
            {
                feedbackMessage = "Rucksack voll — restliche Items bleiben im Container.";
            }

            return grantedItems.Count > 0;
        }

        public void ApplyClientContainerStateUpdate(
            int containerSlotId,
            bool isSearched,
            byte takenMask,
            bool openPopup,
            string feedbackMessage)
        {
            if (IsAuthority)
            {
                return;
            }

            if (!TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container))
            {
                return;
            }

            container.ApplyReplicatedContainerState(isSearched, takenMask);
            if (openPopup)
            {
                OpenSearchableContainerPopup(container, feedbackMessage);
            }
            else if (IsLootContainerPopupOpen && _activePopupContainer == container)
            {
                RefreshActiveLootContainerPopup(feedbackMessage);
            }
            else if (!string.IsNullOrEmpty(feedbackMessage))
            {
                ShowToast(feedbackMessage, 2.2f);
            }
        }

        public void ApplyClientContainerItemGranted(
            int containerSlotId,
            int itemSlotIndex,
            string itemId,
            int quantity,
            bool toSecure,
            WeaponAttachmentFlags attachments,
            byte takenMask)
        {
            if (IsAuthority)
            {
                return;
            }

            ApplyClientGrantedLootPickup(itemId, quantity, toSecure, attachments);
            if (TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container))
            {
                container.ApplyReplicatedContainerState(true, takenMask);
                if (IsLootContainerPopupOpen && _activePopupContainer == container)
                {
                    RefreshActiveLootContainerPopup(string.Empty);
                }
            }
        }

        public void ApplyClientContainerTakeAllResult(
            int containerSlotId,
            byte takenMask,
            CoopContainerGrantedItemNetEntry[] grantedItems,
            string feedbackMessage)
        {
            if (IsAuthority)
            {
                return;
            }

            if (grantedItems != null)
            {
                for (int i = 0; i < grantedItems.Length; i++)
                {
                    CoopContainerGrantedItemNetEntry g = grantedItems[i];
                    ApplyClientGrantedLootPickup(g.ItemId, g.Quantity, preferSecure: false, (WeaponAttachmentFlags)g.AttachmentFlags);
                }
            }

            if (TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable container))
            {
                container.ApplyReplicatedContainerState(true, takenMask);
                if (container.RuntimeState != null && container.RuntimeState.RemainingItemCount == 0)
                {
                    if (_activePopupContainer == container)
                    {
                        CloseLootContainerPopup();
                    }
                }
                else if (IsLootContainerPopupOpen && _activePopupContainer == container)
                {
                    RefreshActiveLootContainerPopup(feedbackMessage);
                }
            }
            else if (!string.IsNullOrEmpty(feedbackMessage))
            {
                ShowToast(feedbackMessage, 2.4f);
            }
        }

        private ExtractionZoneBehaviour FindActiveExtractionZone(Vector3 playerPos)
        {
            for (int i = 0; i < _extractionZones.Length; i++)
            {
                ExtractionZoneBehaviour zone = _extractionZones[i];
                if (zone != null && zone.ContainsPositionXZ(playerPos))
                {
                    return zone;
                }
            }

            return null;
        }

        private void RespawnBuildingEnemyZones()
        {
            if (!IsAuthority)
            {
                return;
            }

            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null)
                {
                    zones[i].RespawnForNewRaid();
                }
            }
        }

        public void RegisterDynamicZombie(ZombieEnemyController zombie)
        {
            if (zombie != null && !_zombies.Contains(zombie))
            {
                _zombies.Add(zombie);
            }
        }

        public void UnregisterDynamicZombie(ZombieEnemyController zombie)
        {
            if (zombie != null)
            {
                _zombies.Remove(zombie);
            }
        }

        public readonly struct SquadCombatTarget
        {
            public readonly ulong ClientId;
            public readonly Vector3 Position;
            public readonly Transform Transform;

            public SquadCombatTarget(ulong clientId, Vector3 position, Transform transform)
            {
                ClientId = clientId;
                Position = position;
                Transform = transform;
            }
        }

        public void InitializeCoopParticipantSystemForRaid()
        {
            _coopRaidConfig ??= JsonConfigLoader.LoadCoopRaidConfig(_coopRaidConfigJson);
            _participantSystem = new CoopRaidParticipantSystem(
                _coopRaidConfig,
                _survival != null ? _survival.Config : null,
                _infection != null ? _infection.Config : null,
                _session != null ? _session.Config : null);
            _spectatorState.Reset();
            _spectatorCamera?.ExitSpectatorMode();
            _hostPendingFinishRecorded = false;
            _hostPendingFinishWasExtraction = false;
            _hostPendingFinishIsInfected = false;
            _hostPendingFinishDeathOutcome = RaidOutcome.Died;
            _isHoldingRevive = false;
            _reviveTargetClientId = CoopRaidParticipantState.NoReviverClientId;
            _cachedClientProgressionModifiers.Clear();
            _participantsEnteredCombatOrLoot.Clear();
            _clientSpreadBloomByClientId.Clear();
            _notifiedOutcomeClientIds.Clear();
            _itemUseTickBuffer.Clear();

            if (!IsAuthority)
            {
                return;
            }

            ulong hostId = LocalClientId;
            string hostName = ZseGameApp.Instance != null && ZseGameApp.Instance.ActiveProfile != null
                ? ZseGameApp.Instance.ActiveProfile.DisplayName
                : "Host";
            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            float baseMaxHp = combat != null ? combat.Config.PlayerMaxHp : 100f;
            float legStam = combat != null ? combat.EffectiveMaxMoveStamina : 100f;
            float armStam = combat != null ? combat.EffectiveMaxCombatStamina : 100f;
            int mag = combat != null ? combat.AmmoInMagazine : 0;
            int reserve = combat != null ? combat.AmmoInReserve : 0;
            Vector3 hostPos = _playerController != null ? _playerController.FootWorldPosition : _raidSpawnPosition;

            CoopRaidParticipantState hostParticipant = _participantSystem.RegisterParticipant(
                hostId,
                hostName,
                _session != null ? _session.CurrentRaid : null,
                baseMaxHp,
                legStam,
                armStam,
                mag,
                reserve,
                new SimVector3(hostPos.x, hostPos.y, hostPos.z),
                weaponCatalog: _weaponCatalog);
            hostParticipant?.ApplyProgressionModifiers(_activeProgressionModifiers);

            CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
            if (coop != null && coop.LobbyState.IsLobbyActive)
            {
                for (int i = 0; i < CoopLobbyState.MaxPlayers; i++)
                {
                    CoopLobbyMember member = coop.LobbyState.GetSlot(i);
                    if (member != null && member.ClientId != hostId)
                    {
                        Vector3 memberPos = RaidAuthorityNetworkState.ComputeGroundedFormationSpawnPosition(
                            hostPos,
                            HostSquadSpawnYawDegrees,
                            Math.Max(1, i));
                        _participantSystem.RegisterParticipant(
                            member.ClientId,
                            member.DisplayName,
                            initialPosition: new SimVector3(memberPos.x, memberPos.y, memberPos.z));
                    }
                }
            }
        }

        private ZseCombatAndWorldVfx _cachedVfx;

        public void ApplyClientCombatFeedback(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint,
            string messageDe)
        {
            ApplyClientCombatFeedback(
                feedbackKind,
                weaponSlot,
                hitTarget,
                killedTarget,
                impactPoint,
                Vector3.up,
                hitTarget ? CombatSurfaceType.Flesh : CombatSurfaceType.None,
                CombatHitZone.Body,
                hitEnvironment: false,
                messageDe);
        }

        public void ApplyClientCombatFeedback(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint,
            Vector3 impactNormal,
            CombatSurfaceType surfaceType,
            CombatHitZone hitZone,
            bool hitEnvironment,
            string messageDe)
        {
            if (IsAuthority)
            {
                return;
            }

            if (feedbackKind == 0)
            {
                _combatBridge?.PlayClientReplicatedCombatFeedback(
                    feedbackKind,
                    weaponSlot,
                    hitTarget,
                    killedTarget,
                    impactPoint,
                    impactNormal,
                    surfaceType,
                    hitZone,
                    hitEnvironment);
                if (hitTarget && _raidHud != null)
                {
                    _raidHud.TriggerHitmarker(killedTarget, hitZone == CombatHitZone.Head);
                }
            }
            else if (feedbackKind == 1)
            {
                _combatBridge?.PlayClientReplicatedCombatFeedback(
                    feedbackKind,
                    weaponSlot,
                    false,
                    false,
                    Vector3.zero,
                    Vector3.up,
                    CombatSurfaceType.None,
                    CombatHitZone.Body,
                    false);
                if (!string.IsNullOrEmpty(messageDe))
                {
                    ShowToast(messageDe, 1.5f);
                }
            }
            else
            {
                _proceduralAudio?.PlayEmptyClick();
                if (!string.IsNullOrEmpty(messageDe))
                {
                    ShowToast(messageDe, 1.8f);
                }
            }
        }

        public void BroadcastHostCombatVfxOnHost(
            Vector3 muzzlePos,
            Vector3 muzzleForward,
            Vector3 impactPos,
            Vector3 impactNormal,
            string weaponId,
            WeaponAttachmentFlags attachments,
            int pelletCount,
            CombatSurfaceType surfaceType,
            CombatHitZone hitZone,
            bool isMelee,
            bool isHitTarget,
            bool isKill,
            bool isEnvironmentHit)
        {
            if (!IsAuthority)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                return;
            }

            byte flags = 0;
            if (isMelee) flags |= CoopCombatVfxNetEvent.FlagMelee;
            if (isHitTarget) flags |= CoopCombatVfxNetEvent.FlagHitTarget;
            if (isKill) flags |= CoopCombatVfxNetEvent.FlagKill;
            if (isEnvironmentHit) flags |= CoopCombatVfxNetEvent.FlagEnvironmentHit;
            if (!isMelee) flags |= CoopCombatVfxNetEvent.FlagHasMuzzle;

            var evt = new CoopCombatVfxNetEvent
            {
                AttackerClientId = LocalClientId,
                WeaponIdCode = CoopCombatVfxNetEvent.EncodeWeaponId(weaponId),
                AttachmentFlags = (ushort)attachments,
                MuzzlePosition = muzzlePos,
                MuzzleForward = muzzleForward.sqrMagnitude > 0.0001f ? muzzleForward.normalized : Vector3.forward,
                ImpactPoint = impactPos,
                ImpactNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : Vector3.up,
                SurfaceType = (byte)surfaceType,
                HitZone = (byte)hitZone,
                Flags = flags,
                PelletCount = (byte)Mathf.Clamp(pelletCount, 1, 255)
            };

            _cachedNetAuth.BroadcastWorldCombatVfxClientRpc(evt);
        }

        public void BroadcastRaiderCombatVfxOnHost(
            Vector3 muzzlePos,
            Vector3 muzzleForward,
            Vector3 impactPos,
            Vector3 impactNormal,
            CombatSurfaceType surfaceType,
            CombatHitZone hitZone,
            bool isRanged,
            bool isKill,
            int raiderId = -1)
        {
            if (!IsAuthority)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                return;
            }

            bool isHitTarget = surfaceType == CombatSurfaceType.Flesh;
            bool isEnvironmentHit = !isHitTarget && surfaceType != CombatSurfaceType.None;
            byte flags = CoopCombatVfxNetEvent.FlagRaider;
            if (!isRanged) flags |= CoopCombatVfxNetEvent.FlagMelee;
            if (isHitTarget) flags |= CoopCombatVfxNetEvent.FlagHitTarget;
            if (isKill) flags |= CoopCombatVfxNetEvent.FlagKill;
            if (isEnvironmentHit) flags |= CoopCombatVfxNetEvent.FlagEnvironmentHit;
            if (isRanged) flags |= CoopCombatVfxNetEvent.FlagHasMuzzle;

            var evt = new CoopCombatVfxNetEvent
            {
                AttackerClientId = raiderId >= 0 ? (ulong)(uint)raiderId : CoopCombatVfxNetEvent.RaiderAttackerId,
                WeaponIdCode = CoopCombatVfxNetEvent.EncodeWeaponId(isRanged ? "gun_carbine_556" : "melee_combat_knife"),
                AttachmentFlags = 0,
                MuzzlePosition = muzzlePos,
                MuzzleForward = muzzleForward.sqrMagnitude > 0.0001f ? muzzleForward.normalized : Vector3.forward,
                ImpactPoint = impactPos,
                ImpactNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : Vector3.up,
                SurfaceType = (byte)surfaceType,
                HitZone = (byte)hitZone,
                Flags = flags,
                PelletCount = 1
            };

            _cachedNetAuth.BroadcastWorldCombatVfxClientRpc(evt);
        }

        public void ApplyClientItemUseResult(
            bool succeeded,
            string itemId,
            string instanceId,
            bool fromSecure,
            string feedbackDe)
        {
            if (IsAuthority)
            {
                return;
            }

            if (succeeded)
            {
                _clientLocalIsUsingItem = false;
                ResolveAmbientAndFoleyController()?.NotifyItemUseCompleted();
            }

            if (succeeded && _session != null && _session.CurrentRaid != null && !string.IsNullOrWhiteSpace(itemId))
            {
                bool consumed = !string.IsNullOrWhiteSpace(instanceId)
                    ? _session.TryConsumeRaidInstance(instanceId, fromSecure, 1)
                    : _session.TryConsumeRaidItem(itemId, 1);
                if (!consumed && !string.IsNullOrWhiteSpace(instanceId))
                {
                    _session.TryConsumeRaidItem(itemId, 1);
                }

                _proceduralAudio?.PlayLootPickup();
            }

            if (!string.IsNullOrEmpty(feedbackDe))
            {
                ShowToast(feedbackDe, 2.5f);
                _inventoryOverlay?.SetFeedback(feedbackDe);
            }

            RefreshInventoryOverlay();
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                RefreshClientRaidHudFromNetwork(_cachedNetAuth);
            }
        }

        private readonly Dictionary<ulong, PlayerProgressionModifiers> _cachedClientProgressionModifiers =
            new Dictionary<ulong, PlayerProgressionModifiers>(4);

        public void ApplyClientProgressionOnHost(
            ulong clientId,
            string skillRanksPacked,
            string crewRolesPacked,
            bool isCrewUndersupplied)
        {
            if (!IsAuthority)
            {
                return;
            }

            // R1-04: Enforce the same pre-combat lock as loadout registration so clients cannot toggle vitality skills mid-raid to self-heal.
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState lockedParticipant))
            {
                if (lockedParticipant.HasEnteredCombatOrLoot ||
                    _participantsEnteredCombatOrLoot.Contains(clientId) ||
                    (lockedParticipant.HasCompletedInitialRegistration && lockedParticipant.HasCompletedActiveRaidResync))
                {
                    return;
                }
            }

            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = (_session != null && _session.CrewAndSkillsConfig != null)
                ? _session.CrewAndSkillsConfig
                : CrewAndSkillsConfig.Default();
            var tempProfile = new PlayerProfileState(iCfg);

            if (!string.IsNullOrWhiteSpace(skillRanksPacked) && skillRanksPacked.Length <= 2048)
            {
                string[] entries = skillRanksPacked.Split(',');
                int limit = Math.Min(entries.Length, 64);
                for (int i = 0; i < limit; i++)
                {
                    string entry = entries[i];
                    if (string.IsNullOrWhiteSpace(entry)) continue;
                    int colon = entry.IndexOf(':');
                    if (colon <= 0 || colon >= entry.Length - 1) continue;
                    string skillId = entry.Substring(0, colon).Trim();
                    string rankStr = entry.Substring(colon + 1).Trim();
                    if (!int.TryParse(rankStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawRank) || rawRank <= 0)
                    {
                        continue;
                    }

                    SkillDefinition skillDef = csCfg.FindSkillById(skillId);
                    if (skillDef != null)
                    {
                        tempProfile.SetSkillRank(skillDef.SkillId, Math.Clamp(rawRank, 0, skillDef.MaxRank));
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(crewRolesPacked) && crewRolesPacked.Length <= 512)
            {
                string[] roleIds = crewRolesPacked.Split(',');
                int limit = Math.Min(roleIds.Length, 8);
                for (int i = 0; i < limit; i++)
                {
                    string roleId = roleIds[i].Trim();
                    if (string.IsNullOrEmpty(roleId)) continue;
                    for (int r = 0; r < csCfg.Crew.Roles.Count; r++)
                    {
                        if (string.Equals(csCfg.Crew.Roles[r].RoleId, roleId, StringComparison.Ordinal))
                        {
                            tempProfile.AddCrewRole(csCfg.Crew.Roles[r].RoleId);
                            break;
                        }
                    }
                }
            }

            tempProfile.SetCrewUndersupplied(isCrewUndersupplied);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(tempProfile, csCfg);
            _cachedClientProgressionModifiers[clientId] = mods;

            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState participant))
            {
                participant.ApplyProgressionModifiers(mods);
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
            }
        }

        private void RefundClientMeleeKillArmStamina(ulong clientId, CoopRaidParticipantState p)
        {
            if (_participantSystem == null || p == null || p.ProgressionModifiers == null)
            {
                return;
            }

            float refund = p.ProgressionModifiers.MeleeKillArmStaminaRefund;
            if (refund <= 0.01f)
            {
                return;
            }

            float nextArm = Math.Min(p.MaxArmStamina, p.ArmStamina + refund);
            _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag, p.AmmoReserve, p.LegStamina, nextArm);
        }

        public void RegisterOrUpdateClientParticipantDualSlotOnHost(
            ulong clientId,
            string displayName,
            string slot1WeaponId,
            ushort slot1AttachmentFlags,
            string slot2WeaponId,
            ushort slot2AttachmentFlags,
            byte activeSlotIndex,
            string slot1AmmoItemId,
            int slot1AmmoCount,
            string slot2AmmoItemId,
            int slot2AmmoCount,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount,
            int antidoteCountInSecure,
            bool isInitialSync = true)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            // A10-05 / Finding #5: Reject mid-raid resupply registration once client entered combat/loot OR exhausted max 1 pre-combat resync!
            CoopRaidParticipantState existing = _participantSystem.GetParticipant(clientId);
            if (existing != null && (existing.HasEnteredCombatOrLoot || _participantsEnteredCombatOrLoot.Contains(clientId)))
            {
                return;
            }

            bool wasInitialAlreadyDone = existing != null && existing.HasCompletedInitialRegistration;
            if (wasInitialAlreadyDone && existing.HasCompletedActiveRaidResync)
            {
                return;
            }

            if (wasInitialAlreadyDone && isInitialSync)
            {
                return;
            }

            PlayerProgressionModifiers cachedMods = _cachedClientProgressionModifiers.TryGetValue(clientId, out PlayerProgressionModifiers foundMods)
                ? foundMods
                : PlayerProgressionModifiers.Identity;

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();

            string s1 = string.IsNullOrWhiteSpace(slot1WeaponId) ? string.Empty : slot1WeaponId.Trim();
            string s2 = string.IsNullOrWhiteSpace(slot2WeaponId) ? string.Empty : slot2WeaponId.Trim();
            WeaponAttachmentFlags s1Att = SanitizeDropAttachments(s1, (WeaponAttachmentFlags)slot1AttachmentFlags);
            WeaponAttachmentFlags s2Att = SanitizeDropAttachments(s2, (WeaponAttachmentFlags)slot2AttachmentFlags);
            string s1Ammo = string.IsNullOrWhiteSpace(slot1AmmoItemId) ? string.Empty : slot1AmmoItemId.Trim();
            string s2Ammo = string.IsNullOrWhiteSpace(slot2AmmoItemId) ? string.Empty : slot2AmmoItemId.Trim();

            ActiveRaidLoadout dualLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                s1,
                s1Att,
                s2,
                s2Att,
                iCfg.SecureContainerCapacity,
                iCfg,
                s1Ammo,
                s2Ammo);

            int safeSlot1Ammo = Math.Clamp(slot1AmmoCount, 0, 500);
            int safeSlot2Ammo = Math.Clamp(slot2AmmoCount, 0, 500);
            int safeBandages = Math.Clamp(bandageCount, 0, 20);
            int safeMedkits = Math.Clamp(medkitCount, 0, 20);
            int safeFood = Math.Clamp(foodCount, 0, 20);
            int safeWater = Math.Clamp(waterCount, 0, 20);

            if (!string.IsNullOrWhiteSpace(s1Ammo) && safeSlot1Ammo > 0)
            {
                dualLoadout.SyncAmmoCount(s1Ammo, safeSlot1Ammo);
            }
            if (!string.IsNullOrWhiteSpace(s2Ammo) &&
                !string.Equals(s2Ammo, s1Ammo, StringComparison.Ordinal) &&
                safeSlot2Ammo > 0)
            {
                dualLoadout.SyncAmmoCount(s2Ammo, safeSlot2Ammo);
            }

            if (safeBandages > 0) dualLoadout.TryAddInitialBackpackItem(iCfg.BandageItemId, safeBandages);
            if (safeMedkits > 0) dualLoadout.TryAddInitialBackpackItem(iCfg.MedkitItemId, safeMedkits);
            if (safeFood > 0) dualLoadout.TryAddInitialBackpackItem(iCfg.FoodItemId, safeFood);
            if (safeWater > 0) dualLoadout.TryAddInitialBackpackItem(iCfg.WaterItemId, safeWater);
            if (antidoteCountInSecure > 0)
            {
                int safeAntidotes = Math.Clamp(antidoteCountInSecure, 0, iCfg.SecureContainerCapacity * 10);
                dualLoadout.TryAddInitialSecureItem(iCfg.AntidoteItemId, safeAntidotes);
            }

            byte normalizedActive = activeSlotIndex <= 2 ? activeSlotIndex : (byte)2;
            CoopRaidParticipantState participant = _participantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId,
                displayName,
                dualLoadout,
                normalizedActive,
                baseMaxHealth: 100f,
                weaponCatalog: wCfg,
                isInitialRegistration: !wasInitialAlreadyDone);
            participant?.ApplyProgressionModifiers(cachedMods);
            if (!isInitialSync && wasInitialAlreadyDone)
            {
                _participantSystem.MarkParticipantCompletedActiveRaidResync(clientId);
            }
            _clientSpreadBloomByClientId.Remove(clientId);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        public void RegisterOrUpdateClientParticipantOnHost(
            ulong clientId,
            string displayName,
            string meleeWeaponId,
            string firearmWeaponId,
            string ammoItemId,
            WeaponAttachmentFlags attachments,
            int totalAmmo,
            bool hasMelee,
            bool hasFirearm,
            Vector3 worldPosition,
            int bandageCount = 0,
            int medkitCount = 0,
            int foodCount = 0,
            int waterCount = 0,
            bool hasAntidoteInSecure = false,
            bool enforceAntiResupply = false)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            // A10-05: Guard legacy join ServerRpc against mid-raid resupply exploits while allowing direct Host test re-registration.
            CoopRaidParticipantState existing = _participantSystem.GetParticipant(clientId);
            if (enforceAntiResupply && existing != null && (existing.HasEnteredCombatOrLoot || _participantsEnteredCombatOrLoot.Contains(clientId)))
            {
                return;
            }

            PlayerProgressionModifiers cachedMods = _cachedClientProgressionModifiers.TryGetValue(clientId, out PlayerProgressionModifiers foundMods)
                ? foundMods
                : PlayerProgressionModifiers.Identity;

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            WeaponStatsSnapshot gunStats = wCfg.BuildWeaponStatsSnapshot(firearmWeaponId, attachments, cachedMods);
            int magCap = hasFirearm ? Math.Max(1, gunStats.MagazineCapacity) : 0;
            int inMag = Math.Min(Math.Max(0, totalAmmo), magCap);
            int reserve = Math.Max(0, totalAmmo - inMag);

            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            var clientLoadout = new ActiveRaidLoadout(
                hasMelee ? meleeWeaponId : string.Empty,
                hasFirearm ? firearmWeaponId : string.Empty,
                iCfg.SecureContainerCapacity,
                iCfg,
                ammoItemId: ammoItemId,
                firearmAttachments: attachments);
            if (!string.IsNullOrWhiteSpace(ammoItemId) && totalAmmo > 0)
            {
                clientLoadout.SyncAmmoCount(ammoItemId, totalAmmo);
            }

            // BUG-053: Mirror Client's starting consumables on Host-side authoritative loadout.
            if (bandageCount > 0) clientLoadout.TryAddInitialBackpackItem(iCfg.BandageItemId, bandageCount);
            if (medkitCount > 0) clientLoadout.TryAddInitialBackpackItem(iCfg.MedkitItemId, medkitCount);
            if (foodCount > 0) clientLoadout.TryAddInitialBackpackItem(iCfg.FoodItemId, foodCount);
            if (waterCount > 0) clientLoadout.TryAddInitialBackpackItem(iCfg.WaterItemId, waterCount);
            if (hasAntidoteInSecure) clientLoadout.TryAddInitialSecureItem(iCfg.AntidoteItemId, 1);

            byte initialSlot = hasFirearm ? (byte)1 : (byte)0;
            // BUG-052: RegisterOrUpdateParticipant cleanly overwrites lobby pre-registration (0/0 ammo)!
            CoopRaidParticipantState participant = _participantSystem.RegisterOrUpdateParticipant(
                clientId,
                displayName,
                clientLoadout,
                100f,
                100f,
                100f,
                inMag,
                reserve,
                new SimVector3(worldPosition.x, worldPosition.y, worldPosition.z),
                equippedWeaponIndex: initialSlot,
                weaponCatalog: wCfg);
            participant?.ApplyProgressionModifiers(cachedMods);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }


        public void NotifyClientDisconnectedOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            _cachedClientProgressionModifiers.Remove(clientId);
            _participantsEnteredCombatOrLoot.Remove(clientId);
            _clientSpreadBloomByClientId.Remove(clientId);
            _notifiedOutcomeClientIds.Remove(clientId);
            _participantSystem.RemoveOrDisconnectParticipant(clientId);
            NotifyUnnotifiedDeadClientsOnHost();

            // BUG-7.9: Avoid softlock if the last remaining teammate disconnects while Host is Downed/Dead/Extracted!
            if (_participantSystem.AreAllSquadMembersFinished())
            {
                if (_hostPendingFinishRecorded)
                {
                    CompletePendingHostFinishIntoSummary();
                }
                else
                {
                    CoopRaidParticipantState hostState = _participantSystem.GetParticipant(LocalClientId);
                    if (hostState != null && (hostState.LifeState == PlayerLifeState.Dead || hostState.LifeState == PlayerLifeState.Downed))
                    {
                        RequestCompleteDeath(RaidOutcome.Died);
                    }
                }
            }
        }

        private void SyncHostParticipantToSystem()
        {
            if (_participantSystem == null)
            {
                return;
            }

            ulong hostId = LocalClientId;
            CoopRaidParticipantState hostState = _participantSystem.GetParticipant(hostId);
            if (hostState == null)
            {
                return;
            }

            if (_playerController != null && hostState.CanMoveAndAct)
            {
                Vector3 pos = _playerController.FootWorldPosition;
                _participantSystem.UpdateValidatedPosition(hostId, pos.x, pos.y, pos.z);
            }

            if (_atmosphere != null)
            {
                _participantSystem.SetParticipantFlashlight(hostId, _atmosphere.IsFlashlightOn);
            }

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            if (combat != null)
            {
                byte activeIdx = (byte)Mathf.Clamp(combat.ActiveSlotIndex, 0, 2);
                if (_session != null && _session.CurrentRaid != null)
                {
                    ActiveRaidLoadout hostRaid = _session.CurrentRaid;
                    string s1 = hostRaid.Slot1WeaponId ?? string.Empty;
                    string s2 = hostRaid.Slot2WeaponId ?? string.Empty;
                    WeaponAttachmentFlags s1Att = hostRaid.Slot1IsFirearm ? hostRaid.Slot1Attachments : WeaponAttachmentFlags.None;
                    WeaponAttachmentFlags s2Att = hostRaid.Slot2IsFirearm ? hostRaid.Slot2Attachments : WeaponAttachmentFlags.None;
                    bool dualChanged = !string.Equals(hostState.Slot1WeaponId, s1, StringComparison.Ordinal) ||
                                       !string.Equals(hostState.Slot2WeaponId, s2, StringComparison.Ordinal) ||
                                       hostState.Slot1Attachments != s1Att ||
                                       hostState.Slot2Attachments != s2Att;
                    if (dualChanged)
                    {
                        _participantSystem.RegisterOrUpdateParticipantDualSlots(
                            hostId,
                            hostState.DisplayName,
                            hostRaid,
                            activeIdx,
                            weaponCatalog: _weaponCatalog);
                    }
                    else if (hostState.ActiveSlotIndex != activeIdx)
                    {
                        _participantSystem.SwitchParticipantSlot(hostId, activeIdx, _weaponCatalog);
                    }
                }
                else
                {
                    byte legacyIdx = combat.ActiveSlot == ActiveWeaponSlot.Firearm
                        ? (byte)1
                        : (combat.ActiveSlot == ActiveWeaponSlot.Unarmed ? (byte)2 : (byte)0);
                    _participantSystem.UpdateWeaponState(
                        hostId,
                        legacyIdx,
                        combat.ActiveMeleeWeaponId,
                        combat.ActiveFirearmWeaponId,
                        combat.ActiveFirearmAttachments,
                        _weaponCatalog);
                }

                _participantSystem.UpdateAmmoAndSurvival(
                    hostId,
                    combat.AmmoInMagazine,
                    combat.AmmoInReserve,
                    combat.CurrentMoveStamina,
                    combat.CurrentCombatStamina,
                    hostState.LifeState == PlayerLifeState.Alive ? (float?)combat.CurrentHp : null);
            }

            if (hostState.Survival != null && _survival != null)
            {
                hostState.Survival.Tick(0.0, null, null, null);
            }

            bool canAct = hostState.CanMoveAndAct;
            bool modalOpen = IsAnyRaidModalOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing;
            if (_playerController != null)
            {
                _playerController.enabled = canAct && !modalOpen;
                // Issue #34: Drop first-person camera onto the ground when Host is Downed/Dead!
                _playerController.ApplyLifeStateCameraPose(hostState.LifeState, Time.deltaTime);
            }
            if (_combatBridge != null)
            {
                _combatBridge.enabled = canAct && !modalOpen;
                _combatBridge.SetFirstPersonViewmodelsVisible(hostState.LifeState == PlayerLifeState.Alive && !_spectatorState.IsSpectating);
            }
        }

        private readonly List<ulong> _coopNewlyZombifiedScratch = new List<ulong>(4);
        private readonly List<ulong> _coopNewlyBleedDeadScratch = new List<ulong>(4);

        private bool TickCoopParticipants(double deltaSeconds)
        {
            if (_participantSystem == null)
            {
                return false;
            }

            float armRegenRate = _combatBridge != null && _combatBridge.Config != null
                ? _combatBridge.Config.CombatStaminaRegenPerSecond
                : 20.0f;
            _participantSystem.CancelStaleRevives(Time.unscaledTime);
            CoopRaidTickResult res = _participantSystem.Tick(deltaSeconds, armRegenRate);

            ulong hostId = LocalClientId;

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            bool netReady = _cachedNetAuth != null && _cachedNetAuth.IsSpawned;

            // BUG-4.1: Tick Host-authoritative timed consumable item uses for remote clients and push completion RPCs.
            _itemUseTickBuffer.Clear();
            _completedItemUseFeedbackBuffer.Clear();
            for (int i = 0; i < _participantSystem.Participants.Count; i++)
            {
                CoopRaidParticipantState p = _participantSystem.Participants[i];
                if (p == null || p.ClientId == hostId || !p.IsUsingItem) continue;
                int totalBefore = p.Loadout != null
                    ? p.Loadout.BackpackGrid.GetCount(p.UsingItemId) + p.Loadout.SecureGrid.GetCount(p.UsingItemId)
                    : 0;
                _itemUseTickBuffer.Add(new ActiveClientItemUseMeta
                {
                    ClientId = p.ClientId,
                    ItemId = p.UsingItemId,
                    InstanceId = p.UsingItemInstanceId,
                    FromSecure = p.UsingItemFromSecure,
                    TotalCountBefore = totalBefore
                });
            }

            if (_itemUseTickBuffer.Count > 0)
            {
                _participantSystem.TickParticipantItemUses(deltaSeconds, _completedItemUseFeedbackBuffer);
                int fbIdx = 0;
                bool anyItemFinished = false;
                for (int i = 0; i < _itemUseTickBuffer.Count; i++)
                {
                    ActiveClientItemUseMeta meta = _itemUseTickBuffer[i];
                    CoopRaidParticipantState rp = _participantSystem.GetParticipant(meta.ClientId);
                    if (rp == null || rp.IsUsingItem) continue;

                    anyItemFinished = true;
                    int totalAfter = rp.Loadout != null
                        ? rp.Loadout.BackpackGrid.GetCount(meta.ItemId) + rp.Loadout.SecureGrid.GetCount(meta.ItemId)
                        : meta.TotalCountBefore;
                    bool consumed = totalAfter < meta.TotalCountBefore;
                    string fb = consumed && fbIdx < _completedItemUseFeedbackBuffer.Count
                        ? _completedItemUseFeedbackBuffer[fbIdx++]
                        : string.Empty;

                    if (netReady)
                    {
                        _cachedNetAuth.NotifyClientItemUseResultClientRpc(
                            consumed,
                            meta.ItemId ?? string.Empty,
                            meta.InstanceId ?? string.Empty,
                            meta.FromSecure,
                            fb ?? string.Empty,
                            _cachedNetAuth.RpcTarget.Single(meta.ClientId, RpcTargetUse.Temp));
                    }
                }

                if (anyItemFinished && netReady)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                }
            }

            int reloadCompleted = _participantSystem.TickParticipantReloads(deltaSeconds, _weaponCatalog, _participantReloadEventsBuffer);
            if (_participantReloadEventsBuffer.Count > 0 || reloadCompleted > 0)
            {
                WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
                for (int i = 0; i < _participantReloadEventsBuffer.Count; i++)
                {
                    CoopParticipantReloadStageEvent evt = _participantReloadEventsBuffer[i];
                    if (evt.Stage == WeaponReloadFoleyStage.ShotgunShell || evt.Stage == WeaponReloadFoleyStage.BoltRack)
                    {
                        CoopRaidParticipantState rp = _participantSystem.GetParticipant(evt.ClientId);
                        if (rp != null && rp.Loadout != null)
                        {
                            string rpAmmoId = rp.GetActiveSlotAmmoItemId();
                            if (string.IsNullOrWhiteSpace(rpAmmoId))
                            {
                                WeaponStatsSnapshot rpSnap = wCfg.BuildWeaponStatsSnapshot(
                                    rp.ActiveFirearmWeaponId,
                                    rp.ActiveAttachments,
                                    rp.ProgressionModifiers);
                                rpAmmoId = !string.IsNullOrWhiteSpace(rpSnap.AmmoItemId)
                                    ? rpSnap.AmmoItemId
                                    : rp.Loadout.AmmoItemId;
                            }
                            if (!string.IsNullOrWhiteSpace(rpAmmoId) && !rp.UsesLoadoutBackedAmmo)
                            {
                                rp.Loadout.SyncAmmoCount(rpAmmoId, rp.GetActiveSlotAmmoInMag() + rp.GetActiveSlotAmmoReserve());
                            }
                        }
                    }

                    if (netReady && evt.ClientId != hostId)
                    {
                        _cachedNetAuth.NotifyClientReloadStageClientRpc(
                            (byte)evt.Stage,
                            (byte)(evt.VariantIndex & 0xFF),
                            _cachedNetAuth.RpcTarget.Single(evt.ClientId, RpcTargetUse.Temp));
                    }
                }

                if (netReady)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                }
            }

            // A3-3 / BUG-8.6: Emit Walk/Sprint/Crouch footstep noise events for moving remote clients onto Host _noiseBus.
            if (netReady && _noiseBus != null && deltaSeconds > 0.0)
            {
                CombatAndNoiseConfig noiseCfg = _combatBridge != null ? _combatBridge.Config : null;
                long tickCount = _combatBridge != null && _combatBridge.CombatState != null ? _combatBridge.CombatState.TickCount : 0L;
                foreach (KeyValuePair<ulong, CoopRemotePlayerAvatar> kvp in _cachedNetAuth.ActiveRemoteAvatars)
                {
                    ulong remoteId = kvp.Key;
                    CoopRemotePlayerAvatar avatar = kvp.Value;
                    if (remoteId == hostId || avatar == null) continue;
                    CoopRaidParticipantState rp = _participantSystem.GetParticipant(remoteId);
                    if (rp == null || !rp.CanMoveAndAct || rp.IsDisconnected) continue;
                    if (_participantSystem.StepRemoteFootstepNoise(
                            remoteId,
                            (float)deltaSeconds,
                            avatar.SmoothedMoveSpeed,
                            isCrouching: false,
                            isSprinting: rp.IsSprinting,
                            isGrounded: !avatar.IsAirborne,
                            out NoiseSourceType footNoiseType,
                            out float footNoiseRadius,
                            noiseCfg))
                    {
                        _noiseBus.Emit(
                            new SimVector3(rp.PosX, rp.PosY, rp.PosZ),
                            footNoiseRadius,
                            footNoiseType == NoiseSourceType.FootstepSprint ? 0.72f : 0.35f,
                            footNoiseType,
                            _currentRaidElapsedSeconds,
                            tickCount);
                    }
                }
            }

            // Issues #27 & #28: Host-authoritatively tick Hunger, Thirst, Bleeding, and Infection timers
            // for all non-host Co-op participants so Client survival and zombification timers never freeze!

            // Issue #38: Host-authoritatively drain/regenerate remote Clients' sprint (leg) stamina from their
            // reported sprint intent — previously it stayed at max forever, so Clients could sprint endlessly.
            if (_combatBridge != null && _combatBridge.Config != null)
            {
                _participantSystem.TickRemoteLegStamina(hostId, deltaSeconds, _combatBridge.Config);
            }

            CoopRemoteSurvivalTickResult survRes = _participantSystem.TickRemoteSurvivalAndInfection(
                hostId,
                deltaSeconds,
                _coopNewlyZombifiedScratch,
                _coopNewlyBleedDeadScratch,
                _weaponCatalog);

            CoopRaidParticipantState hostState = _participantSystem.GetParticipant(hostId);
            // BUG-7.9: If Host died (e.g. bleedout) while teammates are still alive, enter Host spectator immediately!
            if (hostState != null &&
                hostState.LifeState == PlayerLifeState.Dead &&
                !_participantSystem.AreAllSquadMembersFinished() &&
                !_hostPendingFinishRecorded)
            {
                EnterHostSpectatorPendingFinish(wasExtraction: false, isInfected: false, deathOutcome: RaidOutcome.Died);
            }

            bool anyDeathOrWipe = res.NewlyExpiredToDeadCount > 0 ||
                                  res.TriggeredSquadWipe ||
                                  survRes.NewlyZombifiedCount > 0 ||
                                  survRes.NewlyBleedDownedOrDeadCount > 0 ||
                                  survRes.TriggeredSquadWipe;

            if (anyDeathOrWipe)
            {
                CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
                if (coop != null)
                {
                    _participantSystem.SyncOutcomesToLobby(coop.LobbyState);
                }

                for (int i = 0; i < _coopNewlyZombifiedScratch.Count; i++)
                {
                    SendClientRaidOutcomeNotification(
                        _coopNewlyZombifiedScratch[i],
                        extracted: false,
                        isInfected: true,
                        RaidOutcome.DiedZombified);
                }

                for (int i = 0; i < _participantSystem.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participantSystem.Participants[i];
                    if (p != null && p.ClientId != hostId && p.LifeState == PlayerLifeState.Dead &&
                        !_coopNewlyZombifiedScratch.Contains(p.ClientId))
                    {
                        SendClientRaidOutcomeNotification(p.ClientId, extracted: false, isInfected: false, RaidOutcome.Died);
                    }
                }

                // BUG-7.8: Preserve extracted Host finish instead of overwriting with Died!
                if (_hostPendingFinishRecorded && (_hostPendingFinishWasExtraction || _participantSystem.AreAllSquadMembersFinished()))
                {
                    if (_participantSystem.AreAllSquadMembersFinished())
                    {
                        CompletePendingHostFinishIntoSummary();
                        return true;
                    }
                }
                else if (hostState != null && hostState.LifeState == PlayerLifeState.Dead && _participantSystem.AreAllSquadMembersFinished())
                {
                    RequestCompleteDeath(RaidOutcome.Died);
                    return true;
                }
            }

            return false;
        }

        public void GatherLivingSquadTargetsNonAlloc(List<SquadCombatTarget> destination)
        {
            if (destination == null)
            {
                return;
            }

            destination.Clear();
            if (_participantSystem == null || _participantSystem.ParticipantCount == 0)
            {
                if (_combatBridge != null && _combatBridge.CombatState != null && !_combatBridge.CombatState.IsDead)
                {
                    destination.Add(new SquadCombatTarget(LocalClientId, _combatBridge.transform.position, _combatBridge.transform));
                }

                return;
            }

            ulong hostId = LocalClientId;
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            IReadOnlyDictionary<ulong, CoopRemotePlayerAvatar> avatars = _cachedNetAuth != null ? _cachedNetAuth.ActiveRemoteAvatars : null;

            for (int i = 0; i < _participantSystem.Participants.Count; i++)
            {
                CoopRaidParticipantState p = _participantSystem.Participants[i];
                if (p == null || !_participantSystem.IsValidEnemyTarget(p.ClientId))
                {
                    continue;
                }

                if (p.ClientId == hostId && _playerController != null)
                {
                    destination.Add(new SquadCombatTarget(p.ClientId, _playerController.transform.position, _playerController.transform));
                }
                else if (avatars != null && avatars.TryGetValue(p.ClientId, out CoopRemotePlayerAvatar avatar) && avatar != null)
                {
                    destination.Add(new SquadCombatTarget(p.ClientId, avatar.transform.position, avatar.transform));
                }
                else
                {
                    destination.Add(new SquadCombatTarget(p.ClientId, new Vector3(p.PosX, p.PosY, p.PosZ), null));
                }
            }
        }

        public void NotifySquadMemberAttackedByZombie(
            ulong targetClientId,
            int damage,
            float infectionChance,
            EnemyArchetype archetype,
            float moveSlowSeconds = 0f,
            float moveSlowMultiplier = 1f,
            float combatStaminaDrain = 0f,
            float knockbackMeters = 0f,
            Vector3? attackerWorldPos = null,
            bool isBruiserCharge = false)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            DirectionalDamageSourceKind dirKind =
                isBruiserCharge || (archetype == EnemyArchetype.Bruiser && knockbackMeters > 0.05f)
                    ? DirectionalDamageSourceKind.ZombieBruiserCharge
                    : DirectionalDamageSourceKind.ZombieMelee;

            if (_participantSystem == null || _participantSystem.IsSoloSession)
            {
                _combatBridge?.RequestApplyDamage(damage);
                ApplyLocalZombieAttackDebuffs(moveSlowSeconds, moveSlowMultiplier, combatStaminaDrain, knockbackMeters, attackerWorldPos);
                if (attackerWorldPos.HasValue && damage > 0)
                {
                    TriggerLocalDirectionalDamage(attackerWorldPos.Value, damage, dirKind);
                }
                NotifyPlayerBitten(infectionChance, archetype);
                return;
            }

            double roll = ((_currentRaidKills + BiteEventsReceived) % 10) * 0.1 + 0.05;
            CoopDamageResult dmgRes = _participantSystem.ApplyDamage(
                targetClientId,
                damage,
                causesBleed: true,
                causesInfection: infectionChance > 0f,
                bleedRoll01: roll,
                infectionRoll01: roll,
                applyArmorMitigation: true);

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(dmgRes);
                ApplyLocalZombieAttackDebuffs(moveSlowSeconds, moveSlowMultiplier, combatStaminaDrain, knockbackMeters, attackerWorldPos);
                if (attackerWorldPos.HasValue && damage > 0)
                {
                    TriggerLocalDirectionalDamage(attackerWorldPos.Value, damage, dirKind);
                }
                NotifyPlayerBitten(infectionChance, archetype);
            }
            else
            {
                if (combatStaminaDrain > 0f)
                {
                    _participantSystem.DrainArmStaminaWithResistance(targetClientId, combatStaminaDrain);
                }

                // BUG-8.5: Replicate skill-scaled zombie move slow & knockback impulse to remote Co-op client!
                if ((moveSlowSeconds > 0f && moveSlowMultiplier < 0.99f) || (knockbackMeters > 0.05f && attackerWorldPos.HasValue))
                {
                    CoopRaidParticipantState targetP = _participantSystem.GetParticipant(targetClientId);
                    PlayerProgressionModifiers tMods = targetP != null && targetP.ProgressionModifiers != null
                        ? targetP.ProgressionModifiers
                        : PlayerProgressionModifiers.Identity;
                    float effSlowSec = moveSlowSeconds * Mathf.Clamp01(1f - tMods.MoveSlowResistanceRatio);
                    Vector3 knockbackVec = Vector3.zero;
                    if (knockbackMeters > 0.05f && attackerWorldPos.HasValue && targetP != null)
                    {
                        Vector3 away = new Vector3(targetP.PosX, targetP.PosY, targetP.PosZ) - attackerWorldPos.Value;
                        away.y = 0f;
                        if (away.sqrMagnitude > 0.0001f)
                        {
                            knockbackVec = away.normalized * knockbackMeters;
                        }
                    }

                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        _cachedNetAuth.NotifyClientMovementImpulseClientRpc(
                            targetClientId,
                            effSlowSec,
                            moveSlowMultiplier,
                            knockbackVec);
                    }
                }

                if (attackerWorldPos.HasValue && damage > 0)
                {
                    SendClientDirectionalDamageRpc(targetClientId, attackerWorldPos.Value, damage, dirKind);
                }
            }

            HandlePostDamageSquadOutcomes(targetClientId, dmgRes);
        }

        public void ApplyClientMovementImpulse(float slowSeconds, float slowMultiplier, Vector3 knockbackImpulse)
        {
            if (IsAuthority)
            {
                return;
            }

            if (slowSeconds > 0f && slowMultiplier < 0.99f)
            {
                _clientMoveSlowRemainingSeconds = Mathf.Max(_clientMoveSlowRemainingSeconds, slowSeconds);
                _clientMoveSlowMultiplier = Mathf.Min(_clientMoveSlowMultiplier, Mathf.Clamp(slowMultiplier, 0.2f, 1.0f));
                _combatBridge?.ApplyExternalMoveSlow(slowSeconds, slowMultiplier);
            }

            if (knockbackImpulse.sqrMagnitude > 0.0025f && _playerController != null)
            {
                _playerController.ApplyExternalKnockback(knockbackImpulse);
            }
        }

        private void ApplyLocalZombieAttackDebuffs(
            float moveSlowSeconds,
            float moveSlowMultiplier,
            float combatStaminaDrain,
            float knockbackMeters,
            Vector3? attackerWorldPos)
        {
            if (moveSlowSeconds > 0f && moveSlowMultiplier < 0.99f)
            {
                _combatBridge?.ApplyExternalMoveSlow(moveSlowSeconds, moveSlowMultiplier);
            }

            if (combatStaminaDrain > 0f)
            {
                _combatBridge?.ApplyExternalCombatStaminaDrain(combatStaminaDrain);
            }

            if (knockbackMeters > 0.05f && attackerWorldPos.HasValue && _playerController != null)
            {
                Vector3 away = _playerController.transform.position - attackerWorldPos.Value;
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f)
                {
                    away.Normalize();
                    _playerController.ApplyExternalKnockback(away * knockbackMeters);
                }
            }
        }

        public void NotifySquadMemberAttackedByRaider(
            ulong targetClientId,
            int damage,
            float bleedChance,
            RaiderCombatStyle style,
            Vector3? attackerWorldPos = null)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            DirectionalDamageSourceKind dirKind = style == RaiderCombatStyle.MeleeStealth
                ? DirectionalDamageSourceKind.RaiderMelee
                : DirectionalDamageSourceKind.RaiderGunshot;

            if (_participantSystem == null || _participantSystem.IsSoloSession)
            {
                _combatBridge?.RequestApplyDamage(damage, applyArmorMitigation: true);
                if (attackerWorldPos.HasValue && damage > 0)
                {
                    TriggerLocalDirectionalDamage(attackerWorldPos.Value, damage, dirKind);
                }
                NotifyPlayerHitByRaider(bleedChance, style);
                return;
            }

            double roll = ((_currentRaidKills + RaiderHitEventsReceived) % 10) * 0.1 + 0.05;
            CoopDamageResult dmgRes = _participantSystem.ApplyDamage(
                targetClientId,
                damage,
                causesBleed: bleedChance > 0f,
                causesInfection: false,
                bleedRoll01: roll,
                applyArmorMitigation: true);

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(dmgRes);
                if (attackerWorldPos.HasValue && damage > 0)
                {
                    TriggerLocalDirectionalDamage(attackerWorldPos.Value, damage, dirKind);
                }
                NotifyPlayerHitByRaider(bleedChance, style);
            }
            else if (attackerWorldPos.HasValue && damage > 0)
            {
                SendClientDirectionalDamageRpc(targetClientId, attackerWorldPos.Value, damage, dirKind);
            }

            HandlePostDamageSquadOutcomes(targetClientId, dmgRes);
        }

        public void TriggerLocalDirectionalDamage(
            Vector3 attackerWorldPos,
            int damage,
            DirectionalDamageSourceKind sourceKind)
        {
            if (sourceKind == DirectionalDamageSourceKind.Undirected || damage <= 0 || _playerController == null)
            {
                return;
            }

            Vector3 playerPos = _playerController.transform.position;
            float playerYaw = _playerController.CurrentYawDegrees;
            int maxHp = 100;
            if (_combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.EffectiveMaxHp > 0)
            {
                maxHp = _combatBridge.CombatState.EffectiveMaxHp;
            }
            else if (_survival != null && _survival.EffectiveMaxHp > 0)
            {
                maxHp = _survival.EffectiveMaxHp;
            }

            bool isAds = _combatBridge != null && _combatBridge.IsAimingDownSights;
            // ThirdPersonCapsuleController.AddCameraKick already scales by CameraBobIntensity; pass 1.0f here
            // to avoid squaring CameraBobIntensity and to keep directional arcs visible even when bob is 0.
            DirectionalDamageCameraPunch punch = _directionalDamageTracker.RecordDirectionalHit(
                new SimVector3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z),
                new SimVector3(playerPos.x, playerPos.y, playerPos.z),
                playerYaw,
                damage,
                maxHp,
                sourceKind,
                isAds,
                cameraBobIntensity: 1.0f);

            _playerController.AddCameraKick(punch.PitchDegrees, punch.YawDegrees, punch.RollDegrees);
            _raidHud?.UpdateDirectionalDamageIndicators(_directionalDamageTracker, playerPos, playerYaw);
        }

        private void SendClientDirectionalDamageRpc(
            ulong targetClientId,
            Vector3 attackerWorldPos,
            int damage,
            DirectionalDamageSourceKind sourceKind)
        {
            if (!IsAuthority || sourceKind == DirectionalDamageSourceKind.Undirected || damage <= 0)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.NotifyClientDirectionalDamageClientRpc(
                    attackerWorldPos,
                    damage,
                    (byte)sourceKind,
                    _cachedNetAuth.RpcTarget.Single(targetClientId, RpcTargetUse.Temp));
            }
        }

        public void ApplyClientReloadStageFeedback(WeaponReloadFoleyStage stage, int variantIndex)
        {
            if (IsAuthority)
            {
                return;
            }

            _combatBridge?.PlayReloadStageAudioFromNetwork(stage, variantIndex);
        }

        public void SetClientLocalItemUseActive(bool isUsingItem)
        {
            if (IsAuthority)
            {
                return;
            }

            _clientLocalIsUsingItem = isUsingItem;
        }

        public bool RequestCancelActiveItemUse(ItemUseCancelReason reason = ItemUseCancelReason.Sprint)
        {
            if (IsAuthority)
            {
                if (_survival == null || !_survival.IsUsingItem)
                {
                    return false;
                }

                _survival.CancelActiveItemUse();
                _playerController?.SetItemUseActive(false);
                _combatBridge?.SetItemUseActive(false);
                ResolveAmbientAndFoleyController()?.StopItemUseFoley();
                ShowToast(ItemUseMovementRules.CancelToastMessageDe, 2.0f);
                RefreshRaidHud();
                RefreshInventoryOverlay();
                return true;
            }

            if (!_clientLocalIsUsingItem)
            {
                return false;
            }

            _clientLocalIsUsingItem = false;
            _playerController?.SetItemUseActive(false);
            _combatBridge?.SetItemUseActive(false);
            ResolveAmbientAndFoleyController()?.StopItemUseFoley();
            ShowToast(ItemUseMovementRules.CancelToastMessageDe, 2.0f);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.RequestClientCancelItemUseServerRpc();
            }

            return true;
        }

        public void ApplyClientCancelItemUseOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            if (_participantSystem.CancelActiveItemUse(clientId))
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
            }
        }

        private bool HasAnyInteractableInRange()
        {
            if (_playerController == null)
            {
                return false;
            }

            Vector3 bodyPos = _playerController.transform.position;
            Vector3 eyePos = ResolveLocalPlayerEyePosition();
            Vector3 footPos = _playerController.FootWorldPosition;
            if (FindNearestDownedTeammateInRange(footPos, out _, out _, out _, out _))
            {
                return true;
            }

            if (FindNearestDisarmableTripwire(bodyPos) != null)
            {
                return true;
            }

            if (FindAvailableOutpostChest(bodyPos, eyePos, _playerController.transform) != null)
            {
                return true;
            }

            return IsLootContainerPopupOpen ||
                   _lootSearchSession.IsActive ||
                   FindNearestAvailableLoot(bodyPos, eyePos, _playerController.transform) != null;
        }

        private void EnsureItemUseCancelSubscription()
        {
            if (ReferenceEquals(_subscribedItemUseController, _playerController))
            {
                return;
            }

            DetachItemUseCancelSubscription();
            if (_playerController != null)
            {
                _playerController.ItemUseCancelRequested -= HandleItemUseCancelRequested;
                _playerController.ItemUseCancelRequested += HandleItemUseCancelRequested;
                _subscribedItemUseController = _playerController;
            }
        }

        private void DetachItemUseCancelSubscription()
        {
            if (_subscribedItemUseController != null)
            {
                _subscribedItemUseController.ItemUseCancelRequested -= HandleItemUseCancelRequested;
                _subscribedItemUseController = null;
            }
        }

        private void HandleItemUseCancelRequested(ItemUseCancelReason reason)
        {
            if (RequestCancelActiveItemUse(reason) && reason == ItemUseCancelReason.Fire && _playerController != null)
            {
                _playerController.SuppressFireThisFrame = true;
            }
        }

        private ZseAmbientAndFoleyController ResolveAmbientAndFoleyController()
        {
            if (_ambientAndFoleyController == null)
            {
                _ambientAndFoleyController = FindAnyObjectByType<ZseAmbientAndFoleyController>();
            }

            return _ambientAndFoleyController;
        }

        private void SyncLocalMovementAndCombatFeelContext()
        {
            bool inRaid;
            bool isUsingItem;
            bool isBleeding;
            float hpRatio01 = 1.0f;

            if (IsAuthority)
            {
                inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
                isUsingItem = inRaid && _survival != null && _survival.IsUsingItem;
                isBleeding = inRaid && _survival != null && _survival.IsBleeding;
                PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
                if (combat != null && combat.EffectiveMaxHp > 0)
                {
                    hpRatio01 = Mathf.Clamp01((float)combat.CurrentHp / combat.EffectiveMaxHp);
                }
            }
            else
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                inRaid = _cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                         (GameLoopPhase)_cachedNetAuth.LoopPhase.Value == GameLoopPhase.InRaid &&
                         !_clientOutcomeRecorded;
                isUsingItem = inRaid && _clientLocalIsUsingItem;
                isBleeding = false;
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                    _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
                {
                    isBleeding = snap.Bleeding > 0;
                    if (snap.MaxHealth > 0.01f)
                    {
                        hpRatio01 = Mathf.Clamp01(snap.Health / snap.MaxHealth);
                    }
                }
            }

            bool spectating = IsSpectating;
            if (_playerController != null)
            {
                _playerController.SetSpectatorModeActive(spectating);
                _playerController.SetItemUseActive(isUsingItem);
                _playerController.SetInteractableTargetInRange(inRaid && !spectating && HasAnyInteractableInRange());
                if (isUsingItem && _playerController.IsSprintCancelRequestedThisFrame)
                {
                    RequestCancelActiveItemUse(ItemUseCancelReason.Sprint);
                }
            }

            if (_combatBridge != null)
            {
                _combatBridge.SetItemUseActive(isUsingItem);
                _combatBridge.SetExternalSwayContext(isBleeding, hpRatio01);
            }
        }

        private void SyncHostDamageOutcomeToLocalCombat(CoopDamageResult dmgRes)
        {
            if (_combatBridge == null || _combatBridge.CombatState == null)
            {
                return;
            }

            PlayerCombatState combat = _combatBridge.CombatState;
            if (dmgRes.LifeStateAfter == PlayerLifeState.Downed)
            {
                _combatBridge.CancelActiveReload();
                // MS3-01: Also cancel active item use, revive hold, and close inventory immediately on Downed.
                _survival?.CancelActiveItemUse();
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                SetInventoryOverlayOpen(false);
                // Clamp CombatState to 1 HP so PlayerDied/Solo instant death stays suppressed while Downed.
                int clampDelta = Math.Max(0, combat.CurrentHp - 1);
                if (clampDelta > 0)
                {
                    combat.ApplyDamage(clampDelta, applyArmorMitigation: false);
                }
            }
            else if (dmgRes.LifeStateAfter == PlayerLifeState.Dead)
            {
                _combatBridge.RequestApplyDamage(9999, applyArmorMitigation: false);
            }
            else if (dmgRes.DamageApplied > 0f)
            {
                int apply = Mathf.Max(1, Mathf.RoundToInt(dmgRes.DamageApplied));
                if (apply >= combat.CurrentHp)
                {
                    apply = Math.Max(0, combat.CurrentHp - 1);
                }

                if (apply > 0)
                {
                    combat.ApplyDamage(apply, applyArmorMitigation: false);
                }
            }
        }

        private void HandlePostDamageSquadOutcomes(ulong targetClientId, CoopDamageResult dmgRes)
        {
            if (dmgRes.TransitionedToDowned)
            {
                CoopRaidParticipantState p = _participantSystem.GetParticipant(targetClientId);
                string name = p != null ? p.DisplayName : $"Spieler #{targetClientId}";
                ShowToast(string.Format(CultureInfo.InvariantCulture, "{0} ist AM BODEN! [E] Wiederbeleben!", name), 3.5f);
            }

            if (dmgRes.TriggeredSquadWipe)
            {
                CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
                if (coop != null)
                {
                    _participantSystem.SyncOutcomesToLobby(coop.LobbyState);
                }

                ulong hostId = LocalClientId;
                for (int i = 0; i < _participantSystem.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participantSystem.Participants[i];
                    if (p != null && p.ClientId != hostId && p.LifeState == PlayerLifeState.Dead)
                    {
                        SendClientRaidOutcomeNotification(p.ClientId, extracted: false, isInfected: false, RaidOutcome.Died);
                    }
                }

                // BUG-7.8: NEVER overwrite an already-extracted Host's outcome with Died on squad wipe!
                if (_hostPendingFinishRecorded && _hostPendingFinishWasExtraction)
                {
                    CompletePendingHostFinishIntoSummary();
                }
                else
                {
                    ShowToast("TRUPP AUSGELÖSCHT — SQUAD WIPE!", 4.0f);
                    RequestCompleteDeath(RaidOutcome.Died);
                }
            }

            RefreshRaidHud();
        }

        // Issue #37: Firearm friendly-fire hits may cause bleeding (Host victim uses the same deterministic raider-hit roll).
        private const float FriendlyFireFirearmBleedChance = 0.35f;
        private int _friendlyFireHitsResolved;

        public int FriendlyFireHitsResolved => _friendlyFireHitsResolved;

        /// <summary>
        /// Issue #37: Host-only query — closest living teammate (never the attacker) crossed by a shot ray within
        /// <paramref name="maxDistance"/>. Uses validated participant foot positions (Core.Simulation hitbox math).
        /// </summary>
        public bool TryResolveFriendlyFireRay(
            ulong attackerClientId,
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            out ulong targetClientId,
            out float distance)
        {
            targetClientId = ulong.MaxValue;
            distance = float.PositiveInfinity;
            if (!IsAuthority || _participantSystem == null)
            {
                return false;
            }

            return _participantSystem.TryFindFriendlyFireRayTarget(
                attackerClientId,
                new SimVector3(origin.x, origin.y, origin.z),
                new SimVector3(direction.x, direction.y, direction.z),
                maxDistance,
                out targetClientId,
                out distance);
        }

        /// <summary>Issue #37: Host-only query — closest living teammate inside the attacker's melee arc with wall-occlusion check.</summary>
        public bool TryResolveFriendlyFireMelee(
            ulong attackerClientId,
            Vector3 attackerPosition,
            Vector3 forward,
            float rangeMeters,
            out ulong targetClientId,
            out float flatDistance,
            float minFacingDot = CoopFriendlyFireRules.MeleeMinFacingDot)
        {
            targetClientId = ulong.MaxValue;
            flatDistance = float.PositiveInfinity;
            if (!IsAuthority || _participantSystem == null || !_participantSystem.Config.FriendlyFireEnabled || _participantSystem.IsSoloSession)
            {
                return false;
            }

            var simAttacker = new SimVector3(attackerPosition.x, attackerPosition.y, attackerPosition.z);
            var simForward = new SimVector3(forward.x, forward.y, forward.z);
            Vector3 losOrigin = new Vector3(attackerPosition.x, attackerPosition.y + 1.25f, attackerPosition.z);

            for (int i = 0; i < _participantSystem.Participants.Count; i++)
            {
                CoopRaidParticipantState p = _participantSystem.Participants[i];
                if (p == null || p.ClientId == attackerClientId || p.LifeState != PlayerLifeState.Alive)
                {
                    continue;
                }

                if (!CoopFriendlyFireRules.IsInsideMeleeArc(simAttacker, simForward, rangeMeters, p.Position, out float d, minFacingDot) ||
                    d >= flatDistance)
                {
                    continue;
                }

                Vector3 chestPos = new Vector3(p.PosX, p.PosY + 1.25f, p.PosZ);
                if (!PlayerCombatBridge.HasMeleeLineOfSight(losOrigin, chestPos, null, null, _clientMeleeLosBuffer))
                {
                    continue;
                }

                flatDistance = d;
                targetClientId = p.ClientId;
            }

            return targetClientId != ulong.MaxValue;
        }

        public Vector3 GetParticipantChestWorldPosition(ulong clientId)
        {
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return new Vector3(p.PosX, p.PosY + 1.25f, p.PosZ);
            }

            return Vector3.zero;
        }

        /// <summary>
        /// Issue #37: Applies Host-authoritative friendly fire (Host is the only writer of HP/Bleed/LifeState) and
        /// routes feedback: victim toast + damage sync, attacker toast, Downed/Squad-Wipe handling, immediate push.
        /// </summary>
        public CoopDamageResult ApplyFriendlyFireOnHost(ulong attackerClientId, ulong targetClientId, int damage, bool isFirearm)
        {
            if (!IsAuthority || _participantSystem == null || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return default;
            }

            double roll = ((_friendlyFireHitsResolved + _currentRaidKills) % 10) * 0.1 + 0.05;
            CoopDamageResult res = _participantSystem.ApplyFriendlyFireDamage(
                attackerClientId,
                targetClientId,
                damage,
                causesBleed: isFirearm,
                bleedRoll01: roll);
            if (!res.Applied)
            {
                return res;
            }

            _friendlyFireHitsResolved++;
            CoopRaidParticipantState attacker = _participantSystem.GetParticipant(attackerClientId);
            CoopRaidParticipantState victim = _participantSystem.GetParticipant(targetClientId);
            string attackerName = attacker != null ? attacker.DisplayName : $"Spieler #{attackerClientId}";
            string victimName = victim != null ? victim.DisplayName : $"Spieler #{targetClientId}";
            string victimMsg = string.Format(CultureInfo.InvariantCulture, "EIGENBESCHUSS durch {0}! (-{1:0} HP)", attackerName, res.DamageApplied);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            bool netReady = _cachedNetAuth != null && _cachedNetAuth.IsSpawned;

            DirectionalDamageSourceKind ffDirKind = isFirearm
                ? DirectionalDamageSourceKind.RaiderGunshot
                : DirectionalDamageSourceKind.RaiderMelee;
            Vector3 attackerWorldPos = attacker != null
                ? new Vector3(attacker.PosX, attacker.PosY, attacker.PosZ)
                : Vector3.zero;

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(res);
                if (isFirearm && res.LifeStateAfter == PlayerLifeState.Alive && _survival != null)
                {
                    _survival.ApplyRaiderHitBleedDeterministic(FriendlyFireFirearmBleedChance);
                }

                if (attacker != null && res.DamageApplied > 0f)
                {
                    TriggerLocalDirectionalDamage(attackerWorldPos, Mathf.RoundToInt(res.DamageApplied), ffDirKind);
                }

                ShowToast(victimMsg, 2.8f);
            }
            else if (netReady)
            {
                if (attacker != null && res.DamageApplied > 0f)
                {
                    SendClientDirectionalDamageRpc(targetClientId, attackerWorldPos, Mathf.RoundToInt(res.DamageApplied), ffDirKind);
                }

                _cachedNetAuth.NotifyClientToastClientRpc(
                    victimMsg,
                    2.8f,
                    _cachedNetAuth.RpcTarget.Single(targetClientId, RpcTargetUse.Temp));
            }

            string attackerMsg = string.Format(CultureInfo.InvariantCulture, "TEAMTREFFER: {0}!", victimName);
            if (attackerClientId == LocalClientId)
            {
                ShowToast(attackerMsg, 2.2f);
            }
            else if (netReady)
            {
                _cachedNetAuth.NotifyClientToastClientRpc(
                    attackerMsg,
                    2.2f,
                    _cachedNetAuth.RpcTarget.Single(attackerClientId, RpcTargetUse.Temp));
            }

            HandlePostDamageSquadOutcomes(targetClientId, res);
            if (netReady)
            {
                _cachedNetAuth.PushAuthoritativeState();
            }

            return res;
        }

        public void ApplyClientWeaponSwitchOnHost(ulong clientId, byte slotIndex)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            if (!p.CanMoveAndAct || p.IsUsingItem)
            {
                return;
            }

            // A2-1 / A3-1: Switch dual-slot participant directly (cancels reload even on [1] <-> [2] swap!).
            byte targetIdx = slotIndex <= 2 ? slotIndex : (byte)2;
            if (!_participantSystem.SwitchParticipantSlot(clientId, targetIdx, _weaponCatalog))
            {
                // Fallback for legacy single-slot registrations where slot 0/1 maps via melee/firearm ids.
                byte fallbackIdx = slotIndex == 1 && !string.IsNullOrEmpty(p.Slot2WeaponId) ? (byte)1
                    : (!string.IsNullOrEmpty(p.Slot1WeaponId) ? (byte)0 : (byte)2);
                _participantSystem.SwitchParticipantSlot(clientId, fallbackIdx, _weaponCatalog);
            }

            _clientSpreadBloomByClientId.Remove(clientId);

            // BUG-062: Push authoritative state immediately so Client receives confirmation within 1 tick
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }


        public void ApplyClientCycleFireModeOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!_participantSystem.TryCycleFireMode(clientId, wCfg, out WeaponFireMode newMode))
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();

            string msg = $"Feuermodus: {WeaponUiFormatter.GetFireModeDisplayNameDe(newMode)}";
            if (clientId == LocalClientId)
            {
                ShowToast(msg, 1.4f);
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.NotifyClientToastClientRpc(
                    msg,
                    1.4f,
                    _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
        }

        public void ApplyClientReloadOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!p.CanMoveAndAct || p.IsUsingItem || !p.IsActiveSlotFirearm(wCfg))
            {
                return;
            }

            if (p.IsReloading)
            {
                return;
            }

            int availableReserve = p.GetActiveSlotAmmoReserve();
            if (availableReserve <= 0 && p.AmmoReserve <= 0)
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                        2,
                        1,
                        false,
                        false,
                        Vector3.zero,
                        Vector3.up,
                        (byte)CombatSurfaceType.None,
                        (byte)CombatHitZone.Body,
                        false,
                        "Keine Reserve-Munition!",
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }

                return;
            }

            // A3-1: Route ALL firearms (both shotguns and magazine weapons) through Host-authoritative timed reloads!
            if (_participantSystem.TryStartParticipantReload(clientId, wCfg) && _cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushAuthoritativeState();
            }
        }

        private struct ClientMeleeCandidate
        {
            public ZombieEnemyController Zombie;
            public RaiderEnemyController Raider;
            public ulong FriendlyFireClientId;
            public bool IsFriendlyFire;
            public float FlatDistance;
            public Vector3 HitPoint;
        }

        private readonly Collider[] _clientMeleeOverlapBuffer = new Collider[192];
        private readonly RaycastHit[] _clientMeleeLosBuffer = new RaycastHit[32];
        private readonly List<ClientMeleeCandidate> _clientMeleeCandidatesScratch = new List<ClientMeleeCandidate>(8);
        private readonly HashSet<IDamageableTarget> _clientMeleeSeenTargetsScratch = new HashSet<IDamageableTarget>();
        private readonly RaycastHit[] _clientShotRaycastBuffer = new RaycastHit[64];
        private int _clientShotSequence;

        /// <summary>
        /// Issue #37 &amp; #62: Closest blocking world/enemy hit along a shot, skipping every player body (local Host
        /// capsule and remote teammate avatars) and preferring the same enemy's dedicated HeadHitbox when unoccluded.
        /// </summary>
        private bool TryRaycastWorldIgnoringPlayers(Vector3 origin, Vector3 direction, float range, out RaycastHit closest)
        {
            closest = default;
            int count = Physics.RaycastNonAlloc(origin, direction, _clientShotRaycastBuffer, range, ZsePhysicsLayers.BallisticRaycastMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            float bestWorldObstacleDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider col = _clientShotRaycastBuffer[i].collider;
                if (col == null ||
                    col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                    col.GetComponentInParent<CoopRemotePlayerAvatar>() != null)
                {
                    continue;
                }

                float hitDist = _clientShotRaycastBuffer[i].distance;
                if (col.GetComponentInParent<IDamageableTarget>() == null && hitDist < bestWorldObstacleDist)
                {
                    bestWorldObstacleDist = hitDist;
                }

                if (hitDist < best)
                {
                    best = hitDist;
                    closest = _clientShotRaycastBuffer[i];
                    found = true;
                }
            }

            if (found)
            {
                CombatHitZoneResolver.TryPreferDedicatedHeadHit(
                    _clientShotRaycastBuffer,
                    count,
                    bestWorldObstacleDist,
                    ref closest,
                    ref best);
            }

            return found;
        }

        public void ApplyClientAttackOnHost(ulong clientId, Vector3 origin, Vector3 direction, byte weaponIndex)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            // A3-2: Block attacks while downed/dead/using item and ignore untrusted weaponIndex!
            if (!p.CanMoveAndAct || p.IsUsingItem || direction.sqrMagnitude < 0.001f)
            {
                return;
            }

            Vector3 pPos = new Vector3(p.PosX, p.PosY, p.PosZ);
            if ((origin - pPos).sqrMagnitude > 20f)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProgressionModifiers pMods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            bool isFirearm = p.IsActiveSlotFirearm(wCfg);
            string activeWeaponId = p.GetActiveSlotWeaponId();
            WeaponAttachmentFlags activeAtts = isFirearm ? p.GetActiveSlotAttachments() : WeaponAttachmentFlags.None;
            bool isUnarmedFists = p.ActiveSlotIndex == 2 || (!isFirearm && string.IsNullOrWhiteSpace(activeWeaponId));
            WeaponStatsSnapshot snap = isFirearm
                ? wCfg.BuildWeaponStatsSnapshot(activeWeaponId, activeAtts, pMods)
                : (isUnarmedFists
                    ? PlayerCombatState.BuildUnarmedStatsSnapshot(pMods)
                    : wCfg.BuildWeaponStatsSnapshot(activeWeaponId, WeaponAttachmentFlags.None, pMods));

            // Host-authoritative attack cooldown gate BEFORE deducting ammo/stamina or sending toast feedback.
            if (!_participantSystem.TryValidateAndConsumeAttackCooldown(clientId, _currentRaidElapsedSeconds, snap, isFirearm))
            {
                return;
            }

            _participantsEnteredCombatOrLoot.Add(clientId);
            _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);

            if (isFirearm)
            {
                int slotMag = p.GetActiveSlotAmmoInMag();
                int slotReserve = p.GetActiveSlotAmmoReserve();
                if (p.IsReloading)
                {
                    if (p.IsShotgunShellReload && slotMag >= 1)
                    {
                        _participantSystem.TryInterruptParticipantShotgunReloadForFire(clientId);
                    }
                    else
                    {
                        return;
                    }
                }

                if (slotMag <= 0)
                {
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        string msg = slotReserve > 0 ? "Magazin leer — [R] Nachladen!" : "Keine Munition!";
                        _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                            2,
                            1,
                            false,
                            false,
                            Vector3.zero,
                            Vector3.up,
                            (byte)CombatSurfaceType.None,
                            (byte)CombatHitZone.Body,
                            false,
                            msg,
                            _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    }

                    return;
                }

                // Deduct arm stamina on client firearm shot (parity with Host CombatSystem).
                if (snap.ArmStaminaCost > 0.001f)
                {
                    float baseRegenDelay = _combatBridge != null && _combatBridge.Config != null
                        ? _combatBridge.Config.CombatStaminaRegenDelaySeconds
                        : 0.65f;
                    _participantSystem.ConsumeArmStamina(clientId, snap.ArmStaminaCost, baseRegenDelay);
                }

                string activeAmmoId = p.GetActiveSlotAmmoItemId();
                if (p.Loadout != null && !string.IsNullOrWhiteSpace(activeAmmoId))
                {
                    int currentBackpackAmmo = p.Loadout.BackpackGrid.GetCount(activeAmmoId);
                    if (currentBackpackAmmo > 0)
                    {
                        p.Loadout.SyncAmmoCount(activeAmmoId, currentBackpackAmmo - 1);
                    }
                }

                int nextMag = Math.Max(0, slotMag - 1);
                int nextReserve = p.UsesLoadoutBackedAmmo
                    ? Math.Max(0, p.GetSlotAmmoReserve(p.ActiveSlotIndex, wCfg) + (slotMag - nextMag) - 1)
                    : slotReserve;
                _participantSystem.UpdateAmmoAndSurvival(clientId, nextMag, nextReserve, p.LegStamina, p.ArmStamina);
                if (p.UsesLoadoutBackedAmmo)
                {
                    p.SyncLegacySlotViews(wCfg);
                }
            }
            else if (p.ArmStamina < snap.ArmStaminaCost)
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                        2,
                        isUnarmedFists ? (byte)2 : (byte)0,
                        false,
                        false,
                        Vector3.zero,
                        Vector3.up,
                        (byte)CombatSurfaceType.None,
                        (byte)CombatHitZone.Body,
                        false,
                        "Keine Arm-Ausdauer!",
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }

                return;
            }
            else
            {
                // BUG-8.7: ConsumeArmStamina already multiplies by ArmStaminaRegenDelayMultiplier — do NOT multiply twice!
                float armRegenDelay = _combatBridge != null && _combatBridge.Config != null
                    ? _combatBridge.Config.CombatStaminaRegenDelaySeconds
                    : 0.65f;
                _participantSystem.ConsumeArmStamina(clientId, snap.ArmStaminaCost, armRegenDelay);
            }

            long tickCount = _combatBridge != null && _combatBridge.CombatState != null ? _combatBridge.CombatState.TickCount : 0L;
            _noiseBus?.Emit(
                new SimVector3(pPos.x, pPos.y, pPos.z),
                snap.EffectiveNoiseRadius,
                snap.EffectiveNoiseIntensity,
                isFirearm ? NoiseSourceType.Gunshot : NoiseSourceType.MeleeSwing,
                _currentRaidElapsedSeconds,
                tickCount);

            string weaponId = isFirearm ? activeWeaponId : (isUnarmedFists ? "unarmed" : activeWeaponId);
            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(weaponId, activeAtts);
            bool isBlade = !isFirearm && !isUnarmedFists && profile.MeleeCategory == MeleeWeaponCategory.Blade;
            float baseHeadshotMult = _combatBridge != null && _combatBridge.Config != null
                ? _combatBridge.Config.HeadshotDamageMultiplier
                : CombatImpactRules.DefaultHeadshotDamageMultiplier;
            float headshotMult = baseHeadshotMult * snap.HeadshotBonusMultiplier;
            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);

            Vector3 normDir = direction.normalized;
            bool hitAny = false;
            bool killedAny = false;
            bool hitEnvironment = false;
            Vector3 lastImpactPoint = origin + (normDir * snap.RangeMeters);
            Vector3 lastImpactNormal = -normDir;
            CombatSurfaceType lastSurfaceType = CombatSurfaceType.None;
            CombatHitZone lastHitZone = CombatHitZone.Body;
            bool hasBestAudio = false;
            CombatSurfaceType bestAudioSurface = CombatSurfaceType.None;
            CombatHitZone bestAudioHitZone = CombatHitZone.Body;

            if (isFirearm)
            {
                int pellets = Math.Max(1, snap.PelletCount);
                WeaponFireMode activeFireMode = snap.NormalizeFireMode(p.GetActiveSlotFireMode());
                float modeSpreadMul = snap.GetEffectiveSpreadMultiplier(activeFireMode);

                // A3-2 / BUG-8.12: Full Hipfire/ADS/Airborne spread + sustained bloom parity with Host!
                float serverNow = (float)_currentRaidElapsedSeconds;
                _clientSpreadBloomByClientId.TryGetValue(clientId, out ClientSpreadBloomState bloomState);
                float dtSinceLast = bloomState.LastShotServerTime > 0f
                    ? Math.Max(0f, serverNow - bloomState.LastShotServerTime)
                    : 0f;
                if (bloomState.BloomDegrees > 0f && snap.BloomDecayPerSecondDegrees > 0f && dtSinceLast > 0f)
                {
                    bloomState.BloomDegrees = Math.Max(0f, bloomState.BloomDegrees - (snap.BloomDecayPerSecondDegrees * dtSinceLast));
                }

                bool isAirborne = false;
                CoopRemotePlayerAvatar avSpread = null;
                if (_cachedNetAuth != null && _cachedNetAuth.ActiveRemoteAvatars.TryGetValue(clientId, out avSpread) && avSpread != null)
                {
                    isAirborne = avSpread.IsAirborne;
                }
                float adsBlend = avSpread != null && avSpread.IsAiming ? 1f : 0f;
                float baseSpread = snap.SpreadHipDegrees + ((snap.SpreadAdsDegrees - snap.SpreadHipDegrees) * adsBlend);
                float airborneMul = isAirborne ? 1.5f : 1.0f;
                float spreadDeg;
                if (pellets > 1)
                {
                    spreadDeg = Math.Max(2.5f, baseSpread) * modeSpreadMul * airborneMul;
                }
                else if (isAirborne || modeSpreadMul > 1.001f || bloomState.BloomDegrees > 0.01f)
                {
                    float dynamicBase = isAirborne ? baseSpread : (modeSpreadMul > 1.001f ? baseSpread * 0.45f * modeSpreadMul : 0f);
                    spreadDeg = Math.Max(0f, (dynamicBase + bloomState.BloomDegrees) * airborneMul);
                }
                else
                {
                    // Grounded first Semi shot follows Client's aimed ray without double-applying hipfire cone (320m AWP / tight hitbox parity).
                    spreadDeg = 0f;
                }

                if (snap.SustainedBloomPerShotDegrees > 0f && snap.MaxSustainedBloomDegrees > 0f)
                {
                    float bloomGain = snap.SustainedBloomPerShotDegrees * modeSpreadMul * snap.BloomMultiplier;
                    bloomState.BloomDegrees = Math.Min(snap.MaxSustainedBloomDegrees, bloomState.BloomDegrees + bloomGain);
                }
                bloomState.LastShotServerTime = serverNow;
                _clientSpreadBloomByClientId[clientId] = bloomState;

                _clientShotSequence++;

                float effRange = snap.EffectiveRangeMeters;
                float maxRange = snap.MaxBallisticRangeMeters;
                float v0 = snap.MuzzleVelocityMps;
                float gScale = snap.BulletDropGravityScale;
                float zeroRange = snap.ZeroingRangeMeters;
                float minFalloff = snap.MinDamageFalloffMultiplier;
                float segLen = BallisticsRules.GetRecommendedSegmentLengthMeters(maxRange, v0);
                int segCount = BallisticsRules.GetSegmentCount(maxRange, segLen);
                var simOrigin = new SimVector3(origin.x, origin.y, origin.z);
                lastImpactPoint = origin + (normDir * maxRange);
                float pelletKnockback = profile.KnockbackImpulseMeters / Mathf.Sqrt(pellets);

                // Issue #92: autoSyncTransforms is off; flush bone-following hitboxes before client firearm raycasts (Co-op parity with Host).
                Physics.SyncTransforms();

                for (int pellet = 0; pellet < pellets; pellet++)
                {
                    Vector3 rayDir = normDir;
                    if (spreadDeg > 0.01f)
                    {
                        Vector3 upRef = Mathf.Abs(normDir.y) > 0.94f ? Vector3.right : Vector3.up;
                        Vector3 right = Vector3.Cross(upRef, normDir).normalized;
                        Vector3 up = Vector3.Cross(normDir, right).normalized;
                        float effectiveHalfAngle = pellets == 1 ? spreadDeg * 0.30f : spreadDeg;
                        float radialFrac = pellets == 1
                            ? (adsBlend > 0.5f ? 0.25f : 0.55f)
                            : (pellet == 0 ? 0.18f : Mathf.Sqrt(0.25f + 0.75f * ((float)pellet / Math.Max(1, pellets - 1))));
                        float angleRad = (pellet * 2.3999632f) + (_clientShotSequence * 0.73f);
                        float coneRad = Mathf.Deg2Rad * effectiveHalfAngle * radialFrac;
                        float sinCone = Mathf.Sin(coneRad);
                        rayDir = ((normDir * Mathf.Cos(coneRad)) + (right * Mathf.Cos(angleRad) + up * Mathf.Sin(angleRad)) * sinCone).normalized;
                    }

                    var simDir = new SimVector3(rayDir.x, rayDir.y, rayDir.z);
                    for (int s = 0; s < segCount; s++)
                    {
                        float d0 = s * segLen;
                        float d1 = Math.Min(maxRange, (s + 1) * segLen);
                        BallisticsRules.SampleBallisticSegment(simOrigin, simDir, d0, d1, v0, gScale, zeroRange, out SimVector3 simP0, out SimVector3 simP1);
                        var p0 = new Vector3(simP0.X, simP0.Y, simP0.Z);
                        var p1 = new Vector3(simP1.X, simP1.Y, simP1.Z);
                        Vector3 segDelta = p1 - p0;
                        float segDist = segDelta.magnitude;
                        if (segDist <= 0.0001f)
                        {
                            continue;
                        }

                        Vector3 segDir = segDelta / segDist;
                        lastImpactPoint = p1;

                        // Issue #37: Closest world hit ignoring player bodies (teammates are resolved via Core hitboxes below,
                        // and the shooter's own body can never block or be hit by its own shot).
                        bool hasWorldHit = TryRaycastWorldIgnoringPlayers(p0, segDir, segDist, out RaycastHit hit);
                        float worldSegDist = hasWorldHit ? hit.distance : segDist;
                        if (TryResolveFriendlyFireRay(clientId, p0, segDir, worldSegDist, out ulong ffTarget, out float ffDist))
                        {
                            hitAny = true;
                            float distRatio = Mathf.Clamp01(ffDist / segDist);
                            float hitTravelDist = d0 + ((d1 - d0) * distRatio);
                            int finalDmg = BallisticsRules.EvaluateDamageAtDistance(snap.Damage, hitTravelDist, effRange, maxRange, minFalloff);
                            lastImpactPoint = p0 + (segDir * ffDist);
                            lastImpactNormal = -segDir;
                            lastSurfaceType = CombatSurfaceType.Flesh;
                            if (!hasBestAudio || bestAudioSurface != CombatSurfaceType.Flesh)
                            {
                                bestAudioSurface = CombatSurfaceType.Flesh;
                                bestAudioHitZone = CombatHitZone.Body;
                                hasBestAudio = true;
                            }

                            ApplyFriendlyFireOnHost(clientId, ffTarget, finalDmg, isFirearm: true);
                            if (vfx != null)
                            {
                                var ffImpact = new CombatImpactEvent
                                {
                                    HitPoint = lastImpactPoint,
                                    HitNormal = lastImpactNormal,
                                    AttackDirection = segDir,
                                    SurfaceType = CombatSurfaceType.Flesh,
                                    HitZone = CombatHitZone.Body,
                                    WeaponId = weaponId,
                                    Attachments = p.ActiveAttachments,
                                    PelletCount = pellets,
                                    IsMelee = false,
                                    IsBlade = false,
                                    IsKill = false,
                                    IsLocalPlayerAttacker = false,
                                    IsEnvironmentHit = false
                                };
                                vfx.PlayImpact(in ffImpact);
                            }

                            break;
                        }

                        if (hasWorldHit)
                        {
                            float distRatio = Mathf.Clamp01(hit.distance / segDist);
                            float hitTravelDist = d0 + ((d1 - d0) * distRatio);
                            int distDmg = BallisticsRules.EvaluateDamageAtDistance(snap.Damage, hitTravelDist, effRange, maxRange, minFalloff);
                            Vector3 hitNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal : -segDir;
                            lastImpactPoint = hit.point;
                            lastImpactNormal = hitNormal;

                            ZombieEnemyController zombie = hit.collider != null ? hit.collider.GetComponentInParent<ZombieEnemyController>() : null;
                            if (zombie != null && zombie.IsAlive)
                            {
                                CombatHitZone hitZone = CombatHitZoneResolver.ClassifyTargetHit(zombie, hit.collider, hit.point, p0, segDir, isMelee: false);
                                int finalDmg = CombatImpactRules.ApplyHitZoneDamage(distDmg, hitZone, headshotMult);
                                bool pelletKilled = zombie.ApplyHostDamage(finalDmg, hit.point, segDir, pelletKnockback, hitZone, weaponId, isMelee: false, out bool mitigatedByArmor, snap.ArmorPenetrationBonus, origin);
                                CombatSurfaceType impactSurface = mitigatedByArmor ? CombatSurfaceType.Metal : CombatSurfaceType.Flesh;
                                hitAny = true;
                                lastSurfaceType = impactSurface;
                                if (hitZone == CombatHitZone.Head ||
                                    !hasBestAudio ||
                                    (bestAudioSurface != CombatSurfaceType.Flesh && bestAudioSurface != CombatSurfaceType.Metal) ||
                                    (bestAudioSurface == CombatSurfaceType.Metal && impactSurface == CombatSurfaceType.Flesh))
                                {
                                    lastHitZone = hitZone;
                                    bestAudioSurface = impactSurface;
                                    bestAudioHitZone = hitZone;
                                    hasBestAudio = true;
                                }

                                if (pelletKilled)
                                {
                                    killedAny = true;
                                    _participantSystem?.RecordParticipantKill(clientId, isRaider: false, isHeadshot: hitZone == CombatHitZone.Head);
                                    RecordSquadZombieKill(zombie.Archetype);
                                }

                                if (vfx != null)
                                {
                                    var zImpact = new CombatImpactEvent
                                    {
                                        HitPoint = hit.point,
                                        HitNormal = hitNormal,
                                        AttackDirection = segDir,
                                        SurfaceType = impactSurface,
                                        HitZone = hitZone,
                                        WeaponId = weaponId,
                                        Attachments = p.ActiveAttachments,
                                        PelletCount = pellets,
                                        IsMelee = false,
                                        IsBlade = false,
                                        IsKill = pelletKilled,
                                        IsLocalPlayerAttacker = false,
                                        IsEnvironmentHit = false
                                    };
                                    vfx.PlayImpact(in zImpact);
                                }

                                break;
                            }

                            RaiderEnemyController raider = hit.collider != null ? hit.collider.GetComponentInParent<RaiderEnemyController>() : null;
                            if (raider != null && raider.IsAlive)
                            {
                                CombatHitZone hitZone = CombatHitZoneResolver.ClassifyTargetHit(raider, hit.collider, hit.point, p0, segDir, isMelee: false);
                                int finalDmg = CombatImpactRules.ApplyHitZoneDamage(distDmg, hitZone, headshotMult);
                                bool pelletKilled = raider.ApplyHostDamage(finalDmg, hit.point, segDir, pelletKnockback, hitZone, weaponId, isMelee: false, out bool raiderMitigatedByArmor, snap.ArmorPenetrationBonus, origin);
                                CombatSurfaceType raiderSurface = raiderMitigatedByArmor ? CombatSurfaceType.Metal : CombatSurfaceType.Flesh;
                                hitAny = true;
                                lastSurfaceType = raiderSurface;
                                if (hitZone == CombatHitZone.Head ||
                                    !hasBestAudio ||
                                    (bestAudioSurface != CombatSurfaceType.Flesh && bestAudioSurface != CombatSurfaceType.Metal) ||
                                    (bestAudioSurface == CombatSurfaceType.Metal && raiderSurface == CombatSurfaceType.Flesh))
                                {
                                    lastHitZone = hitZone;
                                    bestAudioSurface = raiderSurface;
                                    bestAudioHitZone = hitZone;
                                    hasBestAudio = true;
                                }

                                if (pelletKilled)
                                {
                                    killedAny = true;
                                    _participantSystem?.RecordParticipantKill(clientId, isRaider: true, isHeadshot: hitZone == CombatHitZone.Head);
                                    RecordSquadRaiderKill(raider.ActiveRole);
                                }

                                if (vfx != null)
                                {
                                    var rImpact = new CombatImpactEvent
                                    {
                                        HitPoint = hit.point,
                                        HitNormal = hitNormal,
                                        AttackDirection = segDir,
                                        SurfaceType = raiderSurface,
                                        HitZone = hitZone,
                                        WeaponId = weaponId,
                                        Attachments = p.ActiveAttachments,
                                        PelletCount = pellets,
                                        IsMelee = false,
                                        IsBlade = false,
                                        IsKill = pelletKilled,
                                        IsLocalPlayerAttacker = false,
                                        IsEnvironmentHit = false
                                    };
                                    vfx.PlayImpact(in rImpact);
                                }

                                break;
                            }

                            CombatSurfaceType surf = CombatSurfaceClassifier.Classify(hit.collider, hit.point);
                            if (!hitAny)
                            {
                                hitEnvironment = true;
                                lastSurfaceType = surf;
                                lastHitZone = CombatHitZone.Body;
                            }

                            if (!hasBestAudio)
                            {
                                bestAudioSurface = surf;
                                bestAudioHitZone = CombatHitZone.Body;
                                hasBestAudio = true;
                            }

                            if (vfx != null)
                            {
                                var envImpact = new CombatImpactEvent
                                {
                                    HitPoint = hit.point,
                                    HitNormal = hitNormal,
                                    AttackDirection = segDir,
                                    SurfaceType = surf,
                                    HitZone = CombatHitZone.Body,
                                    WeaponId = weaponId,
                                    Attachments = p.ActiveAttachments,
                                    PelletCount = pellets,
                                    IsMelee = false,
                                    IsBlade = false,
                                    IsKill = false,
                                    IsLocalPlayerAttacker = false,
                                    IsEnvironmentHit = true
                                };
                                vfx.PlayImpact(in envImpact);
                            }

                            break;
                        }
                    }
                }
            }
            else
            {
                // Unified melee surface-range (CombatImpactRules.IsWithinMeleeSurfaceRange), 3-ray LOS & 2H cleave matching Host ResolveMeleeHit.
                Vector3 flatDir = new Vector3(normDir.x, 0f, normDir.z);
                if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
                flatDir.Normalize();

                var simPos = new SimVector3(pPos.x, pPos.y, pPos.z);
                var simFwd = new SimVector3(flatDir.x, 0f, flatDir.z);
                Vector3 losOrigin = new Vector3(pPos.x, pPos.y + 1.25f, pPos.z);
                int maxTargets = Math.Max(1, snap.MeleeMaxTargets);

                _clientMeleeCandidatesScratch.Clear();
                _clientMeleeSeenTargetsScratch.Clear();

                // Issue #92: autoSyncTransforms is off; flush bone-following hitboxes before client melee overlap & fallback raycast (Co-op parity with Host).
                Physics.SyncTransforms();

                Vector3 center = pPos + (Vector3.up * 1.15f);
                int hitCount = Physics.OverlapSphereNonAlloc(center, snap.RangeMeters + 0.85f, _clientMeleeOverlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = _clientMeleeOverlapBuffer[i];
                    if (col == null) continue;

                    ZombieEnemyController z = col.GetComponentInParent<ZombieEnemyController>();
                    if (z != null)
                    {
                        if (!z.IsAlive || _clientMeleeSeenTargetsScratch.Contains(z)) continue;

                        Vector3 zPos = z.transform.position;
                        Vector3 closestPt = PlayerCombatBridge.GetClosestColliderPoint(col, center);
                        if (CombatImpactRules.IsWithinMeleeSurfaceRange(
                                simPos,
                                simFwd,
                                snap.RangeMeters,
                                new SimVector3(closestPt.x, closestPt.y, closestPt.z),
                                new SimVector3(zPos.x, zPos.y, zPos.z),
                                zPos.y,
                                snap.MeleeArcMinDot,
                                out float d))
                        {
                            Vector3 hitPt = zPos + (Vector3.up * 1.15f);
                            if (PlayerCombatBridge.HasAnyMeleeLineOfSight(losOrigin, z, hitPt, null, _clientMeleeLosBuffer))
                            {
                                _clientMeleeSeenTargetsScratch.Add(z);
                                _clientMeleeCandidatesScratch.Add(new ClientMeleeCandidate
                                {
                                    Zombie = z,
                                    FriendlyFireClientId = ulong.MaxValue,
                                    FlatDistance = d,
                                    HitPoint = hitPt
                                });
                            }
                        }

                        continue;
                    }

                    RaiderEnemyController r = col.GetComponentInParent<RaiderEnemyController>();
                    if (r != null && r.IsAlive && !_clientMeleeSeenTargetsScratch.Contains(r))
                    {
                        Vector3 rPos = r.transform.position;
                        Vector3 closestPt = PlayerCombatBridge.GetClosestColliderPoint(col, center);
                        if (CombatImpactRules.IsWithinMeleeSurfaceRange(
                                simPos,
                                simFwd,
                                snap.RangeMeters,
                                new SimVector3(closestPt.x, closestPt.y, closestPt.z),
                                new SimVector3(rPos.x, rPos.y, rPos.z),
                                rPos.y,
                                snap.MeleeArcMinDot,
                                out float d))
                        {
                            Vector3 hitPt = rPos + (Vector3.up * 1.15f);
                            if (PlayerCombatBridge.HasAnyMeleeLineOfSight(losOrigin, r, hitPt, null, _clientMeleeLosBuffer))
                            {
                                _clientMeleeSeenTargetsScratch.Add(r);
                                _clientMeleeCandidatesScratch.Add(new ClientMeleeCandidate
                                {
                                    Raider = r,
                                    FriendlyFireClientId = ulong.MaxValue,
                                    FlatDistance = d,
                                    HitPoint = hitPt
                                });
                            }
                        }
                    }
                }

                if (TryResolveFriendlyFireMelee(clientId, pPos, flatDir, snap.RangeMeters, out ulong ffMeleeTarget, out float ffFlatDist, snap.MeleeArcMinDot))
                {
                    _clientMeleeCandidatesScratch.Add(new ClientMeleeCandidate
                    {
                        FriendlyFireClientId = ffMeleeTarget,
                        IsFriendlyFire = true,
                        FlatDistance = ffFlatDist,
                        HitPoint = GetParticipantChestWorldPosition(ffMeleeTarget)
                    });
                }

                for (int i = 1; i < _clientMeleeCandidatesScratch.Count; i++)
                {
                    ClientMeleeCandidate key = _clientMeleeCandidatesScratch[i];
                    int j = i - 1;
                    while (j >= 0 && _clientMeleeCandidatesScratch[j].FlatDistance > key.FlatDistance)
                    {
                        _clientMeleeCandidatesScratch[j + 1] = _clientMeleeCandidatesScratch[j];
                        j--;
                    }

                    _clientMeleeCandidatesScratch[j + 1] = key;
                }

                int hitsToApply = Math.Min(maxTargets, _clientMeleeCandidatesScratch.Count);
                for (int i = 0; i < hitsToApply; i++)
                {
                    ClientMeleeCandidate c = _clientMeleeCandidatesScratch[i];
                    Vector3 hitPt = c.HitPoint;
                    CombatHitZone hitZone = CombatHitZone.Body;
                    bool killed = false;

                    hitAny = true;
                    CombatSurfaceType hitSurface = CombatSurfaceType.Flesh;
                    if (c.IsFriendlyFire)
                    {
                        ApplyFriendlyFireOnHost(clientId, c.FriendlyFireClientId, snap.Damage, isFirearm: false);
                    }
                    else if (c.Zombie != null)
                    {
                        hitPt = PlayerCombatBridge.ResolveMeleeContactPointWithCollider(origin, normDir, snap.RangeMeters, c.Zombie, null, _clientMeleeLosBuffer, out _, out Collider hitCollider);
                        hitZone = CombatHitZoneResolver.ClassifyTargetHit(c.Zombie, hitCollider, hitPt, origin, normDir, isMelee: true);
                        int finalDmg = CombatImpactRules.ApplyHitZoneDamage(snap.Damage, hitZone, headshotMult);
                        killed = c.Zombie.ApplyHostDamage(finalDmg, hitPt, normDir, profile.KnockbackImpulseMeters, hitZone, weaponId, isMelee: true, out bool mitigatedByArmor, snap.ArmorPenetrationBonus);
                        if (mitigatedByArmor)
                        {
                            hitSurface = CombatSurfaceType.Metal;
                        }
                        if (killed)
                        {
                            killedAny = true;
                            _participantSystem?.RecordParticipantKill(clientId, isRaider: false, isHeadshot: hitZone == CombatHitZone.Head);
                            RecordSquadZombieKill(c.Zombie.Archetype);
                            RefundClientMeleeKillArmStamina(clientId, p);
                        }
                    }
                    else if (c.Raider != null)
                    {
                        hitPt = PlayerCombatBridge.ResolveMeleeContactPointWithCollider(origin, normDir, snap.RangeMeters, c.Raider, null, _clientMeleeLosBuffer, out _, out Collider hitCollider);
                        hitZone = CombatHitZoneResolver.ClassifyTargetHit(c.Raider, hitCollider, hitPt, origin, normDir, isMelee: true);
                        int finalDmg = CombatImpactRules.ApplyHitZoneDamage(snap.Damage, hitZone, headshotMult);
                        killed = c.Raider.ApplyHostDamage(finalDmg, hitPt, normDir, profile.KnockbackImpulseMeters, hitZone, weaponId, isMelee: true, out bool raiderMitigatedByArmor, snap.ArmorPenetrationBonus);
                        if (raiderMitigatedByArmor)
                        {
                            hitSurface = CombatSurfaceType.Metal;
                        }
                        if (killed)
                        {
                            killedAny = true;
                            _participantSystem?.RecordParticipantKill(clientId, isRaider: true, isHeadshot: hitZone == CombatHitZone.Head);
                            RecordSquadRaiderKill(c.Raider.ActiveRole);
                            RefundClientMeleeKillArmStamina(clientId, p);
                        }
                    }

                    lastSurfaceType = hitSurface;
                    if (i == 0 || hitZone == CombatHitZone.Head)
                    {
                        lastImpactPoint = hitPt;
                        lastImpactNormal = -flatDir;
                        lastHitZone = hitZone;
                        bestAudioSurface = hitSurface;
                        bestAudioHitZone = hitZone;
                        hasBestAudio = true;
                    }

                    if (vfx != null)
                    {
                        var meleeImpact = new CombatImpactEvent
                        {
                            HitPoint = hitPt,
                            HitNormal = -flatDir,
                            AttackDirection = normDir,
                            SurfaceType = hitSurface,
                            HitZone = hitZone,
                            WeaponId = weaponId,
                            Attachments = WeaponAttachmentFlags.None,
                            PelletCount = 1,
                            IsMelee = true,
                            IsBlade = isBlade,
                            IsKill = killed,
                            IsLocalPlayerAttacker = false,
                            IsEnvironmentHit = false
                        };
                        vfx.PlayImpact(in meleeImpact);
                    }
                }

                if (!hitAny && TryRaycastWorldIgnoringPlayers(origin, normDir, snap.RangeMeters * 0.85f, out RaycastHit envHit))
                {
                    CombatSurfaceType surf = CombatSurfaceClassifier.Classify(envHit.collider, envHit.point);
                    Vector3 envNormal = envHit.normal.sqrMagnitude > 0.0001f ? envHit.normal : -normDir;
                    hitEnvironment = true;
                    lastImpactPoint = envHit.point;
                    lastImpactNormal = envNormal;
                    lastSurfaceType = surf;
                    lastHitZone = CombatHitZone.Body;
                    bestAudioSurface = surf;
                    bestAudioHitZone = CombatHitZone.Body;
                    hasBestAudio = true;

                    if (vfx != null)
                    {
                        var envMeleeImpact = new CombatImpactEvent
                        {
                            HitPoint = envHit.point,
                            HitNormal = envNormal,
                            AttackDirection = normDir,
                            SurfaceType = surf,
                            HitZone = CombatHitZone.Body,
                            WeaponId = weaponId,
                            Attachments = WeaponAttachmentFlags.None,
                            PelletCount = 1,
                            IsMelee = true,
                            IsBlade = isBlade,
                            IsKill = false,
                            IsLocalPlayerAttacker = false,
                            IsEnvironmentHit = true
                        };
                        vfx.PlayImpact(in envMeleeImpact);
                    }
                }
            }

            // Host-side 3P avatar VFX & world audio for the shooting remote client
            Vector3 muzzleWorldPos = origin;
            Vector3 muzzleWorldFwd = normDir;
            CoopRemotePlayerAvatar shooterAvatar = null;
            if (_cachedNetAuth != null && _cachedNetAuth.ActiveRemoteAvatars.TryGetValue(clientId, out shooterAvatar) && shooterAvatar != null)
            {
                if (shooterAvatar.TryGetMuzzleWorldPose(out Vector3 avatarMuzzlePos, out Vector3 avatarMuzzleFwd, out _, out _))
                {
                    muzzleWorldPos = avatarMuzzlePos;
                    muzzleWorldFwd = avatarMuzzleFwd;
                }

                if (isFirearm)
                {
                    shooterAvatar.PlayRemoteMuzzleVfx(lastImpactPoint, hasExplicitImpact: true);
                }
            }

            if (isFirearm && vfx != null)
            {
                vfx.SpawnWorldTracer(muzzleWorldPos, lastImpactPoint, weaponId, p.ActiveAttachments, Math.Max(1, snap.PelletCount));
            }

            if (hasBestAudio)
            {
                _proceduralAudio?.PlayWorldCombatImpact(bestAudioSurface, bestAudioHitZone, !isFirearm, lastImpactPoint);
            }

            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushAuthoritativeState();
                _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                    0,
                    isFirearm ? (byte)1 : (isUnarmedFists ? (byte)2 : (byte)0),
                    hitAny,
                    killedAny,
                    lastImpactPoint,
                    lastImpactNormal,
                    (byte)lastSurfaceType,
                    (byte)lastHitZone,
                    hitEnvironment,
                    string.Empty,
                    _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));

                byte vfxFlags = 0;
                if (!isFirearm) vfxFlags |= CoopCombatVfxNetEvent.FlagMelee;
                if (hitAny) vfxFlags |= CoopCombatVfxNetEvent.FlagHitTarget;
                if (killedAny) vfxFlags |= CoopCombatVfxNetEvent.FlagKill;
                if (hitEnvironment) vfxFlags |= CoopCombatVfxNetEvent.FlagEnvironmentHit;
                if (isFirearm) vfxFlags |= CoopCombatVfxNetEvent.FlagHasMuzzle;

                var vfxEvt = new CoopCombatVfxNetEvent
                {
                    AttackerClientId = clientId,
                    WeaponIdCode = CoopCombatVfxNetEvent.EncodeWeaponId(weaponId),
                    AttachmentFlags = (ushort)(isFirearm ? p.ActiveAttachments : WeaponAttachmentFlags.None),
                    MuzzlePosition = muzzleWorldPos,
                    MuzzleForward = muzzleWorldFwd,
                    ImpactPoint = lastImpactPoint,
                    ImpactNormal = lastImpactNormal,
                    SurfaceType = (byte)lastSurfaceType,
                    HitZone = (byte)lastHitZone,
                    Flags = vfxFlags,
                    PelletCount = (byte)Mathf.Clamp(isFirearm ? snap.PelletCount : 1, 1, 255)
                };
                _cachedNetAuth.BroadcastWorldCombatVfxClientRpc(vfxEvt);
            }
        }

        public void ApplyClientUseItemOnHost(ulong clientId, string itemId, string instanceId = null, bool fromSecure = false)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (!_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p) || !p.CanMoveAndAct || p.IsUsingItem)
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.NotifyClientItemUseResultClientRpc(
                        false,
                        itemId ?? string.Empty,
                        instanceId ?? string.Empty,
                        fromSecure,
                        "Aktion gerade nicht möglich.",
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
                return;
            }

            // BUG-4.1: Start timed consumable use instead of instant consumption!
            bool started = _participantSystem.TryStartTimedConsumableItem(clientId, itemId, out string feedbackDe, fromSecure, instanceId);
            if (started)
            {
                _participantsEnteredCombatOrLoot.Add(clientId);
                _participantSystem.MarkParticipantEnteredCombatOrLoot(clientId);
            }
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                if (started)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                    // Instant items (UseDurationSeconds <= 0) finish synchronously inside TryStartTimedConsumableItem!
                    if (!p.IsUsingItem)
                    {
                        _cachedNetAuth.NotifyClientItemUseResultClientRpc(
                            true,
                            itemId ?? string.Empty,
                            instanceId ?? string.Empty,
                            fromSecure,
                            feedbackDe ?? string.Empty,
                            _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    }
                }
                else
                {
                    _cachedNetAuth.NotifyClientItemUseResultClientRpc(
                        false,
                        itemId ?? string.Empty,
                        instanceId ?? string.Empty,
                        fromSecure,
                        feedbackDe ?? string.Empty,
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
            }
        }

        public CoopReviveStepResult ApplyReviveHoldOnHost(
            ulong rescuerClientId,
            ulong targetClientId,
            float deltaSeconds,
            bool useServerClockRateLimit = false)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "NO_PARTICIPANT_SYSTEM");
            }

            // BUG-7.2 / BUG-7.3 / A10-06: Remote client RPCs are strictly rate-limited by Host wall clock
            // (ignoring untrusted client deltaSeconds); Host-local E-hold uses authoritative Host deltaSeconds.
            CoopReviveStepResult result = useServerClockRateLimit
                ? _participantSystem.TickReviveHoldServerAuthoritative(rescuerClientId, targetClientId, Time.unscaledTime)
                : _participantSystem.TryStartOrHoldRevive(rescuerClientId, targetClientId, deltaSeconds);
            if (!useServerClockRateLimit && result.Status == CoopReviveStepStatus.InProgress)
            {
                _participantSystem.StampReviveHeartbeat(rescuerClientId, targetClientId, Time.unscaledTime);
            }
            if (result.Completed)
            {
                if (targetClientId == LocalClientId && _combatBridge != null && _combatBridge.CombatState != null)
                {
                    float targetHp = _coopRaidConfig != null ? _coopRaidConfig.ReviveRestoredHealth : 30f;
                    // BUG-7.4: Use ReviveFromDowned so HP=0 bleedout revives succeed cleanly!
                    _combatBridge.CombatState.ReviveFromDowned(Mathf.RoundToInt(targetHp));
                }

                ShowToast("Teammate erfolgreich wiederbelebt!", 2.8f);
            }

            return result;
        }

        public void ApplyReviveCancelOnHost(ulong rescuerClientId)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            _participantSystem.CancelReviveForRescuer(rescuerClientId);
        }

        public void ApplyClientExtractOnHost(ulong clientId)
        {
            ApplyClientExtractOnHost(clientId, enforceZoneAndCountdown: false);
        }

        public void ApplyClientExtractOnHost(ulong clientId, bool enforceZoneAndCountdown)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            CoopRaidParticipantState p = _participantSystem.GetParticipant(clientId);
            if (p == null || p.IsFinished || !p.CanMoveAndAct)
            {
                return;
            }

            if (enforceZoneAndCountdown)
            {
                Vector3 pPos = new Vector3(p.PosX, p.PosY, p.PosZ);
                if (FindActiveExtractionZone(pPos) == null ||
                    p.ExtractionState == null ||
                    !p.ExtractionState.HasCompletedExtraction)
                {
                    return;
                }
            }

            bool infected = p.Infection != null && p.Infection.IsInfected;
            if (!_participantSystem.MarkExtracted(clientId, infected))
            {
                return;
            }

            CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
            if (coop != null)
            {
                _participantSystem.SyncOutcomesToLobby(coop.LobbyState);
            }

            // BUG-058: Notify extracted client so its persistent profile saves Loot, XP, Credits & Infection!
            SendClientRaidOutcomeNotification(
                clientId,
                extracted: true,
                isInfected: infected,
                deathOutcome: infected ? RaidOutcome.ExtractedInfected : RaidOutcome.Extracted);

            // R1-01: If extracting this client triggered a squad wipe of remaining downed teammates, notify them before host finishes!
            NotifyUnnotifiedDeadClientsOnHost();

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();

            ShowToast(string.Format(CultureInfo.InvariantCulture, "{0} hat extrahiert!", p.DisplayName), 2.8f);

            // Prevent Host-Spectator softlock: if Host already extracted/died and all squad members are now finished,
            // transition cleanly into the Raid Summary!
            if (_hostPendingFinishRecorded && _participantSystem.AreAllSquadMembersFinished())
            {
                CompletePendingHostFinishIntoSummary();
            }
        }

        private void NotifyUnnotifiedDeadClientsOnHost()
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            bool sentAny = false;
            for (int i = 0; i < _participantSystem.Participants.Count; i++)
            {
                CoopRaidParticipantState p = _participantSystem.Participants[i];
                if (p == null || p.ClientId == LocalClientId || p.IsDisconnected)
                {
                    continue;
                }

                if (p.LifeState == PlayerLifeState.Dead && !_notifiedOutcomeClientIds.Contains(p.ClientId))
                {
                    RaidOutcome outcome = p.Outcome == CoopPlayerRaidOutcome.DiedZombified
                        ? RaidOutcome.DiedZombified
                        : (p.Outcome == CoopPlayerRaidOutcome.DiedMia ? RaidOutcome.DiedMia : RaidOutcome.Died);
                    SendClientRaidOutcomeNotification(
                        p.ClientId,
                        extracted: false,
                        isInfected: p.Infection != null && p.Infection.IsInfected,
                        deathOutcome: outcome);
                    sentAny = true;
                }
            }

            if (sentAny)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
            }
        }

        private void SendClientRaidOutcomeNotification(
            ulong clientId,
            bool extracted,
            bool isInfected,
            RaidOutcome deathOutcome)
        {
            if (!IsAuthority || clientId == LocalClientId)
            {
                return;
            }

            if (_notifiedOutcomeClientIds.Contains(clientId))
            {
                return;
            }

            _notifiedOutcomeClientIds.Add(clientId);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                CoopRaidParticipantState participant = _participantSystem != null ? _participantSystem.GetParticipant(clientId) : null;
                int participantKills = participant != null ? participant.Kills : 0;
                int zombieKills = participant != null ? participant.ZombieKills : 0;
                int raiderKills = participant != null ? participant.RaiderKills : 0;
                int headshotKills = participant != null ? participant.HeadshotKills : 0;
                bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                // MS1-05: Always send detailed outcome RPC (with explicit outcomeOverride) so DiedZombified and DiedMia
                // preserve exact outcome, RaiderKills, HeadshotKills, and bonus XP!
                _cachedNetAuth.NotifyClientRaidOutcomeDetailedClientRpc(
                    clientId,
                    extracted,
                    isInfected,
                    participantKills,
                    zombieKills,
                    raiderKills,
                    headshotKills,
                    (float)_currentRaidElapsedSeconds,
                    isNightRaid,
                    (byte)deathOutcome);
            }
        }

        public bool FindNearestDownedTeammateInRange(
            Vector3 selfPos,
            out ulong targetClientId,
            out string displayName,
            out float reviveProgress01,
            out float distanceMeters)
        {
            targetClientId = CoopRaidParticipantState.NoReviverClientId;
            displayName = string.Empty;
            reviveProgress01 = 0f;
            distanceMeters = float.MaxValue;

            float maxRange = _coopRaidConfig != null ? _coopRaidConfig.ReviveRangeMeters : 2.5f;
            float maxRangeSq = maxRange * maxRange;
            ulong localId = LocalClientId;

            if (IsAuthority && _participantSystem != null)
            {
                for (int i = 0; i < _participantSystem.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participantSystem.Participants[i];
                    if (p == null || p.ClientId == localId || p.LifeState != PlayerLifeState.Downed)
                    {
                        continue;
                    }

                    Vector3 pPos = new Vector3(p.PosX, p.PosY, p.PosZ);
                    float dSq = (pPos - selfPos).sqrMagnitude;
                    if (dSq <= maxRangeSq && dSq < distanceMeters * distanceMeters)
                    {
                        distanceMeters = Mathf.Sqrt(dSq);
                        targetClientId = p.ClientId;
                        displayName = p.DisplayName;
                        reviveProgress01 = p.ReviveProgress01;
                    }
                }

                return targetClientId != CoopRaidParticipantState.NoReviverClientId;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                foreach (KeyValuePair<ulong, CoopRemotePlayerAvatar> kvp in _cachedNetAuth.ActiveRemoteAvatars)
                {
                    CoopRemotePlayerAvatar avatar = kvp.Value;
                    if (avatar == null || avatar.ClientId == localId || !avatar.IsDowned)
                    {
                        continue;
                    }

                    float dSq = (avatar.transform.position - selfPos).sqrMagnitude;
                    if (dSq <= maxRangeSq && dSq < distanceMeters * distanceMeters)
                    {
                        distanceMeters = Mathf.Sqrt(dSq);
                        targetClientId = avatar.ClientId;
                        displayName = avatar.DisplayName;
                        reviveProgress01 = avatar.ReviveNormalized;
                    }
                }
            }

            return targetClientId != CoopRaidParticipantState.NoReviverClientId;
        }

        private bool TryHandleReviveHoldInput(float deltaSeconds)
        {
            if (_playerController == null)
            {
                return false;
            }

            // BUG-7.2 / BUG-7.3: Cancel active revive immediately if rescuer sprints or attacks.
            if (_playerController.IsSprinting ||
                (Mouse.current != null && Mouse.current.leftButton.isPressed))
            {
                return false;
            }

            ulong targetId = CoopRaidParticipantState.NoReviverClientId;
            if (_isHoldingRevive && _reviveTargetClientId != CoopRaidParticipantState.NoReviverClientId)
            {
                float cancelRange = _coopRaidConfig != null ? _coopRaidConfig.ReviveCancelDistanceMeters : 3.0f;
                float cancelRangeSq = cancelRange * cancelRange;
                Vector3 selfPos = _playerController.FootWorldPosition;
                if (IsAuthority && _participantSystem != null &&
                    _participantSystem.TryGetParticipant(_reviveTargetClientId, out CoopRaidParticipantState activeTarget) &&
                    activeTarget.LifeState == PlayerLifeState.Downed)
                {
                    Vector3 tp = new Vector3(activeTarget.PosX, activeTarget.PosY, activeTarget.PosZ);
                    if ((tp - selfPos).sqrMagnitude <= cancelRangeSq)
                    {
                        targetId = _reviveTargetClientId;
                    }
                }
                else if (!IsAuthority && _cachedNetAuth != null &&
                         _cachedNetAuth.ActiveRemoteAvatars.TryGetValue(_reviveTargetClientId, out CoopRemotePlayerAvatar av) &&
                         av != null && av.IsDowned &&
                         (av.transform.position - selfPos).sqrMagnitude <= cancelRangeSq)
                {
                    targetId = _reviveTargetClientId;
                }
            }

            if (targetId == CoopRaidParticipantState.NoReviverClientId &&
                !FindNearestDownedTeammateInRange(
                    _playerController.FootWorldPosition,
                    out targetId,
                    out _,
                    out _,
                    out _))
            {
                return false;
            }

            _isHoldingRevive = true;
            _reviveTargetClientId = targetId;

            if (IsAuthority)
            {
                ApplyReviveHoldOnHost(LocalClientId, targetId, deltaSeconds);
            }
            else
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _clientReviveSendCooldown -= deltaSeconds;
                    if (_clientReviveSendCooldown <= 0f)
                    {
                        _clientReviveSendCooldown = 0.08f;
                        _cachedNetAuth.RequestClientReviveHoldServerRpc(targetId, 0.08f);
                    }
                }
            }

            return true;
        }

        private void StopLocalReviveHold()
        {
            // BUG-058: Only cancel revive hold state — NEVER reset Spectator or Host-Pending-Finish flags!
            _isHoldingRevive = false;
            _reviveTargetClientId = CoopRaidParticipantState.NoReviverClientId;
            if (IsAuthority)
            {
                ApplyReviveCancelOnHost(LocalClientId);
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.RequestClientReviveCancelServerRpc();
            }
        }

        private void HandleClientInteractionInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && !_cachedNetAuth.ClientHasAppliedSquadSpawn)
            {
                return;
            }

            if (_clientOutcomeRecorded)
            {
                if (_clientViewingSpectatorInsteadOfSummary && kb.tabKey.wasPressedThisFrame)
                {
                    HandleSpectatorShowSummaryRequested();
                }

                return;
            }

            if (AlphaBugReportController.IsAnyModalOpenOrCapturing || AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                return;
            }

            bool clientCanAct = true;
            if (_cachedNetAuth != null && _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                clientCanAct = ((PlayerLifeState)snap.LifeState).CanMoveAndAct();
            }

            if (IsOptionsModalOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetOptionsModalOpen(false);
                }

                return;
            }

            if (IsLootContainerPopupOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                _playerController?.SetInteractableTargetInRange(true);
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
                {
                    CloseLootContainerPopup();
                    return;
                }

                if (kb.eKey.wasPressedThisFrame && _activePopupContainer != null)
                {
                    TryTakeAllContainerItemsLocal(_activePopupContainer.ContainerSlotId);
                    _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    return;
                }

                return;
            }

            if (_lootSearchSession.IsActive)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                _playerController?.SetInteractableTargetInRange(true);
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
                {
                    CancelActiveLootSearch(silent: false);
                    return;
                }
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (invOpen)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
                if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
                {
                    SetInventoryOverlayOpen(false);
                }

                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SetOptionsModalOpen(true);
                return;
            }

            if (!clientCanAct)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                ToggleInventoryOverlay();
                return;
            }

            bool isAds = _combatBridge != null && _combatBridge.IsAimingDownSights;
            bool hasInteractable = HasAnyInteractableInRange();
            _playerController?.SetSpectatorModeActive(IsSpectating);
            _playerController?.SetInteractableTargetInRange(hasInteractable);

            if (isAds)
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }
            }
            else
            {
                if (kb.eKey.isPressed && TryHandleReviveHoldInput(Time.deltaTime))
                {
                    _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    return;
                }

                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                if (kb.eKey.wasPressedThisFrame)
                {
                    bool lootTriggered = TryLootNearestContainer();
                    if (lootTriggered || hasInteractable)
                    {
                        _playerController?.NotifyInteractionTriggeredByEThisFrame();
                    }
                }
            }

            // BUG-053: Mirror Host quick-use hotkeys on Co-op clients ([H] Antidote, [B] Bandage, [V] Medkit, [F] Flashlight).
            if (kb.hKey.wasPressedThisFrame)
            {
                RequestUseAntidote();
            }

            if (kb.bKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.BandageItemId);
            }

            if (kb.vKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.MedkitItemId);
            }

            if (kb.fKey.wasPressedThisFrame)
            {
                RequestToggleFlashlight();
            }
        }

    }
}
