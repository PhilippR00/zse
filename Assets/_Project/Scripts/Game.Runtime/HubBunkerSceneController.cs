using System;
using UnityEngine;
using UnityEngine.InputSystem;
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
        [SerializeField] private OptionsModalController _optionsModal;
        [SerializeField] private HubBunkerLiveStageController _liveStage;
        [SerializeField] private Camera _hubCamera;
        [SerializeField] private Transform _survivorRoot;
        [SerializeField] private SurvivorAppearanceRig _survivorAppearance;
        [SerializeField] private Light _workbenchKeyLight;
        [SerializeField] private Light _bunkerRimLight;
        [SerializeField] private Light _medbayRedAccentLight;

        [Header("9 Primary Camera Stations")]
        [SerializeField] private CameraPose _mainMenuPose = new CameraPose(
            new Vector3(-1.85f, 1.66f, -4.55f),
            new Vector3(0.45f, 1.24f, 0.95f),
            46f);

        [SerializeField] private CameraPose _deployMapTablePose = new CameraPose(
            new Vector3(-1.55f, 2.02f, -1.05f),
            new Vector3(-3.65f, 0.94f, -0.78f),
            38f);

        [SerializeField] private CameraPose _loadoutSurvivorPose = new CameraPose(
            new Vector3(0.0f, 1.24f, -3.15f),
            new Vector3(0.0f, 1.02f, 0.25f),
            40f);

        [SerializeField] private CameraPose _bunkerOverviewPose = new CameraPose(
            new Vector3(-0.22f, 1.54f, -3.55f),
            new Vector3(0.0f, 1.12f, 0.25f),
            42f);

        [SerializeField] private CameraPose _crewQuartersPose = new CameraPose(
            new Vector3(-2.05f, 1.82f, -1.45f),
            new Vector3(-3.25f, 0.68f, -5.65f),
            46f);

        [SerializeField] private CameraPose _tradersRadioPose = new CameraPose(
            new Vector3(2.30f, 1.52f, -2.05f),
            new Vector3(4.15f, 1.28f, -3.90f),
            42f);

        [SerializeField] private CameraPose _craftingWorkbenchPose = new CameraPose(
            new Vector3(2.55f, 1.50f, 0.35f),
            new Vector3(4.68f, 1.08f, 0.25f),
            40f);

        [SerializeField] private CameraPose _characterPortraitPose = new CameraPose(
            new Vector3(0.0f, 1.34f, -2.62f),
            new Vector3(0.0f, 1.16f, 0.25f),
            36f);

        [SerializeField] private CameraPose _coopAirlockPose = new CameraPose(
            new Vector3(-3.14f, 2.46f, 1.28f),
            new Vector3(-3.35f, 2.88f, 4.35f),
            44f);

        [Header("3 Dynamic Sub-Focus Camera Poses")]
        [SerializeField] private CameraPose _bunkerWorkbenchFocusPose = new CameraPose(
            new Vector3(1.98f, 1.66f, -1.30f),
            new Vector3(4.68f, 1.14f, -0.25f),
            42f);

        [SerializeField] private CameraPose _bunkerMedbayFocusPose = new CameraPose(
            new Vector3(-1.85f, 1.66f, -0.15f),
            new Vector3(-4.68f, 1.24f, 1.25f),
            44f);

        [SerializeField] private CameraPose _bunkerGarageFocusPose = new CameraPose(
            new Vector3(1.85f, 1.92f, 0.35f),
            new Vector3(2.85f, 1.15f, 6.20f),
            52f);

        [SerializeField] private float _cameraBlendSpeed = 3.4f;

        private ZseGameApp _app;
        private CameraPose _targetPose;
        private bool _poseInitialized;
        private float _ambienceClock;
        private float _baseWorkbenchIntensity = 14f;
        private float _baseRimIntensity = 7f;
        private float _baseMedbayIntensity = 4.5f;
        private Vector3 _survivorBasePos;
        private Quaternion _survivorBaseRot = Quaternion.identity;
        private bool _survivorBaseRecorded;
        private float _survivorOrbitYawOffset;
        private float _survivorOrbitTargetYawOffset;
        private BunkerStationType? _bunkerCameraFocus;
        private bool _moddingZoomActive;
        private Light _garageFocusWorkLight;
        private CharacterFacialExpressionController _survivorFacialController;
        private ZseAmbientAndFoleyController _hubUiAudio;
        private readonly System.Collections.Generic.Dictionary<string, Vector2> _projectedSectorBuffer =
            new System.Collections.Generic.Dictionary<string, Vector2>(8, StringComparer.Ordinal);
        private readonly Vector2[] _projectedCoopLampBuffer = new Vector2[4];

        public HubBunkerUiController UiController => _uiController;
        public OptionsModalController OptionsModal => _optionsModal;
        public HubBunkerLiveStageController LiveStage => _liveStage;
        public Camera HubCamera => _hubCamera;
        public ZseGameApp GameApp => _app;
        public ZseAmbientAndFoleyController HubUiAudioController => _hubUiAudio;
        public Transform SurvivorRoot => _survivorRoot;
        public SurvivorAppearanceRig SurvivorAppearance => _survivorAppearance;
        public CharacterFacialExpressionController SurvivorFacialController => _survivorFacialController;
        public float SurvivorOrbitYawOffset => _survivorOrbitYawOffset;
        public float SurvivorOrbitTargetYawOffset => _survivorOrbitTargetYawOffset;
        public CameraPose TargetCameraPose => _targetPose;
        public BunkerStationType? ActiveBunkerCameraFocus => _bunkerCameraFocus;
        public bool IsModdingZoomActive => _moddingZoomActive;

        public CameraPose GetModdingWorkbenchPose(bool zoomed)
        {
            Vector3 anchorPos = _liveStage != null && _liveStage.WorkbenchWeaponAnchor != null
                ? _liveStage.WorkbenchWeaponAnchor.position
                : new Vector3(4.68f, 1.02f, 0.25f);
            if (zoomed)
            {
                return new CameraPose(
                    anchorPos + new Vector3(-0.98f, 0.22f, 0.0f),
                    anchorPos + new Vector3(0f, 0.17f, 0f),
                    24f);
            }

            return new CameraPose(
                anchorPos + new Vector3(-1.48f, 0.25f, 0.0f),
                anchorPos + new Vector3(0f, 0.16f, 0f),
                36f);
        }

        private void Awake()
        {
            if (_uiController == null)
            {
                _uiController = FindAnyObjectByType<HubBunkerUiController>();
            }

            if (_optionsModal == null)
            {
                _optionsModal = FindAnyObjectByType<OptionsModalController>();
            }

            if (_liveStage == null)
            {
                _liveStage = FindAnyObjectByType<HubBunkerLiveStageController>();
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

            EnsureHubSurvivorFacialController();

            // Pull serialized Garage focus pose slightly back/up so Lv0 shutter & beacon read cleanly instead of a dark wall block.
            if (_bunkerGarageFocusPose.LookTarget.y < 0.8f)
            {
                _bunkerGarageFocusPose = new CameraPose(
                    new Vector3(1.85f, 1.92f, 0.35f),
                    new Vector3(2.85f, 1.15f, 6.20f),
                    52f);
            }

            EnsureGarageFocusWorkLight();
            EnsureHubUiAudio();
        }

        private ZseAmbientAndFoleyController EnsureHubUiAudio()
        {
            if (_hubUiAudio != null)
            {
                return _hubUiAudio;
            }

            var audioGo = new GameObject("ZSE_HubUiAudioController");
            if (transform.parent != null)
            {
                audioGo.transform.SetParent(transform.parent, worldPositionStays: false);
            }
            else if (gameObject.scene.IsValid() && audioGo.scene != gameObject.scene)
            {
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(audioGo, gameObject.scene);
            }

            _hubUiAudio = audioGo.AddComponent<ZseAmbientAndFoleyController>();
            ZseGameApp app = EnsureGameApp();
            _hubUiAudio.Initialize(
                enableRaidAmbience: false,
                enableSurvivalFoley: false,
                initialSettings: app != null ? app.GameSettings : null,
                mixerOverride: app != null ? app.MasterMixer : null);
            return _hubUiAudio;
        }

        private void OnDestroy()
        {
            if (_hubUiAudio != null)
            {
                Destroy(_hubUiAudio.gameObject);
                _hubUiAudio = null;
            }
        }

        private void EnsureHubSurvivorFacialController()
        {
            if (_survivorRoot == null)
            {
                return;
            }

            if (_survivorFacialController == null)
            {
                _survivorFacialController = _survivorRoot.GetComponent<CharacterFacialExpressionController>();
                if (_survivorFacialController == null)
                {
                    _survivorFacialController = _survivorRoot.gameObject.AddComponent<CharacterFacialExpressionController>();
                }
            }

            Animator survivorAnimator = _survivorRoot.GetComponentInChildren<Animator>(includeInactive: true);
            _survivorFacialController.Configure(FacialExpressionRole.SurvivorViktor, _survivorRoot, survivorAnimator, seed: 1);
        }

        private void EnsureGarageFocusWorkLight()
        {
            if (_garageFocusWorkLight != null)
            {
                return;
            }

            var lightGo = new GameObject("Runtime_GarageFocusWorkLight");
            lightGo.transform.SetParent(transform, worldPositionStays: false);
            lightGo.transform.position = new Vector3(1.85f, 2.75f, 2.35f);
            lightGo.transform.rotation = Quaternion.LookRotation((new Vector3(2.90f, 1.15f, 6.10f) - lightGo.transform.position).normalized, Vector3.up);

            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = new Color(1.0f, 0.87f, 0.70f, 1f);
            l.range = 11.5f;
            l.spotAngle = 82f;
            l.innerSpotAngle = 46f;
            l.intensity = 6.5f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            _garageFocusWorkLight = l;
        }

        private void OnEnable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _app = EnsureGameApp();
            if (_app != null)
            {
                _app.StateChanged += HandleAppStateChanged;
                _app.SettingsChanged += HandleAppSettingsChanged;
                CoopSessionController coop = _app.EnsureCoopSession();
                coop.LobbyChanged += HandleCoopLobbyChanged;
                coop.ExternalInviteAccepted += HandleCoopExternalInviteAccepted;
            }

            EnsureHubUiAudio()?.ApplyAudioSettings(_app != null ? _app.GameSettings : null);

            if (_optionsModal == null)
            {
                _optionsModal = FindAnyObjectByType<OptionsModalController>();
            }

            if (_optionsModal != null)
            {
                _optionsModal.DisplayModeSelected += HandleOptionsDisplayModeSelected;
                _optionsModal.SettingsChanged += HandleOptionsSettingsChanged;
                _optionsModal.QuitGameRequested += HandleQuitGameRequested;
                _optionsModal.UiClickFeedbackRequested += HandleUiClickFeedback;
                _optionsModal.UiConfirmFeedbackRequested += HandleUiConfirmFeedback;
                _optionsModal.UiErrorFeedbackRequested += HandleUiErrorFeedback;
            }

            if (_uiController != null)
            {
                _uiController.UiClickFeedbackRequested += HandleUiClickFeedback;
                _uiController.ProfileCreateRequested += HandleProfileCreateRequested;
                _uiController.ProfileSelectRequested += HandleProfileSelectRequested;
                _uiController.ProfileDeleteRequested += HandleProfileDeleteRequested;
                _uiController.EnterHubRequested += HandleEnterHubRequested;
                _uiController.ReturnToMainMenuRequested += HandleReturnToMainMenuRequested;
                _uiController.OptionsRequested += HandleOptionsRequested;
                _uiController.QuitGameRequested += HandleQuitGameRequested;
                _uiController.TabChanged += HandleTabChanged;
                _uiController.SectorSelected += HandleSectorSelected;
                _uiController.LoadoutChanged += HandleLoadoutChanged;
                _uiController.PackItemToLoadoutRequested += HandlePackItemToLoadoutRequested;
                _uiController.PackStashInstanceToLoadoutRequested += HandlePackStashInstanceToLoadoutRequested;
                _uiController.UnpackLoadoutInstanceRequested += HandleUnpackLoadoutInstanceRequested;
                _uiController.TransferLoadoutItemRequested += HandleTransferLoadoutItemRequested;
                _uiController.SplitLoadoutItemRequested += HandleSplitLoadoutItemRequested;
                _uiController.WeaponSelectRequested += HandleWeaponSelectRequested;
                _uiController.ModAttachRequested += HandleModAttachRequested;
                _uiController.ModDetachRequested += HandleModDetachRequested;
                _uiController.ModAttachInstanceRequested += HandleModAttachInstanceRequested;
                _uiController.ModDetachInstanceRequested += HandleModDetachInstanceRequested;
                _uiController.ModDetachAllInstanceRequested += HandleModDetachAllInstanceRequested;
                _uiController.WeaponInstanceSelectInSlotRequested += HandleWeaponInstanceSelectInSlotRequested;
                _uiController.TraderSellInstanceRequested += HandleTraderSellInstanceRequested;
                _uiController.ModdingSelectionChanged += HandleModdingSelectionChanged;
                _uiController.ModdingOrbitDeltaRequested += HandleModdingOrbitDeltaRequested;
                _uiController.ModdingOrbitResetRequested += HandleModdingOrbitResetRequested;
                _uiController.ModdingZoomToggled += HandleModdingZoomToggled;
                _uiController.ToggleTimeOfDayRequested += HandleToggleTimeOfDayRequested;
                _uiController.HubTreatmentRequested += HandleHubTreatmentRequested;
                _uiController.StartRaidRequested += HandleStartRaidRequested;
                _uiController.TraderBuyRequested += HandleTraderBuyRequested;
                _uiController.TraderSellRequested += HandleTraderSellRequested;
                _uiController.TraderSelected += HandleTraderSelected;
                _uiController.ContractAcceptRequested += HandleContractAcceptRequested;
                _uiController.ContractAbandonRequested += HandleContractAbandonRequested;
                _uiController.ContractClaimRequested += HandleContractClaimRequested;
                _uiController.BunkerStationFocusRequested += HandleBunkerStationFocusRequested;
                _uiController.SurvivorRotateDeltaRequested += HandleSurvivorRotateDeltaRequested;
                _uiController.BunkerStationUpgradeRequested += HandleBunkerStationUpgradeRequested;
                _uiController.VehicleUnlockRequested += HandleVehicleUnlockRequested;
                _uiController.CraftRecipeRequested += HandleCraftRecipeRequested;
                _uiController.CrewHireRequested += HandleCrewHireRequested;
                _uiController.CrewDismissRequested += HandleCrewDismissRequested;
                _uiController.CrewResupplyRequested += HandleCrewResupplyRequested;
                _uiController.SkillAllocateRequested += HandleSkillAllocateRequested;
                _uiController.SkillRespecRequested += HandleSkillRespecRequested;
                _uiController.SkillTreeMigrationNoticeDismissed += HandleSkillTreeMigrationNoticeDismissed;
                _uiController.CoopHostStartRequested += HandleCoopHostStartRequested;
                _uiController.CoopInviteRequested += HandleCoopInviteRequested;
                _uiController.CoopCopyInviteTokenRequested += HandleCoopCopyInviteTokenRequested;
                _uiController.CoopTransportModeSelected += HandleCoopTransportModeSelected;
                _uiController.CoopRefreshFriendLobbiesRequested += HandleCoopRefreshFriendLobbiesRequested;
                _uiController.CoopInviteSteamFriendRequested += HandleCoopInviteSteamFriendRequested;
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
                    _app.ReconcileAndSaveAfterCoopAbort();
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
                        _uiController.SelectTab(HubBunkerTab.Loadout, notify: false);
                    }
                }

                _uiController.SetProjected3DMapMode(_liveStage != null && _liveStage.HasMapTableAnchors);
                PushStateToUi();
                SyncLiveStage(snapAnimations: true);
            }

            UpdateTargetCameraPose();
            SnapCameraToTargetPose();
            UpdateProjectedMapPins();
            UpdateProjectedCoopLampLabels();
        }

        private void OnDisable()
        {
            if (_app != null)
            {
                _app.StateChanged -= HandleAppStateChanged;
                _app.SettingsChanged -= HandleAppSettingsChanged;
                CoopSessionController existingCoop = _app.CoopSessionOrNull;
                if (existingCoop != null)
                {
                    existingCoop.LobbyChanged -= HandleCoopLobbyChanged;
                    existingCoop.ExternalInviteAccepted -= HandleCoopExternalInviteAccepted;
                }
            }

            if (_optionsModal != null)
            {
                _optionsModal.DisplayModeSelected -= HandleOptionsDisplayModeSelected;
                _optionsModal.SettingsChanged -= HandleOptionsSettingsChanged;
                _optionsModal.QuitGameRequested -= HandleQuitGameRequested;
                _optionsModal.UiClickFeedbackRequested -= HandleUiClickFeedback;
                _optionsModal.UiConfirmFeedbackRequested -= HandleUiConfirmFeedback;
                _optionsModal.UiErrorFeedbackRequested -= HandleUiErrorFeedback;
            }

            if (_uiController != null)
            {
                _uiController.UiClickFeedbackRequested -= HandleUiClickFeedback;
                _uiController.ProfileCreateRequested -= HandleProfileCreateRequested;
                _uiController.ProfileSelectRequested -= HandleProfileSelectRequested;
                _uiController.ProfileDeleteRequested -= HandleProfileDeleteRequested;
                _uiController.EnterHubRequested -= HandleEnterHubRequested;
                _uiController.ReturnToMainMenuRequested -= HandleReturnToMainMenuRequested;
                _uiController.OptionsRequested -= HandleOptionsRequested;
                _uiController.QuitGameRequested -= HandleQuitGameRequested;
                _uiController.TabChanged -= HandleTabChanged;
                _uiController.SectorSelected -= HandleSectorSelected;
                _uiController.LoadoutChanged -= HandleLoadoutChanged;
                _uiController.PackItemToLoadoutRequested -= HandlePackItemToLoadoutRequested;
                _uiController.PackStashInstanceToLoadoutRequested -= HandlePackStashInstanceToLoadoutRequested;
                _uiController.UnpackLoadoutInstanceRequested -= HandleUnpackLoadoutInstanceRequested;
                _uiController.TransferLoadoutItemRequested -= HandleTransferLoadoutItemRequested;
                _uiController.SplitLoadoutItemRequested -= HandleSplitLoadoutItemRequested;
                _uiController.WeaponSelectRequested -= HandleWeaponSelectRequested;
                _uiController.ModAttachRequested -= HandleModAttachRequested;
                _uiController.ModDetachRequested -= HandleModDetachRequested;
                _uiController.ModAttachInstanceRequested -= HandleModAttachInstanceRequested;
                _uiController.ModDetachInstanceRequested -= HandleModDetachInstanceRequested;
                _uiController.ModDetachAllInstanceRequested -= HandleModDetachAllInstanceRequested;
                _uiController.WeaponInstanceSelectInSlotRequested -= HandleWeaponInstanceSelectInSlotRequested;
                _uiController.TraderSellInstanceRequested -= HandleTraderSellInstanceRequested;
                _uiController.ModdingSelectionChanged -= HandleModdingSelectionChanged;
                _uiController.ModdingOrbitDeltaRequested -= HandleModdingOrbitDeltaRequested;
                _uiController.ModdingOrbitResetRequested -= HandleModdingOrbitResetRequested;
                _uiController.ModdingZoomToggled -= HandleModdingZoomToggled;
                _uiController.ToggleTimeOfDayRequested -= HandleToggleTimeOfDayRequested;
                _uiController.HubTreatmentRequested -= HandleHubTreatmentRequested;
                _uiController.StartRaidRequested -= HandleStartRaidRequested;
                _uiController.TraderBuyRequested -= HandleTraderBuyRequested;
                _uiController.TraderSellRequested -= HandleTraderSellRequested;
                _uiController.TraderSelected -= HandleTraderSelected;
                _uiController.ContractAcceptRequested -= HandleContractAcceptRequested;
                _uiController.ContractAbandonRequested -= HandleContractAbandonRequested;
                _uiController.ContractClaimRequested -= HandleContractClaimRequested;
                _uiController.BunkerStationFocusRequested -= HandleBunkerStationFocusRequested;
                _uiController.SurvivorRotateDeltaRequested -= HandleSurvivorRotateDeltaRequested;
                _uiController.BunkerStationUpgradeRequested -= HandleBunkerStationUpgradeRequested;
                _uiController.VehicleUnlockRequested -= HandleVehicleUnlockRequested;
                _uiController.CraftRecipeRequested -= HandleCraftRecipeRequested;
                _uiController.CrewHireRequested -= HandleCrewHireRequested;
                _uiController.CrewDismissRequested -= HandleCrewDismissRequested;
                _uiController.CrewResupplyRequested -= HandleCrewResupplyRequested;
                _uiController.SkillAllocateRequested -= HandleSkillAllocateRequested;
                _uiController.SkillRespecRequested -= HandleSkillRespecRequested;
                _uiController.SkillTreeMigrationNoticeDismissed -= HandleSkillTreeMigrationNoticeDismissed;
                _uiController.CoopHostStartRequested -= HandleCoopHostStartRequested;
                _uiController.CoopInviteRequested -= HandleCoopInviteRequested;
                _uiController.CoopCopyInviteTokenRequested -= HandleCoopCopyInviteTokenRequested;
                _uiController.CoopTransportModeSelected -= HandleCoopTransportModeSelected;
                _uiController.CoopRefreshFriendLobbiesRequested -= HandleCoopRefreshFriendLobbiesRequested;
                _uiController.CoopInviteSteamFriendRequested -= HandleCoopInviteSteamFriendRequested;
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
            if (_optionsModal != null && _optionsModal.IsOpen &&
                !AlphaBugReportController.IsAnyModalOpenOrCapturing &&
                !AlphaBugReportController.DidConsumeEscapeThisFrame)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    _optionsModal.Close();
                }
            }

            float dt = Time.deltaTime;
            _ambienceClock += dt;
            BlendCamera(dt);
            UpdateSurvivorOrbit(dt);
            UpdateBunkerAmbience();
            UpdateProjectedMapPins();
            UpdateProjectedCoopLampLabels();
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
            _bunkerOverviewPose = bunkerWorkbenchPose;
            UpdateTargetCameraPose();
        }

        public void SetBunkerCameraFocus(BunkerStationType? station)
        {
            _bunkerCameraFocus = station;
            if (_uiController != null)
            {
                _uiController.SetBunkerFocusHighlight(station);
            }
            UpdateTargetCameraPose();
        }

        public void SyncLiveStage(bool snapAnimations = false)
        {
            if (_liveStage == null || _app == null)
            {
                return;
            }

            _app.InitializeIfNeeded();
            PlayerProfileState profile = _app.Session != null ? _app.Session.Profile : null;
            CoopSessionController coop = _app.CoopSessionOrNull;
            string traderId = _uiController != null ? _uiController.SelectedTraderId : "trader_medic";
            ResolveDisplayedMissionSelection(coop, out string displaySectorId, out RaidTimeOfDayPreset displayTimeOfDay);

            _liveStage.ApplyFullState(
                profile,
                _app.SelectedLoadout,
                _app.SectorCatalog,
                displaySectorId,
                displayTimeOfDay,
                traderId,
                coop != null ? coop.LobbyState : null,
                snapAnimations);

            if (_uiController != null)
            {
                _uiController.SetProjected3DMapMode(_liveStage.HasMapTableAnchors);

                if (!_uiController.IsMainMenuVisible && _uiController.ActiveTab == HubBunkerTab.Modding)
                {
                    _liveStage.SetModdingSpotlightBoost(true);
                    if (_uiController.TryGetSelectedModdingWeaponVisual(out string modWepId, out WeaponAttachmentFlags modWepFlags))
                    {
                        _liveStage.SetModdingShowcaseWeapon(modWepId, modWepFlags, interactiveInspection: true);
                    }
                    else
                    {
                        _liveStage.SetModdingShowcaseWeapon(string.Empty, WeaponAttachmentFlags.None, interactiveInspection: false);
                    }
                }
                else
                {
                    _liveStage.ClearModdingShowcaseOverride();
                    _liveStage.SetModdingSpotlightBoost(false);
                }
            }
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
            CoopSessionController coop = _app.EnsureCoopSession();
            ResolveDisplayedMissionSelection(coop, out string displaySectorId, out RaidTimeOfDayPreset displayTimeOfDay);
            _uiController.BeginBatchUpdate();
            _uiController.SetSelectedLoadout(_app.SelectedLoadout, notify: false);
            _uiController.SelectSector(displaySectorId, notify: false);
            _uiController.SetTimeOfDayPreset(displayTimeOfDay);
            _uiController.SetContractCatalog(_app.ContractCatalog);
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
                    coop.DiscoveredFriendLobbies,
                    coop.OnlineSteamFriends);
                _uiController.SetCoopFeedback(coop.LastFeedbackMessage, coop.LastFeedbackIsWarning);
            }
            _uiController.SetSaveStatusText(_app.LastSaveStatusMessage, isWarning: false);

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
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

        private void HandleAppSettingsChanged(GameSettingsState settings)
        {
            _hubUiAudio?.ApplyAudioSettings(settings);
        }

        private void HandleUiClickFeedback()
        {
            EnsureHubUiAudio()?.PlayUiClick();
        }

        private void HandleUiConfirmFeedback()
        {
            EnsureHubUiAudio()?.PlayUiConfirm();
        }

        private void HandleUiErrorFeedback()
        {
            EnsureHubUiAudio()?.PlayUiError();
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
            else if (_uiController != null)
            {
                _uiController.SetProfileFeedback("Profil konnte nicht geladen werden.", isWarning: true);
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

        private void HandleOptionsRequested()
        {
            if (_optionsModal == null)
            {
                _optionsModal = FindAnyObjectByType<OptionsModalController>();
                if (_optionsModal != null)
                {
                    _optionsModal.DisplayModeSelected -= HandleOptionsDisplayModeSelected;
                    _optionsModal.DisplayModeSelected += HandleOptionsDisplayModeSelected;
                    _optionsModal.SettingsChanged -= HandleOptionsSettingsChanged;
                    _optionsModal.SettingsChanged += HandleOptionsSettingsChanged;
                    _optionsModal.QuitGameRequested -= HandleQuitGameRequested;
                    _optionsModal.QuitGameRequested += HandleQuitGameRequested;
                    _optionsModal.UiClickFeedbackRequested -= HandleUiClickFeedback;
                    _optionsModal.UiClickFeedbackRequested += HandleUiClickFeedback;
                    _optionsModal.UiConfirmFeedbackRequested -= HandleUiConfirmFeedback;
                    _optionsModal.UiConfirmFeedbackRequested += HandleUiConfirmFeedback;
                    _optionsModal.UiErrorFeedbackRequested -= HandleUiErrorFeedback;
                    _optionsModal.UiErrorFeedbackRequested += HandleUiErrorFeedback;
                }
            }

            if (_optionsModal == null)
            {
                return;
            }

            _app = EnsureGameApp();
            _app.InitializeIfNeeded();
            _optionsModal.OpenOptions(_app.GameSettings, openedFromRaid: false);
        }

        private void HandleQuitGameRequested()
        {
            _app = EnsureGameApp();
            if (_app != null)
            {
                _app.RequestQuitApplication();
            }
            else
            {
                Application.Quit();
            }
        }

        private void HandleOptionsDisplayModeSelected(GameDisplayMode mode)
        {
            _app = EnsureGameApp();
            _app.InitializeIfNeeded();
            _app.SetDisplayMode(mode);
            if (_optionsModal != null)
            {
                string status = mode == GameDisplayMode.Windowed
                    ? "Fenstermodus übernommen und gespeichert."
                    : (mode == GameDisplayMode.ExclusiveFullscreen
                        ? "Exklusives Vollbild übernommen und gespeichert."
                        : "Vollbild (Randlos) übernommen und gespeichert.");
                _optionsModal.ApplySettingsState(_app.GameSettings, status);
            }
        }

        private void HandleOptionsSettingsChanged(GameSettingsState updated, string statusMessage)
        {
            _app = EnsureGameApp();
            _app.InitializeIfNeeded();
            _app.ApplyAndSaveGameSettings(updated);
            if (_optionsModal != null)
            {
                _optionsModal.ApplySettingsState(_app.GameSettings, statusMessage);
            }
        }

        private void HandleTabChanged(HubBunkerTab tab)
        {
            if (tab != HubBunkerTab.Bunker)
            {
                _bunkerCameraFocus = null;
                if (_uiController != null)
                {
                    _uiController.SetBunkerFocusHighlight(null);
                }
            }

            if (tab != HubBunkerTab.Loadout)
            {
                _survivorOrbitTargetYawOffset = 0f;
            }

            if (tab == HubBunkerTab.Modding)
            {
                _liveStage?.SetModdingSpotlightBoost(true);
            }
            else
            {
                _moddingZoomActive = false;
                _liveStage?.ClearModdingShowcaseOverride();
                _liveStage?.SetModdingSpotlightBoost(false);
            }

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
        }

        private void HandleTraderSelected(string traderId)
        {
            if (_liveStage != null)
            {
                _liveStage.ApplyTraderStationState(traderId, snap: false);
            }
        }

        private void HandleBunkerStationFocusRequested(BunkerStationType? station)
        {
            SetBunkerCameraFocus(station);
        }

        private void HandleSurvivorRotateDeltaRequested(float deltaYawDegrees)
        {
            _survivorOrbitTargetYawOffset += deltaYawDegrees;
        }

        private void ResolveDisplayedMissionSelection(
            CoopSessionController coop,
            out string sectorId,
            out RaidTimeOfDayPreset timeOfDay)
        {
            if (coop != null &&
                coop.LobbyState != null &&
                coop.LobbyState.IsClient &&
                !string.IsNullOrWhiteSpace(coop.LobbyState.SelectedSectorId))
            {
                sectorId = coop.LobbyState.SelectedSectorId;
                timeOfDay = coop.LobbyState.SelectedTimeOfDay;
                return;
            }

            sectorId = _app != null ? _app.SelectedSectorId : ProfileSaveRecord.DefaultSectorId;
            timeOfDay = _app != null ? _app.SelectedTimeOfDay : RaidTimeOfDayPreset.LateAutumnDay;
        }

        private void HandleSectorSelected(string sectorId)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.CoopSessionOrNull;
            if (coop != null && coop.LobbyState != null && coop.LobbyState.IsClient)
            {
                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText("Sektor wird vom Host festgelegt.", isWarning: true);
                }

                PushStateToUi();
                return;
            }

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

        private void HandlePackItemToLoadoutRequested(string itemId, int quantity, bool toSecure, int? targetX, int? targetY, bool? targetRot)
        {
            if (_app == null) return;
            bool ok = _app.TryPackItemToHubLoadout(itemId, quantity, toSecure, targetX, targetY, targetRot);
            if (!ok && _uiController != null)
            {
                _uiController.SetLoadoutModFeedback(
                    toSecure ? "Secure Container voll (max. 3 Einträge) oder Item nicht zulässig." : "Gegenstand konnte nicht in den Einsatz-Rucksack gepackt werden.",
                    isWarning: true);
            }
        }

        private void HandlePackStashInstanceToLoadoutRequested(string instanceId, bool toSecure, int? qty, int? targetX, int? targetY, bool? targetRot)
        {
            if (_app == null) return;
            bool ok = _app.TryPackStashInstanceToHubLoadout(instanceId, toSecure, qty, targetX, targetY, targetRot);
            if (!ok && _uiController != null)
            {
                _uiController.SetLoadoutModFeedback(
                    toSecure ? "Secure Container voll (max. 3 Einträge) oder Item nicht zulässig." : "Gegenstand konnte nicht in den Einsatz-Rucksack gepackt werden.",
                    isWarning: true);
            }
        }

        private void HandleUnpackLoadoutInstanceRequested(string instanceId, bool fromSecure, int? qty, int? targetX, int? targetY, bool? targetRot)
        {
            if (_app == null) return;
            bool ok = _app.TryUnpackHubLoadoutInstanceToStash(instanceId, fromSecure, qty, targetX, targetY, targetRot);
            if (!ok && _uiController != null)
            {
                _uiController.SetLoadoutModFeedback("Kein Platz im Stash-Raster.", isWarning: true);
            }
        }

        private void HandleTransferLoadoutItemRequested(string instanceId, bool fromSecure, int? targetX, int? targetY, bool? targetRot)
        {
            if (_app == null) return;
            if (!_app.TryTransferHubLoadoutItem(instanceId, fromSecure, targetX, targetY, targetRot) && _uiController != null)
            {
                _uiController.SetLoadoutModFeedback(
                    fromSecure ? "Übertragung in den Einsatz-Rucksack fehlgeschlagen." : "Secure Container voll (max. 3 Einträge) oder Item nicht zulässig.",
                    isWarning: true);
            }
        }

        private void HandleSplitLoadoutItemRequested(bool inSecure, string instanceId, int? qty, int? targetX, int? targetY, bool? targetRot, bool? targetInSecure)
        {
            if (_app == null) return;
            if (!_app.TrySplitHubLoadoutItem(inSecure, instanceId, qty, targetX, targetY, targetRot, targetInSecure) && _uiController != null)
            {
                _uiController.SetLoadoutModFeedback("Stapel konnte nicht halbiert werden (Limit erreicht).", isWarning: true);
            }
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

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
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

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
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

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
        }

        private void HandleModAttachInstanceRequested(HubWeaponTarget target, string modItemId)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TryAttachModToInstance(target, modItemId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }

            if (_uiController != null)
            {
                _uiController.SetModdingFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }

            SyncLiveStage(snapAnimations: false);
        }

        private void HandleModDetachInstanceRequested(HubWeaponTarget target, WeaponAttachmentFlags flag)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TryDetachModFromInstance(target, flag);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }

            if (_uiController != null)
            {
                _uiController.SetModdingFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }

            SyncLiveStage(snapAnimations: false);
        }

        private void HandleModDetachAllInstanceRequested(HubWeaponTarget target)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TryDetachAllModsFromInstance(target);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }

            if (_uiController != null)
            {
                _uiController.SetModdingFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }

            SyncLiveStage(snapAnimations: false);
        }

        private void HandleWeaponInstanceSelectInSlotRequested(int slotIndex, string stashInstanceId)
        {
            if (_app == null) return;
            WeaponModdingActionResult result = _app.TrySelectWeaponInstanceInSlot(slotIndex, stashInstanceId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }

            if (_uiController != null)
            {
                if (_uiController.ActiveTab == HubBunkerTab.Modding)
                {
                    _uiController.SetModdingFeedback(result.MessageDe, isWarning: !result.Succeeded);
                }
                else
                {
                    _uiController.SetLoadoutModFeedback(result.MessageDe, isWarning: !result.Succeeded);
                }

                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (_survivorAppearance != null)
            {
                _survivorAppearance.ApplyLoadout(_app.SelectedLoadout);
            }

            UpdateTargetCameraPose();
            SyncLiveStage(snapAnimations: false);
        }

        private void HandleTraderSellInstanceRequested(string traderId, string stashInstanceId)
        {
            if (_app == null) return;
            TradeTransactionResult result = _app.TrySellStashInstanceToTrader(traderId, stashInstanceId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }

            if (_uiController != null)
            {
                _uiController.SetTraderFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }

            if (result.Succeeded && _liveStage != null)
            {
                _liveStage.TriggerTradePulse();
            }
        }

        private void HandleModdingSelectionChanged(string weaponId, WeaponAttachmentFlags attachments)
        {
            if (_liveStage == null || _uiController == null || _uiController.IsMainMenuVisible || _uiController.ActiveTab != HubBunkerTab.Modding)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(weaponId))
            {
                _liveStage.SetModdingShowcaseWeapon(string.Empty, WeaponAttachmentFlags.None, interactiveInspection: false);
                return;
            }

            _liveStage.SetModdingShowcaseWeapon(weaponId, attachments, interactiveInspection: true);
        }

        private void HandleModdingOrbitDeltaRequested(float yawDelta, float pitchDelta)
        {
            _liveStage?.AddModdingWeaponOrbit(yawDelta, pitchDelta);
        }

        private void HandleModdingOrbitResetRequested()
        {
            _liveStage?.ResetModdingWeaponOrbit();
        }

        private void HandleModdingZoomToggled(bool zoomed)
        {
            _moddingZoomActive = zoomed;
            UpdateTargetCameraPose();
        }

        private void HandleToggleTimeOfDayRequested()
        {
            if (_app == null) return;
            CoopSessionController coop = _app.CoopSessionOrNull;
            if (coop != null && coop.LobbyState != null && coop.LobbyState.IsClient)
            {
                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText("Einsatzzeit wird vom Host festgelegt.", isWarning: true);
                }

                PushStateToUi();
                return;
            }

            _app.ToggleTimeOfDay();
        }

        private void HandleHubTreatmentRequested()
        {
            if (_app == null) return;
            if (_app.TryPayHubTreatment())
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText("NICHT GENUG CREDITS FÜR BEHANDLUNG", isWarning: true);
                }
            }
        }

        private void HandleTraderBuyRequested(string traderId, string offerId)
        {
            if (_app == null) return;
            TradeTransactionResult result = _app.TryBuyFromTrader(traderId, offerId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
            if (_uiController != null)
            {
                _uiController.SetTraderFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
            if (result.Succeeded && _liveStage != null)
            {
                _liveStage.TriggerTradePulse();
            }
        }

        private void HandleTraderSellRequested(string traderId, string itemId, int quantity)
        {
            if (_app == null) return;
            TradeTransactionResult result = _app.TrySellToTrader(traderId, itemId, quantity);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
            if (_uiController != null)
            {
                _uiController.SetTraderFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
            if (result.Succeeded && _liveStage != null)
            {
                _liveStage.TriggerTradePulse();
            }
        }

        private void HandleContractAcceptRequested(string contractId)
        {
            if (_app == null) return;
            ContractActionResult result = _app.TryAcceptContract(contractId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
            if (_uiController != null)
            {
                _uiController.SetContractFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleContractAbandonRequested(string contractId)
        {
            if (_app == null) return;
            ContractActionResult result = _app.TryAbandonContract(contractId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
            if (_uiController != null)
            {
                _uiController.SetContractFeedback(result.MessageDe, isWarning: !result.Succeeded);
                if (!result.Succeeded)
                {
                    _uiController.SetSaveStatusText(result.MessageDe, isWarning: true);
                }
            }
        }

        private void HandleContractClaimRequested(string contractId)
        {
            if (_app == null) return;
            ContractActionResult result = _app.TryClaimContract(contractId);
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
                if (_liveStage != null)
                {
                    _liveStage.TriggerTradePulse();
                }
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
            if (_uiController != null)
            {
                _uiController.SetContractFeedback(result.MessageDe, isWarning: !result.Succeeded);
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
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
                SetBunkerCameraFocus(stationType);
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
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
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
                SetBunkerCameraFocus(BunkerStationType.Garage);
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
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
            if (result.Succeeded)
            {
                EnsureHubUiAudio()?.PlayUiConfirm();
                if (_liveStage != null)
                {
                    _liveStage.TriggerCraftingPulse();
                }
            }
            else
            {
                EnsureHubUiAudio()?.PlayUiError();
            }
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

        private void HandleSkillTreeMigrationNoticeDismissed()
        {
            if (_app == null) return;
            _app.DismissSkillTreeMigrationNotice();
            PushStateToUi();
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

        private void HandleCoopInviteSteamFriendRequested(CoopSteamFriendInfo friend)
        {
            if (_app == null) return;
            CoopSessionController coop = _app.EnsureCoopSession();
            CoopActionResult res = coop.InviteSteamFriend(friend.SteamId, friend.PersonaName);
            PushCoopActionResultToUi(coop, res);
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
                coop.DiscoveredFriendLobbies,
                coop.OnlineSteamFriends);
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
                EnsureHubUiAudio()?.PlayUiError();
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
            CoopSessionController coop = _app.EnsureCoopSession();
            if (coop != null && coop.LobbyState != null && coop.LobbyState.IsClient)
            {
                EnsureHubUiAudio()?.PlayUiError();
                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText("Nur der Host kann den gemeinsamen Einsatz starten.", isWarning: true);
                }

                return;
            }

            if (!string.IsNullOrWhiteSpace(sectorId))
            {
                _app.SelectSector(sectorId);
            }

            _app.UpdateSelectedLoadout(loadout);

            if (!_app.DeployToSelectedSector(loadScene: true))
            {
                EnsureHubUiAudio()?.PlayUiError();
                SectorDeployCheck check = _app.EvaluateSelectedSectorDeployment();
                string msg = check.ReasonMessageDe;
                if (coop != null && coop.LobbyState != null && coop.LobbyState.IsHost)
                {
                    CoopStartCheck coopCheck = coop.EvaluateCoopDeployReadiness(check);
                    if (!coopCheck.CanStart && !string.IsNullOrWhiteSpace(coopCheck.ReasonMessageDe))
                    {
                        msg = coopCheck.ReasonMessageDe;
                    }

                    if (_uiController != null)
                    {
                        _uiController.SetCoopFeedback(msg, isWarning: true);
                    }
                }

                if (_uiController != null)
                {
                    _uiController.SetSaveStatusText(msg, isWarning: true);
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
                case HubBunkerTab.Deploy:
                    _targetPose = _deployMapTablePose;
                    break;
                case HubBunkerTab.Loadout:
                    _targetPose = _loadoutSurvivorPose;
                    break;
                case HubBunkerTab.Modding:
                    _targetPose = GetModdingWorkbenchPose(_moddingZoomActive);
                    break;
                case HubBunkerTab.Bunker:
                {
                    CameraPose baseBunkerPose = _bunkerCameraFocus switch
                    {
                        BunkerStationType.Workbench => _bunkerWorkbenchFocusPose,
                        BunkerStationType.Medbay => _bunkerMedbayFocusPose,
                        BunkerStationType.Garage => _bunkerGarageFocusPose,
                        _ => _bunkerOverviewPose
                    };
                    // Shift LookTarget left (-cameraRight) so the focused station sits centered in the open right ~66% beside the left Bunker sidebar.
                    _targetPose = ApplyLeftSidebarFramingOffset(baseBunkerPose, rightBiasRatio: 0.16f);
                    break;
                }
                case HubBunkerTab.Crew:
                    _targetPose = _crewQuartersPose;
                    break;
                case HubBunkerTab.Traders:
                    _targetPose = _tradersRadioPose;
                    break;
                case HubBunkerTab.Crafting:
                    _targetPose = _craftingWorkbenchPose;
                    break;
                case HubBunkerTab.Character:
                    _targetPose = _characterPortraitPose;
                    break;
                case HubBunkerTab.Coop:
                    _targetPose = _coopAirlockPose;
                    break;
                default:
                    _targetPose = _mainMenuPose;
                    break;
            }
        }

        private static CameraPose ApplyLeftSidebarFramingOffset(CameraPose pose, float rightBiasRatio)
        {
            Vector3 toTarget = pose.LookTarget - pose.Position;
            float dist = toTarget.magnitude;
            if (dist < 0.01f || Mathf.Abs(rightBiasRatio) < 0.0001f)
            {
                return pose;
            }

            Vector3 forward = toTarget / dist;
            Vector3 cameraRight = Vector3.Cross(Vector3.up, forward);
            if (cameraRight.sqrMagnitude < 0.0001f)
            {
                return pose;
            }

            cameraRight.Normalize();
            pose.LookTarget -= cameraRight * (dist * rightBiasRatio);
            return pose;
        }

        private void BlendCamera(float dt)
        {
            if (_hubCamera == null || !_poseInitialized)
            {
                return;
            }

            // Serene exponential glide with gentle micro-breathing on wide establishing shots
            float t = 1f - Mathf.Exp(-Mathf.Max(0.5f, _cameraBlendSpeed) * dt);
            bool calmStaticShot = _uiController != null && !_uiController.IsMainMenuVisible &&
                                  (_uiController.ActiveTab == HubBunkerTab.Deploy || _uiController.ActiveTab == HubBunkerTab.Modding);
            float swayAmp = calmStaticShot ? 0.004f : 0.018f;
            Vector3 microSway = new Vector3(
                Mathf.Sin(_ambienceClock * 0.42f) * swayAmp,
                Mathf.Cos(_ambienceClock * 0.31f) * (swayAmp * 0.65f),
                0f);

            Vector3 desiredPos = _targetPose.Position + microSway;
            _hubCamera.transform.position = Vector3.Lerp(_hubCamera.transform.position, desiredPos, t);

            Vector3 dir = _targetPose.LookTarget - _hubCamera.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                _hubCamera.transform.rotation = Quaternion.Slerp(_hubCamera.transform.rotation, desiredRot, t);
            }

            _hubCamera.fieldOfView = Mathf.Lerp(_hubCamera.fieldOfView, _targetPose.FieldOfView, t);
        }

        private void UpdateSurvivorOrbit(float dt)
        {
            if (_survivorRoot == null || !_survivorBaseRecorded)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-7.0f * dt);
            _survivorOrbitYawOffset = Mathf.Lerp(_survivorOrbitYawOffset, _survivorOrbitTargetYawOffset, t);
            _survivorRoot.localRotation = _survivorBaseRot * Quaternion.Euler(0f, _survivorOrbitYawOffset, 0f);
        }

        public void UpdateProjectedMapPins()
        {
            if (_uiController == null || _liveStage == null || _hubCamera == null)
            {
                return;
            }

            if (_uiController.IsMainMenuVisible || _uiController.ActiveTab != HubBunkerTab.Deploy)
            {
                return;
            }

            if (_liveStage.TryProjectMapMarkersToViewport(_hubCamera, out Vector2 homeVp, _projectedSectorBuffer))
            {
                _uiController.ApplyProjectedMapMarkers(homeVp, _projectedSectorBuffer);
            }
        }

        public void UpdateProjectedCoopLampLabels()
        {
            if (_uiController == null || _liveStage == null || _hubCamera == null)
            {
                return;
            }

            if (_uiController.IsMainMenuVisible || _uiController.ActiveTab != HubBunkerTab.Coop)
            {
                return;
            }

            if (_liveStage.TryProjectCoopLampsToViewport(_hubCamera, _projectedCoopLampBuffer))
            {
                CoopSessionController coop = _app != null ? _app.CoopSessionOrNull : null;
                CoopLobbyState lobby = coop != null ? coop.LobbyState : null;
                bool localInfected = _app != null && _app.Session != null && _app.Session.Profile != null && _app.Session.Profile.IsInfectedInHub;
                _uiController.ApplyProjectedCoopLampLabels(_projectedCoopLampBuffer, lobby, localInfected);
            }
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

            if (_garageFocusWorkLight != null)
            {
                bool inBunkerTab = _uiController != null && !_uiController.IsMainMenuVisible && _uiController.ActiveTab == HubBunkerTab.Bunker;
                bool garageFocused = inBunkerTab && _bunkerCameraFocus == BunkerStationType.Garage;
                int garLv = _app != null && _app.Session != null && _app.Session.Profile != null
                    ? _app.Session.Profile.BunkerGarageLevel
                    : 0;
                bool showFill = garageFocused || (inBunkerTab && garLv <= 0);
                _garageFocusWorkLight.enabled = showFill;
                if (showFill)
                {
                    _garageFocusWorkLight.intensity = garageFocused
                        ? (garLv <= 0 ? 11.5f : 6.0f)
                        : 3.5f;
                }
            }

            // Skeletal Animator (Idle_Alert) drives Viktor's breathing & subtle weight shift when present.
            // Keep static root transform untouched so no procedural wobble fights the Humanoid rig.
            bool drivenByAnimator = _survivorAppearance != null && _survivorAppearance.HasActiveAnimator;
            if (!drivenByAnimator && _survivorRoot != null && _survivorBaseRecorded)
            {
                float breatheY = Mathf.Sin(_ambienceClock * 1.6f) * 0.008f;
                float yawSway = Mathf.Sin(_ambienceClock * 0.65f) * 1.6f;
                _survivorRoot.localPosition = _survivorBasePos + new Vector3(0f, breatheY, 0f);
                _survivorRoot.localRotation = _survivorBaseRot * Quaternion.Euler(0f, _survivorOrbitYawOffset + yawSway, 0f);
            }
        }
    }
}
