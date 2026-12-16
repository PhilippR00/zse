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

            if (!_session.CompleteExtraction(isInfected, _currentRaidElapsedSeconds, _currentRaidKills))
            {
                return false;
            }

            _participantSystem?.MarkExtracted(LocalClientId, isInfected);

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

            if (!_session.CompleteDeath(deathOutcome, _currentRaidElapsedSeconds, _currentRaidKills))
            {
                return false;
            }

            _participantSystem?.MarkDead(LocalClientId, deathOutcome);

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
            }

            SyncSceneState();
            return true;
        }

        public bool RequestReturnToHub()
        {
            if (!IsAuthority || _session == null)
            {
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

            _raiders = FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            _lootContainers = FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
            _extractionZones = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include);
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
            for (int i = 0; i < _raiders.Length; i++)
            {
                if (_raiders[i] != null)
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

        private void HandleReturnToHubRequested() => RequestReturnToHub();
        private void HandleUseAntidoteRequested() => RequestUseAntidote();
        private void HandleTargetKilled() => RecordKill();
        private void HandleInventoryCloseRequested() => SetInventoryOverlayOpen(false);
        private void HandleInventoryUseItemRequested(string itemId, string instanceId, bool fromSecure) => RequestUseRaidItem(itemId, instanceId, fromSecure);
        private void HandleInventoryRotateItemRequested(bool inSecure, string instanceId) => RequestRotateRaidItem(inSecure, instanceId);
        private void HandleInventoryMoveItemRequested(bool inSecure, string instanceId, int x, int y, bool rot) => RequestMoveRaidItem(inSecure, instanceId, x, y, rot);
        private void HandleInventoryTransferItemRequested(string instanceId, bool fromSecure, int? x, int? y, bool? rot) => RequestTransferRaidItem(instanceId, fromSecure, x, y, rot);
        private void HandleInventoryDropItemRequested(string instanceId, bool fromSecure) => RequestDropRaidItem(instanceId, fromSecure);

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            if (hitTarget && _raidHud != null)
            {
                _raidHud.TriggerHitmarker(killedTarget);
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

        private void HandleWeaponStateChanged()
        {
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

            CharacterController cc = _playerController.GetComponent<CharacterController>();
            if (cc != null)
            {
                bool wasEnabled = cc.enabled;
                cc.enabled = false;
                _playerController.transform.SetPositionAndRotation(targetPos, targetRot);
                cc.enabled = wasEnabled;
            }
            else
            {
                _playerController.transform.SetPositionAndRotation(targetPos, targetRot);
            }

            _playerController.SyncLookFromTransform();
        }

        private void SyncSceneState()
        {
            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (_playerController != null)
            {
                _playerController.enabled = inRaid;
            }

            if (_raidCameraRig != null)
            {
                _raidCameraRig.SetActive(inRaid);
            }

            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.ApplySessionState(_session);
            }

            if (_raidHud != null)
            {
                _raidHud.SetHudVisible(inRaid);
                if (inRaid)
                {
                    RefreshRaidHud();
                }
            }

            if (!inRaid)
            {
                SetInventoryOverlayOpen(false);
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
            if (_raidHud == null || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            int antidotes = _session.CurrentRaid != null
                ? _session.CurrentRaid.GetTotalCount(_session.Config.AntidoteItemId)
                : 0;

            double timerDisplay = _extraction != null ? _extraction.RaidRemainingSeconds : _currentRaidElapsedSeconds;
            bool timerCritical = _extraction != null && _extraction.IsRaidTimerCritical;

            _raidHud.BeginBatchUpdate();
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
                    _playerController.transform.position,
                    out _,
                    out string downedName,
                    out _,
                    out _))
                {
                    prompt = string.Format(CultureInfo.InvariantCulture, "[E] HALTEN · {0} WIEDERBELEBEN", downedName);
                }
                else
                {
                    LootContainerInteractable near = FindNearestAvailableLoot(_playerController.transform.position);
                    if (near != null)
                    {
                        if (near != _lastPromptContainer)
                        {
                            _lastPromptContainer = near;
                            _cachedContainerPrompt = $"[E] Durchsuchen: {near.ContainerLabel}";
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

            _raidHud.SetInteractionPrompt(prompt);
            _raidHud.EndBatchUpdate();
        }

        private readonly List<CoopPlayerPoseNetData> _hudSquadPosesBuffer = new List<CoopPlayerPoseNetData>(4);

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
                                      _playerController.transform.position,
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
        }

        private void RefreshClientRaidHudFromNetwork(RaidAuthorityNetworkState netAuth)
        {
            if (_raidHud == null || netAuth == null || !netAuth.IsSpawned)
            {
                return;
            }

            _raidHud.BeginBatchUpdate();
            _raidHud.SetHudVisible((GameLoopPhase)netAuth.LoopPhase.Value == GameLoopPhase.InRaid);

            if (netAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                var lifeState = (PlayerLifeState)snap.LifeState;
                _raidHud.SetLocalLifeState(
                    lifeState,
                    snap.BleedoutSeconds,
                    _coopRaidConfig != null ? _coopRaidConfig.BleedoutDurationSeconds : 30f,
                    snap.ReviveProgress01);
                _raidHud.SetInfectionBanner(snap.Infected != 0, snap.InfectionSeconds, 0, snap.InfectionSeconds < 60f);
                _raidHud.SetSurvivalStatus(
                    snap.Hunger,
                    SurvivalNeedLevel.Normal,
                    snap.Thirst,
                    SurvivalNeedLevel.Normal,
                    snap.Bleeding,
                    netAuth.PlayerWeightKg.Value,
                    EncumbranceLevel.Light,
                    false,
                    string.Empty,
                    0f,
                    0f);
            }

            string downedName = string.Empty;
            float reviveProg = 0f;
            bool showReviveHint = _playerController != null &&
                                  FindNearestDownedTeammateInRange(
                                      _playerController.transform.position,
                                      out _,
                                      out downedName,
                                      out reviveProg,
                                      out _);
            _raidHud.SetReviveTargetPrompt(showReviveHint, downedName, reviveProg);

            netAuth.GatherSquadPosesNonAlloc(_hudSquadPosesBuffer);
            _raidHud.SetSquadStatusList(_hudSquadPosesBuffer, LocalClientId);
            _raidHud.EndBatchUpdate();
        }
    }
}
