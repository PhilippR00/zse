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
        public bool TryLootNearestContainer()
        {
            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _playerController != null)
                {
                    _cachedNetAuth.RequestClientLootNearestServerRpc(_playerController.transform.position);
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

            LootContainerInteractable nearest = FindNearestAvailableLoot(worldPosition);
            if (nearest == null)
            {
                return false;
            }

            if (!nearest.TryLoot(this))
            {
                return false;
            }

            string itemName = _session.Config.GetDisplayName(nearest.ItemId);
            string dest = nearest.PreferSecureContainer ? " (Secure)" : string.Empty;
            _proceduralAudio?.PlayLootPickup();
            ShowToast(string.Format(CultureInfo.InvariantCulture, "Gefunden: {0} x{1}{2}", itemName, nearest.Quantity, dest), 2.5f);
            return true;
        }

        private void RefreshClientHudFromNetworkState()
        {
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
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
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _infection == null)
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

            if (res.CompletedItemUse && !string.IsNullOrEmpty(res.CompletedFeedbackDe))
            {
                ShowToast(res.CompletedFeedbackDe, 2.8f);
                _inventoryOverlay?.SetFeedback(res.CompletedFeedbackDe);
                if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
                {
                    RefreshInventoryOverlay();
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
            _playerController?.SetInventoryOverlayOpen(effectiveOpen);
            _raidHud?.SetCrosshairSuppressed(effectiveOpen);
            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.SetOpen(effectiveOpen);
                if (effectiveOpen)
                {
                    RefreshInventoryOverlay();
                }
            }
        }

        public ItemUseResult RequestUseRaidItem(
            string itemId,
            string instanceId = null,
            bool fromSecureContainer = false,
            bool completeImmediately = false)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _survival == null)
            {
                return new ItemUseResult(false, false, itemId, "Nur im laufenden Raid nutzbar.");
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

        public bool RequestRotateRaidItem(bool inSecureContainer, string instanceId)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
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
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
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
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            bool moved = _session.TryTransferRaidItem(instanceId, fromSecureContainer, targetX, targetY, targetRotated);
            string destName = fromSecureContainer ? "Rucksack" : "Secure Container";
            _inventoryOverlay?.SetFeedback(moved
                ? $"In {destName} verschoben."
                : $"Kein freier Platz im {destName}.");
            RefreshRaidHud();
            RefreshInventoryOverlay();
            return moved;
        }

        public bool RequestDropRaidItem(string instanceId, bool fromSecureContainer)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            if (!_session.TryDropRaidItem(instanceId, fromSecureContainer, out GridItemPlacement dropped))
            {
                return false;
            }

            string name = _session.Config.GetDisplayName(dropped.ItemId);
            string activeAmmoId = GetActiveRaidAmmoItemId();
            if (_combatBridge != null &&
                string.Equals(dropped.ItemId, activeAmmoId, StringComparison.Ordinal))
            {
                _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, activeAmmoId);
            }

            if (_survival != null)
            {
                SurvivalTickResult r = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(r.MoveSpeedMultiplier);
            }

            string msg = string.Format(CultureInfo.InvariantCulture, "Abgelegt: {0} x{1}", name, dropped.Quantity);
            ShowToast(msg, 2.2f);
            _inventoryOverlay?.SetFeedback(msg);
            RefreshRaidHud();
            RefreshInventoryOverlay();
            return true;
        }

        public RaidTimerUpdateResult TickExtractionAndRaidTimer(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _extraction == null)
            {
                return RaidTimerUpdateResult.Running;
            }

            ExtractionZoneBehaviour activeZone = _playerController != null
                ? FindActiveExtractionZone(_playerController.transform.position)
                : null;

            ExtractionZoneType? insideType = activeZone != null ? activeZone.ZoneType : (ExtractionZoneType?)null;
            SimVector3 zonePos = activeZone != null
                ? new SimVector3(activeZone.transform.position.x, activeZone.transform.position.y, activeZone.transform.position.z)
                : SimVector3.Zero;

            double simClock = _combatBridge != null && _combatBridge.CombatState != null
                ? _combatBridge.CombatState.ElapsedTimeSeconds
                : _currentRaidElapsedSeconds;

            RaidTimerUpdateResult result = _extraction.Tick(deltaSeconds, insideType, zonePos, _noiseBus, simClock);
            if (result == RaidTimerUpdateResult.ExpiredMia)
            {
                RequestCompleteDeath(RaidOutcome.DiedMia);
            }
            else if (result == RaidTimerUpdateResult.Extracted)
            {
                RequestCompleteExtraction();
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
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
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
                else if (kb.rKey.wasPressedThisFrame)
                {
                    _inventoryOverlay.TriggerRotateSelected();
                }

                return;
            }

            if (kb.eKey.wasPressedThisFrame)
            {
                TryLootNearestContainer();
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
            if (!IsAuthority || _atmosphere == null) return false;
            bool isOn = _atmosphere.ToggleFlashlight();
            _proceduralAudio?.PlayFlashlightClick();
            ShowToast(isOn ? "Taschenlampe EIN (Achtung: Sichtbarkeit erhöht)" : "Taschenlampe AUS", 1.8f);
            RefreshRaidHud();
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
            LootContainerInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _lootContainers.Length; i++)
            {
                LootContainerInteractable c = _lootContainers[i];
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos))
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
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos))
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

    }
}
