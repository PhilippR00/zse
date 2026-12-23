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

            if (_combatBridge != null && _session.CurrentRaid != null)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, GetActiveRaidAmmoItemId());
            }

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                _participantSystem.MarkExtracted(LocalClientId, isInfected);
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
            bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
            if (!_session.CompleteExtraction(
                isInfected,
                _currentRaidElapsedSeconds,
                _currentRaidKills,
                _currentRaidZombieKills,
                _currentRaidRaiderKills,
                _currentRaidHeadshotKills,
                ResolveActiveSectorXpMultiplier(),
                isNightRaid))
            {
                return false;
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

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
            if (!_session.CompleteDeath(
                deathOutcome,
                _currentRaidElapsedSeconds,
                _currentRaidKills,
                _currentRaidZombieKills,
                _currentRaidRaiderKills,
                _currentRaidHeadshotKills,
                ResolveActiveSectorXpMultiplier()))
            {
                return false;
            }

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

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
                bool isRaider = _combatBridge.LastKilledTarget is RaiderEnemyController;
                if (isRaider)
                {
                    _currentRaidRaiderKills++;
                }
                else
                {
                    _currentRaidZombieKills++;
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
        private void HandleInventoryRotateItemRequested(bool inSecure, string instanceId) => RequestRotateRaidItem(inSecure, instanceId);
        private void HandleInventoryMoveItemRequested(bool inSecure, string instanceId, int x, int y, bool rot) => RequestMoveRaidItem(inSecure, instanceId, x, y, rot);
        private void HandleInventoryTransferItemRequested(string instanceId, bool fromSecure, int? x, int? y, bool? rot) => RequestTransferRaidItem(instanceId, fromSecure, x, y, rot);
        private void HandleInventorySplitItemRequested(bool inSecure, string instanceId, int? x, int? y, bool? rot, bool? targetInSecure) => RequestSplitRaidItem(inSecure, instanceId, x, y, rot, targetInSecure);
        private void HandleInventoryDropItemRequested(string instanceId, bool fromSecure) => RequestDropRaidItem(instanceId, fromSecure);

        public bool RequestSplitRaidItem(
            bool inSecureContainer,
            string instanceId,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null,
            bool? targetInSecureContainer = null)
        {
            if (_session == null || _session.CurrentRaid == null || string.IsNullOrWhiteSpace(instanceId))
            {
                return false;
            }

            string activeAmmoId = GetActiveRaidAmmoItemId();
            InventoryGrid sourceGrid = inSecureContainer ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            GridItemPlacement sourceItem = sourceGrid.FindByInstanceId(instanceId);
            bool affectsActiveAmmo = _combatBridge != null &&
                                     sourceItem != null &&
                                     string.Equals(sourceItem.ItemId, activeAmmoId, StringComparison.Ordinal);
            if (affectsActiveAmmo && IsAuthority)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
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
                if (affectsActiveAmmo)
                {
                    RefreshInventoryOverlay();
                }

                return false;
            }

            if (affectsActiveAmmo)
            {
                bool destSecure = targetInSecureContainer ?? inSecureContainer;
                if (destSecure != inSecureContainer)
                {
                    _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, activeAmmoId);
                    if (IsAuthority)
                    {
                        RefreshRaidHud();
                    }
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

            if (_participantSystem != null && !_participantSystem.IsSoloSession)
            {
                ulong hostId = LocalClientId;
                CoopRaidParticipantState hostState = _participantSystem.GetParticipant(hostId);
                if (hostState != null && hostState.LifeState == PlayerLifeState.Alive)
                {
                    CoopDamageResult res = _participantSystem.ApplyDamage(hostId, 9999f);
                    if (res.LifeStateAfter == PlayerLifeState.Downed)
                    {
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

            _playerController.TeleportTo(targetPos, targetRot);

            HostSquadSpawnPosition = targetPos;
            HostSquadSpawnYawDegrees = Mathf.Repeat(targetRot.eulerAngles.y, 360f);
            HasValidHostSquadSpawn = true;

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            _cachedNetAuth?.SetSquadSpawnAsHost(targetPos, HostSquadSpawnYawDegrees);
        }

        public void OnClientSquadSpawnApplied(Vector3 spawnPos, float yawDegrees)
        {
            if (IsAuthority)
            {
                return;
            }

            _clientOutcomeRecorded = false;
            _clientViewingSpectatorInsteadOfSummary = false;
            _hubOverlay?.SetSummaryTemporarilyHiddenForSpectator(false);
            _hubOverlay?.SetCoopSpectateAvailability(false);
            _combatBridge?.SetFirstPersonViewmodelsVisible(true);
            if (_raidCameraRig != null && !_spectatorState.IsSpectating)
            {
                _raidCameraRig.SetActive(true);
            }

            // BUG-058: When Client deployed from persistent Hub_Bunker via Co-op, bind directly to ZseGameApp.Instance.Session
            // so extracted loot, XP, credits & infection persist into the Client's real profile save!
            ZseGameApp app = ZseGameApp.Instance;
            if (!_usingPersistentGameApp && app != null)
            {
                app.InitializeIfNeeded();
                if (app.Session != null && app.Session.Phase != GameLoopPhase.InRaid)
                {
                    _usingPersistentGameApp = true;
                    _session = app.Session;
                    _activeSector = app.GetSelectedSector();
                    if (_weaponCatalog != null)
                    {
                        _session.ConfigureWeaponCatalog(_weaponCatalog);
                    }
                }
            }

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
            if (IsAuthority || _clientOutcomeRecorded)
            {
                return;
            }

            _clientOutcomeRecorded = true;
            if (_combatBridge != null && _session != null && _session.CurrentRaid != null)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, GetActiveRaidAmmoItemId());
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
                    if (extracted)
                    {
                        _session.CompleteExtraction(isInfected, elapsedSeconds, kills, 0, 0, 0, sectorXpMul, isNightRaid);
                    }
                    else
                    {
                        _session.CompleteDeath(deathOutcome, elapsedSeconds, kills, 0, 0, 0, sectorXpMul);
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

        private LoadoutSelection ResolveClientRaidLoadoutSelection()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                LoadoutSelection sel = app.SelectedLoadout;
                if (sel.TakeMelee || sel.TakeFirearm || !string.IsNullOrWhiteSpace(sel.MeleeWeaponId) || !string.IsNullOrWhiteSpace(sel.FirearmWeaponId))
                {
                    return sel;
                }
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
                _raidHud.SetCrosshairSuppressed(_spectatorState.IsSpectating || IsAnyRaidModalOpen);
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
                }
                if (inRaid)
                {
                    RefreshRaidHud();
                }
            }

            if (!inRaid)
            {
                DetachFireModeSubscription();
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
                _survival);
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
            _raidHud.ApplyCombatState(
                _combatBridge != null ? _combatBridge.CombatState : null,
                antidotes,
                timerDisplay,
                timerCritical);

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
                    _survival);
            }

            if (_combatBridge != null)
            {
                float adsBlend = !_spectatorState.IsSpectating && _combatBridge.enabled ? _combatBridge.AdsBlend01 : 0f;
                bool firearmActive = _combatBridge.CombatState != null && _combatBridge.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm;
                _raidHud.SetAdsCrosshairBlend(adsBlend);
                _raidHud.SetScopeZoomState(firearmActive ? _combatBridge.ActiveFirearmStats : default, firearmActive ? adsBlend : 0f);
                _meleeRangeCheckCooldown -= Time.deltaTime;
                if (_meleeRangeCheckCooldown <= 0f)
                {
                    _meleeRangeCheckCooldown = 0.10f;
                    _cachedMeleeTargetInRange = _combatBridge.HasLivingTargetInMeleeRange(out _);
                }

                _raidHud.SetMeleeTargetInRange(_cachedMeleeTargetInRange);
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
                    RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(_playerController.transform.position);
                    RaiderOutpostChestInteractable nearChest = nearTripwire == null
                        ? FindAvailableOutpostChest(_playerController.transform.position)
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
                        LootContainerInteractable near = FindNearestAvailableLoot(_playerController.transform.position);
                        if (near != null)
                        {
                            if (near != _lastPromptContainer)
                            {
                                _lastPromptContainer = near;
                                _cachedContainerPrompt = near.DestroyOnLoot
                                    ? $"[E] Aufheben: {near.ContainerLabel}"
                                    : $"[E] Durchsuchen: {near.ContainerLabel}";
                            }

                            prompt = _cachedContainerPrompt;
                        }
                        else
                        {
                            _lastPromptContainer = null;
                            _cachedContainerPrompt = string.Empty;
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
            if (_hasPushedHudPrefs &&
                _lastPushedControlsHint == showControlsHint &&
                _lastPushedCompassStrip == showCompassStrip)
            {
                return;
            }

            _hasPushedHudPrefs = true;
            _lastPushedControlsHint = showControlsHint;
            _lastPushedCompassStrip = showCompassStrip;
            _raidHud.SetHudPreferences(showControlsHint, showCompassStrip);
        }

        private void PushSectorAndSummaryContext(bool force)
        {
            SectorDefinition sector = _activeSector;
            if (sector == null && ZseGameApp.Instance != null)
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
                    if (p == null) continue;
                    _hudSquadPosesBuffer.Add(new CoopPlayerPoseNetData
                    {
                        Occupied = true,
                        ClientId = p.ClientId,
                        DisplayName = p.DisplayName,
                        Hp = Mathf.RoundToInt(p.Health),
                        MaxHp = Mathf.Max(1, Mathf.RoundToInt(p.MaxHealth)),
                        LifeState = (byte)p.LifeState
                    });
                }
            }
            else if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.GatherSquadPosesNonAlloc(_hudSquadPosesBuffer);
            }

            _raidHud.SetSquadStatusList(_hudSquadPosesBuffer, localId);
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
            }
            _raidHud.SetHudVisible(showHud);
            _raidHud.SetCrosshairSuppressed(_spectatorState.IsSpectating || IsAnyRaidModalOpen);
            float clientAdsBlend = showHud && !_spectatorState.IsSpectating && _combatBridge != null && _combatBridge.enabled ? _combatBridge.AdsBlend01 : 0f;
            bool clientFirearmActive = _combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm;
            _raidHud.SetAdsCrosshairBlend(clientAdsBlend);
            _raidHud.SetScopeZoomState(clientFirearmActive ? _combatBridge.ActiveFirearmStats : default, clientFirearmActive ? clientAdsBlend : 0f);

            if (netAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                var lifeState = (PlayerLifeState)snap.LifeState;
                _raidHud.SetLocalLifeState(
                    lifeState,
                    snap.BleedoutSeconds,
                    _coopRaidConfig != null ? _coopRaidConfig.BleedoutDurationSeconds : 30f,
                    snap.ReviveProgress01);

                if (_combatBridge != null && _combatBridge.CombatState != null)
                {
                    ActiveWeaponSlot rawReplicatedSlot = snap.WeaponIndex == 1
                        ? ActiveWeaponSlot.Firearm
                        : ActiveWeaponSlot.Melee;
                    ActiveWeaponSlot effectiveSlot = _combatBridge.ResolveEffectiveReplicatedWeaponSlot(rawReplicatedSlot);
                    WeaponFireMode effectiveMode = _combatBridge.ResolveEffectiveReplicatedFireMode((WeaponFireMode)snap.FireMode);
                    bool slotChanged = _combatBridge.CombatState.ApplyReplicatedParticipantSnapshot(
                        Mathf.RoundToInt(snap.Health),
                        Mathf.Max(1, Mathf.RoundToInt(snap.MaxHealth)),
                        snap.LegStamina,
                        snap.ArmStamina,
                        snap.AmmoInMag,
                        snap.AmmoReserve,
                        effectiveSlot,
                        effectiveMode);
                    if (slotChanged)
                    {
                        _combatBridge.SyncWeaponVisuals();
                    }
                }

                _raidHud.SetInfectionBanner(snap.Infected != 0, snap.InfectionSeconds, antidotes, snap.InfectionSeconds > 0f && snap.InfectionSeconds < 60f);

                SurvivalNeedLevel hungerLvl = snap.Hunger <= 20f ? SurvivalNeedLevel.Critical : (snap.Hunger <= 45f ? SurvivalNeedLevel.Warning : SurvivalNeedLevel.Normal);
                SurvivalNeedLevel thirstLvl = snap.Thirst <= 20f ? SurvivalNeedLevel.Critical : (snap.Thirst <= 45f ? SurvivalNeedLevel.Warning : SurvivalNeedLevel.Normal);
                float weightKg = _session != null && _session.CurrentRaid != null
                    ? _session.CurrentRaid.ComputeTotalCarriedWeightKg(_session.Config, _weaponCatalog)
                    : netAuth.PlayerWeightKg.Value;
                float bonusKg = _activeProgressionModifiers != null ? _activeProgressionModifiers.CarryWeightBonusKg : 0f;
                float heavyKg = (_survival != null && _survival.Config != null ? _survival.Config.HeavyWeightKg : 20f) + bonusKg;
                float overweightKg = (_survival != null && _survival.Config != null ? _survival.Config.OverweightMaxKg : 30f) + bonusKg;
                EncumbranceLevel weightLvl = weightKg >= overweightKg ? EncumbranceLevel.Overweight : (weightKg >= heavyKg ? EncumbranceLevel.Heavy : EncumbranceLevel.Light);

                _raidHud.SetSurvivalStatus(
                    snap.Hunger,
                    hungerLvl,
                    snap.Thirst,
                    thirstLvl,
                    snap.Bleeding,
                    weightKg,
                    weightLvl,
                    false,
                    string.Empty,
                    0f,
                    0f);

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
            _raidHud.SetSquadStatusList(_hudSquadPosesBuffer, LocalClientId);
            ApplySpectatorHudState(isHost: false, system: _clientSpectatorMirror);

            string clientPrompt = _toastMessage;
            if (string.IsNullOrEmpty(clientPrompt) && !_spectatorState.IsSpectating && _playerController != null)
            {
                RaiderTripwireInteractable nearTripwire = FindNearestDisarmableTripwire(_playerController.transform.position);
                RaiderOutpostChestInteractable nearChest = nearTripwire == null
                    ? FindAvailableOutpostChest(_playerController.transform.position)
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
                    LootContainerInteractable nearDrop = FindNearestAvailableLoot(_playerController.transform.position);
                    if (nearDrop != null)
                    {
                        clientPrompt = nearDrop.DestroyOnLoot
                            ? $"[E] Aufheben: {nearDrop.ContainerLabel}"
                            : $"[E] Durchsuchen: {nearDrop.ContainerLabel}";
                    }
                }
            }
            _raidHud.SetInteractionPrompt(clientPrompt);
            _raidHud.EndBatchUpdate();
        }

        private void EnterHostSpectatorPendingFinish(bool wasExtraction, bool isInfected, RaidOutcome deathOutcome)
        {
            _hostPendingFinishRecorded = true;
            _hostPendingFinishWasExtraction = wasExtraction;
            _hostPendingFinishIsInfected = isInfected;
            _hostPendingFinishDeathOutcome = deathOutcome;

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

            for (int i = 0; i < _hudSquadPosesBuffer.Count; i++)
            {
                CoopPlayerPoseNetData pose = _hudSquadPosesBuffer[i];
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

                if (poseLife == PlayerLifeState.Downed && p.LifeState == PlayerLifeState.Alive)
                {
                    _clientSpectatorMirror.ApplyDamage(pose.ClientId, 9999f);
                }
                else if (poseLife == PlayerLifeState.Dead && p.LifeState != PlayerLifeState.Dead)
                {
                    _clientSpectatorMirror.MarkDead(pose.ClientId);
                }
                else if (poseLife == PlayerLifeState.Extracted && p.LifeState != PlayerLifeState.Extracted)
                {
                    _clientSpectatorMirror.MarkExtracted(pose.ClientId, pose.IsInfected);
                }
                else if (poseLife == PlayerLifeState.Alive && p.LifeState == PlayerLifeState.Downed)
                {
                    _clientSpectatorMirror.TryStartOrHoldRevive(LocalClientId, pose.ClientId, 10.0, distanceMeters: 0.5f);
                }

                if (p.CanMoveAndAct)
                {
                    _clientSpectatorMirror.UpdateValidatedPosition(pose.ClientId, pose.Position.x, pose.Position.y, pose.Position.z);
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
            string weaponId = target != null
                ? (target.EquippedWeaponIndex == 1 ? target.ActiveFirearmWeaponId : target.ActiveMeleeWeaponId)
                : string.Empty;
            string weaponDisplay = WeaponUiFormatter.GetWeaponDisplayName(weaponId, _session?.Config);
            WeaponAttachmentFlags mods = target != null && target.EquippedWeaponIndex == 1
                ? target.ActiveAttachments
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
                    isNightRaid);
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
                    sectorXpMul);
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

            if (!_clientOutcomeRecorded)
            {
                _clientOutcomeRecorded = true;
                if (_session != null && _session.Phase == GameLoopPhase.InRaid)
                {
                    float sectorXpMul = ResolveActiveSectorXpMultiplier();
                    bool isNightRaid = _atmosphere != null && _atmosphere.IsNight;
                    if (extracted)
                    {
                        _session.CompleteExtraction(infected, _currentRaidElapsedSeconds, _currentRaidKills, 0, 0, 0, sectorXpMul, isNightRaid);
                    }
                    else
                    {
                        _session.CompleteDeath(RaidOutcome.Died, _currentRaidElapsedSeconds, _currentRaidKills, 0, 0, 0, sectorXpMul);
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
                    _session?.CompleteDeath(
                        RaidOutcome.Died,
                        _currentRaidElapsedSeconds,
                        _currentRaidKills,
                        _currentRaidZombieKills,
                        _currentRaidRaiderKills,
                        _currentRaidHeadshotKills,
                        ResolveActiveSectorXpMultiplier());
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
    }
}
