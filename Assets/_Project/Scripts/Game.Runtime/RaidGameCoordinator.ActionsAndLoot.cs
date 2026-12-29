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
                                _session.TryAddRaidLoot(stack.ItemId, stack.Quantity, stack.PreferSecure);
                            }
                        }
                    }
                }

                RaiderOutpostRuntime outpost = ResolveOutpostRuntime();
                if (outpost != null && outpost.OutpostChest != null)
                {
                    outpost.OutpostChest.ApplyClientReplicatedOpenedState(true);
                    _proceduralAudio?.PlayChestUnlock(outpost.OutpostChest.transform.position);
                }
                else if (_playerController != null)
                {
                    _proceduralAudio?.PlayChestUnlock(_playerController.transform.position);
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

            if (!nearest.TryLoot(this))
            {
                return false;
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

            Vector3 clientEyePos = ResolveEyePositionForClient(clientId, worldPosition);
            LootContainerInteractable nearest = FindNearestAvailableLoot(worldPosition, clientEyePos, ignoredPlayerRoot: null);
            if (nearest == null)
            {
                return false;
            }

            itemId = nearest.ItemId;
            quantity = nearest.Quantity;
            preferSecure = nearest.PreferSecureContainer;
            attachments = SanitizeDropAttachments(itemId, nearest.Attachments);

            // BUG-057: Check & insert into authoritative Client loadout BEFORE consuming the container!
            // If Client's backpack is full, send a toast RPC and leave the container/drop intact.
            CoopRaidParticipantState p = null;
            int addedToBackpack = 0;
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out p) && p.Loadout != null)
            {
                int bpBefore = p.Loadout.BackpackGrid.GetCount(itemId);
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

                addedToBackpack = p.Loadout.BackpackGrid.GetCount(itemId) - bpBefore;
            }

            if (!nearest.TryConsumeForRemoteClient(this))
            {
                return false;
            }

            if (p != null && p.Loadout != null && addedToBackpack > 0 &&
                string.Equals(itemId, p.Loadout.AmmoItemId, StringComparison.Ordinal))
            {
                // Issue #52 / BUG-052: Book only backpack-looted ammo onto authoritative AmmoReserve (never Secure Container ammo).
                _participantSystem.UpdateAmmoAndSurvival(
                    clientId,
                    p.AmmoInMag,
                    p.AmmoReserve + addedToBackpack,
                    p.LegStamina,
                    p.ArmStamina);
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _cachedNetAuth?.PushAuthoritativeState();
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
            if (_session.TryAddRaidLoot(itemId, quantity, preferSecure, effectiveAttachments))
            {
                string itemName = _session.Config.GetDisplayName(itemId);
                string modSuffix = effectiveAttachments != WeaponAttachmentFlags.None
                    ? " " + WeaponUiFormatter.FormatAttachmentBadgesSummary(effectiveAttachments)
                    : string.Empty;
                string dest = preferSecure ? " (Secure)" : string.Empty;
                _proceduralAudio?.PlayLootPickup();
                ShowToast(string.Format(CultureInfo.InvariantCulture, "Aufgehoben: {0}{1} x{2}{3}", itemName, modSuffix, quantity, dest), 2.5f);
                RefreshInventoryOverlay();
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
                        if (removedFromGrid && removedMods == sanitizedNewAttachments)
                        {
                            sanitizedNewAttachments = SanitizeDropAttachments(firearmWeaponId, removedMods);
                        }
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
                        if (!tempBp.TryRemoveByItemId(meleeWeaponId, 1))
                        {
                            tempSec.TryRemoveByItemId(meleeWeaponId, 1);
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
                int magCap = Math.Max(1, gunStats.MagazineCapacity);
                int inMag = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Min(totalAmmo, magCap) : 0;
                int reserve = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Max(0, totalAmmo - inMag) : 0;

                string effectiveAmmoId = !string.IsNullOrWhiteSpace(gunStats.AmmoItemId)
                    ? gunStats.AmmoItemId
                    : (!string.IsNullOrWhiteSpace(ammoItemId) ? ammoItemId.Trim() : p.Loadout.AmmoItemId);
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
                if (!string.IsNullOrWhiteSpace(effectiveAmmoId))
                {
                    updatedLoadout.SyncAmmoCount(effectiveAmmoId, totalAmmo);
                }
                else if (!string.IsNullOrWhiteSpace(p.Loadout.AmmoItemId))
                {
                    updatedLoadout.SyncAmmoCount(p.Loadout.AmmoItemId, updatedLoadout.BackpackGrid.GetCount(p.Loadout.AmmoItemId));
                }

                _participantSystem.ApplyParticipantLoadoutAndAmmo(
                    clientId,
                    p.DisplayName,
                    updatedLoadout,
                    inMag,
                    reserve,
                    normalizedSlot,
                    weaponCatalog: wCfg);
            }
            else
            {
                WeaponStatsSnapshot gunStats = wCfg.BuildWeaponStatsSnapshot(firearmWeaponId, sanitizedNewAttachments, p.ProgressionModifiers);
                int magCap = Math.Max(1, gunStats.MagazineCapacity);
                int inMag = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Min(totalAmmo, magCap) : 0;
                int reserve = !string.IsNullOrWhiteSpace(firearmWeaponId) ? Math.Max(0, totalAmmo - inMag) : 0;
                _participantSystem.UpdateWeaponState(clientId, normalizedSlot, meleeWeaponId, firearmWeaponId, sanitizedNewAttachments, wCfg);
                _participantSystem.UpdateAmmoAndSurvival(clientId, inMag, reserve, p.LegStamina, p.ArmStamina);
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

            if (p.Loadout != null)
            {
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

                if (actionKind == 2)
                {
                    // Swap Slot 1 <-> Slot 2
                    updated.TrySwapWeaponSlots(out _, wCfg);
                }
                else if (actionKind == 1 && (targetSlotIndex == 0 || targetSlotIndex == 1))
                {
                    // Unequip target slot to Backpack or Secure Container
                    updated.TryUnequipWeaponSlotToGrid(targetSlotIndex, toOrFromSecure, totalAmmo, wCfg);
                }
                else if (actionKind == 3 && (targetSlotIndex == 0 || targetSlotIndex == 1))
                {
                    // Drop target slot directly (World drop spawned via RequestClientDropWorldItemServerRpc)
                    updated.TryDropWeaponFromSlot(targetSlotIndex, out _, totalAmmo, wCfg);
                }
                else if (targetSlotIndex == 0 || targetSlotIndex == 1)
                {
                    // Equip target weapon from Backpack/Secure into targetSlotIndex
                    string desiredId = targetSlotIndex == 0 ? cleanS1 : cleanS2;
                    WeaponAttachmentFlags desiredAtt = targetSlotIndex == 0 ? sanS1 : sanS2;
                    if (!string.IsNullOrWhiteSpace(desiredId))
                    {
                        InventoryGrid srcGrid = toOrFromSecure ? updated.SecureGrid : updated.BackpackGrid;
                        GridItemPlacement match = FindPlacementByItemAndMods(srcGrid, desiredId, desiredAtt);
                        if (match != null)
                        {
                            updated.TryEquipWeaponFromGridToSlot(
                                targetSlotIndex,
                                match.InstanceId,
                                toOrFromSecure,
                                wCfg,
                                out _,
                                currentTotalAmmoForPreviousFirearm: totalAmmo,
                                allowOverflowPreviousWeaponDrop: !previousWeaponPlacedInGrid);
                        }
                    }
                }
                else
                {
                    updated = ActiveRaidLoadout.CreateWithDualSlots(
                        cleanS1,
                        sanS1,
                        cleanS2,
                        sanS2,
                        p.Loadout.SecureContainer.MaxDistinctItems,
                        iCfg);
                    updated.BackpackGrid.ImportPlacements(p.Loadout.BackpackGrid.ExportPlacements(), null, iCfg);
                    updated.SecureGrid.ImportPlacements(p.Loadout.SecureGrid.ExportPlacements(), null, iCfg);
                }

                string effectiveAmmoId = !string.IsNullOrWhiteSpace(activeAmmoItemId)
                    ? activeAmmoItemId.Trim()
                    : updated.AmmoItemId;
                int hostTotalAmmo = !string.IsNullOrWhiteSpace(effectiveAmmoId)
                    ? updated.BackpackGrid.GetCount(effectiveAmmoId)
                    : 0;
                if (hostTotalAmmo <= 0 && totalAmmo > 0 && actionKind == 0 && p.Loadout.BackpackGrid.GetCount(effectiveAmmoId) == 0 &&
                    p.AmmoInMag + p.AmmoReserve > 0)
                {
                    hostTotalAmmo = p.AmmoInMag + p.AmmoReserve;
                }

                WeaponStatsSnapshot gunStats = updated.HasFirearm
                    ? wCfg.BuildWeaponStatsSnapshot(updated.FirearmWeaponId, updated.FirearmAttachments, p.ProgressionModifiers)
                    : default;
                int magCap = updated.HasFirearm ? Math.Max(1, gunStats.MagazineCapacity) : 0;
                int inMag = updated.HasFirearm ? Math.Min(Math.Max(0, hostTotalAmmo), magCap) : 0;
                int reserve = updated.HasFirearm ? Math.Max(0, hostTotalAmmo - inMag) : 0;

                byte clampedSlot = normalizedSlot;
                if (clampedSlot == 0 && !updated.HasSlot1Weapon) clampedSlot = updated.HasSlot2Weapon ? (byte)1 : (byte)2;
                if (clampedSlot == 1 && !updated.HasSlot2Weapon) clampedSlot = updated.HasSlot1Weapon ? (byte)0 : (byte)2;

                _participantSystem.ApplyParticipantLoadoutAndAmmo(
                    clientId,
                    p.DisplayName,
                    updated,
                    inMag,
                    reserve,
                    clampedSlot == 1 ? (byte)1 : (byte)0,
                    weaponCatalog: wCfg);
                if (clampedSlot == 2)
                {
                    _participantSystem.UpdateWeaponState(
                        clientId,
                        2,
                        updated.MeleeWeaponId,
                        updated.FirearmWeaponId,
                        updated.FirearmAttachments,
                        wCfg);
                }
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.PushAuthoritativeState();
        }

        private static GridItemPlacement FindPlacementByItemAndMods(
            InventoryGrid grid,
            string itemId,
            WeaponAttachmentFlags preferredAttachments)
        {
            if (grid == null || string.IsNullOrWhiteSpace(itemId))
            {
                return null;
            }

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
                    return p;
                }

                fallback ??= p;
            }

            return fallback;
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

            string activeAmmoId = GetActiveRaidAmmoItemId();
            if (target == RaidModWeaponTarget.EquippedFirearm && IsAuthority && _combatBridge != null)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
            }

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

            HandleRaidModdingResult(res);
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

            string activeAmmoId = GetActiveRaidAmmoItemId();
            if (target == RaidModWeaponTarget.EquippedFirearm && IsAuthority && _combatBridge != null)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            RaidWeaponModdingActionResult res = _session.TryDetachModInRaid(
                target,
                targetWeaponInstanceId,
                flag,
                _combatBridge != null ? _combatBridge.CombatState : null,
                _survival,
                IsLocalPlayerDownedOrDead(),
                wCfg);

            HandleRaidModdingResult(res);
            return res;
        }

        private void HandleRaidModdingResult(RaidWeaponModdingActionResult res)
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

            if (res.AffectedActiveFirearm)
            {
                if (_combatBridge != null)
                {
                    _combatBridge.RefreshActiveFirearmAttachmentsAfterModding();
                }

                SyncTacticalLightToAtmosphere();

                string activeAmmoId = GetActiveRaidAmmoItemId();
                int backpackAmmoTotal = _session.CurrentRaid.BackpackGrid.GetCount(activeAmmoId);
                if (IsAuthority)
                {
                    if (_participantSystem != null && _combatBridge != null && _combatBridge.CombatState != null)
                    {
                        WeaponCatalogConfig wCfg = _weaponCatalog ?? _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
                        ulong hostId = LocalClientId;
                        _participantSystem.TryApplyClientFirearmAttachmentsUpdate(
                            hostId,
                            _session.CurrentRaid.FirearmAttachments,
                            backpackAmmoTotal,
                            wCfg,
                            out _,
                            out _,
                            out _,
                            out _);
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
                else
                {
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        _cachedNetAuth.RequestClientUpdateFirearmAttachmentsServerRpc(
                            (ushort)_session.CurrentRaid.FirearmAttachments,
                            backpackAmmoTotal);
                    }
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
                    _atmosphere.ResetForRaid(replicatedTod);
                    _atmosphereController.ApplyPresetImmediate(replicatedTod);
                }
            }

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
                if (_playerController != null) _playerController.enabled = false;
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

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (_playerController != null)
            {
                _playerController.enabled = canMove && !invOpen;
                // Issue #34: Drop first-person camera onto the ground while Downed/Dead!
                _playerController.ApplyLifeStateCameraPose(clientLifeState, Time.deltaTime);
            }
            if (_combatBridge != null)
            {
                _combatBridge.enabled = canMove && !invOpen;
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
            bool effectiveOpen = open && _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (effectiveOpen && IsOptionsModalOpen)
            {
                _optionsModal.Close(notify: false);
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
                var fallbackStore = new GameSettingsStore();
                fallbackStore.Save(saved);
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
            if (!IsAuthority || _combatBridge == null || _session == null || _session.CurrentRaid == null)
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

            return _combatBridge.CombatState.ActiveSlot switch
            {
                ActiveWeaponSlot.Firearm => (byte)1,
                ActiveWeaponSlot.Unarmed => (byte)2,
                _ => (byte)0
            };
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid ausrüstbar.");
            }

            SyncAllLoadedFirearmAmmoToLoadout();

            int? activeSlotHint = _combatBridge != null && _combatBridge.CombatState != null &&
                                  (_combatBridge.CombatState.ActiveSlotIndex == 0 || _combatBridge.CombatState.ActiveSlotIndex == 1)
                ? (int?)_combatBridge.CombatState.ActiveSlotIndex
                : null;
            int? prevTotalAmmo = null;
            if (_combatBridge != null && _combatBridge.CombatState != null && _session.CurrentRaid.HasFirearm)
            {
                prevTotalAmmo = _combatBridge.CombatState.GetTotalAmmoForCaliber(_session.CurrentRaid.AmmoItemId);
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid ausrüstbar.");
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid verfügbar.");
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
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
            DispatchWorldDropForPlayer(dropped.ItemId, dropped.Quantity, droppedAttachments);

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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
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

        public bool RequestTransferRaidItem(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return false;
            }

            string activeAmmoId = GetActiveRaidAmmoItemId();
            InventoryGrid sourceGrid = fromSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement movingItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsActiveAmmo = _combatBridge != null &&
                                     movingItem != null &&
                                     string.Equals(movingItem.ItemId, activeAmmoId, StringComparison.Ordinal);
            if (affectsActiveAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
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
            if (moved && affectsActiveAmmo)
            {
                _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, activeAmmoId);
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
            if (_session == null || _session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return false;
            }

            string activeAmmoId = GetActiveRaidAmmoItemId();
            InventoryGrid sourceGrid = fromSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement droppingItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsActiveAmmo = _combatBridge != null &&
                                     droppingItem != null &&
                                     string.Equals(droppingItem.ItemId, activeAmmoId, StringComparison.Ordinal);
            if (affectsActiveAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
            }

            if (!_session.TryDropRaidItem(instanceId, fromSecureContainer, out GridItemPlacement dropped))
            {
                if (affectsActiveAmmo)
                {
                    RefreshInventoryOverlay();
                }

                return false;
            }

            string name = _session.Config.GetDisplayName(dropped.ItemId);
            if (_combatBridge != null &&
                string.Equals(dropped.ItemId, activeAmmoId, StringComparison.Ordinal))
            {
                _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, activeAmmoId);
            }

            // BUG-046 + Issue #110: Spawn grounded, pickable World-Drop preserving weapon-bound attachments!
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
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (dropId <= 0 || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return null;
            }

            string trimmedId = itemId.Trim();
            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(trimmedId, attachments);
            return CreateWorldDropGameObject(dropId, trimmedId, quantity, worldPos, yawDegrees, effectiveAttachments);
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
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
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

            TrySpawnWorldItemVisual(dropRoot.transform, itemId, groundedPos, out Renderer pouchHighlightRenderer);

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
            RegisterDynamicLootContainer(interactable);
            return interactable;
        }

        private bool TrySpawnWorldItemVisual(
            Transform parent,
            string itemId,
            Vector3 groundedPos,
            out Renderer pouchHighlightRenderer)
        {
            pouchHighlightRenderer = null;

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
                if (col == null) continue;
                if (playerRoot != null && (col.transform == playerRoot || col.transform.IsChildOf(playerRoot))) continue;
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
            bool hostCanExtract = !_spectatorState.IsSpectating &&
                                  (_participantSystem == null ||
                                   !_participantSystem.TryGetParticipant(hostId, out CoopRaidParticipantState hp) ||
                                   hp.CanMoveAndAct);

            ExtractionZoneBehaviour activeZone = hostCanExtract && _playerController != null
                ? FindActiveExtractionZone(_playerController.transform.position)
                : null;

            ExtractionZoneType? insideType = activeZone != null ? activeZone.ZoneType : (ExtractionZoneType?)null;
            SimVector3 zonePos = activeZone != null
                ? new SimVector3(activeZone.transform.position.x, activeZone.transform.position.y, activeZone.transform.position.z)
                : SimVector3.Zero;

            RaidTimerUpdateResult result = _extraction.Tick(deltaSeconds, insideType, zonePos, _noiseBus, simClock);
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

                RequestCompleteDeath(RaidOutcome.DiedMia);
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


        private void HandleInteractionInput()
        {
            if (AlphaBugReportController.IsAnyModalOpenOrCapturing || AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (IsOptionsModalOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetOptionsModalOpen(false);
                }

                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                ToggleInventoryOverlay();
                return;
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (invOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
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

        public bool RequestToggleFlashlight()
        {
            // BUG-058: Allow Co-op Clients to toggle their own local flashlight ([F]) during raids.
            if (_atmosphere == null) return false;
            bool isOn = _atmosphere.ToggleFlashlight();
            _proceduralAudio?.PlayFlashlightClick();
            ShowToast(isOn ? "Taschenlampe EIN (Achtung: Sichtbarkeit erhöht)" : "Taschenlampe AUS", 1.8f);
            if (IsAuthority)
            {
                RefreshRaidHud();
            }
            else
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    RefreshClientRaidHudFromNetwork(_cachedNetAuth);
                }
            }

            return isOn;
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
            return FindNearestAvailableLoot(playerPos, eyePos, ignoredRoot);
        }

        private LootContainerInteractable FindNearestAvailableLoot(Vector3 playerPos, Vector3 eyePos, Transform ignoredPlayerRoot)
        {
            LootContainerInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _lootContainers.Length; i++)
            {
                LootContainerInteractable c = _lootContainers[i];
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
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
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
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
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos) || !c.HasLineOfSight(eyePos, ignoredPlayerRoot))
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
                if (ResolveAmbientAndFoleyController() == null)
                {
                    _proceduralAudio?.PlayReloadClick();
                }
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
            bool hasAntidoteInSecure = false)
        {
            if (!IsAuthority || _participantSystem == null)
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
            _participantSystem.RemoveOrDisconnectParticipant(clientId);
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

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            if (combat != null)
            {
                _participantSystem.UpdateWeaponState(
                    hostId,
                    combat.ActiveSlot == ActiveWeaponSlot.Firearm ? (byte)1 : (byte)0,
                    combat.ActiveMeleeWeaponId,
                    combat.ActiveFirearmWeaponId,
                    combat.ActiveFirearmAttachments,
                    _weaponCatalog);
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
            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (_playerController != null)
            {
                _playerController.enabled = canAct && !invOpen;
                // Issue #34: Drop first-person camera onto the ground when Host is Downed/Dead!
                _playerController.ApplyLifeStateCameraPose(hostState.LifeState, Time.deltaTime);
            }
            if (_combatBridge != null)
            {
                _combatBridge.enabled = canAct && !invOpen;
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
            CoopRaidTickResult res = _participantSystem.Tick(deltaSeconds, armRegenRate);

            ulong hostId = LocalClientId;

            int reloadCompleted = _participantSystem.TickParticipantReloads(deltaSeconds, _weaponCatalog, _participantReloadEventsBuffer);
            if (_participantReloadEventsBuffer.Count > 0 || reloadCompleted > 0)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                bool netReady = _cachedNetAuth != null && _cachedNetAuth.IsSpawned;
                WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
                for (int i = 0; i < _participantReloadEventsBuffer.Count; i++)
                {
                    CoopParticipantReloadStageEvent evt = _participantReloadEventsBuffer[i];
                    if (evt.Stage == WeaponReloadFoleyStage.ShotgunShell || evt.Stage == WeaponReloadFoleyStage.BoltRack)
                    {
                        CoopRaidParticipantState rp = _participantSystem.GetParticipant(evt.ClientId);
                        if (rp != null && rp.Loadout != null)
                        {
                            WeaponStatsSnapshot rpSnap = wCfg.BuildWeaponStatsSnapshot(
                                rp.ActiveFirearmWeaponId,
                                rp.ActiveAttachments,
                                rp.ProgressionModifiers);
                            string rpAmmoId = !string.IsNullOrWhiteSpace(rpSnap.AmmoItemId)
                                ? rpSnap.AmmoItemId
                                : rp.Loadout.AmmoItemId;
                            if (!string.IsNullOrWhiteSpace(rpAmmoId))
                            {
                                rp.Loadout.SyncAmmoCount(rpAmmoId, rp.AmmoInMag + rp.AmmoReserve);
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

                if (_hostPendingFinishRecorded && _participantSystem.AreAllSquadMembersFinished())
                {
                    CompletePendingHostFinishIntoSummary();
                    return true;
                }

                CoopRaidParticipantState hostState = _participantSystem.GetParticipant(hostId);
                if (hostState != null && hostState.LifeState == PlayerLifeState.Dead && _participantSystem.AreAllSquadMembersFinished())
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

                if (attackerWorldPos.HasValue && damage > 0)
                {
                    SendClientDirectionalDamageRpc(targetClientId, attackerWorldPos.Value, damage, dirKind);
                }
            }

            HandlePostDamageSquadOutcomes(targetClientId, dmgRes);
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

            return FindNearestAvailableLoot(bodyPos, eyePos, _playerController.transform) != null;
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

                ShowToast("TRUPP AUSGELÖSCHT — SQUAD WIPE!", 4.0f);
                RequestCompleteDeath(RaidOutcome.Died);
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

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(res);
                if (isFirearm && res.LifeStateAfter == PlayerLifeState.Alive && _survival != null)
                {
                    _survival.ApplyRaiderHitBleedDeterministic(FriendlyFireFirearmBleedChance);
                }

                ShowToast(victimMsg, 2.8f);
            }
            else if (netReady)
            {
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

            if (!p.CanMoveAndAct)
            {
                return;
            }

            byte normalized = slotIndex switch
            {
                0 => (byte)0,
                1 => (byte)1,
                2 => (byte)2,
                _ => (byte)0
            };
            if (p.Loadout != null)
            {
                if (normalized == 1 && !p.Loadout.HasFirearm) normalized = p.Loadout.HasMeleeWeapon ? (byte)0 : (byte)2;
                else if (normalized == 0 && !p.Loadout.HasMeleeWeapon) normalized = (byte)2; // Issue #199: auto Fists fallback
            }

            _participantSystem.UpdateWeaponState(clientId, normalized, p.ActiveMeleeWeaponId, p.ActiveFirearmWeaponId, p.ActiveAttachments, _weaponCatalog);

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

            if (!p.CanMoveAndAct || p.IsUsingItem)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot snap = wCfg.BuildWeaponStatsSnapshot(p.ActiveFirearmWeaponId, p.ActiveAttachments, p.ProgressionModifiers);

            // Issue #52 / #31: Reconcile authoritative reserve ammo strictly from participant's BackpackGrid
            // (never Secure Container ammo!) so Secure ammo cannot be reloaded in Co-op either.
            string effectiveAmmoId = !string.IsNullOrWhiteSpace(snap.AmmoItemId)
                ? snap.AmmoItemId
                : (p.Loadout != null ? p.Loadout.AmmoItemId : "ammo_9mm");
            if (p.AmmoReserve <= 0 && p.Loadout != null && !string.IsNullOrWhiteSpace(effectiveAmmoId))
            {
                int totalInBackpack = p.Loadout.BackpackGrid.GetCount(effectiveAmmoId);
                if (totalInBackpack > p.AmmoInMag)
                {
                    _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag, totalInBackpack - p.AmmoInMag, p.LegStamina, p.ArmStamina);
                }
            }

            if (p.AmmoReserve <= 0)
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

            bool isShotgun = snap.WeaponClass == WeaponClass.Shotgun ||
                             string.Equals(snap.WeaponId, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase);
            if (isShotgun)
            {
                if (p.IsReloading)
                {
                    return;
                }

                if (_participantSystem.TryStartParticipantReload(clientId, wCfg) && _cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                }

                return;
            }

            int needed = Math.Max(0, snap.MagazineCapacity - p.AmmoInMag);
            int load = Math.Min(needed, p.AmmoReserve);
            if (load > 0)
            {
                _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag + load, p.AmmoReserve - load, p.LegStamina, p.ArmStamina);
                if (p.Loadout != null && !string.IsNullOrWhiteSpace(effectiveAmmoId))
                {
                    p.Loadout.SyncAmmoCount(effectiveAmmoId, p.AmmoInMag + p.AmmoReserve);
                }

                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                    _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                        1,
                        1,
                        false,
                        false,
                        Vector3.zero,
                        Vector3.up,
                        (byte)CombatSurfaceType.None,
                        (byte)CombatHitZone.Body,
                        false,
                        "Nachgeladen.",
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    _cachedNetAuth.NotifyClientReloadStageClientRpc(
                        (byte)WeaponReloadFoleyStage.MagIn,
                        0,
                        _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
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
            int count = Physics.RaycastNonAlloc(origin, direction, _clientShotRaycastBuffer, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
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

            if (!p.CanMoveAndAct || direction.sqrMagnitude < 0.001f)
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
            bool isFirearm = weaponIndex == 1 && (p.Loadout == null || p.Loadout.HasFirearm);
            bool isUnarmedFists = weaponIndex == 2 || (!isFirearm && string.IsNullOrWhiteSpace(p.ActiveMeleeWeaponId));
            WeaponStatsSnapshot snap = isFirearm
                ? wCfg.BuildWeaponStatsSnapshot(p.ActiveFirearmWeaponId, p.ActiveAttachments, pMods)
                : (isUnarmedFists
                    ? PlayerCombatState.BuildUnarmedStatsSnapshot(pMods)
                    : wCfg.BuildWeaponStatsSnapshot(p.ActiveMeleeWeaponId, WeaponAttachmentFlags.None, pMods));

            // Host-authoritative attack cooldown gate BEFORE deducting ammo/stamina or sending toast feedback.
            if (!_participantSystem.TryValidateAndConsumeAttackCooldown(clientId, _currentRaidElapsedSeconds, snap, isFirearm))
            {
                return;
            }

            if (isFirearm)
            {
                if (p.IsReloading)
                {
                    if (p.IsShotgunShellReload && p.AmmoInMag >= 1)
                    {
                        _participantSystem.TryInterruptParticipantShotgunReloadForFire(clientId);
                    }
                    else
                    {
                        return;
                    }
                }

                if (p.AmmoInMag <= 0)
                {
                    if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                    {
                        string msg = p.AmmoReserve > 0 ? "Magazin leer — [R] Nachladen!" : "Keine Munition!";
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

                _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag - 1, p.AmmoReserve, p.LegStamina, p.ArmStamina);
                if (p.Loadout != null && !string.IsNullOrWhiteSpace(p.Loadout.AmmoItemId))
                {
                    p.Loadout.SyncAmmoCount(p.Loadout.AmmoItemId, p.AmmoInMag + p.AmmoReserve);
                }
            }
            else if (p.ArmStamina < snap.ArmStaminaCost)
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.NotifyClientCombatFeedbackClientRpc(
                        2,
                        0,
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
                float armRegenDelay = (_combatBridge != null && _combatBridge.Config != null
                    ? _combatBridge.Config.CombatStaminaRegenDelaySeconds
                    : 0.65f) * pMods.ArmStaminaRegenDelayMultiplier;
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

            string weaponId = isFirearm ? p.ActiveFirearmWeaponId : (isUnarmedFists ? "unarmed" : p.ActiveMeleeWeaponId);
            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(weaponId, isFirearm ? p.ActiveAttachments : WeaponAttachmentFlags.None);
            bool isBlade = !isFirearm && profile.MeleeCategory == MeleeWeaponCategory.Blade;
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
                float modeSpreadMul = snap.GetEffectiveSpreadMultiplier(p.ActiveFireMode);
                float spreadDeg = pellets > 1
                    ? Math.Max(2.5f, snap.SpreadHipDegrees) * modeSpreadMul
                    : (modeSpreadMul > 1.001f ? snap.SpreadHipDegrees * 0.45f * modeSpreadMul : 0f);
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
                        float radialFrac = pellets == 1
                            ? 0.50f
                            : (pellet == 0 ? 0.18f : Mathf.Sqrt(0.25f + 0.75f * ((float)pellet / Math.Max(1, pellets - 1))));
                        float angleRad = (pellet * 2.3999632f) + (_clientShotSequence * 0.73f);
                        float coneRad = Mathf.Deg2Rad * spreadDeg * radialFrac;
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
                                bool pelletKilled = zombie.ApplyHostDamage(finalDmg, hit.point, segDir, pelletKnockback, hitZone, weaponId, isMelee: false, out bool mitigatedByArmor, snap.ArmorPenetrationBonus);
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
                                    _participantSystem?.RecordKill(clientId);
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
                                bool pelletKilled = raider.ApplyHostDamage(finalDmg, hit.point, segDir, pelletKnockback, hitZone, weaponId, isMelee: false, out bool raiderMitigatedByArmor, snap.ArmorPenetrationBonus);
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
                                    _participantSystem?.RecordKill(clientId);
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
                            _participantSystem?.RecordKill(clientId);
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
                            _participantSystem?.RecordKill(clientId);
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
                    isFirearm ? (byte)1 : (byte)0,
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

            bool succeeded = _participantSystem.TryUseConsumableItem(clientId, itemId, out string feedbackDe);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                if (succeeded)
                {
                    _cachedNetAuth.PushAuthoritativeState();
                }

                _cachedNetAuth.NotifyClientItemUseResultClientRpc(
                    succeeded,
                    itemId ?? string.Empty,
                    instanceId ?? string.Empty,
                    fromSecure,
                    feedbackDe ?? string.Empty,
                    _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
        }

        public CoopReviveStepResult ApplyReviveHoldOnHost(ulong rescuerClientId, ulong targetClientId, float deltaSeconds)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "NO_PARTICIPANT_SYSTEM");
            }

            CoopReviveStepResult result = _participantSystem.TryStartOrHoldRevive(rescuerClientId, targetClientId, Math.Clamp(deltaSeconds, 0.001f, 0.5f));
            if (result.Completed)
            {
                if (targetClientId == LocalClientId && _combatBridge != null && _combatBridge.CombatState != null)
                {
                    float targetHp = _coopRaidConfig != null ? _coopRaidConfig.ReviveRestoredHealth : 30f;
                    int healDelta = Math.Max(0, Mathf.RoundToInt(targetHp) - _combatBridge.CombatState.CurrentHp);
                    if (healDelta > 0)
                    {
                        _combatBridge.CombatState.Heal(healDelta);
                    }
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
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            CoopRaidParticipantState p = _participantSystem.GetParticipant(clientId);
            if (p == null || p.IsFinished)
            {
                return;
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

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                CoopRaidParticipantState participant = _participantSystem != null ? _participantSystem.GetParticipant(clientId) : null;
                int participantKills = participant != null ? participant.Kills : 0;
                bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                _cachedNetAuth.NotifyClientRaidOutcomeClientRpc(
                    extracted,
                    isInfected,
                    (byte)deathOutcome,
                    _currentRaidElapsedSeconds,
                    participantKills,
                    isNightRaid,
                    _cachedNetAuth.RpcTarget.Single(clientId, RpcTargetUse.Temp));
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

            if (!FindNearestDownedTeammateInRange(
                _playerController.FootWorldPosition,
                out ulong targetId,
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

            if (_cachedNetAuth != null && _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                !((PlayerLifeState)snap.LifeState).CanMoveAndAct())
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                return;
            }

            if (AlphaBugReportController.IsAnyModalOpenOrCapturing || AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                return;
            }

            if (IsOptionsModalOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetOptionsModalOpen(false);
                }

                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                ToggleInventoryOverlay();
                return;
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (invOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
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
