using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Scene controller for Hub_Bunker.unity.
    /// Connects <see cref="HubBunkerUiController"/> to the persistent <see cref="ZseGameApp"/> singleton,
    /// drives smooth 3D bunker camera presets per screen/tab, and animates subtle bunker lamp & survivor ambience.
    /// </summary>
    public sealed class HubBunkerSceneController : MonoBehaviour
    {
        [Serializable]
        public struct CameraPose
        {
            public Vector3 Position;
            public Vector3 LookTarget;
            public float FieldOfView;

            public CameraPose(Vector3 position, Vector3 lookTarget, float fieldOfView)
            {
                Position = position;
                LookTarget = lookTarget;
                FieldOfView = fieldOfView;
            }
        }

        [Header("Scene References")]
        [SerializeField] private HubBunkerUiController _uiController;
        [SerializeField] private Camera _hubCamera;
        [SerializeField] private Transform _survivorRoot;
        [SerializeField] private SurvivorAppearanceRig _survivorAppearance;
        [SerializeField] private Light _workbenchKeyLight;
        [SerializeField] private Light _bunkerRimLight;
        [SerializeField] private Light _medbayRedAccentLight;

        [Header("Camera Presets")]
        [SerializeField] private CameraPose _mainMenuPose = new CameraPose(
            new Vector3(-1.35f, 1.72f, -3.55f),
            new Vector3(-0.35f, 1.24f, 0.20f),
            44f);

        [SerializeField] private CameraPose _loadoutSurvivorPose = new CameraPose(
            new Vector3(0.06f, 1.38f, -2.75f),
            new Vector3(0.0f, 1.12f, 0.0f),
            40f);

        [SerializeField] private CameraPose _deployMapTablePose = new CameraPose(
            new Vector3(-1.55f, 1.85f, -3.25f),
            new Vector3(-0.45f, 1.05f, 0.45f),
            46f);

        [SerializeField] private CameraPose _bunkerWorkbenchPose = new CameraPose(
            new Vector3(-0.85f, 1.82f, -3.95f),
            new Vector3(0.55f, 1.28f, 0.45f),
            48f);

        [SerializeField] private float _cameraBlendSpeed = 5.5f;

        private ZseGameApp _app;
        private CameraPose _targetPose;
        private bool _poseInitialized;
        private float _ambienceClock;
        private float _baseWorkbenchIntensity = 18f;
        private float _baseRimIntensity = 10f;
        private float _baseMedbayIntensity = 4.5f;
        private Vector3 _survivorBasePos;
        private Quaternion _survivorBaseRot = Quaternion.identity;
        private bool _survivorBaseRecorded;

        public HubBunkerUiController UiController => _uiController;
        public Camera HubCamera => _hubCamera;
        public ZseGameApp GameApp => _app;
        public SurvivorAppearanceRig SurvivorAppearance => _survivorAppearance;

        private void Awake()
        {
            if (_uiController == null)
            {
                _uiController = FindAnyObjectByType<HubBunkerUiController>();
            }

            if (_hubCamera == null)
            {
                _hubCamera = Camera.main;
            }

            if (_workbenchKeyLight != null) _baseWorkbenchIntensity = _workbenchKeyLight.intensity;
            if (_bunkerRimLight != null) _baseRimIntensity = _bunkerRimLight.intensity;
            if (_medbayRedAccentLight != null) _baseMedbayIntensity = _medbayRedAccentLight.intensity;

            if (_survivorRoot != null)
            {
                _survivorBasePos = _survivorRoot.localPosition;
                _survivorBaseRot = _survivorRoot.localRotation;
                _survivorBaseRecorded = true;

                if (_survivorAppearance == null)
                {
                    _survivorAppearance = _survivorRoot.GetComponent<SurvivorAppearanceRig>();
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.AutoResolveReferencesIfNeeded();
                _survivorAppearance.ConfigureAnimator();
            }
        }

        private void OnEnable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _app = EnsureGameApp();
            if (_app != null)
            {
                _app.StateChanged += HandleAppStateChanged;
                CoopSessionController coop = _app.EnsureCoopSession();
                coop.LobbyChanged += HandleCoopLobbyChanged;
                coop.ExternalInviteAccepted += HandleCoopExternalInviteAccepted;
            }

            if (_uiController != null)
            {
                _uiController.ProfileCreateRequested += HandleProfileCreateRequested;
                _uiController.ProfileSelectRequested += HandleProfileSelectRequested;
                _uiController.ProfileDeleteRequested += HandleProfileDeleteRequested;
                _uiController.EnterHubRequested += HandleEnterHubRequested;
                _uiController.ReturnToMainMenuRequested += HandleReturnToMainMenuRequested;
                _uiController.TabChanged += HandleTabChanged;
                _uiController.SectorSelected += HandleSectorSelected;
                _uiController.LoadoutChanged += HandleLoadoutChanged;
                _uiController.WeaponSelectRequested += HandleWeaponSelectRequested;
                _uiController.ModAttachRequested += HandleModAttachRequested;
                _uiController.ModDetachRequested += HandleModDetachRequested;
                _uiController.ToggleTimeOfDayRequested += HandleToggleTimeOfDayRequested;
                _uiController.HubTreatmentRequested += HandleHubTreatmentRequested;
                _uiController.StartRaidRequested += HandleStartRaidRequested;
                _uiController.TraderBuyRequested += HandleTraderBuyRequested;
                _uiController.TraderSellRequested += HandleTraderSellRequested;
                _uiController.BunkerStationUpgradeRequested += HandleBunkerStationUpgradeRequested;
                _uiController.VehicleUnlockRequested += HandleVehicleUnlockRequested;
                _uiController.CraftRecipeRequested += HandleCraftRecipeRequested;
                _uiController.CrewHireRequested += HandleCrewHireRequested;
                _uiController.CrewDismissRequested += HandleCrewDismissRequested;
                _uiController.CrewResupplyRequested += HandleCrewResupplyRequested;
                _uiController.SkillAllocateRequested += HandleSkillAllocateRequested;
                _uiController.SkillRespecRequested += HandleSkillRespecRequested;
                _uiController.CoopHostStartRequested += HandleCoopHostStartRequested;
                _uiController.CoopInviteRequested += HandleCoopInviteRequested;
                _uiController.CoopCopyInviteTokenRequested += HandleCoopCopyInviteTokenRequested;
                _uiController.CoopTransportModeSelected += HandleCoopTransportModeSelected;
                _uiController.CoopRefreshFriendLobbiesRequested += HandleCoopRefreshFriendLobbiesRequested;
                _uiController.CoopJoinFriendLobbyRequested += HandleCoopJoinFriendLobbyRequested;
                _uiController.CoopCancelConnectRequested += HandleCoopCancelConnectRequested;
                _uiController.CoopJoinRequested += HandleCoopJoinRequested;
                _uiController.CoopJoinByTokenRequested += HandleCoopJoinByTokenRequested;
                _uiController.CoopStopSessionRequested += HandleCoopStopSessionRequested;
                _uiController.CoopReadyToggleRequested += HandleCoopReadyToggleRequested;
                _uiController.CoopKickRequested += HandleCoopKickRequested;
                _uiController.CoopDeployRequested += HandleCoopDeployRequested;
            }
        }

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _app = EnsureGameApp();
            _app.InitializeIfNeeded();

            if (_app.Session != null)
            {
                if (_app.Session.Phase == GameLoopPhase.InRaid)
                {
                    _app.Session.AbortRaidSafelyToHub();
                }
                else if (_app.Session.Phase == GameLoopPhase.RaidSummary)
                {
                    _app.Session.ReturnToHub();
                }
            }

            bool openHubDirectly = _app.StartInHubOnNextLoad && _app.ActiveProfile != null;
            _app.ConsumeStartInHubFlag();

            CoopSessionController coop = _app.EnsureCoopSession();
            bool coldLaunchJoinTriggered = coop != null && coop.TryProcessPendingColdLaunchInvite();
            bool hasActiveCoopSession = coop != null && (coop.LobbyState.IsLobbyActive || coop.IsConnectingOrPending);
            if ((coldLaunchJoinTriggered || hasActiveCoopSession) && _app.ActiveProfile == null)
            {
                _app.CreateProfile(ProfileCatalogState.DefaultDisplayName);
            }

            if (coop != null && coop.LobbyState.IsLobbyActive)
            {
                coop.NotifyReturnedToHub();
            }

            if (_uiController != null)
            {
                if (coldLaunchJoinTriggered || hasActiveCoopSession)
                {
                    _uiController.SetMainMenuVisible(false);
                    _uiController.SelectTab(HubBunkerTab.Coop, notify: false);
                }
                else
                {
                    _uiController.SetMainMenuVisible(!openHubDirectly);
                    if (openHubDirectly)
                    {
                        _uiController.SelectTab(HubBunkerTab.Deploy, notify: false);
                    }
                }

                PushStateToUi();
            }

            UpdateTargetCameraPose();
            SnapCameraToTargetPose();
        }

        private void OnDisable()
        {
            if (_app != null)
            {
                _app.StateChanged -= HandleAppStateChanged;
                CoopSessionController existingCoop = _app.CoopSessionOrNull;
                if (existingCoop != null)
                {
                    existingCoop.LobbyChanged -= HandleCoopLobbyChanged;
                    existingCoop.ExternalInviteAccepted -= HandleCoopExternalInviteAccepted;
                }
            }

            if (_uiController != null)
            {
                _uiController.ProfileCreateRequested -= HandleProfileCreateRequested;
                _uiController.ProfileSelectRequested -= HandleProfileSelectRequested;
                _uiController.ProfileDeleteRequested -= HandleProfileDeleteRequested;
                _uiController.EnterHubRequested -= HandleEnterHubRequested;
                _uiController.ReturnToMainMenuRequested -= HandleReturnToMainMenuRequested;
                _uiController.TabChanged -= HandleTabChanged;
                _uiController.SectorSelected -= HandleSectorSelected;
                _uiController.LoadoutChanged -= HandleLoadoutChanged;
                _uiController.WeaponSelectRequested -= HandleWeaponSelectRequested;
                _uiController.ModAttachRequested -= HandleModAttachRequested;
                _uiController.ModDetachRequested -= HandleModDetachRequested;
                _uiController.ToggleTimeOfDayRequested -= HandleToggleTimeOfDayRequested;
                _uiController.HubTreatmentRequested -= HandleHubTreatmentRequested;
                _uiController.StartRaidRequested -= HandleStartRaidRequested;
                _uiController.TraderBuyRequested -= HandleTraderBuyRequested;
                _uiController.TraderSellRequested -= HandleTraderSellRequested;
                _uiController.BunkerStationUpgradeRequested -= HandleBunkerStationUpgradeRequested;
                _uiController.VehicleUnlockRequested -= HandleVehicleUnlockRequested;
                _uiController.CraftRecipeRequested -= HandleCraftRecipeRequested;
                _uiController.CrewHireRequested -= HandleCrewHireRequested;
                _uiController.CrewDismissRequested -= HandleCrewDismissRequested;
                _uiController.CrewResupplyRequested -= HandleCrewResupplyRequested;
                _uiController.SkillAllocateRequested -= HandleSkillAllocateRequested;
                _uiController.SkillRespecRequested -= HandleSkillRespecRequested;
                _uiController.CoopHostStartRequested -= HandleCoopHostStartRequested;
                _uiController.CoopInviteRequested -= HandleCoopInviteRequested;
                _uiController.CoopCopyInviteTokenRequested -= HandleCoopCopyInviteTokenRequested;
                _uiController.CoopTransportModeSelected -= HandleCoopTransportModeSelected;
                _uiController.CoopRefreshFriendLobbiesRequested -= HandleCoopRefreshFriendLobbiesRequested;
                _uiController.CoopJoinFriendLobbyRequested -= HandleCoopJoinFriendLobbyRequested;
                _uiController.CoopCancelConnectRequested -= HandleCoopCancelConnectRequested;
                _uiController.CoopJoinRequested -= HandleCoopJoinRequested;
                _uiController.CoopJoinByTokenRequested -= HandleCoopJoinByTokenRequested;
                _uiController.CoopStopSessionRequested -= HandleCoopStopSessionRequested;
                _uiController.CoopReadyToggleRequested -= HandleCoopReadyToggleRequested;
                _uiController.CoopKickRequested -= HandleCoopKickRequested;
                _uiController.CoopDeployRequested -= HandleCoopDeployRequested;
            }
        }

        private void Update()
        {
            _ambienceClock += Time.deltaTime;
            BlendCamera(Time.deltaTime);
            UpdateBunkerAmbience();
        }

        public void SetCameraPresets(
            CameraPose mainMenuPose,
            CameraPose loadoutSurvivorPose,
            CameraPose deployMapTablePose,
            CameraPose bunkerWorkbenchPose)
        {
            _mainMenuPose = mainMenuPose;
            _loadoutSurvivorPose = loadoutSurvivorPose;
            _deployMapTablePose = deployMapTablePose;
            _bunkerWorkbenchPose = bunkerWorkbenchPose;
            UpdateTargetCameraPose();
        }

        public void SnapCameraToTargetPose()
        {
            if (_hubCamera == null)
            {
                return;
            }

            if (!_poseInitialized)
            {
                UpdateTargetCameraPose();
            }

            _hubCamera.transform.position = _targetPose.Position;
            Vector3 dir = _targetPose.LookTarget - _targetPose.Position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                _hubCamera.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }

            _hubCamera.fieldOfView = _targetPose.FieldOfView;
        }

        public void PushStateToUi()
        {
            if (_uiController == null || _app == null)
            {
                return;
            }

            _app.InitializeIfNeeded();
            _uiController.BeginBatchUpdate();
            _uiController.SetSelectedLoadout(_app.SelectedLoadout, notify: false);
            _uiController.SelectSector(_app.SelectedSectorId, notify: false);
            _uiController.SetTimeOfDayPreset(_app.SelectedTimeOfDay);
            CoopSessionController coop = _app.EnsureCoopSession();
            _uiController.ApplyState(
                _app.Catalog,
                _app.Session,
                _app.SectorCatalog,
                _app.HubTreatmentCostCredits,
                _app.TraderCatalog,
                _app.BunkerConfig,
                _app.CrewAndSkillsConfig,
                coop != null ? coop.LobbyState : null);
            _uiController.EndBatchUpdate();
            if (coop != null)
            {
                _uiController.SetCoopTransportStatus(coop.BackendStatusLabelDe, coop.IsSteamInviteAvailable);
                _uiController.SetCoopSteamPresentationState(
                    coop.PreferredTransportMode,
                    coop.IsSteamInviteAvailable,
                    coop.IsSteamRelayReady,
                    coop.SteamDetailedStatusDe,
                    coop.ActiveInviteToken,
                    coop.IsConnectingOrPending,
                    coop.DiscoveredFriendLobbies);
                _uiController.SetCoopFeedback(coop.LastFeedbackMessage, coop.LastFeedbackIsWarning);
            }
            _uiController.SetSaveStatusText(_app.LastSaveStatusMessage, isWarning: false);

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }
        }

        private ZseGameApp EnsureGameApp()
        {
            if (ZseGameApp.Instance != null)
            {
                return ZseGameApp.Instance;
            }

            ZseGameApp existing = FindAnyObjectByType<ZseGameApp>();
            if (existing != null)
            {
                existing.InitializeIfNeeded();
                return existing;
            }

            var go = new GameObject("ZseGameApp");
            ZseGameApp created = go.AddComponent<ZseGameApp>();
            created.InitializeIfNeeded();
            return created;
        }

        private void HandleAppStateChanged()
        {
            PushStateToUi();
        }

        private void HandleProfileCreateRequested(string displayName)
        {
            if (_app == null) return;
            ProfileSaveRecord created = _app.CreateProfile(displayName);
            if (_uiController != null && created != null)
            {
                _uiController.SetProfileFeedback($"Profil '{created.DisplayName}' angelegt und gespeichert.", isWarning: false);
            }
        }

        private void HandleProfileSelectRequested(string profileId)
        {
            if (_app == null) return;
            if (_app.SelectProfile(profileId))
            {
                ProfileSaveRecord active = _app.ActiveProfile;
                if (_uiController != null && active != null)
                {
                    _uiController.SetProfileFeedback($"Profil '{active.DisplayName}' aktiv.", isWarning: false);
                }
            }
        }

        private void HandleProfileDeleteRequested(string profileId)
        {
            if (_app == null) return;
            if (_app.DeleteProfile(profileId) && _uiController != null)
            {
                _uiController.SetProfileFeedback("Profil gelöscht.", isWarning: false);
            }
        }

        private void HandleEnterHubRequested()
        {
            if (_app == null || _uiController == null) return;

            if (_app.ActiveProfile == null)
            {
                _uiController.SetProfileFeedback("Bitte zuerst ein Profil anlegen oder auswählen.", isWarning: true);
                return;
            }

            _app.MarkEnterHubIntent();
            _uiController.SetMainMenuVisible(false);
            PushStateToUi();
            UpdateTargetCameraPose();
        }

        private void HandleReturnToMainMenuRequested()
        {
            if (_uiController == null) return;
            _uiController.SetMainMenuVisible(true);
            PushStateToUi();
            UpdateTargetCameraPose();
        }

        private void HandleTabChanged(HubBunkerTab tab)
        {
            UpdateTargetCameraPose();
        }

        private void HandleSectorSelected(string sectorId)
        {
            if (_app == null) return;
            _app.SelectSector(sectorId);
        }

        private void HandleLoadoutChanged(LoadoutSelection loadout)
        {
            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(loadout);
            }

            if (_app == null) return;
            _app.UpdateSelectedLoadout(loadout);
        }

        private void HandleWeaponSelectRequested(ActiveWeaponSlot slot, string weaponId)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TrySelectWeapon(slot, weaponId);
            if (_uiController != null)
            {
                _uiController.SetLoadoutModFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }
        }

        private void HandleModAttachRequested(string modItemId)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TryAttachMod(modItemId);
            if (_uiController != null)
            {
                _uiController.SetLoadoutModFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }
        }

        private void HandleModDetachRequested(WeaponAttachmentFlags flag)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TryDetachMod(flag);
            if (_uiController != null)
            {
                _uiController.SetLoadoutModFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }
        }

        private void HandleToggleTimeOfDayRequested()
        {
            if (_app == null) return;
            _app.ToggleTimeOfDay();
        }

        private void HandleHubTreatmentRequested()
        {
            if (_app == null) return;
            if (!_app.TryPayHubTreatment() && _uiController != null)
            {
                _uiController.SetSaveStatusText("NICHT GENUG CREDITS FÜR BEHANDLUNG", isWarning: true);
            }
        }

        private void HandleTraderBuyRequested(string traderId, string offerId)
        {
            if (_app == null) return;
            TradeTransactionResult result = _app.TryBuyFromTrader(traderId, offerId);
            if (_uiController != null)
            {
                _uiController.SetTraderFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleTraderSellRequested(string traderId, string itemId, int quantity)
        {
            if (_app == null) return;
            TradeTransactionResult result = _app.TrySellToTrader(traderId, itemId, quantity);
            if (_uiController != null)
            {
                _uiController.SetTraderFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleBunkerStationUpgradeRequested(BunkerStationType stationType)
        {
            if (_app == null) return;
            BunkerActionResult result = _app.TryUpgradeBunkerStation(stationType);
            if (_uiController != null)
            {
                _uiController.SetBunkerFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleVehicleUnlockRequested()
        {
            if (_app == null) return;
            BunkerActionResult result = _app.TryUnlockVehicle();
            if (_uiController != null)
            {
                _uiController.SetBunkerFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleCraftRecipeRequested(string recipeId)
        {
            if (_app == null) return;
            CraftExecutionResult result = _app.TryCraftRecipe(recipeId);
            if (_uiController != null)
            {
                _uiController.SetCraftingFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleCrewHireRequested(string roleId)
        {
            if (_app == null) return;
            CrewActionResult result = _app.TryHireCrewRole(roleId);
            if (_uiController != null)
            {
                _uiController.SetCrewFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleCrewDismissRequested(string roleId)
        {
            if (_app == null) return;
            CrewActionResult result = _app.TryDismissCrewRole(roleId);
            if (_uiController != null)
            {
                _uiController.SetCrewFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleCrewResupplyRequested()
        {
            if (_app == null) return;
            CrewActionResult result = _app.TryResupplyCrew();
            if (_uiController != null)
            {
                _uiController.SetCrewFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleSkillAllocateRequested(string skillId)
        {
            if (_app == null) return;
            SkillActionResult result = _app.TryAllocateSkill(skillId);
            if (_uiController != null)
            {
                _uiController.SetCharacterFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleSkillRespecRequested()
        {
            if (_app == null) return;
            SkillActionResult result = _app.TryRespecSkills();
            if (_uiController != null)
            {
                _uiController.SetCharacterFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleCoopLobbyChanged()
        {
            PushStateToUi();
        }

        private void HandleCoopExternalInviteAccepted(CoopInviteDescriptor invite)
        {
            if (_app != null && _app.ActiveProfile == null)
            {
                _app.CreateProfile(ProfileCatalogState.DefaultDisplayName);
            }

            if (_uiController != null)
            {
                _uiController.SetMainMenuVisible(false);
                _uiController.SelectTab(HubBunkerTab.Coop, notify: false);
            }

            PushStateToUi();
        }

        private void HandleCoopHostStartRequested(ushort port)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.StartHostLobby(port);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopJoinRequested(string ipAddress, ushort port)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.JoinLobbyByAddress(ipAddress, port);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopInviteRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.RequestFriendInvite();
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopCopyInviteTokenRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.CopyActiveInviteTokenToClipboard();
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopTransportModeSelected(CoopTransportMode mode)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.SetPreferredTransportMode(mode);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopRefreshFriendLobbiesRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            coop.RefreshFriendLobbies();
            PushStateToUi();
        }

        private void HandleCoopJoinFriendLobbyRequested(CoopFriendLobbyInfo info)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.JoinFriendLobby(info);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopCancelConnectRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.CancelPendingConnection();
            PushCoopActionResultToUi(coop, res);
        }

        private void PushCoopActionResultToUi(CoopSessionController coop, CoopActionResult res)
        {
            if (_uiController == null || coop == null) return;
            _uiController.SetCoopTransportStatus(coop.BackendStatusLabelDe, coop.IsSteamInviteAvailable);
            _uiController.SetCoopSteamPresentationState(
                coop.PreferredTransportMode,
                coop.IsSteamInviteAvailable,
                coop.IsSteamRelayReady,
                coop.SteamDetailedStatusDe,
                coop.ActiveInviteToken,
                coop.IsConnectingOrPending,
                coop.DiscoveredFriendLobbies);
            _uiController.SetCoopFeedback(res.MessageDe, isWarning: !res.Succeeded);
            _uiController.SetCoopLobbyState(coop.LobbyState);
        }

        private void HandleCoopJoinByTokenRequested(string token)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.JoinByInviteToken(token);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopStopSessionRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.StopCoopSession();
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopReadyToggleRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.ToggleLocalReady();
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopKickRequested(ulong targetClientId)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.KickMember(targetClientId);
            PushCoopActionResultToUi(coop, res);
        }

        private void HandleCoopDeployRequested()
        {
            if (_app == null) return;
            if (!_app.DeployToSelectedSector(loadScene: true))
            {
                CoopSessionController coop = _app.EnsureCoopSession();
                SectorDeployCheck check = _app.EvaluateSelectedSectorDeployment();
                CoopStartCheck coopCheck = coop.EvaluateCoopDeployReadiness(check);
                string msg = !coopCheck.CanStart ? coopCheck.ReasonMessageDe : check.ReasonMessageDe;
                if (_uiController != null)
                {
                    _uiController.SetCoopFeedback(msg, isWarning: true);
                    _uiController.SetSaveStatusText(msg, isWarning: true);
                }
            }
        }

        private void HandleStartRaidRequested(string sectorId, LoadoutSelection loadout)
        {
            if (_app == null) return;
            if (!string.IsNullOrWhiteSpace(sectorId))
            {
                _app.SelectSector(sectorId);
            }

            _app.UpdateSelectedLoadout(loadout);

            if (!_app.DeployToSelectedSector(loadScene: true))
            {
                SectorDeployCheck check = _app.EvaluateSelectedSectorDeployment();
                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText(check.ReasonMessageDe, isWarning: true);
                }
            }
        }

        private void UpdateTargetCameraPose()
        {
            _poseInitialized = true;
            if (_uiController == null || _uiController.IsMainMenuVisible)
            {
                _targetPose = _mainMenuPose;
                return;
            }

            switch (_uiController.ActiveTab)
            {
                case HubBunkerTab.Loadout:
                case HubBunkerTab.Character:
                    _targetPose = _loadoutSurvivorPose;
                    break;
                case HubBunkerTab.Deploy:
                    _targetPose = _deployMapTablePose;
                    break;
                default:
                    _targetPose = _bunkerWorkbenchPose;
                    break;
            }
        }

        private void BlendCamera(float dt)
        {
            if (_hubCamera == null || !_poseInitialized)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-Mathf.Max(0.5f, _cameraBlendSpeed) * dt);
            _hubCamera.transform.position = Vector3.Lerp(_hubCamera.transform.position, _targetPose.Position, t);

            Vector3 dir = _targetPose.LookTarget - _hubCamera.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                _hubCamera.transform.rotation = Quaternion.Slerp(_hubCamera.transform.rotation, desiredRot, t);
            }

            _hubCamera.fieldOfView = Mathf.Lerp(_hubCamera.fieldOfView, _targetPose.FieldOfView, t);
        }

        private void UpdateBunkerAmbience()
        {
            if (_workbenchKeyLight != null)
            {
                float noise = Mathf.PerlinNoise(_ambienceClock * 2.4f, 0.7f);
                float subtleHum = 0.94f + (noise * 0.10f);
                _workbenchKeyLight.intensity = _baseWorkbenchIntensity * subtleHum;
            }

            if (_bunkerRimLight != null)
            {
                float wave = 0.95f + (0.05f * Mathf.Sin(_ambienceClock * 1.1f));
                _bunkerRimLight.intensity = _baseRimIntensity * wave;
            }

            if (_medbayRedAccentLight != null)
            {
                bool infected = _app != null && _app.Session != null && _app.Session.Profile != null && _app.Session.Profile.IsInfectedInHub;
                float speed = infected ? 4.5f : 1.5f;
                float amp = infected ? 0.45f : 0.14f;
                float pulse = 1f + (amp * Mathf.Sin(_ambienceClock * speed));
                _medbayRedAccentLight.intensity = _baseMedbayIntensity * (infected ? 1.45f : 1f) * pulse;
            }

            // Skeletal Animator (Idle_Alert) drives Viktor's breathing & subtle weight shift when present.
            // Keep static root transform untouched so no procedural wobble fights the Humanoid rig.
            bool drivenByAnimator = _survivorAppearance != null && _survivorAppearance.HasActiveAnimator;
            if (!drivenByAnimator && _survivorRoot != null && _survivorBaseRecorded)
            {
                float breatheY = Mathf.Sin(_ambienceClock * 1.6f) * 0.008f;
                float yawSway = Mathf.Sin(_ambienceClock * 0.65f) * 1.6f;
                _survivorRoot.localPosition = _survivorBasePos + new Vector3(0f, breatheY, 0f);
                _survivorRoot.localRotation = _survivorBaseRot * Quaternion.Euler(0f, yawSway, 0f);
            }
        }
    }
}
