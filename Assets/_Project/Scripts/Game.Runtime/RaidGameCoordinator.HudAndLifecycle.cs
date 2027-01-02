using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed partial class RaidGameCoordinator
    {
        public bool RequestCompleteExtraction()
        {
            return RequestCompleteExtraction(_infection != null && _infection.IsInfected);
        }

        private float ResolveActiveSectorXpMultiplier() =>
            _activeSector != null ? _activeSector.XpMultiplier : 1.0f;

        public bool RequestCompleteExtraction(bool isInfected)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            SyncAllLoadedFirearmAmmoToLoadout();

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                _participantSystem.MarkExtracted(LocalClientId, isInfected);
                NotifyUnnotifiedDeadClientsOnHost();
                if (!_participantSystem.AreAllSquadMembersFinished())
                {
                    EnterHostSpectatorPendingFinish(wasExtraction: true, isInfected: isInfected, deathOutcome: RaidOutcome.Extracted);
                    return true;
                }
            }
            else
            {
                _participantSystem?.MarkExtracted(LocalClientId, isInfected);
            }

            ExitSpectatorModeIfActive();
            EnsureRunKillStatsMatchActiveRaid();
            if (_session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return false;
            }
            bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
            List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: true, isNightRaid: isNightRaid);
            if (!_session.CompleteExtraction(
                isInfected,
                _currentRaidElapsedSeconds,
                _currentRaidKills,
                _currentRaidZombieKills,
                _currentRaidRaiderKills,
                _currentRaidHeadshotKills,
                ResolveActiveSectorXpMultiplier(),
                isNightRaid,
                contractSummaries))
            {
                return false;
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

            _directionalDamageTracker.Clear();
            SyncSceneState();
            return true;
        }

        public bool RequestCompleteDeath(RaidOutcome deathOutcome = RaidOutcome.Died)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                _participantSystem.MarkDead(LocalClientId, deathOutcome);
                NotifyUnnotifiedDeadClientsOnHost();
                if (!_participantSystem.AreAllSquadMembersFinished())
                {
                    EnterHostSpectatorPendingFinish(wasExtraction: false, isInfected: false, deathOutcome: deathOutcome);
                    return true;
                }
            }
            else
            {
                _participantSystem?.MarkDead(LocalClientId, deathOutcome);
            }

            ExitSpectatorModeIfActive();
            EnsureRunKillStatsMatchActiveRaid();
            if (_session.Phase != GameLoopPhase.InRaid || _session.CurrentRaid == null)
            {
                return false;
            }
            bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
            List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: false, isNightRaid: isNightRaid);
            if (!_session.CompleteDeath(
                deathOutcome,
                _currentRaidElapsedSeconds,
                _currentRaidKills,
                _currentRaidZombieKills,
                _currentRaidRaiderKills,
                _currentRaidHeadshotKills,
                ResolveActiveSectorXpMultiplier(),
                contractSummaries))
            {
                return false;
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

            _directionalDamageTracker.Clear();
            SyncSceneState();
            return true;
        }

        public bool RequestReturnToHub()
        {
            if (_session == null)
            {
                return false;
            }

            if (!IsAuthority)
            {
                // BUG-066: Allow extracted/dead Co-op clients to return cleanly from their Summary overlay.
                if (!_clientOutcomeRecorded && _session.Phase != GameLoopPhase.RaidSummary)
                {
                    return false;
                }

                _clientViewingSpectatorInsteadOfSummary = false;
                ExitSpectatorModeIfActive();
                if (ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.CoopSessionOrNull?.StopCoopSession();
                }

                if (_usingPersistentGameApp && ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.ReturnToHubBunker();
                    return true;
                }

                if (_session.ReturnToHub())
                {
                    SyncSceneState();
                    return true;
                }

                return false;
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.ReturnToHubBunker();
                return true;
            }

            if (!_session.ReturnToHub())
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        public bool RequestHubTreatment()
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            int effectiveCost = _session.ComputeProgressionModifiers().ApplyHubTreatmentDiscount(_hubTreatmentCostCredits);
            if (!_session.TryPayHubTreatment(effectiveCost))
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        public void ShowToast(string message, float durationSeconds = 2.5f)
        {
            _toastMessage = message ?? string.Empty;
            _toastRemainingSeconds = Mathf.Max(0.1f, durationSeconds);
        }


        public void RefreshSceneCaches()
        {
            _zombies.Clear();
            ZombieEnemyController[] foundZombies = FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            for (int i = 0; i < foundZombies.Length; i++)
            {
                if (foundZombies[i] != null)
                {
                    _zombies.Add(foundZombies[i]);
                }
            }

            _raiders.Clear();
            RaiderEnemyController[] foundRaiders = FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            for (int i = 0; i < foundRaiders.Length; i++)
            {
                if (foundRaiders[i] != null)
                {
                    _raiders.Add(foundRaiders[i]);
                }
            }
            LootContainerInteractable[] foundLoot = FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
            var staticLoot = new List<LootContainerInteractable>(foundLoot.Length);
            for (int i = 0; i < foundLoot.Length; i++)
            {
                LootContainerInteractable lc = foundLoot[i];
                if (lc != null && lc.WorldLootSlotId == 0 && !lc.DestroyOnLoot)
                {
                    staticLoot.Add(lc);
                }
            }
            _lootContainers = staticLoot.ToArray();
            _extractionZones = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include);

            // BUG-057: Sort loot containers & extraction zones deterministically by world position + name
            // so Host and Co-op Clients always agree on array indices across different machines!
            Array.Sort(_lootContainers, CompareBehavioursDeterministically);
            Array.Sort(_extractionZones, CompareBehavioursDeterministically);
            _cachedNetAuth?.InvalidateSceneEnemyLookups();
        }

        private static int CompareBehavioursDeterministically(MonoBehaviour a, MonoBehaviour b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            Vector3 pa = a.transform.position;
            Vector3 pb = b.transform.position;
            int cmp = Mathf.RoundToInt(pa.x * 10f).CompareTo(Mathf.RoundToInt(pb.x * 10f));
            if (cmp != 0) return cmp;
            cmp = Mathf.RoundToInt(pa.y * 10f).CompareTo(Mathf.RoundToInt(pb.y * 10f));
            if (cmp != 0) return cmp;
            cmp = Mathf.RoundToInt(pa.z * 10f).CompareTo(Mathf.RoundToInt(pb.z * 10f));
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.gameObject.name, b.gameObject.name);
        }

        private void ResetArenaEntities()
        {
            for (int i = 0; i < _dynamicLootContainers.Count; i++)
            {
                if (_dynamicLootContainers[i] != null)
                {
                    Destroy(_dynamicLootContainers[i].gameObject);
                }
            }
            _dynamicLootContainers.Clear();

            for (int i = _zombies.Count - 1; i >= 0; i--)
            {
                if (_zombies[i] == null)
                {
                    _zombies.RemoveAt(i);
                }
                else
                {
                    _zombies[i].ResetForNewRaid();
                }
            }

            int raidSeedBase = Environment.TickCount;
            for (int i = _raiders.Count - 1; i >= 0; i--)
            {
                if (_raiders[i] == null)
                {
                    _raiders.RemoveAt(i);
                }
                else
                {
                    _raiders[i].ResetForNewRaid(raidSeedBase ^ (_raiders[i].RaiderId * 7919));
                }
            }

            for (int i = 0; i < _lootContainers.Length; i++)
            {
                if (_lootContainers[i] != null)
                {
                    _lootContainers[i].ResetForNewRaid();
                }
            }
        }

        private int _trackedRaidCounterForStats = -1;
        private int _currentRaidZombieKills;
        private int _currentRaidRaiderKills;
        private int _currentRaidHeadshotKills;

        public int CurrentRaidZombieKills => _currentRaidZombieKills;
        public int CurrentRaidRaiderKills => _currentRaidRaiderKills;
        public int CurrentRaidHeadshotKills => _currentRaidHeadshotKills;

        private void EnsureRunKillStatsMatchActiveRaid()
        {
            if (_session == null)
            {
                return;
            }

            if (_session.RaidCounter != _trackedRaidCounterForStats)
            {
                _trackedRaidCounterForStats = _session.RaidCounter;
                _currentRaidZombieKills = 0;
                _currentRaidRaiderKills = 0;
                _currentRaidHeadshotKills = 0;
            }
        }

        private void HandleReturnToHubRequested() => RequestReturnToHub();
        private void HandleUseAntidoteRequested() => RequestUseAntidote();
        private void HandleTargetKilled()
        {
            EnsureRunKillStatsMatchActiveRaid();
            RecordKill();
            if (_combatBridge != null)
            {
                if (_combatBridge.LastKilledTarget is RaiderEnemyController raider)
                {
                    _currentRaidRaiderKills++;
                    RecordSquadRaiderKill(raider.ActiveRole);
                }
                else if (_combatBridge.LastKilledTarget is ZombieEnemyController zombie)
                {
                    _currentRaidZombieKills++;
                    RecordSquadZombieKill(zombie.Archetype);
                }
                else
                {
                    _currentRaidZombieKills++;
                    RecordSquadZombieKill(EnemyArchetype.Walker);
                }

                if (_combatBridge.LastKillWasHeadshot)
                {
                    _currentRaidHeadshotKills++;
                }
            }
        }
        private void HandleInventoryCloseRequested() => SetInventoryOverlayOpen(false);
        private void HandleInventoryUseItemRequested(string itemId, string instanceId, bool fromSecure) => RequestUseRaidItem(itemId, instanceId, fromSecure);
        private void HandleInventoryEquipWeaponRequested(string instanceId, bool fromSecure) => RequestEquipRaidWeapon(instanceId, fromSecure);
        private void HandleInventoryEquipWeaponToSlotRequested(int slotIndex, string instanceId, bool fromSecure) => RequestEquipRaidWeaponToSlot(slotIndex, instanceId, fromSecure, allowOverflowDrop: true);
        private void HandleInventoryUnequipWeaponSlotRequested(int slotIndex, bool toSecure) => RequestUnequipRaidWeaponSlot(slotIndex, toSecure);
        private void HandleInventorySwapWeaponSlotsRequested() => RequestSwapRaidWeaponSlots();
        private void HandleInventoryDropEquippedWeaponSlotRequested(int slotIndex) => RequestDropEquippedRaidWeaponSlot(slotIndex);
        private void HandleInventoryTransferItemRequested(string instanceId, bool fromSecure, int? x, int? y, bool? rot) => RequestTransferRaidItem(instanceId, fromSecure, x, y, rot);
        private void HandleInventorySplitItemRequested(bool inSecure, string instanceId, int? x, int? y, bool? rot, bool? targetInSecure) => RequestSplitRaidItem(inSecure, instanceId, x, y, rot, targetInSecure);
        private void HandleInventoryDropItemRequested(string instanceId, bool fromSecure) => RequestDropRaidItem(instanceId, fromSecure);
        private void HandleInventoryAttachModRequested(RaidModWeaponTarget target, string targetInstanceId, string modItemId, string preferredModInstanceId, bool? preferredModFromSecure) =>
            RequestAttachRaidMod(target, targetInstanceId, modItemId, preferredModInstanceId, preferredModFromSecure);
        private void HandleInventoryDetachModRequested(RaidModWeaponTarget target, string targetInstanceId, WeaponAttachmentFlags flag) =>
            RequestDetachRaidMod(target, targetInstanceId, flag);

        public bool RequestSplitRaidItem(
            bool inSecureContainer,
            string instanceId,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null,
            bool? targetInSecureContainer = null)
        {
            if (_session == null || _session.CurrentRaid == null || string.IsNullOrWhiteSpace(instanceId) ||
                IsLocalPlayerDownedOrDead() || IsLocalItemUseActive)
            {
                return false;
            }

            InventoryGrid sourceGrid = inSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement sourceItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsEquippedAmmo = _combatBridge != null &&
                                       sourceItem != null &&
                                       IsEquippedFirearmCaliber(_session.CurrentRaid, sourceItem.ItemId);
            if (affectsEquippedAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, sourceItem.ItemId);
            }

            if (!_session.TrySplitRaidItem(inSecureContainer, instanceId, out GridItemPlacement newStack, targetX, targetY, targetRotated, targetInSecureContainer))
            {
                bool blockedRaidOnlySplit = targetInSecureContainer == true &&
                                            !inSecureContainer &&
                                            sourceItem != null &&
                                            _session.Config.TryGetItem(sourceItem.ItemId, out ItemDefinition splitDef) &&
                                            splitDef.IsRaidOnlyItem;
                _inventoryOverlay?.SetFeedback(blockedRaidOnlySplit
                    ? "Nur In-Raid — kann nicht im Secure Container verstaut werden!"
                    : "Kein freier Platz zum Teilen!");
                if (affectsEquippedAmmo)
                {
                    RefreshInventoryOverlay();
                }

                return false;
            }

            bool destSecure = targetInSecureContainer ?? inSecureContainer;
            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    if (destSecure != inSecureContainer)
                    {
                        _cachedNetAuth.RequestClientInventoryCrossGridSplitServerRpc(
                            newStack.ItemId,
                            newStack.Quantity,
                            inSecureContainer,
                            destSecure);
                    }
                    else
                    {
                        _cachedNetAuth.RequestClientInventorySplitServerRpc(newStack.ItemId, newStack.Quantity, inSecureContainer);
                    }
                }
            }

            if (affectsEquippedAmmo && destSecure != inSecureContainer)
            {
                _combatBridge.ReconcileAllSlotsAmmoWithBackpack(_session.CurrentRaid, newStack.ItemId);
                if (IsAuthority)
                {
                    RefreshRaidHud();
                }
            }

            _proceduralAudio?.PlayLootPickup();
            string itemName = _session.Config.GetDisplayName(newStack.ItemId);
            _inventoryOverlay?.SetFeedback(string.Format(CultureInfo.InvariantCulture, "Geteilt: {0} (x{1})", itemName, newStack.Quantity));
            RefreshInventoryOverlay();
            return true;
        }

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            if (_lootSearchSession.IsActive)
            {
                _weaponActionSinceLastSearchTick = true;
            }

            if (hitTarget && _raidHud != null)
            {
                bool isHeadshot = _combatBridge != null && _combatBridge.LastHitZone == CombatHitZone.Head;
                _raidHud.TriggerHitmarker(killedTarget, isHeadshot);
            }
        }

        private void HandlePlayerDied()
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            CancelActiveLootSearch(silent: true);
            CloseLootContainerPopup();

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                ulong hostId = LocalClientId;
                CoopRaidParticipantState hostState = _participantSystem.GetParticipant(hostId);
                if (hostState != null && hostState.LifeState == PlayerLifeState.Alive)
                {
                    CoopDamageResult res = _participantSystem.ApplyDamage(hostId, 9999f);
                    if (res.LifeStateAfter == PlayerLifeState.Downed)
                    {
                        // MS3-01: Cancel active item use, revive hold, reload, and close inventory when Host goes Downed.
                        _survival?.CancelActiveItemUse();
                        _combatBridge?.CancelActiveReload();
                        if (_isHoldingRevive)
                        {
                            StopLocalReviveHold();
                        }
                        SetInventoryOverlayOpen(false);
                        _playerController?.ApplyLifeStateCameraPose(PlayerLifeState.Downed, 10f);
                        ShowToast("AM BODEN! Warte auf Wiederbelebung durch Mitspieler [E]!", 4.0f);
                        RefreshRaidHud();
                        return;
                    }
                }
                else if (hostState != null && hostState.LifeState == PlayerLifeState.Downed)
                {
                    return;
                }
            }

            RequestCompleteDeath(RaidOutcome.Died);
        }

        private PlayerCombatBridge _fireModeSubscribedBridge;

        private void EnsureFireModeSubscription()
        {
            if (_fireModeSubscribedBridge == _combatBridge)
            {
                return;
            }

            DetachFireModeSubscription();
            if (_combatBridge != null)
            {
                _combatBridge.FireModeChanged -= HandleFireModeChanged;
                _combatBridge.FireModeChanged += HandleFireModeChanged;
                _fireModeSubscribedBridge = _combatBridge;
            }
        }

        private void DetachFireModeSubscription()
        {
            if (_fireModeSubscribedBridge != null)
            {
                _fireModeSubscribedBridge.FireModeChanged -= HandleFireModeChanged;
                _fireModeSubscribedBridge = null;
            }
        }

        private void OnDestroy()
        {
            DetachFireModeSubscription();
            DetachItemUseCancelSubscription();
            DetachGameSettingsSubscription();
            DetachLootContainerOverlaySubscription();
            if (_worldDropPouchBodyMaterial != null)
            {
                Destroy(_worldDropPouchBodyMaterial);
                _worldDropPouchBodyMaterial = null;
            }
            if (_worldDropPouchTrimMaterial != null)
            {
                Destroy(_worldDropPouchTrimMaterial);
                _worldDropPouchTrimMaterial = null;
            }
        }

        private void HandleFireModeChanged(WeaponFireMode mode)
        {
            ShowToast($"Feuermodus: {WeaponUiFormatter.GetFireModeDisplayNameDe(mode)}", 1.4f);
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
        }

        private void HandleWeaponStateChanged()
        {
            if (_lootSearchSession.IsActive)
            {
                _weaponActionSinceLastSearchTick = true;
            }

            EnsureFireModeSubscription();
            SyncTacticalLightToAtmosphere();
            RefreshRaidHud();
        }

        private void ResetPlayerToSpawn()
        {
            if (_playerController == null)
            {
                return;
            }

            Vector3 targetPos = _raidSpawnPosition;
            Quaternion targetRot = Quaternion.identity;
            if (_largeMapRuntime != null &&
                _largeMapRuntime.TryPickSpawnPoint(Environment.TickCount, out Vector3 sectorSpawnPos, out Quaternion sectorSpawnRot))
            {
                targetPos = sectorSpawnPos;
                targetRot = sectorSpawnRot;
            }

            Vector3 groundFootPos = targetPos;
            float bestGroundY = float.MinValue;
            RaycastHit[] spawnHits = Physics.RaycastAll(
                new Vector3(targetPos.x, targetPos.y + 3.0f, targetPos.z),
                Vector3.down,
                12.0f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int hi = 0; hi < spawnHits.Length; hi++)
            {
                Collider hc = spawnHits[hi].collider;
                if (hc == null || hc.isTrigger || hc is CharacterController) continue;
                if (hc.transform == _playerController.transform || hc.transform.IsChildOf(_playerController.transform)) continue;
                if (spawnHits[hi].point.y > bestGroundY)
                {
                    bestGroundY = spawnHits[hi].point.y;
                }
            }

            if (bestGroundY > float.MinValue * 0.5f)
            {
                groundFootPos.y = bestGroundY;
            }

            // Lift by CapsuleCenterHeightAboveFeet so CharacterController feet sit flush on ground with 0 underground tunneling!
            // Issue #153: Strip any residual pitch/roll and enforce eye-level horizon pitch (0°) with mouse-delta spike guard.
            float flatSpawnYaw = Mathf.Repeat(targetRot.eulerAngles.y, 360f);
            targetRot = Quaternion.Euler(0f, flatSpawnYaw, 0f);
            Vector3 capsuleSpawnPos = groundFootPos + (Vector3.up * _playerController.CapsuleCenterHeightAboveFeet);
            _playerController.TeleportTo(capsuleSpawnPos, targetRot);
            _playerController.ResetLookToHorizon();

            HostSquadSpawnPosition = groundFootPos;
            HostSquadSpawnYawDegrees = flatSpawnYaw;
            HasValidHostSquadSpawn = true;

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.SetSquadSpawnAsHost(groundFootPos, HostSquadSpawnYawDegrees);
        }

        public void OnClientSquadSpawnApplied(Vector3 spawnPos, float yawDegrees)
        {
            if (IsAuthority)
            {
                return;
            }

            _clientOutcomeRecorded = false;
            _clientOutcomeCameraPoseApplied = false;
            _clientViewingSpectatorInsteadOfSummary = false;
            _clientMoveSlowRemainingSeconds = 0f;
            _clientMoveSlowMultiplier = 1.0f;
            _playerController?.ResetLookToHorizon();
            _hubOverlay?.SetSummaryTemporarilyHiddenForSpectator(false);
            _hubOverlay?.SetCoopSpectateAvailability(false);
            _combatBridge?.SetFirstPersonViewmodelsVisible(true);
            if (_raidCameraRig != null && !_spectatorState.IsSpectating)
            {
                _raidCameraRig.SetActive(true);
            }

            // BUG-058 / A1-05 / BUG-7.12 / BUG-8.9: Bind to persistent session on Co-op deploy and resolve
            // _activeSector strictly from the ACTUALLY loaded scene or replicated lobby sector — NEVER app.GetSelectedSector()!
            ZseGameApp app = ZseGameApp.Instance;
            if (!_usingPersistentGameApp && app != null)
            {
                app.InitializeIfNeeded();
                if (app.Session != null && app.Session.Phase != GameLoopPhase.InRaid)
                {
                    _usingPersistentGameApp = true;
                    _session = app.Session;
                    if (_weaponCatalog != null)
                    {
                        _session.ConfigureWeaponCatalog(_weaponCatalog);
                    }
                }
            }

            _activeSector = ResolveClientActiveSectorFromLoadedSceneOrLobby(app);

            LoadoutSelection clientSelection = ResolveClientRaidLoadoutSelection();
            if (_session != null && _session.Phase != GameLoopPhase.InRaid)
            {
                if (_session.Phase == GameLoopPhase.RaidSummary)
                {
                    _session.ReturnToHub();
                }

                if (_weaponCatalog != null)
                {
                    _session.ConfigureWeaponCatalog(_weaponCatalog);
                }

                if (!_session.TryStartRaid(clientSelection))
                {
                    _session.TryStartRaid(_session.Config.CreateDefaultLoadoutSelection());
                }
            }

            _activeProgressionModifiers = _session != null
                ? _session.ComputeProgressionModifiers()
                : PlayerProgressionModifiers.Identity;
            _survival?.ResetForRaid();
            _survival?.ApplyProgressionModifiers(_activeProgressionModifiers);
            _atmosphere?.ApplyProgressionModifiers(_activeProgressionModifiers);

            if (_combatBridge != null)
            {
                EnsureFireModeSubscription();
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                _combatBridge.BindNetworkAuthority(_cachedNetAuth);
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                WeaponCatalogConfig catalog = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
                if (_session != null && _session.CurrentRaid != null)
                {
                    string activeAmmoId = !string.IsNullOrWhiteSpace(_session.CurrentRaid.AmmoItemId)
                        ? _session.CurrentRaid.AmmoItemId
                        : _session.Config.AmmoItemId;
                    _combatBridge.InitializeForRaid(_session.CurrentRaid, activeAmmoId, _activeProgressionModifiers, catalog);
                }
                else
                {
                    _combatBridge.InitializeForLoadoutSelection(clientSelection, _activeProgressionModifiers, catalog);
                }
            }

            SyncTacticalLightToAtmosphere();
            _largeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            _largeMapRuntime?.RefreshFixedPoiAnchors();
            InitializeContractTrackerForRaid();
            HasAppliedClientRaidInit = true;

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                // Issue #31: Re-sync actual unpacked CurrentRaid ammo & consumables to Host!
                _cachedNetAuth.ResyncLocalParticipantRegistrationFromActiveRaid();
                RefreshClientRaidHudFromNetwork(_cachedNetAuth);
            }
        }

        /// <summary>
        /// BUG-058: Authoritative Host->Client raid completion handler. Finalizes the Client's raid session
        /// (CompleteExtraction / CompleteDeath) and saves Loot, XP, Credits & Infection into ZseGameApp!
        /// </summary>
        public void ApplyAuthoritativeClientRaidOutcome(
            bool extracted,
            bool isInfected,
            RaidOutcome deathOutcome,
            double elapsedSeconds,
            int kills,
            bool? isNightRaidOverride = null)
        {
            ApplyAuthoritativeClientRaidOutcomeCore(
                extracted,
                isInfected,
                deathOutcome,
                elapsedSeconds,
                kills,
                zombieKills: 0,
                raiderKills: 0,
                headshotKills: 0,
                isNightRaidOverride);
        }

        private string _lastAuthClientAmmoCaliber = string.Empty;
        private int _lastAuthClientAmmoTotal = -1;

        public void ApplyAuthoritativeClientRaidOutcomeDetailed(
            bool extracted,
            bool isInfected,
            int kills,
            int zombieKills,
            int raiderKills,
            int headshotKills,
            float raidDurationSeconds,
            bool isNightRaid,
            byte outcomeOverride = 255)
        {
            RaidOutcome deathOutcome;
            if (extracted)
            {
                deathOutcome = isInfected ? RaidOutcome.ExtractedInfected : RaidOutcome.Extracted;
            }
            else if (outcomeOverride >= (byte)RaidOutcome.Died && outcomeOverride <= (byte)RaidOutcome.DiedMia)
            {
                deathOutcome = (RaidOutcome)outcomeOverride;
            }
            else
            {
                deathOutcome = RaidOutcome.Died;
            }
            ApplyAuthoritativeClientRaidOutcomeCore(
                extracted,
                isInfected,
                deathOutcome,
                raidDurationSeconds,
                kills,
                zombieKills,
                raiderKills,
                headshotKills,
                isNightRaid);
        }

        private void ApplyAuthoritativeClientRaidOutcomeCore(
            bool extracted,
            bool isInfected,
            RaidOutcome deathOutcome,
            double elapsedSeconds,
            int kills,
            int zombieKills,
            int raiderKills,
            int headshotKills,
            bool? isNightRaidOverride)
        {
            if (IsAuthority || _clientOutcomeRecorded)
            {
                return;
            }

            _clientOutcomeRecorded = true;
            _clientLocalIsUsingItem = false;
            _clientMoveSlowRemainingSeconds = 0f;
            _clientMoveSlowMultiplier = 1.0f;
            _directionalDamageTracker.Clear();
            SyncAllLoadedFirearmAmmoToLoadout();

            if (_playerController != null && !_clientOutcomeCameraPoseApplied)
            {
                _clientOutcomeCameraPoseApplied = true;
                _playerController.ApplyLifeStateCameraPose(
                    extracted ? PlayerLifeState.Extracted : PlayerLifeState.Dead,
                    10f);
            }

            if (_session != null)
            {
                if (_session.Phase == GameLoopPhase.Hub)
                {
                    LoadoutSelection fallbackSel = ResolveClientRaidLoadoutSelection();
                    if (!_session.TryStartRaid(fallbackSel))
                    {
                        _session.TryStartRaid(_session.Config.CreateDefaultLoadoutSelection());
                    }
                }

                if (_session.Phase == GameLoopPhase.InRaid)
                {
                    float sectorXpMul = ResolveActiveSectorXpMultiplier();
                    bool isNightRaid = isNightRaidOverride ?? (_atmosphere != null && _atmosphere.IsNight);
                    List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: extracted, isNightRaid: isNightRaid);
                    if (extracted)
                    {
                        _session.CompleteExtraction(
                            isInfected,
                            elapsedSeconds,
                            kills,
                            zombieKills,
                            raiderKills,
                            headshotKills,
                            sectorXpMul,
                            isNightRaid,
                            contractSummaries);
                    }
                    else
                    {
                        _session.CompleteDeath(
                            deathOutcome,
                            elapsedSeconds,
                            kills,
                            zombieKills,
                            raiderKills,
                            headshotKills,
                            sectorXpMul,
                            contractSummaries);
                    }
                }
            }

            if (_hubOverlay == null) _hubOverlay = FindAnyObjectByType<HubOverlayController>();

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

            // BUG-066: Immediately present personal Raid Summary, unlock cursor, hide FP viewmodels,
            // and offer seamless toggle into Spectator Mode while teammates remain active in the raid.
            _clientViewingSpectatorInsteadOfSummary = false;
            SetInventoryOverlayOpen(false);
            SetOptionsModalOpen(false);
            if (_playerController != null) _playerController.enabled = false;
            if (_combatBridge != null)
            {
                _combatBridge.enabled = false;
                _combatBridge.SetFirstPersonViewmodelsVisible(false);
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            EvaluateSpectatorLifecycleClient(_cachedNetAuth);
            bool hasActiveTeammates = HasActiveCoopTeammatesForClient();
            string waitHint = hasActiveTeammates
                ? (extracted
                    ? "EXTRAHIERT · Warte auf aktive Mitspieler … (Fortschritt gespeichert)"
                    : "GEFALLEN · Warte auf aktive Mitspieler … (Fortschritt gespeichert)")
                : "Alle Mitspieler fertig · Stash & Profil aktualisiert";

            _raidHud?.SetHudVisible(false);
            AlphaBugReportController.Instance?.SetInRaidPlacement(false);
            PushSectorAndSummaryContext(force: true);
            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.SetSummaryTemporarilyHiddenForSpectator(false);
                _hubOverlay.SetCoopSpectateAvailability(hasActiveTeammates, waitHint);
                _hubOverlay.ApplySessionState(_session);
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;

            string msg = extracted
                ? (isInfected ? "EXTRAHIERT (INFIZIERT) · Fortschritt gespeichert!" : "EXTRAKTION ERFOLGREICH · Beute & XP gespeichert!")
                : "GEFALLEN · Raid-Ergebnis gespeichert.";
            ShowToast(msg, 4.0f);
        }

        public void HandleClientSpectateSquadRequested()
        {
            if (IsAuthority || !_clientOutcomeRecorded)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            EvaluateSpectatorLifecycleClient(_cachedNetAuth);
            if (!HasActiveCoopTeammatesForClient())
            {
                ShowToast("Keine aktiven Mitspieler mehr im Raid.", 2.2f);
                _hubOverlay?.SetCoopSpectateAvailability(false, "Alle Mitspieler fertig · Stash & Profil aktualisiert");
                return;
            }

            _clientViewingSpectatorInsteadOfSummary = true;
            _hubOverlay?.SetSummaryTemporarilyHiddenForSpectator(true);
            EvaluateSpectatorLifecycleClient(_cachedNetAuth);
            ApplySpectatorHudState(isHost: false, system: _clientSpectatorMirror);
            _raidHud?.SetHudVisible(true);
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        public void HandleSpectatorShowSummaryRequested()
        {
            if (IsAuthority || !_clientOutcomeRecorded)
            {
                return;
            }

            SwitchClientPostOutcomeToSummary();
        }

        private void SwitchClientPostOutcomeToSummary()
        {
            _clientViewingSpectatorInsteadOfSummary = false;
            _spectatorState.Reset();
            _spectatorCamera?.ExitSpectatorMode();
            _combatBridge?.SetFirstPersonViewmodelsVisible(false);
            _raidHud?.SetSpectatorStatus(false, false, false, string.Empty, 0, 100, PlayerLifeState.Alive, string.Empty, WeaponAttachmentFlags.None);
            _raidHud?.SetHudVisible(false);
            AlphaBugReportController.Instance?.SetInRaidPlacement(false);
            PushSectorAndSummaryContext(force: true);
            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.SetSummaryTemporarilyHiddenForSpectator(false);
                _hubOverlay.ApplySessionState(_session);
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private bool HasActiveCoopTeammatesForClient()
        {
            if (_clientSpectatorMirror == null)
            {
                return false;
            }

            IReadOnlyList<CoopRaidParticipantState> participants = _clientSpectatorMirror.Participants;
            for (int i = 0; i < participants.Count; i++)
            {
                CoopRaidParticipantState p = participants[i];
                if (p != null && p.ClientId != LocalClientId && !p.IsFinished)
                {
                    return true;
                }
            }

            return false;
        }

        private SectorDefinition ResolveClientActiveSectorFromLoadedSceneOrLobby(ZseGameApp app)
        {
            SectorCatalogConfig catalog = app != null && app.SectorCatalog != null
                ? app.SectorCatalog
                : SectorCatalogConfig.Default();
            string sceneName = SceneManager.GetActiveScene().name;
            if (!string.IsNullOrWhiteSpace(sceneName))
            {
                SectorDefinition byScene = catalog.FindBySceneName(sceneName);
                if (byScene != null)
                {
                    return byScene;
                }
            }

            CoopSessionController coop = app != null ? app.CoopSessionOrNull : null;
            if (coop != null && coop.LobbyState != null && !string.IsNullOrWhiteSpace(coop.LobbyState.SelectedSectorId))
            {
                SectorDefinition byLobby = catalog.FindById(coop.LobbyState.SelectedSectorId);
                if (byLobby != null)
                {
                    return byLobby;
                }
            }

            return null;
        }

        private LoadoutSelection ResolveClientRaidLoadoutSelection()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                // A1-06: Preserve intentional unarmed deployments (do NOT fall back to default Crowbar+Pistol).
                return app.SelectedLoadout;
            }

            return _session != null
                ? _session.Config.CreateDefaultLoadoutSelection()
                : ItemsAndLoadoutsConfig.Default().CreateDefaultLoadoutSelection();
        }

        private void SyncSceneState()
        {
            EnsureRunKillStatsMatchActiveRaid();
            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            EnsureGameSettingsSubscription();
            if (_playerController != null)
            {
                _playerController.enabled = inRaid;
            }

            if (_raidCameraRig != null)
            {
                _raidCameraRig.SetActive(inRaid);
            }

            PushSectorAndSummaryContext(force: true);
            AlphaBugReportController.Instance?.SetInRaidPlacement(inRaid);

            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.ApplySessionState(_session);
            }

            if (_raidHud != null)
            {
                _raidHud.SetHudVisible(inRaid);
                _raidHud.SetCrosshairSuppressed(_spectatorState.IsSpectating || IsAnyRaidModalOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing);
                if (ZseGameApp.Instance != null)
                {
                    SyncHudPreferencesFromSettings(ZseGameApp.Instance.GameSettings);
                }
                else if (!_hasPushedHudPrefs)
                {
                    SyncHudPreferencesFromSettings(ResolveCurrentGameSettings());
                }

                if (!inRaid)
                {
                    _raidHud.SetAdsCrosshairBlend(0f);
                    _raidHud.SetScopeZoomState(default, 0f);
                    _compassPoiMarkersBuffer.Clear();
                    _raidHud.SetCompassPoiMarkers(_compassPoiMarkersBuffer);
                }
                if (inRaid)
                {
                    _contractTrackerDirty = true;
                    RefreshRaidHud();
                }
            }

            if (!inRaid)
            {
                _clientLocalIsUsingItem = false;
                _directionalDamageTracker.Clear();
                DetachFireModeSubscription();
                CancelActiveLootSearch(silent: true);
                CloseLootContainerPopup();
                SetInventoryOverlayOpen(false);
                SetOptionsModalOpen(false);
            }
            else
            {
                EnsureFireModeSubscription();
            }
        }

        private void RefreshInventoryOverlay()
        {
            if (_inventoryOverlay == null || !_inventoryOverlay.IsOpen || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            _inventoryOverlay.ApplyState(
                _session,
                _combatBridge != null ? _combatBridge.CombatState : null,
                _infection,
                _survival,
                IsLocalPlayerDownedOrDead());
        }

        private void RefreshRaidHud()
        {
            EnsureRunKillStatsMatchActiveRaid();
            if (_raidHud == null || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            EnsureFireModeSubscription();

            int antidotes = _session.CurrentRaid != null
                ? _session.CurrentRaid.GetTotalCount(_session.Config.AntidoteItemId)
                : 0;

            double timerDisplay = _extraction != null ? _extraction.RaidRemainingSeconds : _currentRaidElapsedSeconds;
            bool timerCritical = _extraction != null && _extraction.IsRaidTimerCritical;

            _raidHud.BeginBatchUpdate();
            EnsureGameSettingsSubscription();
            if (ZseGameApp.Instance != null)
            {
                SyncHudPreferencesFromSettings(ZseGameApp.Instance.GameSettings);
            }
            PushSectorAndSummaryContext(force: false);
            PushCompassHeadingToHud();
            PushContractTrackerToHudIfDirty();
            _raidHud.ApplyCombatState(
                _combatBridge != null ? _combatBridge.CombatState : null,
                antidotes,
                timerDisplay,
                timerCritical);

            if (_raidHud != null)
            {
                _raidHud.SetCrosshairSuppressed(_spectatorState.IsSpectating || IsAnyRaidModalOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing);
            }

            if (_infection != null)
            {
                _raidHud.SetInfectionBanner(
                    _infection.IsInfected,
                    _infection.RemainingSeconds,
                    antidotes,
                    _infection.Stage == InfectionStage.InfectedCritical);
            }

            if (_extraction != null)
            {
                _raidHud.SetExtractionBanner(
                    _extraction.IsExtracting,
                    _extraction.ActiveZone != null ? _extraction.ActiveZone.DisplayName : string.Empty,
                    _extraction.ActiveZone != null && _extraction.ActiveZone.EmitsAlarmNoise,
                    _extraction.ExtractionProgress01,
                    _extraction.ExtractionRemainingSeconds);
            }

            if (_atmosphere != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_survival != null)
            {
                string useTitle = _survival.IsUsingItem
                    ? _session.Config.GetDisplayName(_survival.UsingItemId)
                    : string.Empty;
                _raidHud.SetSurvivalStatus(
                    _survival.HungerPercent,
                    _survival.HungerLevel,
                    _survival.ThirstPercent,
                    _survival.ThirstLevel,
                    _survival.BleedStacks,
                    _survival.CurrentCarryWeightKg,
                    _survival.WeightLevel,
                    _survival.IsUsingItem,
                    useTitle,
                    _survival.UseProgress01,
                    _survival.UseRemainingSeconds);
            }

            if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
            {
                _inventoryOverlay.RefreshLiveVitals(
                    _session,
                    _combatBridge != null ? _combatBridge.CombatState : null,
                    _infection,
                    _survival,
                    IsLocalPlayerDownedOrDead());
            }

            if (_combatBridge != null)
            {
                float adsBlend = !_spectatorState.IsSpectating && _combatBridge.enabled ? _combatBridge.AdsBlend01 : 0f;
                bool firearmActive = _combatBridge.CombatState != null && _combatBridge.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm;
                _raidHud.SetAdsCrosshairBlend(adsBlend);
                _raidHud.SetScopeZoomState(firearmActive ? _combatBridge.ActiveFirearmStats : default, firearmActive ? adsBlend : 0f);
                _raidHud.SetBreathHoldState(
                    _combatBridge.ShouldShowBreathHud,
                    _combatBridge.BreathRatio01,
                    _combatBridge.IsHoldingBreath,
                    _combatBridge.IsBreathExhausted);
                _meleeRangeCheckCooldown -= Time.deltaTime;
                if (_meleeRangeCheckCooldown <= 0f)
                {
                    _meleeRangeCheckCooldown = 0.10f;
                    _cachedMeleeTargetInRange = _combatBridge.HasLivingTargetInMeleeRange(out _);
                }

                _raidHud.SetMeleeTargetInRange(_cachedMeleeTargetInRange);
            }

            if (_playerController != null && !_spectatorState.IsSpectating)
            {
                _raidHud.UpdateDirectionalDamageIndicators(
                    _directionalDamageTracker,
                    _playerController.transform.position,
                    _playerController.CurrentYawDegrees);
            }

            ApplyCoopParticipantAndSquadToHud();

            string prompt = _toastMessage;
            if (string.IsNullOrEmpty(prompt) && _playerController != null)
            {
                if (FindNearestDownedTeammateInRange(
                    _playerController.FootWorldPosition,
                    out _,
                    out string downedName,
                    out _,
                    out _))
                {
                    prompt = string.Format(CultureInfo.InvariantCulture, "[E] HALTEN · {0} WIEDERBELEBEN", downedName);
                }
                else
                {
                    Vector3 hostBodyPos = _playerController.transform.position;
                    Vector3 hostEyePos = ResolveLocalPlayerEyePosition();
                    RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(hostBodyPos);
                    RaiderOutpostChestInteractable nearChest = nearTripwire == null
                        ? FindAvailableOutpostChest(hostBodyPos, hostEyePos, _playerController.transform)
                        : null;
                    if (nearTripwire != null)
                    {
                        _lastPromptContainer = null;
                        _cachedContainerPrompt = string.Empty;
                        prompt = nearTripwire.GetDisarmPrompt();
                    }
                    else if (nearChest != null)
                    {
                        _lastPromptContainer = null;
                        _cachedContainerPrompt = string.Empty;
                        prompt = nearChest.GetInteractionPrompt(PlayerHasOutpostKeyLocal());
                    }
                    else
                    {
                        LootContainerInteractable near = FindNearestAvailableLoot(hostBodyPos, hostEyePos, _playerController.transform);
                        if (near != null)
                        {
                            if (near.IsSearchableContainer)
                            {
                                _lastPromptContainer = null;
                                _cachedContainerPrompt = string.Empty;
                                prompt = near.FormatInteractionPrompt();
                            }
                            else
                            {
                                if (near != _lastPromptContainer)
                                {
                                    _lastPromptContainer = near;
                                    _cachedContainerPrompt = near.FormatInteractionPrompt();
                                }

                                prompt = _cachedContainerPrompt;
                            }
                        }
                        else
                        {
                            LootContainerInteractable emptyContainer = FindNearestEmptySearchedContainer(hostBodyPos, hostEyePos, _playerController.transform);
                            _lastPromptContainer = null;
                            _cachedContainerPrompt = string.Empty;
                            if (emptyContainer != null)
                            {
                                prompt = emptyContainer.FormatInteractionPrompt();
                            }
                        }
                    }
                }
            }

            _raidHud.SetInteractionPrompt(prompt);
            _raidHud.EndBatchUpdate();
        }

        private readonly List<CoopPlayerPoseNetData> _hudSquadPosesBuffer = new List<CoopPlayerPoseNetData>(4);
        private ZseGameApp _subscribedSettingsApp;
        private bool _hasPushedHudPrefs;
        private bool _lastPushedControlsHint;
        private bool _lastPushedCompassStrip;
        private bool _hasPushedSectorContext;
        private string _lastPushedSectorCode = string.Empty;
        private string _lastPushedSectorName = string.Empty;
        private bool _lastPushedIsNight;

        private void DetachGameSettingsSubscription()
        {
            if (_subscribedSettingsApp != null)
            {
                _subscribedSettingsApp.SettingsChanged -= HandleCoordinatorGameSettingsChanged;
                _subscribedSettingsApp = null;
            }
        }

        private void EnsureGameSettingsSubscription()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (ReferenceEquals(app, _subscribedSettingsApp))
            {
                return;
            }

            if (_subscribedSettingsApp != null)
            {
                _subscribedSettingsApp.SettingsChanged -= HandleCoordinatorGameSettingsChanged;
            }

            _subscribedSettingsApp = app;
            if (_subscribedSettingsApp != null)
            {
                _subscribedSettingsApp.SettingsChanged += HandleCoordinatorGameSettingsChanged;
            }
        }

        private void HandleCoordinatorGameSettingsChanged(GameSettingsState settings)
        {
            if (this == null)
            {
                if (_subscribedSettingsApp != null)
                {
                    _subscribedSettingsApp.SettingsChanged -= HandleCoordinatorGameSettingsChanged;
                    _subscribedSettingsApp = null;
                }

                return;
            }

            SyncHudPreferencesFromSettings(settings);
        }

        private void SyncHudPreferencesFromSettings(GameSettingsState settings)
        {
            if (_raidHud == null || settings == null || settings.Gameplay == null)
            {
                return;
            }

            bool showControlsHint = settings.Gameplay.ShowControlsHint;
            bool showCompassStrip = settings.Gameplay.ShowCompassStrip;
            bool showContractTracker = settings.Gameplay.ShowContractTracker;
            if (_hasPushedHudPrefs &&
                _lastPushedControlsHint == showControlsHint &&
                _lastPushedCompassStrip == showCompassStrip &&
                _lastPushedShowContractTracker == showContractTracker)
            {
                return;
            }

            _hasPushedHudPrefs = true;
            _lastPushedControlsHint = showControlsHint;
            _lastPushedCompassStrip = showCompassStrip;
            _lastPushedShowContractTracker = showContractTracker;
            _raidHud.SetHudPreferences(showControlsHint, showCompassStrip);
            _raidHud.SetContractTrackerVisible(showContractTracker);
        }

        private void PushSectorAndSummaryContext(bool force)
        {
            SectorDefinition sector = _activeSector;
            if (sector == null && ZseGameApp.Instance != null)
            {
                if (!IsAuthority)
                {
                    sector = ResolveClientActiveSectorFromLoadedSceneOrLobby(ZseGameApp.Instance);
                }
                else
                {
                    CoopSessionController coop = ZseGameApp.Instance.CoopSessionOrNull;
                    if (coop != null &&
                        coop.LobbyState != null &&
                        coop.LobbyState.IsClient &&
                        !string.IsNullOrWhiteSpace(coop.LobbyState.SelectedSectorId) &&
                        ZseGameApp.Instance.SectorCatalog != null)
                    {
                        sector = ZseGameApp.Instance.SectorCatalog.FindById(coop.LobbyState.SelectedSectorId);
                    }

                    if (sector == null)
                    {
                        sector = ZseGameApp.Instance.GetSelectedSector();
                    }
                }
            }

            string sectorCode = sector != null && !string.IsNullOrWhiteSpace(sector.Code) ? sector.Code : string.Empty;
            string sectorName = sector != null && !string.IsNullOrWhiteSpace(sector.DisplayName) ? sector.DisplayName : string.Empty;
            bool isNight = _atmosphere != null && _atmosphere.IsNight;

            if (!force &&
                _hasPushedSectorContext &&
                _lastPushedIsNight == isNight &&
                string.Equals(_lastPushedSectorCode, sectorCode, StringComparison.Ordinal) &&
                string.Equals(_lastPushedSectorName, sectorName, StringComparison.Ordinal))
            {
                return;
            }

            _hasPushedSectorContext = true;
            _lastPushedSectorCode = sectorCode;
            _lastPushedSectorName = sectorName;
            _lastPushedIsNight = isNight;

            _raidHud?.SetSectorContext(sectorCode, sectorName, isNight);
            _hubOverlay?.SetRaidContext(sectorCode, sectorName, isNight);
        }

        private void PushCompassHeadingToHud()
        {
            if (_raidHud == null || _playerController == null)
            {
                return;
            }

            float playerYaw = Mathf.Repeat(_playerController.CurrentYawDegrees, 360f);
            float quietBearing = float.NaN;
            float loudBearing = float.NaN;

            if (_extractionZones != null && _extractionZones.Length > 0)
            {
                Vector3 playerPos = _playerController.transform.position;
                float bestQuietSqr = float.MaxValue;
                float bestLoudSqr = float.MaxValue;

                for (int i = 0; i < _extractionZones.Length; i++)
                {
                    ExtractionZoneBehaviour zone = _extractionZones[i];
                    if (zone == null)
                    {
                        continue;
                    }

                    Vector3 zonePos = zone.transform.position;
                    float dx = zonePos.x - playerPos.x;
                    float dz = zonePos.z - playerPos.z;
                    float distSqr = (dx * dx) + (dz * dz);

                    if (zone.ZoneType == ExtractionZoneType.LoudEarly)
                    {
                        if (distSqr < bestLoudSqr)
                        {
                            bestLoudSqr = distSqr;
                            loudBearing = Mathf.Repeat(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 360f);
                        }
                    }
                    else
                    {
                        if (distSqr < bestQuietSqr)
                        {
                            bestQuietSqr = distSqr;
                            quietBearing = Mathf.Repeat(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 360f);
                        }
                    }
                }
            }

            _raidHud.SetCompassHeading(playerYaw, quietBearing, loudBearing);
            PushCompassPoiMarkersToHud(_playerController.transform.position);
        }

        private void ApplyCoopParticipantAndSquadToHud()
        {
            if (_raidHud == null)
            {
                return;
            }

            ulong localId = LocalClientId;
            CoopRaidParticipantState localP = _participantSystem != null ? _participantSystem.GetParticipant(localId) : null;
            if (localP != null)
            {
                _raidHud.SetLocalLifeState(
                    localP.LifeState,
                    (float)localP.BleedoutRemainingSeconds,
                    _coopRaidConfig != null ? _coopRaidConfig.BleedoutDurationSeconds : 30f,
                    localP.ReviveProgress01);
            }
            else
            {
                _raidHud.SetLocalLifeState(PlayerLifeState.Alive, 0f, 30f, 0f);
            }

            string downedName = string.Empty;
            float reviveProg = 0f;
            bool showReviveHint = _playerController != null &&
                                  (localP == null || localP.CanMoveAndAct) &&
                                  FindNearestDownedTeammateInRange(
                                      _playerController.FootWorldPosition,
                                      out _,
                                      out downedName,
                                      out reviveProg,
                                      out _);
            _raidHud.SetReviveTargetPrompt(showReviveHint, downedName, reviveProg);

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _hudSquadPosesBuffer.Clear();
            if (_participantSystem != null && _participantSystem.ParticipantCount > 1)
            {
                for (int i = 0; i < _participantSystem.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participantSystem.Participants[i];
                    if (p == null || p.IsDisconnected) continue;
                    _hudSquadPosesBuffer.Add(new CoopPlayerPoseNetData
                    {
                        Occupied = true,
                        ClientId = p.ClientId,
                        DisplayName = p.DisplayName,
                        Position = new Vector3(p.PosX, p.PosY, p.PosZ),
                        Hp = Mathf.RoundToInt(p.Health),
                        MaxHp = Mathf.Max(1, Mathf.RoundToInt(p.MaxHealth)),
                        IsDead = p.LifeState == PlayerLifeState.Dead,
                        IsInfected = p.Infection != null && p.Infection.IsInfected,
                        LifeState = (byte)p.LifeState,
                        WeaponIndex = p.EquippedWeaponIndex,
                        ActiveSlotIndex = p.ActiveSlotIndex,
                        Slot1WeaponId = p.Slot1WeaponId ?? string.Empty,
                        Slot2WeaponId = p.Slot2WeaponId ?? string.Empty,
                        Slot1AttachmentFlags = (ushort)p.Slot1Attachments,
                        Slot2AttachmentFlags = (ushort)p.Slot2Attachments,
                        IsFlashlightOn = p.IsFlashlightOn,
                        IsExtracting = p.ClientId == localId
                            ? (_extraction != null && _extraction.IsExtracting)
                            : (p.ExtractionState != null && p.ExtractionState.IsExtracting)
                    });
                }
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.GatherSquadPosesNonAlloc(_hudSquadPosesBuffer);
            }

            Vector3 localPos = _playerController != null ? _playerController.FootWorldPosition : Vector3.zero;
            float camYaw = _playerController != null ? Mathf.Repeat(_playerController.CurrentYawDegrees, 360f) : 0f;
            _raidHud.SetSquadStatusList(_hudSquadPosesBuffer, localId, localPos);
            _raidHud.SetCompassTeammateMarkers(_hudSquadPosesBuffer, localId, localPos, camYaw);
            ApplySpectatorHudState(isHost: IsAuthority, system: _participantSystem);
        }

        private void RefreshClientRaidHudFromNetwork(RaidAuthorityNetworkState netAuth)
        {
            if (_raidHud == null || netAuth == null || !netAuth.IsSpawned)
            {
                return;
            }

            EnsureFireModeSubscription();

            bool inRaid = (GameLoopPhase)netAuth.LoopPhase.Value == GameLoopPhase.InRaid;
            bool showHud = (inRaid && (!_clientOutcomeRecorded || _clientViewingSpectatorInsteadOfSummary)) ||
                           (_clientOutcomeRecorded && _clientViewingSpectatorInsteadOfSummary);
            double raidRemaining = Math.Max(0.0, netAuth.RaidRemainingSeconds.Value);
            bool timerCritical = raidRemaining > 0.0 && raidRemaining <= 60.0;
            int antidotes = _session != null && _session.CurrentRaid != null
                ? _session.CurrentRaid.GetTotalCount(_session.Config.AntidoteItemId)
                : 0;

            _raidHud.BeginBatchUpdate();
            EnsureGameSettingsSubscription();
            if (ZseGameApp.Instance != null)
            {
                SyncHudPreferencesFromSettings(ZseGameApp.Instance.GameSettings);
            }
            else if (!_hasPushedHudPrefs)
            {
                SyncHudPreferencesFromSettings(ResolveCurrentGameSettings());
            }
            PushSectorAndSummaryContext(force: false);
            AlphaBugReportController.Instance?.SetInRaidPlacement(showHud);
            if (showHud)
            {
                PushCompassHeadingToHud();
                PushContractTrackerToHudIfDirty();
            }
            _raidHud.SetHudVisible(showHud);
            _raidHud.SetCrosshairSuppressed(_spectatorState.IsSpectating || IsAnyRaidModalOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing);
            float clientAdsBlend = showHud && !_spectatorState.IsSpectating && _combatBridge != null && _combatBridge.enabled ? _combatBridge.AdsBlend01 : 0f;
            bool clientFirearmActive = _combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm;
            _raidHud.SetAdsCrosshairBlend(clientAdsBlend);
            _raidHud.SetScopeZoomState(clientFirearmActive ? _combatBridge.ActiveFirearmStats : default, clientFirearmActive ? clientAdsBlend : 0f);
            if (_combatBridge != null)
            {
                _raidHud.SetBreathHoldState(
                    showHud && !_spectatorState.IsSpectating && _combatBridge.ShouldShowBreathHud,
                    _combatBridge.BreathRatio01,
                    _combatBridge.IsHoldingBreath,
                    _combatBridge.IsBreathExhausted);
            }
            if (_playerController != null && showHud && !_spectatorState.IsSpectating)
            {
                _raidHud.UpdateDirectionalDamageIndicators(
                    _directionalDamageTracker,
                    _playerController.transform.position,
                    _playerController.CurrentYawDegrees);
            }

            if (netAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                var lifeState = (PlayerLifeState)snap.LifeState;
                _raidHud.SetLocalLifeState(
                    lifeState,
                    snap.BleedoutSeconds,
                    _coopRaidConfig != null ? _coopRaidConfig.BleedoutDurationSeconds : 30f,
                    snap.ReviveProgress01);

                _clientLocalIsUsingItem = snap.IsUsingItem;

                if (_combatBridge != null && _combatBridge.CombatState != null)
                {
                    byte rawSlotIdx = snap.ActiveSlotIndex <= 2 ? snap.ActiveSlotIndex : snap.WeaponIndex;
                    byte effectiveSlotIdx = _combatBridge.ResolveEffectiveReplicatedSlotIndex(rawSlotIdx);

                    WeaponFireMode snapS1Mode = (WeaponFireMode)snap.Slot1FireMode;
                    WeaponFireMode snapS2Mode = (WeaponFireMode)snap.Slot2FireMode;
                    WeaponFireMode rawActiveMode = effectiveSlotIdx == 0 ? snapS1Mode : (effectiveSlotIdx == 1 ? snapS2Mode : (WeaponFireMode)snap.FireMode);
                    WeaponFireMode effectiveActiveMode = _combatBridge.ResolveEffectiveReplicatedFireMode(rawActiveMode);
                    if (effectiveSlotIdx == 0) snapS1Mode = effectiveActiveMode;
                    else if (effectiveSlotIdx == 1) snapS2Mode = effectiveActiveMode;

                    bool slotChanged = _combatBridge.CombatState.ApplyReplicatedParticipantSnapshot(
                        Mathf.RoundToInt(snap.Health),
                        Mathf.Max(1, Mathf.RoundToInt(snap.MaxHealth)),
                        snap.LegStamina,
                        snap.ArmStamina,
                        effectiveSlotIdx,
                        snap.Slot1AmmoInMag,
                        snap.Slot2AmmoInMag,
                        snapS1Mode,
                        snapS2Mode,
                        snap.AmmoReserve,
                        snap.IsReloading,
                        snap.ReloadProgress01,
                        (ShotgunReloadPhase)snap.ShotgunReloadPhase);
                    if (slotChanged)
                    {
                        _combatBridge.SyncWeaponVisuals();
                    }

                    // MS1-02 (race-safe): Only mirror authoritative spent shots into local BackpackGrid when
                    // the Host confirmed our current slot (effectiveSlotIdx == rawSlotIdx) and Host total ammo
                    // strictly decreased vs both the prior authoritative snapshot AND current local count.
                    // This prevents 1-RTT ammo duplication on Drop/Transfer, loot deletion on pickup, and
                    // cross-caliber corruption during optimistic dual-slot switches.
                    if (_session != null && _session.CurrentRaid != null &&
                        effectiveSlotIdx == rawSlotIdx &&
                        _combatBridge.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm &&
                        !string.IsNullOrWhiteSpace(_combatBridge.CombatState.ActiveAmmoItemId))
                    {
                        string activeAmmoId = _combatBridge.CombatState.ActiveAmmoItemId;
                        int hostTotal = _combatBridge.CombatState.GetTotalAmmoForCaliber(activeAmmoId);
                        int localCount = _session.CurrentRaid.BackpackGrid.GetCount(activeAmmoId);
                        if (string.Equals(_lastAuthClientAmmoCaliber, activeAmmoId, StringComparison.Ordinal) &&
                            _lastAuthClientAmmoTotal >= 0 &&
                            hostTotal < _lastAuthClientAmmoTotal &&
                            hostTotal < localCount)
                        {
                            _session.CurrentRaid.SyncAmmoCount(activeAmmoId, hostTotal);
                        }

                        _lastAuthClientAmmoCaliber = activeAmmoId;
                        _lastAuthClientAmmoTotal = hostTotal;
                    }
                    else if (effectiveSlotIdx != rawSlotIdx)
                    {
                        _lastAuthClientAmmoCaliber = string.Empty;
                        _lastAuthClientAmmoTotal = -1;
                    }
                }

                _raidHud.SetInfectionBanner(snap.Infected != 0, snap.InfectionSeconds, antidotes, snap.InfectionSeconds > 0f && snap.InfectionSeconds < 60f);

                SurvivalNeedLevel hungerLvl = snap.Hunger <= 20f ? SurvivalNeedLevel.Critical : (snap.Hunger <= 45f ? SurvivalNeedLevel.Warning : SurvivalNeedLevel.Normal);
                SurvivalNeedLevel thirstLvl = snap.Thirst <= 20f ? SurvivalNeedLevel.Critical : (snap.Thirst <= 45f ? SurvivalNeedLevel.Warning : SurvivalNeedLevel.Normal);
                // BUG-4.2 / BUG-4.4 / BUG-8.4: Never fall back to Host's global PlayerWeightKg!
                float weightKg = _session != null && _session.CurrentRaid != null
                    ? _session.CurrentRaid.ComputeTotalCarriedWeightKg(_session.Config, _weaponCatalog)
                    : 0f;
                float bonusKg = _activeProgressionModifiers != null ? _activeProgressionModifiers.CarryWeightBonusKg : 0f;
                float heavyKg = (_survival != null && _survival.Config != null ? _survival.Config.HeavyWeightKg : 20f) + bonusKg;
                float overweightKg = (_survival != null && _survival.Config != null ? _survival.Config.OverweightMaxKg : 30f) + bonusKg;
                EncumbranceLevel weightLvl = weightKg >= overweightKg ? EncumbranceLevel.Overweight : (weightKg >= heavyKg ? EncumbranceLevel.Heavy : EncumbranceLevel.Light);

                float weightMoveMul = 1.0f;
                if (_survival != null)
                {
                    _survival.UpdateCarryWeight(weightKg);
                    _survival.ComputeWeightModifiers(weightKg, out _, out weightMoveMul);
                }
                float itemUseMoveMul = ItemUseMovementRules.GetMoveSpeedMultiplier(snap.IsUsingItem);
                _playerController?.SetMoveSpeedMultiplier(weightMoveMul * itemUseMoveMul * _clientMoveSlowMultiplier);

                string useTitle = snap.IsUsingItem && _session != null && _session.Config != null && !string.IsNullOrWhiteSpace(snap.UsingItemId)
                    ? _session.Config.GetDisplayName(snap.UsingItemId)
                    : string.Empty;
                _raidHud.SetSurvivalStatus(
                    snap.Hunger,
                    hungerLvl,
                    snap.Thirst,
                    thirstLvl,
                    snap.Bleeding,
                    weightKg,
                    weightLvl,
                    snap.IsUsingItem,
                    useTitle,
                    snap.ItemUseProgress01,
                    snap.ItemUseRemainingSeconds);

                if (_inventoryOverlay != null)
                {
                    _inventoryOverlay.SetClientVitalsOverride(
                        active: true,
                        snap.Hunger,
                        snap.Thirst,
                        snap.Bleeding,
                        snap.Infected != 0,
                        snap.InfectionSeconds,
                        snap.IsUsingItem,
                        snap.UsingItemId,
                        snap.ItemUseRemainingSeconds);
                    if (_inventoryOverlay.IsOpen)
                    {
                        _inventoryOverlay.RefreshLiveVitals(
                            _session,
                            _combatBridge != null ? _combatBridge.CombatState : null,
                            _infection,
                            _survival,
                            IsLocalPlayerDownedOrDead());
                    }
                }

                // BUG-058: Personal per-client extraction banner driven by Host-authoritative participant snapshot!
                if (snap.Extracting != 0)
                {
                    bool isLoud = snap.Extracting == 2;
                    string exLabel = !string.IsNullOrEmpty(snap.ExtractionZoneLabel)
                        ? snap.ExtractionZoneLabel
                        : (isLoud ? "LAUTE KURZ-EXTRAKTION · ALARM!" : "RUHIGE RAND-EXTRAKTION");
                    _raidHud.SetExtractionBanner(
                        true,
                        exLabel,
                        isLoud,
                        snap.ExtractionProgress01,
                        snap.ExtractionRemainingSeconds);
                }
                else
                {
                    _raidHud.SetExtractionBanner(false, string.Empty, false, 0f, 0.0);
                }
            }
            else
            {
                _raidHud.SetExtractionBanner(false, string.Empty, false, 0f, 0.0);
            }

            // BUG-048: Always push replicated RaidRemainingSeconds + local CombatState to Client HUD!
            _raidHud.ApplyCombatState(
                _combatBridge != null ? _combatBridge.CombatState : null,
                antidotes,
                raidRemaining,
                timerCritical);

            if (_atmosphere != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            string downedName = string.Empty;
            float reviveProg = 0f;
            bool showReviveHint = !_spectatorState.IsSpectating &&
                                  _playerController != null &&
                                  FindNearestDownedTeammateInRange(
                                      _playerController.FootWorldPosition,
                                      out _,
                                      out downedName,
                                      out reviveProg,
                                      out _);
            _raidHud.SetReviveTargetPrompt(showReviveHint, downedName, reviveProg);

            netAuth.GatherSquadPosesNonAlloc(_hudSquadPosesBuffer);
            Vector3 clientLocalPos = _playerController != null ? _playerController.FootWorldPosition : Vector3.zero;
            float clientCamYaw = _playerController != null ? Mathf.Repeat(_playerController.CurrentYawDegrees, 360f) : 0f;
            _raidHud.SetSquadStatusList(_hudSquadPosesBuffer, LocalClientId, clientLocalPos);
            _raidHud.SetCompassTeammateMarkers(_hudSquadPosesBuffer, LocalClientId, clientLocalPos, clientCamYaw);
            ApplySpectatorHudState(isHost: false, system: _clientSpectatorMirror);

            string clientPrompt = _toastMessage;
            if (string.IsNullOrEmpty(clientPrompt) && !_spectatorState.IsSpectating && _playerController != null)
            {
                Vector3 clientBodyPos = _playerController.transform.position;
                Vector3 clientEyePos = ResolveLocalPlayerEyePosition();
                RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(clientBodyPos);
                RaiderOutpostChestInteractable nearChest = nearTripwire == null
                    ? FindAvailableOutpostChest(clientBodyPos, clientEyePos, _playerController.transform)
                    : null;
                if (nearTripwire != null)
                {
                    clientPrompt = nearTripwire.GetDisarmPrompt();
                }
                else if (nearChest != null)
                {
                    clientPrompt = nearChest.GetInteractionPrompt(PlayerHasOutpostKeyLocal());
                }
                else
                {
                    LootContainerInteractable nearDrop = FindNearestAvailableLoot(clientBodyPos, clientEyePos, _playerController.transform);
                    if (nearDrop != null)
                    {
                        clientPrompt = nearDrop.FormatInteractionPrompt();
                    }
                    else
                    {
                        LootContainerInteractable emptyContainer = FindNearestEmptySearchedContainer(clientBodyPos, clientEyePos, _playerController.transform);
                        if (emptyContainer != null)
                        {
                            clientPrompt = emptyContainer.FormatInteractionPrompt();
                        }
                    }
                }
            }
            _raidHud.SetInteractionPrompt(clientPrompt);
            _raidHud.EndBatchUpdate();
        }

        private List<RaidContractProgressSummaryEntry> _frozenHostContractSummaries;

        private void EnterHostSpectatorPendingFinish(bool wasExtraction, bool isInfected, RaidOutcome deathOutcome)
        {
            _hostPendingFinishRecorded = true;
            _hostPendingFinishWasExtraction = wasExtraction;
            _hostPendingFinishIsInfected = isInfected;
            _hostPendingFinishDeathOutcome = deathOutcome;
            // BUG-8.11: Freeze Host's contract progress at personal finish (symmetric with Clients).
            bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
            _frozenHostContractSummaries = CommitContractsForRaidEnd(survived: wasExtraction, isNightRaid: isNightRaid);
            _directionalDamageTracker.Clear();

            _atmosphere?.SetFlashlight(false);
            if (_atmosphereController != null && _atmosphere != null)
            {
                _atmosphereController.ApplyPresetImmediate(_atmosphere.TimeOfDay);
            }

            if (_playerController != null) _playerController.enabled = false;
            if (_combatBridge != null) _combatBridge.enabled = false;

            CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
            if (coop != null)
            {
                _participantSystem?.SyncOutcomesToLobby(coop.LobbyState);
            }

            EvaluateSpectatorLifecycleHost();
            ShowToast("ZUSCHAUER-MODUS AKTIV · Warte auf aktive Mitspieler", 3.5f);
            RefreshRaidHud();
        }

        public void EvaluateSpectatorLifecycleHost()
        {
            if (_participantSystem == null || _participantSystem.IsSoloSession)
            {
                if (_spectatorState.IsSpectating)
                {
                    ExitSpectatorModeIfActive();
                }

                return;
            }

            CoopSpectatorEvaluationResult eval = _spectatorState.EvaluateLifecycle(_participantSystem, LocalClientId, isHost: true);
            if (eval.ShouldTransitionToSquadCompletionSummary && _hostPendingFinishRecorded)
            {
                CompletePendingHostFinishIntoSummary();
                return;
            }

            UpdateSpectatorCameraFromState(_participantSystem, eval.IsSpectating, eval.ObservedClientId);
        }

        private void EvaluateSpectatorLifecycleClient(RaidAuthorityNetworkState netAuth)
        {
            if (netAuth == null || !netAuth.IsSpawned)
            {
                return;
            }

            _clientSpectatorMirror ??= new CoopRaidParticipantSystem(_coopRaidConfig, _survival?.Config, _infection?.Config, _session?.Config);
            netAuth.GatherSquadPosesNonAlloc(_hudSquadPosesBuffer);

            if (_hudSquadPosesBuffer.Count <= 1)
            {
                ExitSpectatorModeIfActive();
                return;
            }

            _spectatorPresentClientIdsBuffer.Clear();
            for (int i = 0; i < _hudSquadPosesBuffer.Count; i++)
            {
                CoopPlayerPoseNetData pose = _hudSquadPosesBuffer[i];
                _spectatorPresentClientIdsBuffer.Add(pose.ClientId);
                CoopRaidParticipantState p = _clientSpectatorMirror.GetParticipant(pose.ClientId) ??
                    _clientSpectatorMirror.RegisterParticipant(
                        pose.ClientId,
                        pose.DisplayName,
                        maxHealth: pose.MaxHp > 0 ? pose.MaxHp : 100f);
                var poseLife = (PlayerLifeState)pose.LifeState;
                if (pose.IsDead && poseLife == PlayerLifeState.Alive) poseLife = PlayerLifeState.Dead;

                _clientSpectatorMirror.UpdateAmmoAndSurvival(
                    pose.ClientId,
                    p.AmmoInMag,
                    p.AmmoReserve,
                    p.LegStamina,
                    p.ArmStamina,
                    pose.Hp);
                _clientSpectatorMirror.UpdateWeaponState(
                    pose.ClientId,
                    pose.WeaponIndex,
                    pose.MeleeWeaponId,
                    pose.FirearmWeaponId,
                    (WeaponAttachmentFlags)pose.AttachmentFlags);

                if (poseLife != p.LifeState)
                {
                    _clientSpectatorMirror.ApplyReplicatedLifeState(pose.ClientId, poseLife, pose.IsInfected);
                }

                if (p.CanMoveAndAct)
                {
                    _clientSpectatorMirror.UpdateValidatedPosition(pose.ClientId, pose.Position.x, pose.Position.y, pose.Position.z);
                }
            }

            // R1-02: Mark teammates that vanished from SquadPoses (disconnected) so spectator camera switches off ghost targets.
            for (int i = 0; i < _clientSpectatorMirror.Participants.Count; i++)
            {
                CoopRaidParticipantState mirrored = _clientSpectatorMirror.Participants[i];
                if (mirrored == null || mirrored.ClientId == LocalClientId || mirrored.IsDisconnected)
                {
                    continue;
                }

                if (!_spectatorPresentClientIdsBuffer.Contains(mirrored.ClientId))
                {
                    _clientSpectatorMirror.RemoveOrDisconnectParticipant(mirrored.ClientId);
                }
            }

            // Mirror authoritative local participant outcome even if SquadPoses lags by a frame
            CoopRaidParticipantState localMirror = _clientSpectatorMirror.GetParticipant(LocalClientId);
            if (localMirror == null && _clientOutcomeRecorded)
            {
                localMirror = _clientSpectatorMirror.RegisterParticipant(LocalClientId, "Client", maxHealth: 100f);
            }
            if (localMirror != null && _clientOutcomeRecorded && !localMirror.IsFinished)
            {
                bool survived = _session?.LastSummary?.Survived ?? true;
                if (survived)
                {
                    _clientSpectatorMirror.MarkExtracted(LocalClientId, _session?.LastSummary?.Outcome == RaidOutcome.ExtractedInfected);
                }
                else
                {
                    _clientSpectatorMirror.MarkDead(LocalClientId);
                }
            }

            // BUG-066: When client already received outcome and is viewing the Summary overlay,
            // keep _clientSpectatorMirror updated without taking over the camera until user clicks MITSPIELER ZUSCHAUEN.
            if (_clientOutcomeRecorded && !_clientViewingSpectatorInsteadOfSummary)
            {
                if (_spectatorCamera != null && _spectatorCamera.IsSpectating)
                {
                    _spectatorCamera.ExitSpectatorMode();
                }

                return;
            }

            CoopSpectatorEvaluationResult eval = _spectatorState.EvaluateLifecycle(_clientSpectatorMirror, LocalClientId, isHost: false);
            UpdateSpectatorCameraFromState(_clientSpectatorMirror, eval.IsSpectating, eval.ObservedClientId);
        }

        private void UpdateSpectatorCameraFromState(CoopRaidParticipantSystem system, bool shouldSpectate, ulong observedId)
        {
            if (!shouldSpectate || observedId == CoopSpectatorState.NoTargetClientId)
            {
                if (_spectatorCamera != null && _spectatorCamera.IsSpectating)
                {
                    _spectatorCamera.ExitSpectatorMode();
                }

                _raidHud?.SetCrosshairSuppressed(IsAnyRaidModalOpen);
                return;
            }

            Transform targetTransform = null;
            Vector3 fallbackPos = Vector3.zero;
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null &&
                _cachedNetAuth.ActiveRemoteAvatars.TryGetValue(observedId, out CoopRemotePlayerAvatar avatar) &&
                avatar != null)
            {
                targetTransform = avatar.transform;
                fallbackPos = avatar.transform.position;
            }
            else if (system != null && system.TryGetParticipant(observedId, out CoopRaidParticipantState p))
            {
                fallbackPos = new Vector3(p.PosX, p.PosY, p.PosZ);
            }

            if (_spectatorCamera != null)
            {
                _spectatorCamera.BindSceneReferences(Camera.main, _combatBridge);
                if (_spectatorCamera.IsSpectating)
                {
                    _spectatorCamera.UpdateObservedTarget(targetTransform, fallbackPos);
                }
                else
                {
                    _spectatorCamera.EnterSpectatorMode(targetTransform, fallbackPos);
                }
            }

            _raidHud?.SetCrosshairSuppressed(true);
        }

        private void ApplySpectatorHudState(bool isHost, CoopRaidParticipantSystem system)
        {
            if (_raidHud == null)
            {
                return;
            }

            if (!_spectatorState.IsSpectating)
            {
                _raidHud.SetSpectatorStatus(false, isHost, false, string.Empty, 0, 100, PlayerLifeState.Alive, string.Empty, WeaponAttachmentFlags.None);
                _raidHud.SetSpectatorTargetCycleInfo(0, 0);
                return;
            }

            // Issue #39: "2 / 3" index + prev/next buttons whenever more than one teammate can be observed.
            _raidHud.SetSpectatorTargetCycleInfo(_spectatorState.ObservedTargetIndex + 1, _spectatorState.ObservableTargetCount);

            CoopRaidParticipantState target = _spectatorState.GetObservedParticipant(system);
            string name = target != null ? target.DisplayName : "Mitspieler";
            int hp = target != null ? Mathf.RoundToInt(target.Health) : 100;
            int maxHp = target != null ? Mathf.Max(1, Mathf.RoundToInt(target.MaxHealth)) : 100;
            PlayerLifeState targetLife = target != null ? target.LifeState : PlayerLifeState.Alive;
            string weaponId = target != null ? target.GetActiveSlotWeaponId() : string.Empty;
            if (target != null && string.IsNullOrEmpty(weaponId) && target.ActiveSlotIndex != 2)
            {
                weaponId = target.EquippedWeaponIndex == 1 ? target.ActiveFirearmWeaponId : target.ActiveMeleeWeaponId;
            }
            string weaponDisplay = target != null && target.ActiveSlotIndex == 2
                ? "Fäuste"
                : WeaponUiFormatter.GetWeaponDisplayName(weaponId, _session?.Config);
            WeaponAttachmentFlags mods = target != null && target.IsActiveSlotFirearm(_weaponCatalog)
                ? target.GetActiveSlotAttachments()
                : WeaponAttachmentFlags.None;

            _raidHud.SetSpectatorStatus(
                isSpectating: true,
                isHost: isHost,
                hostAbortArmed: _spectatorState.HostEmergencyAbortArmed,
                observedDisplayName: name,
                observedHp: hp,
                observedMaxHp: maxHp,
                observedLifeState: targetLife,
                observedWeaponDisplayName: weaponDisplay,
                observedAttachments: mods,
                showSummaryButton: !isHost && _clientOutcomeRecorded);
        }

        private void CompletePendingHostFinishIntoSummary()
        {
            _hostPendingFinishRecorded = false;
            ExitSpectatorModeIfActive();
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            EnsureRunKillStatsMatchActiveRaid();
            float sectorXpMul = ResolveActiveSectorXpMultiplier();
            bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
            List<RaidContractProgressSummaryEntry> contractSummaries = _frozenHostContractSummaries
                ?? CommitContractsForRaidEnd(survived: _hostPendingFinishWasExtraction, isNightRaid: isNightRaid);
            _frozenHostContractSummaries = null;
            if (_hostPendingFinishWasExtraction)
            {
                _session.CompleteExtraction(
                    _hostPendingFinishIsInfected,
                    _currentRaidElapsedSeconds,
                    _currentRaidKills,
                    _currentRaidZombieKills,
                    _currentRaidRaiderKills,
                    _currentRaidHeadshotKills,
                    sectorXpMul,
                    isNightRaid,
                    contractSummaries);
            }
            else
            {
                _session.CompleteDeath(
                    _hostPendingFinishDeathOutcome,
                    _currentRaidElapsedSeconds,
                    _currentRaidKills,
                    _currentRaidZombieKills,
                    _currentRaidRaiderKills,
                    _currentRaidHeadshotKills,
                    sectorXpMul,
                    contractSummaries);
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

            SyncSceneState();
        }

        private void ExitSpectatorModeIfActive()
        {
            _spectatorState.Reset();
            _spectatorCamera?.ExitSpectatorMode();
            _raidHud?.SetSpectatorStatus(false, IsAuthority, false, string.Empty, 0, 100, PlayerLifeState.Alive, string.Empty, WeaponAttachmentFlags.None);
            _raidHud?.SetCrosshairSuppressed(IsAnyRaidModalOpen);
        }

        public void CycleSpectatorTarget(int direction) => HandleSpectatorCycleTargetRequested(direction);

        /// <summary>Issue #39: Directly observe a specific active teammate (e.g. via UI selection).</summary>
        public bool SelectSpectatorTarget(ulong clientId)
        {
            CoopRaidParticipantSystem sys = IsAuthority ? _participantSystem : _clientSpectatorMirror;
            bool changed = _spectatorState.TrySelectTarget(sys, clientId);
            if (changed)
            {
                UpdateSpectatorCameraFromState(sys, _spectatorState.IsSpectating, _spectatorState.ObservedClientId);
                ApplySpectatorHudState(IsAuthority, sys);
            }

            return changed;
        }

        private bool IsPointerOverInteractiveRaidHud(Vector2 screenPosition)
        {
            return _raidHud != null && _raidHud.IsScreenPointOverInteractiveSpectatorUi(screenPosition);
        }

        private void HandleSpectatorCycleTargetRequested(int direction)
        {
            CoopRaidParticipantSystem sys = IsAuthority ? _participantSystem : _clientSpectatorMirror;
            if (_spectatorState.CycleTarget(sys, direction))
            {
                UpdateSpectatorCameraFromState(sys, _spectatorState.IsSpectating, _spectatorState.ObservedClientId);
                ApplySpectatorHudState(IsAuthority, sys);
            }
        }

        public void HandleSpectatorLeaveRequested()
        {
            if (IsAuthority || !_spectatorState.CanClientLeaveEarlyImmediately)
            {
                return;
            }

            CoopRaidParticipantState localSnap = _clientSpectatorMirror?.GetParticipant(LocalClientId);
            bool extracted = localSnap != null && localSnap.LifeState == PlayerLifeState.Extracted;
            bool infected = localSnap != null && localSnap.Infection != null && localSnap.Infection.IsInfected;

            ExitSpectatorModeIfActive();
            // MS1-01: Clear spectator summary suppression BEFORE SyncSceneState so RaidSummary is visible
            // when a client leaves early after choosing "MITSPIELER ZUSCHAUEN" -> "VERLASSEN".
            _clientViewingSpectatorInsteadOfSummary = false;
            _hubOverlay?.SetSummaryTemporarilyHiddenForSpectator(false);
            _hubOverlay?.SetCoopSpectateAvailability(false, "Raid verlassen · Stash & Profil aktualisiert");
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;

            if (!_clientOutcomeRecorded)
            {
                _clientOutcomeRecorded = true;
                if (extracted)
                {
                    SyncAllLoadedFirearmAmmoToLoadout();
                }
                if (_session != null && _session.Phase == GameLoopPhase.InRaid)
                {
                    float sectorXpMul = ResolveActiveSectorXpMultiplier();
                    bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                    List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: extracted, isNightRaid: isNightRaid);
                    if (extracted)
                    {
                        _session.CompleteExtraction(infected, _currentRaidElapsedSeconds, _currentRaidKills, 0, 0, 0, sectorXpMul, isNightRaid, contractSummaries);
                    }
                    else
                    {
                        _session.CompleteDeath(RaidOutcome.Died, _currentRaidElapsedSeconds, _currentRaidKills, 0, 0, 0, sectorXpMul, contractSummaries);
                    }
                }

                if (_usingPersistentGameApp && ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.RecordRaidCompletedAndSave();
                }
            }

            if (ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.CoopSessionOrNull?.StopCoopSession();
            }

            SyncSceneState();
        }

        private void OnSpectatorHostEmergencyAbortEvent() => HandleSpectatorHostEmergencyAbortRequested();

        public HostEmergencyAbortStepResult HandleSpectatorHostEmergencyAbortRequested()
        {
            if (!IsAuthority || !_spectatorState.IsSpectating)
            {
                return HostEmergencyAbortStepResult.NotAllowed;
            }

            HostEmergencyAbortStepResult step = _spectatorState.RequestHostEmergencyAbortStep();
            if (step == HostEmergencyAbortStepResult.Armed)
            {
                ShowToast("WARNUNG: Erneuter Klick beendet P2P-Session für aktive Mitspieler!", 4.5f);
                ApplySpectatorHudState(true, _participantSystem);
            }
            else if (step == HostEmergencyAbortStepResult.Confirmed)
            {
                if (_hostPendingFinishRecorded)
                {
                    CompletePendingHostFinishIntoSummary();
                }
                else
                {
                    ExitSpectatorModeIfActive();
                    EnsureRunKillStatsMatchActiveRaid();
                    bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                    List<RaidContractProgressSummaryEntry> contractSummaries = CommitContractsForRaidEnd(survived: false, isNightRaid: isNightRaid);
                    _session?.CompleteDeath(
                        RaidOutcome.Died,
                        _currentRaidElapsedSeconds,
                        _currentRaidKills,
                        _currentRaidZombieKills,
                        _currentRaidRaiderKills,
                        _currentRaidHeadshotKills,
                        ResolveActiveSectorXpMultiplier(),
                        contractSummaries);
                    if (_usingPersistentGameApp && ZseGameApp.Instance != null)
                    {
                        ZseGameApp.Instance.RecordRaidCompletedAndSave();
                    }

                    SyncSceneState();
                }

                if (ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.CoopSessionOrNull?.StopCoopSession();
                }
            }

            return step;
        }

        private SectorCatalogConfig ResolveActiveSectorCatalog()
        {
            return ZseGameApp.Instance != null && ZseGameApp.Instance.SectorCatalog != null
                ? ZseGameApp.Instance.SectorCatalog
                : SectorCatalogConfig.Default();
        }

        private string ResolveActiveSectorId()
        {
            if (_activeSector != null && !string.IsNullOrWhiteSpace(_activeSector.SectorId))
            {
                return _activeSector.SectorId;
            }

            if (!IsAuthority)
            {
                SectorDefinition clientResolved = ResolveClientActiveSectorFromLoadedSceneOrLobby(ZseGameApp.Instance);
                if (clientResolved != null && !string.IsNullOrWhiteSpace(clientResolved.SectorId))
                {
                    return clientResolved.SectorId;
                }
            }

            if (_largeMapRuntime != null && !string.IsNullOrWhiteSpace(_largeMapRuntime.SectorId))
            {
                return _largeMapRuntime.SectorId;
            }

            return ProfileSaveRecord.DefaultSectorId;
        }

        private int ResolveActiveSectorRiskLevel()
        {
            if (_activeSector != null && _activeSector.RiskLevel > 0)
            {
                return _activeSector.RiskLevel;
            }

            SectorDefinition def = ResolveActiveSectorCatalog().FindById(ResolveActiveSectorId());
            return def != null && def.RiskLevel > 0 ? def.RiskLevel : 1;
        }

        private void InitializeContractTrackerForRaid()
        {
            _visitedPoiIdsThisRaid.Clear();
            _cachedCompassPoiTargets.Clear();
            _frozenHostContractSummaries = null;
            _contractTrackerDirty = true;
            _poiVisitCheckCooldown = 0f;

            if (_session != null && _session.Profile != null)
            {
                ContractCatalogConfig catalog = ContractCatalog;
                ContractService.EnsureRepeatableOffersInitialized(_session.Profile, catalog, ResolveActiveSectorCatalog());
                _contractTracker = RaidContractTracker.CreateForRaid(_session.Profile, catalog);
            }
            else
            {
                _contractTracker = null;
            }

            if (_contractTracker != null && _pendingRemoteContractEvents.Count > 0)
            {
                var queued = new List<CoopSquadContractEventNetData>(_pendingRemoteContractEvents);
                _pendingRemoteContractEvents.Clear();
                for (int i = 0; i < queued.Count; i++)
                {
                    ApplyRemoteSquadContractEvent(queued[i]);
                }
            }

            PushContractTrackerToHudIfDirty();
        }

        public void RecordSquadZombieKill(EnemyArchetype archetype)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            bool isNight = _atmosphere != null && _atmosphere.IsNight;
            if (_contractTracker != null && _contractTracker.RecordZombieKill(archetype, sectorId, riskLevel, isNight) > 0)
            {
                _contractTrackerDirty = true;
            }

            BroadcastOrSkipSquadContractEvent(
                CoopSquadContractEventNetData.KindZombieKill,
                (byte)archetype,
                sectorId,
                riskLevel,
                string.Empty,
                isNight);
        }

        public void RecordSquadRaiderKill(RaiderRole role)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            bool isNight = _atmosphere != null && _atmosphere.IsNight;
            if (_contractTracker != null && _contractTracker.RecordRaiderKill(role, sectorId, riskLevel, isNight) > 0)
            {
                _contractTrackerDirty = true;
            }

            BroadcastOrSkipSquadContractEvent(
                CoopSquadContractEventNetData.KindRaiderKill,
                (byte)role,
                sectorId,
                riskLevel,
                string.Empty,
                isNight);
        }

        public bool NotifyPoiVisitedForTesting(string poiId)
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            return NotifyFixedPoiVisitedInternal(poiId, string.Empty, broadcast: IsAuthority);
        }

        public void ApplyRemoteSquadContractEvent(CoopSquadContractEventNetData evt)
        {
            if (IsAuthority)
            {
                return;
            }

            if (_contractTracker == null)
            {
                if (_pendingRemoteContractEvents.Count < 64)
                {
                    _pendingRemoteContractEvents.Add(evt);
                }

                return;
            }

            if (_contractTracker.IsCommitted)
            {
                return;
            }

            string sectorId = !string.IsNullOrWhiteSpace(evt.SectorId) ? evt.SectorId : ResolveActiveSectorId();
            int riskLevel = evt.SectorRiskLevel > 0 ? evt.SectorRiskLevel : ResolveActiveSectorRiskLevel();
            int updated = 0;

            switch (evt.EventKind)
            {
                case CoopSquadContractEventNetData.KindZombieKill:
                    updated = _contractTracker.RecordZombieKill((EnemyArchetype)evt.SubType, sectorId, riskLevel, evt.IsNight);
                    break;
                case CoopSquadContractEventNetData.KindRaiderKill:
                    updated = _contractTracker.RecordRaiderKill((RaiderRole)evt.SubType, sectorId, riskLevel, evt.IsNight);
                    break;
                case CoopSquadContractEventNetData.KindOutpostChestOpened:
                    updated = _contractTracker.RecordOutpostChestOpened(sectorId, riskLevel, evt.IsNight);
                    break;
                case CoopSquadContractEventNetData.KindVisitPoi:
                {
                    string normalized = ContractService.NormalizePoiId(evt.PoiId);
                    if (!string.IsNullOrEmpty(normalized) && _visitedPoiIdsThisRaid.Add(normalized))
                    {
                        updated = _contractTracker.RecordPoiVisited(normalized, sectorId, riskLevel, evt.IsNight);
                        if (updated > 0)
                        {
                            string displayName = ResolvePoiDisplayName(normalized, normalized);
                            ShowToast($"Auftragsziel erreicht: {displayName}", 3.5f);
                        }
                    }
                    break;
                }
            }

            if (updated > 0)
            {
                _contractTrackerDirty = true;
                PushContractTrackerToHudIfDirty();
            }
        }

        private void TickFixedPoiVisitDetection(float deltaTime)
        {
            if (!IsAuthority || _largeMapRuntime == null)
            {
                return;
            }

            _poiVisitCheckCooldown -= deltaTime;
            if (_poiVisitCheckCooldown > 0f)
            {
                return;
            }

            _poiVisitCheckCooldown = PoiVisitCheckIntervalSeconds;
            IReadOnlyList<FixedPoiWorldAnchor> anchors = _largeMapRuntime.FixedPoiAnchors;
            if (anchors == null || anchors.Count == 0)
            {
                return;
            }

            _poiSquadPositionsBuffer.Clear();
            if (!_spectatorState.IsSpectating && _playerController != null)
            {
                _poiSquadPositionsBuffer.Add(_playerController.transform.position);
            }

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                IReadOnlyList<CoopRaidParticipantState> participants = _participantSystem.Participants;
                for (int i = 0; i < participants.Count; i++)
                {
                    CoopRaidParticipantState p = participants[i];
                    if (p != null && p.ClientId != LocalClientId && p.LifeState == PlayerLifeState.Alive)
                    {
                        _poiSquadPositionsBuffer.Add(new Vector3(p.PosX, p.PosY, p.PosZ));
                    }
                }
            }

            if (_poiSquadPositionsBuffer.Count == 0)
            {
                return;
            }

            for (int a = 0; a < anchors.Count; a++)
            {
                FixedPoiWorldAnchor anchor = anchors[a];
                if (_visitedPoiIdsThisRaid.Contains(anchor.PoiId))
                {
                    continue;
                }

                float radiusSq = anchor.TriggerRadiusMeters * anchor.TriggerRadiusMeters;
                for (int p = 0; p < _poiSquadPositionsBuffer.Count; p++)
                {
                    Vector3 pos = _poiSquadPositionsBuffer[p];
                    if (Mathf.Abs(pos.y - anchor.WorldPosition.y) > 12f)
                    {
                        continue;
                    }

                    float dx = pos.x - anchor.WorldPosition.x;
                    float dz = pos.z - anchor.WorldPosition.z;
                    if ((dx * dx) + (dz * dz) <= radiusSq)
                    {
                        NotifyFixedPoiVisitedInternal(anchor.PoiId, anchor.DisplayNameDe, broadcast: true);
                        break;
                    }
                }
            }
        }

        public void ReplayVisitedPoisToClient(ulong targetClientId)
        {
            if (!IsAuthority || targetClientId == LocalClientId || _visitedPoiIdsThisRaid.Count == 0)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                return;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            bool isNight = _atmosphere != null && _atmosphere.IsNight;
            foreach (string poiId in _visitedPoiIdsThisRaid)
            {
                if (string.IsNullOrWhiteSpace(poiId)) continue;
                var evt = new CoopSquadContractEventNetData
                {
                    EventKind = CoopSquadContractEventNetData.KindVisitPoi,
                    SubType = 0,
                    SectorRiskLevel = riskLevel,
                    IsNight = isNight,
                    SectorId = sectorId ?? string.Empty,
                    PoiId = poiId
                };
                _cachedNetAuth.SendSquadContractEventToClient(targetClientId, evt);
            }
        }

        private bool NotifyFixedPoiVisitedInternal(string rawPoiId, string displayNameFallback, bool broadcast)
        {
            string normalized = ContractService.NormalizePoiId(rawPoiId);
            if (string.IsNullOrEmpty(normalized) || !_visitedPoiIdsThisRaid.Add(normalized))
            {
                return false;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            bool isNight = _atmosphere != null && _atmosphere.IsNight;
            int updated = _contractTracker != null
                ? _contractTracker.RecordPoiVisited(normalized, sectorId, riskLevel, isNight)
                : 0;

            if (updated > 0)
            {
                _contractTrackerDirty = true;
                string displayName = ResolvePoiDisplayName(normalized, displayNameFallback);
                ShowToast($"Auftragsziel erreicht: {displayName}", 3.5f);
            }

            if (broadcast)
            {
                BroadcastOrSkipSquadContractEvent(
                    CoopSquadContractEventNetData.KindVisitPoi,
                    0,
                    sectorId,
                    riskLevel,
                    normalized,
                    isNight);
            }

            return updated > 0;
        }

        private string ResolvePoiDisplayName(string normalizedPoiId, string fallback)
        {
            for (int i = 0; i < _cachedCompassPoiTargets.Count; i++)
            {
                ContractCompassPoiTarget t = _cachedCompassPoiTargets[i];
                if (string.Equals(t.PoiId, normalizedPoiId, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(t.TargetDisplayName))
                {
                    return t.TargetDisplayName;
                }
            }

            if (_largeMapRuntime != null &&
                _largeMapRuntime.TryGetFixedPoiAnchor(normalizedPoiId, out FixedPoiWorldAnchor anchor) &&
                !string.IsNullOrWhiteSpace(anchor.DisplayNameDe))
            {
                return anchor.DisplayNameDe;
            }

            return !string.IsNullOrWhiteSpace(fallback) ? fallback : normalizedPoiId;
        }

        private static string FormatCompassPoiShortLabel(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "POI";
            }

            string s = displayName.Trim();
            int parenIdx = s.IndexOf('(');
            if (parenIdx > 0)
            {
                s = s.Substring(0, parenIdx).Trim();
            }

            int ampIdx = s.IndexOf('&');
            if (ampIdx > 0)
            {
                s = s.Substring(0, ampIdx).Trim();
            }

            if (s.Length > 16)
            {
                s = s.Substring(0, 15).TrimEnd() + ".";
            }

            return s;
        }

        private void BroadcastOrSkipSquadContractEvent(
            byte eventKind,
            byte subType,
            string sectorId,
            int riskLevel,
            string poiId,
            bool isNight)
        {
            if (_cachedNetAuth == null)
            {
                _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            }

            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _cachedNetAuth.IsServer)
            {
                _cachedNetAuth.BroadcastSquadContractEvent(new CoopSquadContractEventNetData
                {
                    EventKind = eventKind,
                    SubType = subType,
                    SectorId = sectorId ?? string.Empty,
                    SectorRiskLevel = riskLevel,
                    PoiId = poiId ?? string.Empty,
                    IsNight = isNight
                });
            }
        }

        private void HandleContractTrackerToggled(bool visible)
        {
            _lastPushedShowContractTracker = visible;
            ZseGameApp.Instance?.SetGameplayShowContractTracker(visible);
        }

        private void PushContractTrackerToHudIfDirty()
        {
            if (_raidHud == null || !_contractTrackerDirty)
            {
                return;
            }

            _contractTrackerDirty = false;
            _cachedCompassPoiTargets.Clear();

            if (_contractTracker == null)
            {
                _raidHud.SetContractTrackerEntries(Array.Empty<RaidContractTrackerEntry>());
                return;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            List<RaidContractTrackerEntry> entries = _contractTracker.GetRelevantTrackerEntries(sectorId, riskLevel, 3);
            _raidHud.SetContractTrackerEntries(entries);

            List<ContractCompassPoiTarget> targets = _contractTracker.GetCompassPoiTargets(sectorId);
            for (int i = 0; i < targets.Count; i++)
            {
                _cachedCompassPoiTargets.Add(targets[i]);
            }
        }

        private void PushCompassPoiMarkersToHud(Vector3 playerPos)
        {
            if (_raidHud == null)
            {
                return;
            }

            _compassPoiMarkersBuffer.Clear();
            if (_contractTracker == null || _largeMapRuntime == null || _cachedCompassPoiTargets.Count == 0)
            {
                _raidHud.SetCompassPoiMarkers(_compassPoiMarkersBuffer);
                return;
            }

            for (int i = 0; i < _cachedCompassPoiTargets.Count; i++)
            {
                ContractCompassPoiTarget target = _cachedCompassPoiTargets[i];
                if (string.IsNullOrWhiteSpace(target.PoiId))
                {
                    continue;
                }

                // Skip duplicate markers for the same POI
                bool duplicate = false;
                for (int j = 0; j < _compassPoiMarkersBuffer.Count; j++)
                {
                    if (string.Equals(_compassPoiMarkersBuffer[j].PoiId, target.PoiId, StringComparison.OrdinalIgnoreCase))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate)
                {
                    continue;
                }

                // Strictly known fixed POIs only — NEVER Raider outposts!
                if (!_largeMapRuntime.TryGetFixedPoiAnchor(target.PoiId, out FixedPoiWorldAnchor anchor))
                {
                    continue;
                }

                float dx = anchor.WorldPosition.x - playerPos.x;
                float dz = anchor.WorldPosition.z - playerPos.z;
                float bearing = Mathf.Repeat(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 360f);
                float distance = Mathf.Sqrt((dx * dx) + (dz * dz));
                string label = FormatCompassPoiShortLabel(!string.IsNullOrWhiteSpace(target.TargetDisplayName) ? target.TargetDisplayName : anchor.DisplayNameDe);
                _compassPoiMarkersBuffer.Add(new HudCompassPoiMarker(target.PoiId, label, bearing, distance));
            }

            _raidHud.SetCompassPoiMarkers(_compassPoiMarkersBuffer);
        }

        private List<RaidContractProgressSummaryEntry> CommitContractsForRaidEnd(bool survived, bool isNightRaid)
        {
            if (_session == null || _session.Profile == null)
            {
                return null;
            }

            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            List<RaidContractProgressSummaryEntry> summaries = _contractTracker != null && !_contractTracker.IsCommitted
                ? _contractTracker.CommitRaidEnd(survived, sectorId, riskLevel, isNightRaid)
                : null;
            ContractService.RotateRepeatableOffersAfterRaid(_session.Profile, ContractCatalog, ResolveActiveSectorCatalog());
            return summaries;
        }
    }
}
