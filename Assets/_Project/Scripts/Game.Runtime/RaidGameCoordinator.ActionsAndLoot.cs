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

            EvaluateSpectatorLifecycleClient(_cachedNetAuth);

            if (_raidCameraRig != null && !_spectatorState.IsSpectating)
            {
                if (_raidCameraRig.activeSelf != inRaid)
                {
                    _raidCameraRig.SetActive(inRaid);
                }
            }

            bool canMove = inRaid && !_spectatorState.IsSpectating;
            if (_cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                canMove = canMove && ((PlayerLifeState)snap.LifeState).CanMoveAndAct();
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (_playerController != null) _playerController.enabled = canMove && !invOpen;
            if (_combatBridge != null) _combatBridge.enabled = canMove && !invOpen;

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

            if (kb.eKey.isPressed && TryHandleReviveHoldInput(Time.deltaTime))
            {
                return;
            }

            if (_isHoldingRevive)
            {
                StopLocalReviveHold();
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

            if (!IsAuthority)
            {
                return;
            }

            ulong hostId = LocalClientId;
            string hostName = ZseGameApp.Instance != null && ZseGameApp.Instance.ActiveProfile != null
                ? ZseGameApp.Instance.ActiveProfile.DisplayName
                : "Host";
            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            float maxHp = combat != null ? combat.EffectiveMaxHp : 100f;
            float legStam = combat != null ? combat.EffectiveMaxMoveStamina : 100f;
            float armStam = combat != null ? combat.EffectiveMaxCombatStamina : 100f;
            int mag = combat != null ? combat.AmmoInMagazine : 0;
            int reserve = combat != null ? combat.AmmoInReserve : 0;
            Vector3 hostPos = _playerController != null ? _playerController.transform.position : _raidSpawnPosition;

            _participantSystem.RegisterParticipant(
                hostId,
                hostName,
                _session != null ? _session.CurrentRaid : null,
                maxHp,
                legStam,
                armStam,
                mag,
                reserve,
                new SimVector3(hostPos.x, hostPos.y, hostPos.z));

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
            Vector3 worldPosition)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            WeaponStatsSnapshot gunStats = wCfg.BuildWeaponStatsSnapshot(firearmWeaponId, attachments);
            int magCap = hasFirearm ? Math.Max(1, gunStats.MagazineCapacity) : 0;
            int inMag = Math.Min(totalAmmo, magCap);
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

            _participantSystem.RegisterParticipant(
                clientId,
                displayName,
                clientLoadout,
                100f,
                100f,
                100f,
                inMag,
                reserve,
                new SimVector3(worldPosition.x, worldPosition.y, worldPosition.z));
            _participantSystem.UpdateWeaponState(
                clientId,
                hasFirearm ? (byte)1 : (byte)0,
                meleeWeaponId,
                firearmWeaponId,
                attachments);
        }

        public void NotifyClientDisconnectedOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null)
            {
                return;
            }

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
                Vector3 pos = _playerController.transform.position;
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
                    combat.ActiveFirearmAttachments);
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
            if (_playerController != null) _playerController.enabled = canAct && !invOpen;
            if (_combatBridge != null) _combatBridge.enabled = canAct && !invOpen;
        }

        private bool TickCoopParticipants(double deltaSeconds)
        {
            if (_participantSystem == null)
            {
                return false;
            }

            CoopRaidTickResult res = _participantSystem.Tick(deltaSeconds);
            if (res.NewlyExpiredToDeadCount > 0 || res.TriggeredSquadWipe)
            {
                CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
                if (coop != null)
                {
                    _participantSystem.SyncOutcomesToLobby(coop.LobbyState);
                }

                CoopRaidParticipantState hostState = _participantSystem.GetParticipant(LocalClientId);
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

        public void NotifySquadMemberAttackedByZombie(ulong targetClientId, int damage, float infectionChance, EnemyArchetype archetype)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            if (_participantSystem == null || _participantSystem.IsSoloSession)
            {
                _combatBridge?.RequestApplyDamage(damage);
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
                infectionRoll01: roll);

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(dmgRes);
                NotifyPlayerBitten(infectionChance, archetype);
            }

            HandlePostDamageSquadOutcomes(targetClientId, dmgRes);
        }

        public void NotifySquadMemberAttackedByRaider(ulong targetClientId, int damage, float bleedChance, RaiderCombatStyle style)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            if (_participantSystem == null || _participantSystem.IsSoloSession)
            {
                _combatBridge?.RequestApplyDamage(damage, applyArmorMitigation: true);
                NotifyPlayerHitByRaider(bleedChance, style);
                return;
            }

            double roll = ((_currentRaidKills + RaiderHitEventsReceived) % 10) * 0.1 + 0.05;
            CoopDamageResult dmgRes = _participantSystem.ApplyDamage(
                targetClientId,
                damage,
                causesBleed: bleedChance > 0f,
                causesInfection: false,
                bleedRoll01: roll);

            if (targetClientId == LocalClientId)
            {
                SyncHostDamageOutcomeToLocalCombat(dmgRes);
                NotifyPlayerHitByRaider(bleedChance, style);
            }

            HandlePostDamageSquadOutcomes(targetClientId, dmgRes);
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

                ShowToast("TRUPP AUSGELÖSCHT — SQUAD WIPE!", 4.0f);
                RequestCompleteDeath(RaidOutcome.Died);
            }

            RefreshRaidHud();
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

            byte normalized = slotIndex == 0 ? (byte)0 : (byte)1;
            _participantSystem.UpdateWeaponState(clientId, normalized, p.ActiveMeleeWeaponId, p.ActiveFirearmWeaponId, p.ActiveAttachments);
        }

        public void ApplyClientReloadOnHost(ulong clientId)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            if (!p.CanMoveAndAct || p.AmmoReserve <= 0)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot snap = wCfg.BuildWeaponStatsSnapshot(p.ActiveFirearmWeaponId, p.ActiveAttachments);
            int needed = Math.Max(0, snap.MagazineCapacity - p.AmmoInMag);
            int load = Math.Min(needed, p.AmmoReserve);
            if (load > 0)
            {
                _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag + load, p.AmmoReserve - load, p.LegStamina, p.ArmStamina);
            }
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
            if ((origin - pPos).sqrMagnitude > 16f)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? WeaponCatalogConfig.Default();
            bool isFirearm = weaponIndex == 1 && (p.Loadout == null || p.Loadout.HasFirearm);
            WeaponStatsSnapshot snap = isFirearm
                ? wCfg.BuildWeaponStatsSnapshot(p.ActiveFirearmWeaponId, p.ActiveAttachments)
                : wCfg.BuildWeaponStatsSnapshot(p.ActiveMeleeWeaponId);

            if (isFirearm)
            {
                if (p.AmmoInMag <= 0)
                {
                    return;
                }

                _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag - 1, p.AmmoReserve, p.LegStamina, p.ArmStamina);
            }
            else if (p.ArmStamina < snap.ArmStaminaCost)
            {
                return;
            }
            else
            {
                _participantSystem.UpdateAmmoAndSurvival(clientId, p.AmmoInMag, p.AmmoReserve, p.LegStamina, Math.Max(0f, p.ArmStamina - snap.ArmStaminaCost));
            }

            long tickCount = _combatBridge != null && _combatBridge.CombatState != null ? _combatBridge.CombatState.TickCount : 0L;
            _noiseBus?.Emit(
                new SimVector3(pPos.x, pPos.y, pPos.z),
                snap.EffectiveNoiseRadius,
                snap.EffectiveNoiseIntensity,
                isFirearm ? NoiseSourceType.Gunshot : NoiseSourceType.MeleeSwing,
                _currentRaidElapsedSeconds,
                tickCount);

            if (Physics.Raycast(origin, direction.normalized, out RaycastHit hit, snap.RangeMeters, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ZombieEnemyController zombie = hit.collider != null ? hit.collider.GetComponentInParent<ZombieEnemyController>() : null;
                if (zombie != null && zombie.IsAlive)
                {
                    if (zombie.ApplyHostDamage(snap.Damage, hit.point, pPos))
                    {
                        RecordKill();
                    }

                    return;
                }

                RaiderEnemyController raider = hit.collider != null ? hit.collider.GetComponentInParent<RaiderEnemyController>() : null;
                if (raider != null && raider.IsAlive)
                {
                    if (raider.ApplyHostDamage(snap.Damage, hit.point, pPos, CombatFaction.Player, (int)clientId))
                    {
                        RecordKill();
                    }
                }
            }
        }

        public void ApplyClientUseItemOnHost(ulong clientId, string itemId)
        {
            if (!IsAuthority || _participantSystem == null || !_participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                return;
            }

            if (!p.CanMoveAndAct || p.Loadout == null || string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }

            if (!p.Loadout.TryConsumeItemFromAnyContainer(itemId, 1))
            {
                return;
            }

            if (string.Equals(itemId, _session?.Config.MedkitItemId, StringComparison.Ordinal))
            {
                _participantSystem.HealParticipant(clientId, 45f);
            }
            else if (string.Equals(itemId, _session?.Config.BandageItemId, StringComparison.Ordinal))
            {
                p.Survival?.StopBleeding();
                _participantSystem.HealParticipant(clientId, 10f);
            }
            else if (string.Equals(itemId, _session?.Config.AntidoteItemId, StringComparison.Ordinal))
            {
                p.Infection?.ForceCureFromExternalConsumption();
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
            bool infected = p != null && p.Infection != null && p.Infection.IsInfected;
            _participantSystem.MarkExtracted(clientId, infected);
            CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
            if (coop != null)
            {
                _participantSystem.SyncOutcomesToLobby(coop.LobbyState);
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
                _playerController.transform.position,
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
            _spectatorState.Reset();
            _spectatorCamera?.ExitSpectatorMode();
            _hostPendingFinishRecorded = false;
            _hostPendingFinishWasExtraction = false;
            _hostPendingFinishIsInfected = false;
            _hostPendingFinishDeathOutcome = RaidOutcome.Died;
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
            if (_cachedNetAuth != null && _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                !((PlayerLifeState)snap.LifeState).CanMoveAndAct())
            {
                if (_isHoldingRevive)
                {
                    StopLocalReviveHold();
                }

                return;
            }

            if (kb.eKey.isPressed && TryHandleReviveHoldInput(Time.deltaTime))
            {
                return;
            }

            if (_isHoldingRevive)
            {
                StopLocalReviveHold();
            }

            if (kb.eKey.wasPressedThisFrame)
            {
                TryLootNearestContainer();
            }
        }

    }
}
