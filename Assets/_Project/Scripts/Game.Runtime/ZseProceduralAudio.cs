using System;
using UnityEngine;
using UnityEngine.Audio;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-dependency procedural survival audio synthesizer for ZSE.
    /// Generates distinct tactile foley & combat clips: suppressed muted pffft, booming 12G shotgun,
    /// snappy 9mm SMG, crisp 5.56 carbine, punchy 7.62 DMR, heavy .308 bolt-action sniper, 9mm pistol,
    /// fast knife slash, heavy fire axe cleave, crowbar swing/hit, footsteps, flashlight click,
    /// loot latch, bite crunch, extraction siren.
    /// </summary>
    public sealed class ZseProceduralAudio : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const int SfxPoolSize = 6;
        private const float BaseSfxSourceVolume = 0.72f;
        private const int FootstepBankSize = 6;
        private const int LandBankSize = 3;
        private const float WalkFootstepInterval = 0.52f;
        private const float SprintFootstepInterval = 0.34f;
        private const float CrouchFootstepInterval = 0.64f;
        private const float WalkFootstepVolume = 0.10f;
        private const float SprintFootstepVolume = 0.18f;
        private const float CrouchFootstepVolume = 0.055f;
        private const float WorldWalkFootstepVolume = 0.085f;
        private const float WorldSprintFootstepVolume = 0.15f;
        private const float WorldWalkFootstepMaxDist = 14f;
        private const float WorldSprintFootstepMaxDist = 22f;
        private const float JumpTakeoffVolume = 0.14f;
        private const float WorldJumpTakeoffVolume = 0.11f;
        private const float WorldJumpMaxDist = 14f;
        private const float LandBaseVolume = 0.22f;
        private const float WorldLandBaseVolume = 0.18f;
        private const float MinLandImpactSpeedMps = 1.5f;
        private const float ReferenceJumpLandSpeedMps = 6.43f;
        private const float WorldLandMinMaxDist = 14f;
        private const float WorldLandMaxMaxDist = 28f;
        private const float MinFootstepSpeedSq = 0.16f;
        private const int RemoteFootstepBaseEntityId = -200;
        private const int FallbackHowlerEntityId = -301;
        private const int FallbackBruiserEntityId = -302;
        private const int FallbackDoorKnockEntityId = -303;
        private const int FallbackBiteEntityId = -304;
        private const float RiotGearRattleMaxDist = 18f;
        private const float BodyFallMaxDist = 22f;

        private AudioSource[] _sfxPool;
        private int _sfxPoolIndex;
        private RaidGameCoordinator _coordinator;
        private PlayerCombatBridge _combat;
        private ThirdPersonCapsuleController _player;
        private CharacterController _playerController;
        private float _masterGain = 1.0f;
        private float _effectsGain = 1.0f;
        private float _ambientGain = 1.0f;
        private float _musicGain = 1.0f;
        private float _uiGain = 1.0f;
        private bool _muted;
        private bool _muteInBackground;
        private bool _hasExplicitAudioSettings;

        private AudioClip _clipGunshot;
        private AudioClip _clipGunshotSuppressed;
        private AudioClip _clipGunshotSmg9mm;
        private AudioClip _clipGunshotShotgun12g;
        private AudioClip _clipGunshotCarbine556;
        private AudioClip _clipGunshotDmrSks;
        private AudioClip _clipGunshotSniper308;
        private AudioClip _clipRaiderGunshot;
        private AudioClip _clipMeleeSwing;
        private AudioClip _clipMeleeHit;
        private AudioClip _clipKnifeSwing;
        private AudioClip _clipKnifeHit;
        private AudioClip _clipFireAxeSwing;
        private AudioClip _clipFireAxeHit;
        private AudioClip _clipWoodBatSwing;
        private AudioClip _clipWoodBatHit;
        private AudioClip _clipHeavyHammerSwing;
        private AudioClip _clipHeavyHammerHit;
        private AudioClip _clipKillConfirm;
        private AudioClip[] _clipFootsteps;
        private AudioClip _clipJumpTakeoff;
        private AudioClip[] _clipLands;
        private AudioClip _clipFlashlightClick;
        private AudioClip _clipFireModeClick;
        private AudioClip _clipLootPickup;
        private AudioClip _clipBite;
        private AudioClip _clipAlarmPulse;
        private AudioClip _clipReloadClick;
        private AudioClip _clipEmptyClick;
        private AudioClip _clipImpactFlesh;
        private AudioClip _clipImpactHeadshotCrunch;
        private AudioClip _clipImpactConcrete;
        private AudioClip _clipImpactMetal;
        private AudioClip _clipImpactWood;
        private AudioClip _clipImpactDirt;
        private AudioClip _clipMeleeImpactHard;
        private AudioClip _clipMeleeImpactMetal;
        private AudioClip _clipHowlerScream;
        private AudioClip _clipBruiserRoar;
        private AudioClip _clipDoorKnock;
        private AudioClip _clipRaiderReload;
        private AudioClip _clipRaiderCallout;
        private AudioClip _clipTripwireRattle;
        private AudioClip _clipChestUnlock;

        private float _footstepTimer;
        private int _lastFootstepIndex = -1;
        private bool _nextFootstepLeft;
        private int _lastWorldFootstepIndex = -1;
        private bool _nextWorldFootstepLeft;
        private int _lastLandIndex = -1;
        private int _lastWorldLandIndex = -1;
        private int _lastAlarmPulseCount;
        private float _clientAlarmTimer;
        private float _lastClientObservedHp = -1f;
        private RaidAuthorityNetworkState _cachedNetAuth;
        private ZseSpatialAudioPool _spatialPool;
        private ZseAmbientAndFoleyController _ambientAndFoley;
        private ZseAudioClipLibrary _clipLibrary;
        private ZombieAudioDirector _audioDirector;
        private ZombieAudioConfig _zombieAudioConfig;
        private readonly GroundSurfaceProbe _playerSurfaceProbe = new GroundSurfaceProbe();

        public string LastPlayedClipName { get; private set; } = string.Empty;
        public string LastPlayedImpactClipName { get; private set; } = string.Empty;
        public float LastPlayedVolume { get; private set; }
        public int FootstepClipCount => _clipFootsteps != null ? _clipFootsteps.Length : 0;
        public AudioClip JumpTakeoffClip => _clipJumpTakeoff;
        public int LandClipCount => _clipLands != null ? _clipLands.Length : 0;
        public AudioSource[] SfxPoolSourcesForTests => _sfxPool;
        public ZseSpatialAudioPool SpatialAudioPool
        {
            get
            {
                EnsureSpatialSystemsInitialized();
                return _spatialPool;
            }
        }
        public ZseAmbientAndFoleyController AmbientAndFoleyController
        {
            get
            {
                EnsureSpatialSystemsInitialized();
                return _ambientAndFoley;
            }
        }

        public AudioSource GetSfxPoolSource(int index)
        {
            if (_sfxPool == null || index < 0 || index >= _sfxPool.Length)
            {
                return null;
            }

            return _sfxPool[index];
        }
        public ZseAudioClipLibrary AudioClipLibrary
        {
            get
            {
                EnsureSpatialSystemsInitialized();
                return _clipLibrary;
            }
        }
        public ZombieAudioDirector AudioDirector
        {
            get
            {
                EnsureSpatialSystemsInitialized();
                return _audioDirector;
            }
        }

        public AudioClip GetFootstepClip(int index)
        {
            if (_clipFootsteps == null || index < 0 || index >= _clipFootsteps.Length)
            {
                return null;
            }

            return _clipFootsteps[index];
        }

        public AudioClip GetLandClip(int index)
        {
            if (_clipLands == null || index < 0 || index >= _clipLands.Length)
            {
                return null;
            }

            return _clipLands[index];
        }
        public float CurrentMasterGain => _masterGain;
        public float CurrentEffectsGain => _effectsGain;
        public float CurrentAmbientGain => _ambientGain;
        public float CurrentMusicGain => _musicGain;
        public float CurrentUiGain => _uiGain;
        public bool IsMuted => _muted;
        public bool MuteInBackground => _muteInBackground;

        public void ApplyAudioSettings(GameSettingsState settings)
        {
            AudioSettingsState audio = settings?.Audio;
            _hasExplicitAudioSettings = audio != null;
            _muted = audio != null && audio.Muted;
            _muteInBackground = audio != null && audio.MuteInBackground;
            _masterGain = audio != null ? audio.EffectiveMasterGain : 1.0f;
            _effectsGain = audio != null ? audio.EffectiveEffectsGain : 1.0f;
            _ambientGain = audio != null ? audio.EffectiveAmbientGain : 1.0f;
            _musicGain = audio != null ? audio.EffectiveMusicGain : 1.0f;
            _uiGain = audio != null ? audio.EffectiveUiGain : 1.0f;

            if (_sfxPool != null)
            {
                for (int i = 0; i < _sfxPool.Length; i++)
                {
                    if (_sfxPool[i] != null)
                    {
                        _sfxPool[i].volume = AudioMixerRoutingRules.ComputeSourceVolume(
                            BaseSfxSourceVolume,
                            _effectsGain,
                            _sfxPool[i].outputAudioMixerGroup != null);
                    }
                }
            }

            if (_spatialPool != null)
            {
                // Effects gain only: AudioListener.volume already applies Master/Mute/MuteInBackground.
                _spatialPool.SetEffectsGain(_effectsGain);
            }

            if (_ambientAndFoley != null)
            {
                _ambientAndFoley.ApplyAudioSettings(settings);
            }

            // Continuous procedural wind-noise ambience loop was removed (Issue #137);
            // keep _ambientGain tracked for OptionsModal & GameSettings parity.
        }

        public void RefreshMixerRouting(AudioMixer mixerOverride = null)
        {
            AudioMixerGroup effectsGroup = AudioSettingsApplier.ResolveMixerGroup(
                AudioMixerRoutingRules.EffectsGroupName,
                mixerOverride);

            if (_sfxPool != null)
            {
                bool isRouted = effectsGroup != null;
                for (int i = 0; i < _sfxPool.Length; i++)
                {
                    if (_sfxPool[i] != null)
                    {
                        _sfxPool[i].outputAudioMixerGroup = effectsGroup;
                        _sfxPool[i].volume = AudioMixerRoutingRules.ComputeSourceVolume(
                            BaseSfxSourceVolume,
                            _effectsGain,
                            isRouted);
                    }
                }
            }

            _spatialPool?.RefreshMixerRouting(mixerOverride);
            _ambientAndFoley?.RefreshMixerRouting(mixerOverride);
        }

        public void SetZombieAudioConfig(ZombieAudioConfig config)
        {
            _zombieAudioConfig = config ?? ZombieAudioConfig.Default();
            _audioDirector = new ZombieAudioDirector(_zombieAudioConfig);
            if (_spatialPool != null)
            {
                _spatialPool.StopAll();
                _spatialPool.BindDirector(_audioDirector);
                _spatialPool.SetEffectsGain(_effectsGain);
            }
            else
            {
                EnsureSpatialSystemsInitialized();
            }
        }

        public void EnsureSpatialSystemsInitialized()
        {
            if (_clipLibrary == null)
            {
                _clipLibrary = new ZseAudioClipLibrary();
            }

            if (_audioDirector == null)
            {
                _audioDirector = new ZombieAudioDirector(_zombieAudioConfig ?? ZombieAudioConfig.Default());
            }

            if (_spatialPool == null)
            {
                // Managed sibling GameObject (Option b) keeps ZseProceduralAudio's direct child AudioSource count at 6
                // while ensuring zero cross-scene leaks via cleanup in OnDestroy().
                var poolGo = new GameObject("ZSE_SpatialAudioPool");
                if (transform.parent != null)
                {
                    poolGo.transform.SetParent(transform.parent, worldPositionStays: false);
                }
                else if (gameObject.scene.IsValid() && poolGo.scene != gameObject.scene)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(poolGo, gameObject.scene);
                }

                _spatialPool = poolGo.AddComponent<ZseSpatialAudioPool>();
                _spatialPool.Initialize(_audioDirector, _effectsGain);
            }

            if (_ambientAndFoley == null)
            {
                // Managed sibling GameObject keeps ZseProceduralAudio's direct child AudioSource count at 6 (Issue #137)
                // while ensuring zero cross-scene leaks via cleanup in OnDestroy().
                var afGo = new GameObject("ZSE_AmbientAndFoleyController");
                if (transform.parent != null)
                {
                    afGo.transform.SetParent(transform.parent, worldPositionStays: false);
                }
                else if (gameObject.scene.IsValid() && afGo.scene != gameObject.scene)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(afGo, gameObject.scene);
                }

                _ambientAndFoley = afGo.AddComponent<ZseAmbientAndFoleyController>();
                ZseGameApp app = ZseGameApp.Instance;
                _ambientAndFoley.Initialize(
                    enableRaidAmbience: true,
                    enableSurvivalFoley: true,
                    initialSettings: app != null ? app.GameSettings : null,
                    mixerOverride: app != null ? app.MasterMixer : null);
            }
        }

        private void Awake()
        {
            AudioMixerGroup effectsGroup = AudioSettingsApplier.ResolveMixerGroup(AudioMixerRoutingRules.EffectsGroupName);
            bool isRouted = effectsGroup != null;
            _sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.outputAudioMixerGroup = effectsGroup;
                src.volume = AudioMixerRoutingRules.ComputeSourceVolume(BaseSfxSourceVolume, _effectsGain, isRouted);
                _sfxPool[i] = src;
            }

            BuildAllClips();
            EnsureSpatialSystemsInitialized();
        }

        private void Start()
        {
            RefreshMixerRouting();
        }

        private void OnEnable()
        {
            _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            _combat = FindAnyObjectByType<PlayerCombatBridge>();
            _player = FindAnyObjectByType<ThirdPersonCapsuleController>();
            _playerController = _player != null ? _player.GetComponent<CharacterController>() : null;

            if (_combat != null)
            {
                _combat.AttackResolved -= HandleAttackResolved;
                _combat.AttackResolved += HandleAttackResolved;
                _combat.FireModeChanged -= HandleFireModeChanged;
                _combat.FireModeChanged += HandleFireModeChanged;
            }

            if (_coordinator != null)
            {
                _coordinator.PlayerBitten += HandlePlayerBitten;
            }

            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
                app.SettingsChanged += HandleGameSettingsChanged;
                ApplyAudioSettings(app.GameSettings);
            }
            else
            {
                ApplyAudioSettings(null);
            }
        }

        private void OnDisable()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
            }

            if (_combat != null)
            {
                _combat.AttackResolved -= HandleAttackResolved;
                _combat.FireModeChanged -= HandleFireModeChanged;
            }

            if (_coordinator != null)
            {
                _coordinator.PlayerBitten -= HandlePlayerBitten;
            }

            if (_spatialPool != null)
            {
                _spatialPool.StopAll();
            }

            if (_ambientAndFoley != null)
            {
                _ambientAndFoley.StopAll();
            }
        }

        private void OnDestroy()
        {
            if (_spatialPool != null)
            {
                Destroy(_spatialPool.gameObject);
                _spatialPool = null;
            }

            if (_ambientAndFoley != null)
            {
                Destroy(_ambientAndFoley.gameObject);
                _ambientAndFoley = null;
            }

            DestroyClip(ref _clipGunshot);
            DestroyClip(ref _clipGunshotSuppressed);
            DestroyClip(ref _clipGunshotSmg9mm);
            DestroyClip(ref _clipGunshotShotgun12g);
            DestroyClip(ref _clipGunshotCarbine556);
            DestroyClip(ref _clipGunshotDmrSks);
            DestroyClip(ref _clipGunshotSniper308);
            DestroyClip(ref _clipRaiderGunshot);
            DestroyClip(ref _clipMeleeSwing);
            DestroyClip(ref _clipMeleeHit);
            DestroyClip(ref _clipKnifeSwing);
            DestroyClip(ref _clipKnifeHit);
            DestroyClip(ref _clipFireAxeSwing);
            DestroyClip(ref _clipFireAxeHit);
            DestroyClip(ref _clipWoodBatSwing);
            DestroyClip(ref _clipWoodBatHit);
            DestroyClip(ref _clipHeavyHammerSwing);
            DestroyClip(ref _clipHeavyHammerHit);
            DestroyClip(ref _clipKillConfirm);
            if (_clipFootsteps != null)
            {
                for (int i = 0; i < _clipFootsteps.Length; i++)
                {
                    DestroyClip(ref _clipFootsteps[i]);
                }

                _clipFootsteps = null;
            }
            DestroyClip(ref _clipJumpTakeoff);
            if (_clipLands != null)
            {
                for (int i = 0; i < _clipLands.Length; i++)
                {
                    DestroyClip(ref _clipLands[i]);
                }

                _clipLands = null;
            }
            DestroyClip(ref _clipFlashlightClick);
            DestroyClip(ref _clipFireModeClick);
            DestroyClip(ref _clipLootPickup);
            DestroyClip(ref _clipBite);
            DestroyClip(ref _clipAlarmPulse);
            DestroyClip(ref _clipReloadClick);
            DestroyClip(ref _clipEmptyClick);
            DestroyClip(ref _clipImpactFlesh);
            DestroyClip(ref _clipImpactHeadshotCrunch);
            DestroyClip(ref _clipImpactConcrete);
            DestroyClip(ref _clipImpactMetal);
            DestroyClip(ref _clipImpactWood);
            DestroyClip(ref _clipImpactDirt);
            DestroyClip(ref _clipMeleeImpactHard);
            DestroyClip(ref _clipMeleeImpactMetal);
            DestroyClip(ref _clipHowlerScream);
            DestroyClip(ref _clipBruiserRoar);
            DestroyClip(ref _clipDoorKnock);
            DestroyClip(ref _clipRaiderReload);
            DestroyClip(ref _clipRaiderCallout);
            DestroyClip(ref _clipTripwireRattle);
            DestroyClip(ref _clipChestUnlock);
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null)
            {
                Destroy(clip);
                clip = null;
            }
        }

        private void Update()
        {
            double nowSec = Time.timeAsDouble;
            _audioDirector?.Tick(nowSec);
            _spatialPool?.Tick(nowSec);

            if (Application.isBatchMode)
            {
                return;
            }

            // BUG-064: Lazy re-bind in case ZseProceduralAudio.OnEnable() ran before Coordinator/Player/Combat init on Co-op Clients
            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
                if (_coordinator != null)
                {
                    _coordinator.PlayerBitten -= HandlePlayerBitten;
                    _coordinator.PlayerBitten += HandlePlayerBitten;
                }
            }

            if (_combat == null)
            {
                _combat = _coordinator != null && _coordinator.CombatBridge != null
                    ? _coordinator.CombatBridge
                    : FindAnyObjectByType<PlayerCombatBridge>();
                if (_combat != null)
                {
                    _combat.AttackResolved -= HandleAttackResolved;
                    _combat.AttackResolved += HandleAttackResolved;
                    _combat.FireModeChanged -= HandleFireModeChanged;
                    _combat.FireModeChanged += HandleFireModeChanged;
                }
            }

            if (_player == null)
            {
                _player = _coordinator != null && _coordinator.PlayerController != null
                    ? _coordinator.PlayerController
                    : FindAnyObjectByType<ThirdPersonCapsuleController>();
                _playerController = _player != null ? _player.GetComponent<CharacterController>() : null;
            }

            if (_coordinator == null)
            {
                return;
            }

            bool isClientActiveInRaid = !_coordinator.IsAuthority &&
                                        (_coordinator.HasAppliedClientRaidInit || _coordinator.CurrentPhase == GameLoopPhase.InRaid);
            bool inRaid = _coordinator.CurrentPhase == GameLoopPhase.InRaid || isClientActiveInRaid;
            if (!inRaid)
            {
                _lastAlarmPulseCount = 0;
                _clientAlarmTimer = 0f;
                _lastClientObservedHp = -1f;
                return;
            }

            // BUG-064 + Issue #35: Only restore AudioListener.volume if user settings did not explicitly silence audio.
            if (AudioListener.pause)
            {
                AudioListener.pause = false;
            }
            bool intentionallySilent = _muted || (_muteInBackground && !Application.isFocused) || (_hasExplicitAudioSettings && _masterGain <= 0.001f);
            if (!intentionallySilent && AudioListener.volume <= 0.001f)
            {
                AudioListener.volume = _hasExplicitAudioSettings ? _masterGain : 1f;
            }

            bool hasMoveInput = _player != null && _player.enabled && _player.CurrentMoveInput.sqrMagnitude > 0.04f;
            bool canPlayFootstep = hasMoveInput && _player.CameraLifeState == PlayerLifeState.Alive && Time.deltaTime > 0f;
            if (canPlayFootstep)
            {
                if (_playerController == null)
                {
                    _playerController = _player.GetComponent<CharacterController>();
                }

                if (_playerController != null)
                {
                    Vector3 vel = _playerController.velocity;
                    float horizSpeedSq = (vel.x * vel.x) + (vel.z * vel.z);
                    canPlayFootstep = _playerController.enabled && _playerController.isGrounded && horizSpeedSq > MinFootstepSpeedSq;
                }
            }

            if (canPlayFootstep)
            {
                _footstepTimer -= Time.deltaTime;
                if (_footstepTimer <= 0f)
                {
                    bool isCrouching = _player.IsCrouching;
                    bool isSprinting = !isCrouching && _player.IsSprinting;
                    _footstepTimer = isSprinting
                        ? SprintFootstepInterval
                        : (isCrouching ? CrouchFootstepInterval : WalkFootstepInterval);
                    float baseVolume = isSprinting
                        ? SprintFootstepVolume
                        : (isCrouching ? CrouchFootstepVolume : WalkFootstepVolume);
                    AudioClip stepClip = SelectLocalPlayerFootstepClip(isSprinting, isCrouching, nowSec, out float lrGain, out float lrPitch);
                    PlayOneShotSafe(stepClip, baseVolume * lrGain, lrPitch);
                }
            }
            else
            {
                _footstepTimer = 0.12f;
            }

            if (_coordinator.IsAuthority)
            {
                if (_coordinator.Extraction != null && _coordinator.Extraction.AlarmPulsesEmitted > _lastAlarmPulseCount)
                {
                    _lastAlarmPulseCount = _coordinator.Extraction.AlarmPulsesEmitted;
                    PlayExtractionAlarmPulse();
                }
            }
            else
            {
                // BUG-064: Replicate Loud-Exfil siren & damage/bite audio on Co-op Clients from ParticipantSnapshot
                if (_cachedNetAuth == null) _cachedNetAuth = _coordinator.GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                    _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
                {
                    if (snap.Extracting == 2)
                    {
                        _clientAlarmTimer -= Time.deltaTime;
                        if (_clientAlarmTimer <= 0f)
                        {
                            _clientAlarmTimer = 2.6f;
                            PlayExtractionAlarmPulse();
                        }
                    }
                    else
                    {
                        _clientAlarmTimer = 0f;
                    }

                    if (_lastClientObservedHp >= 0f && snap.Health < _lastClientObservedHp - 0.5f)
                    {
                        PlayOneShotSafe(_clipBite, 0.58f, UnityEngine.Random.Range(0.92f, 1.06f));
                    }
                    _lastClientObservedHp = snap.Health;
                }
            }
        }

        public void PlayUiClick()
        {
            ZseAmbientAndFoleyController af = AmbientAndFoleyController;
            if (af != null && af.PlayUiClick())
            {
                LastPlayedClipName = af.LastPlayedUiClipName;
                LastPlayedVolume = af.LastPlayedUiVolume;
                return;
            }

            if (_clipFlashlightClick == null)
            {
                return;
            }

            bool isRouted = _sfxPool != null && _sfxPool.Length > 0 && _sfxPool[0] != null && _sfxPool[0].outputAudioMixerGroup != null;
            float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(0.36f, _uiGain, isRouted);
            LastPlayedClipName = _clipFlashlightClick.name;
            LastPlayedVolume = computedVol;

            if (_sfxPool == null || _sfxPool.Length == 0 || Application.isBatchMode)
            {
                return;
            }

            AudioSource src = _sfxPool[_sfxPoolIndex];
            _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;
            if (src == null)
            {
                return;
            }

            src.pitch = 1.08f;
            src.PlayOneShot(_clipFlashlightClick, 0.36f);
        }

        public void PlayUiConfirm()
        {
            ZseAmbientAndFoleyController af = AmbientAndFoleyController;
            if (af != null && af.PlayUiConfirm())
            {
                LastPlayedClipName = af.LastPlayedUiClipName;
                LastPlayedVolume = af.LastPlayedUiVolume;
            }
        }

        public void PlayUiError()
        {
            ZseAmbientAndFoleyController af = AmbientAndFoleyController;
            if (af != null && af.PlayUiError())
            {
                LastPlayedClipName = af.LastPlayedUiClipName;
                LastPlayedVolume = af.LastPlayedUiVolume;
            }
        }

        public void PlayFlashlightClick() => PlayOneShotSafe(_clipFlashlightClick, 0.45f, 1.0f);
        public void PlayFireModeClick() => PlayOneShotSafe(_clipFireModeClick, 0.42f, 1.0f);
        public void PlayLootPickup() => PlayOneShotSafe(_clipLootPickup, 0.50f, 1.0f);
        public void PlayReloadClick() => PlayOneShotSafe(_clipReloadClick, 0.52f, 1.0f);
        public void PlayEmptyClick() => PlayOneShotSafe(_clipEmptyClick, 0.46f, 1.0f);
        public void PlayExtractionAlarmPulse() => PlayOneShotSafe(_clipAlarmPulse, 0.58f, 1.0f);
        public void PlayRaiderGunshot() => PlayOneShotSafe(_clipRaiderGunshot, 0.58f, UnityEngine.Random.Range(0.92f, 1.06f));
        public void PlayRaiderMelee() => PlayOneShotSafe(_clipMeleeSwing, 0.42f, UnityEngine.Random.Range(0.88f, 1.04f));

        public void PlayRaiderGunshot(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 70f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipRaiderGunshot, 0.58f * atten, UnityEngine.Random.Range(0.92f, 1.06f));
            }
        }

        public void PlayRaiderMelee(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 24f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipMeleeSwing, 0.42f * atten, UnityEngine.Random.Range(0.88f, 1.04f));
            }
        }

        public void PlayRaiderReload(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 28f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipRaiderReload, 0.56f * atten, UnityEngine.Random.Range(0.95f, 1.05f));
            }
        }

        public void PlayRaiderCallout(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 45f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipRaiderCallout, 0.64f * atten, UnityEngine.Random.Range(0.94f, 1.06f));
            }
        }

        public void PlayTripwireRattle(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 55f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipTripwireRattle, 0.78f * atten, UnityEngine.Random.Range(0.95f, 1.05f));
            }
        }

        public void PlayChestUnlock(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 24f);
            if (atten > 0.02f)
            {
                PlayOneShotSafe(_clipChestUnlock, 0.68f * atten, UnityEngine.Random.Range(0.96f, 1.04f));
            }
        }

        public void PlayWorldFirearmShot(string weaponId, bool isSuppressed, Vector3 worldPos)
        {
            float maxDist = isSuppressed ? 34f : 75f;
            float atten = ComputeWorldAttenuation(worldPos, maxDist);
            if (atten <= 0.02f) return;

            AudioClip clip = SelectFirearmClip(weaponId, isSuppressed, out float baseVol);
            PlayOneShotSafe(clip, baseVol * atten * 0.85f, UnityEngine.Random.Range(0.95f, 1.05f));
        }

        public void PlayWorldMeleeSwing(string weaponId, Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 24f);
            if (atten <= 0.02f) return;

            AudioClip clip = SelectMeleeClip(weaponId, hitTarget: false, out float baseVol);
            PlayOneShotSafe(clip, baseVol * atten * 0.85f, UnityEngine.Random.Range(0.94f, 1.06f));
        }

        public void PlayWorldBite(Vector3 worldPos)
        {
            float atten = ComputeWorldAttenuation(worldPos, 22f);
            if (atten <= 0.02f) return;

            EnsureSpatialSystemsInitialized();
            float baseVol = 0.60f;
            float pitch = UnityEngine.Random.Range(0.90f, 1.08f);
            if (_clipBite != null)
            {
                LastPlayedClipName = _clipBite.name;
                LastPlayedVolume = baseVol * atten * _effectsGain;
                _spatialPool.PlayOverlay(FallbackBiteEntityId, _clipBite, worldPos, baseVol, pitch, 22f, Time.timeAsDouble);
            }
        }

        public void PlayWorldFootstep(Vector3 worldPos, bool isSprinting)
        {
            float maxDist = isSprinting ? WorldSprintFootstepMaxDist : WorldWalkFootstepMaxDist;
            float atten = ComputeWorldAttenuation(worldPos, maxDist);
            if (atten <= 0.02f) return;

            EnsureSpatialSystemsInitialized();
            float baseVolume = isSprinting ? WorldSprintFootstepVolume : WorldWalkFootstepVolume;
            bool isLeft = _nextWorldFootstepLeft;
            AudioClip proceduralClip = SelectNextFootstepClip(ref _lastWorldFootstepIndex, ref _nextWorldFootstepLeft, out float lrGain, out float lrPitch);

            // Preserve procedural clip telemetry for FootstepAudioPlayModeTests regression parity.
            if (proceduralClip != null)
            {
                LastPlayedClipName = proceduralClip.name;
                LastPlayedVolume = baseVolume * lrGain * atten * _effectsGain;
            }

            CombatSurfaceType surface = GroundSurfaceProbe.SampleSurfaceImmediate(worldPos, null);
            FootstepGaitProfile profile = isSprinting ? FootstepGaitProfile.PlayerSprint : FootstepGaitProfile.PlayerWalk;
            int entityId = RemoteFootstepBaseEntityId - (Mathf.Abs(Mathf.RoundToInt(worldPos.x * 2f) * 31 + Mathf.RoundToInt(worldPos.z * 2f)) % 64);
            bool played3D = PlayWorldFootstep3D(entityId, profile, surface, worldPos, isCharging: false, isLeftFoot: isLeft, volumeScale: 1f, ignoredRoot: null);
            if (!played3D && proceduralClip != null)
            {
                PlayOneShotSafe(proceduralClip, baseVolume * lrGain * atten, lrPitch);
            }
        }

        public bool PlayWorldZombieVocal(
            int entityId,
            EnemyArchetype archetype,
            ZombieVocalKind kind,
            Vector3 worldPos,
            bool isNight,
            float volumeScale = 1f,
            Transform ignoredRoot = null)
        {
            EnsureSpatialSystemsInitialized();
            AudioClip[] clips = _clipLibrary.GetZombieVocalClips(archetype, kind);
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            float distanceMeters = Vector3.Distance(ResolveListenerPosition(), worldPos);
            float estimatedDuration = ComputeMaxClipLength(clips, 0.9f);
            double nowSec = Time.timeAsDouble;

            VocalPlayDecision decision = _audioDirector.TryAcquireVocal(
                entityId,
                archetype,
                kind,
                distanceMeters,
                isNight,
                nowSec,
                clips.Length,
                estimatedDuration);
            if (!decision.Allowed || decision.VariantIndex < 0 || decision.VariantIndex >= clips.Length)
            {
                return false;
            }

            AudioClip clip = clips[decision.VariantIndex];
            if (clip == null)
            {
                _audioDirector.ReleaseVocalSlot(decision.VoiceSlot);
                return false;
            }

            float baseVolume = GetZombieVocalBaseVolume(kind) * decision.Gain * Mathf.Max(0f, volumeScale);
            bool started = _spatialPool.PlayVocal(
                decision.VoiceSlot,
                entityId,
                clip,
                worldPos,
                baseVolume,
                decision.Pitch,
                decision.MaxDistance,
                nowSec,
                decision.EstimatedDurationSec,
                ignoredRoot);
            if (!started)
            {
                _audioDirector.ReleaseVocalSlot(decision.VoiceSlot);
                return false;
            }

            LastPlayedClipName = clip.name;
            LastPlayedVolume = baseVolume * _spatialPool.LastOcclusionVolumeFactor * _effectsGain;
            return true;
        }

        public bool PlayWorldFootstep3D(
            int entityId,
            FootstepGaitProfile profile,
            CombatSurfaceType surface,
            Vector3 worldPos,
            bool isCharging = false,
            bool isLeftFoot = true,
            float volumeScale = 1f,
            Transform ignoredRoot = null)
        {
            EnsureSpatialSystemsInitialized();
            CombatSurfaceType normalizedSurface = (surface == CombatSurfaceType.None || surface == CombatSurfaceType.Flesh)
                ? CombatSurfaceType.ConcreteAsphalt
                : surface;
            AudioClip[] clips = _clipLibrary.GetFootstepClips(normalizedSurface, profile);
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            float distanceMeters = Vector3.Distance(ResolveListenerPosition(), worldPos);
            float estimatedDuration = ComputeMaxClipLength(clips, 0.30f);
            double nowSec = Time.timeAsDouble;

            FootstepPlayDecision decision = _audioDirector.TryAcquireFootstep(
                entityId,
                profile,
                distanceMeters,
                isCharging,
                isLeftFoot,
                nowSec,
                clips.Length,
                estimatedDuration);
            if (!decision.Allowed || decision.VariantIndex < 0 || decision.VariantIndex >= clips.Length)
            {
                return false;
            }

            AudioClip clip = clips[decision.VariantIndex];
            if (clip == null)
            {
                _audioDirector.ReleaseFootstepSlot(decision.VoiceSlot);
                return false;
            }

            float pitch = decision.Pitch;
            if (profile == FootstepGaitProfile.PlayerCrouch || profile == FootstepGaitProfile.HowlerLight)
            {
                pitch *= 0.90f;
            }
            else if (profile == FootstepGaitProfile.BruiserStomp)
            {
                pitch *= isCharging ? 0.92f : 0.86f;
            }

            float baseVolume = GetFootstepBaseVolume(profile, isCharging) * decision.Gain * Mathf.Max(0f, volumeScale);
            bool started = _spatialPool.PlayFootstep(
                decision.VoiceSlot,
                entityId,
                clip,
                normalizedSurface,
                worldPos,
                baseVolume,
                pitch,
                decision.MaxDistance,
                nowSec,
                estimatedDuration,
                ignoredRoot);
            if (!started)
            {
                _audioDirector.ReleaseFootstepSlot(decision.VoiceSlot);
                return false;
            }

            return true;
        }

        public bool PlayWorldRiotGearRattle(int entityId, Vector3 worldPos, Transform ignoredRoot = null)
        {
            EnsureSpatialSystemsInitialized();
            AudioClip[] clips = _clipLibrary.RiotGearRattleClips;
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            float dist = Vector3.Distance(ResolveListenerPosition(), worldPos);
            if (dist > RiotGearRattleMaxDist)
            {
                return false;
            }

            int streamKey = 0x31000000 | (entityId & 0xFFFF);
            int idx = _audioDirector.PickNextVariant(streamKey, clips.Length);
            if (idx < 0 || idx >= clips.Length || clips[idx] == null)
            {
                return false;
            }

            return _spatialPool.PlayOverlay(
                entityId,
                clips[idx],
                worldPos,
                0.24f,
                UnityEngine.Random.Range(0.95f, 1.05f),
                RiotGearRattleMaxDist,
                Time.timeAsDouble,
                ignoredRoot);
        }

        public bool PlayWorldBodyFall(int entityId, Vector3 worldPos, Transform ignoredRoot = null)
        {
            EnsureSpatialSystemsInitialized();
            AudioClip[] clips = _clipLibrary.BodyFallClips;
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            float dist = Vector3.Distance(ResolveListenerPosition(), worldPos);
            if (dist > BodyFallMaxDist)
            {
                return false;
            }

            int streamKey = 0x32000000 | (entityId & 0xFFFF);
            int idx = _audioDirector.PickNextVariant(streamKey, clips.Length);
            if (idx < 0 || idx >= clips.Length || clips[idx] == null)
            {
                return false;
            }

            return _spatialPool.PlayOverlay(
                entityId,
                clips[idx],
                worldPos,
                0.44f,
                UnityEngine.Random.Range(0.94f, 1.04f),
                BodyFallMaxDist,
                Time.timeAsDouble,
                ignoredRoot);
        }

        public void NotifyEntityRemoved(int entityId)
        {
            _audioDirector?.NotifyEntityRemoved(entityId);
            _spatialPool?.NotifyEntityRemoved(entityId);
        }

        public Vector3 ResolveListenerPosition()
        {
            if (_spatialPool != null)
            {
                return _spatialPool.ResolveListenerPosition();
            }

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                return mainCam.transform.position;
            }

            if (_player != null)
            {
                return _player.transform.position;
            }

            return transform.position;
        }

        private AudioClip SelectLocalPlayerFootstepClip(bool isSprinting, bool isCrouching, double nowSec, out float gainMultiplier, out float pitchMultiplier)
        {
            bool isLeft = _nextFootstepLeft;
            _nextFootstepLeft = !_nextFootstepLeft;

            EnsureSpatialSystemsInitialized();
            CombatSurfaceType surface = _playerSurfaceProbe.SampleSurface(_player.transform.position, _player.transform, nowSec);
            FootstepGaitProfile profile = isSprinting
                ? FootstepGaitProfile.PlayerSprint
                : (isCrouching ? FootstepGaitProfile.PlayerCrouch : FootstepGaitProfile.PlayerWalk);

            AudioClip[] clips = _clipLibrary.GetFootstepClips(surface, profile);
            if (clips != null && clips.Length > 0)
            {
                int streamKey = 0x10000000 | (((int)surface & 0xFF) << 8) | ((int)profile & 0xFF);
                int idx = _audioDirector.PickNextVariant(streamKey, clips.Length);
                if (idx >= 0 && idx < clips.Length && clips[idx] != null)
                {
                    ZombieAudioConfig cfg = _audioDirector.Config;
                    gainMultiplier = isLeft ? cfg.LrLeftGain : cfg.LrRightGain;
                    float basePitch = isLeft ? cfg.LrLeftPitch : cfg.LrRightPitch;
                    if (isCrouching)
                    {
                        basePitch *= 0.90f;
                    }

                    pitchMultiplier = Mathf.Clamp(basePitch * UnityEngine.Random.Range(0.97f, 1.03f), 0.84f, 1.06f);
                    return clips[idx];
                }
            }

            // Fallback to procedural footsteps if WAV bank is unavailable.
            bool savedLeft = isLeft;
            return SelectNextFootstepClip(ref _lastFootstepIndex, ref savedLeft, out gainMultiplier, out pitchMultiplier);
        }

        private static float ComputeMaxClipLength(AudioClip[] clips, float fallback)
        {
            float maxLen = 0f;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && clips[i].length > maxLen)
                {
                    maxLen = clips[i].length;
                }
            }

            return maxLen > 0.05f ? maxLen : fallback;
        }

        private static float GetZombieVocalBaseVolume(ZombieVocalKind kind)
        {
            switch (kind)
            {
                case ZombieVocalKind.Idle: return 0.36f;
                case ZombieVocalKind.Feeder: return 0.34f;
                case ZombieVocalKind.DoorKnock: return 0.48f;
                case ZombieVocalKind.Investigate: return 0.42f;
                case ZombieVocalKind.Chase: return 0.50f;
                case ZombieVocalKind.Aggro: return 0.62f;
                case ZombieVocalKind.Attack: return 0.64f;
                case ZombieVocalKind.Pain: return 0.56f;
                case ZombieVocalKind.Death: return 0.60f;
                case ZombieVocalKind.SleeperWake: return 0.64f;
                case ZombieVocalKind.HowlerWindup: return 0.58f;
                case ZombieVocalKind.HowlerScream: return 0.86f;
                case ZombieVocalKind.BruiserRoar: return 0.82f;
                default: return 0.40f;
            }
        }

        private static float GetFootstepBaseVolume(FootstepGaitProfile profile, bool isCharging)
        {
            switch (profile)
            {
                case FootstepGaitProfile.PlayerCrouch:
                case FootstepGaitProfile.HowlerLight:
                    return 0.11f;
                case FootstepGaitProfile.PlayerWalk:
                case FootstepGaitProfile.RaiderBoot:
                    return 0.22f;
                case FootstepGaitProfile.WalkerShuffle:
                    return 0.20f;
                case FootstepGaitProfile.CrawlerScrape:
                    return 0.24f;
                case FootstepGaitProfile.PlayerSprint:
                case FootstepGaitProfile.RunnerSprint:
                    return 0.30f;
                case FootstepGaitProfile.RiotBoot:
                    return 0.34f;
                case FootstepGaitProfile.BruiserStomp:
                    return isCharging ? 0.56f : 0.44f;
                default:
                    return 0.22f;
            }
        }

        public void PlayJumpTakeoff()
        {
            if (_clipJumpTakeoff == null) return;
            PlayOneShotSafe(_clipJumpTakeoff, JumpTakeoffVolume, UnityEngine.Random.Range(0.95f, 1.05f));
        }

        public void PlayWorldJumpTakeoff(Vector3 worldPos)
        {
            if (_clipJumpTakeoff == null) return;
            float atten = ComputeWorldAttenuation(worldPos, WorldJumpMaxDist);
            if (atten <= 0.02f) return;

            PlayOneShotSafe(_clipJumpTakeoff, WorldJumpTakeoffVolume * atten, UnityEngine.Random.Range(0.94f, 1.06f));
        }

        public void PlayLand(float impactSpeedMps)
        {
            float scale = ComputeLandVolumeScale(impactSpeedMps);
            if (scale <= 0f) return;

            AudioClip landClip = SelectNextLandClip(ref _lastLandIndex, impactSpeedMps, out float pitch);
            PlayOneShotSafe(landClip, LandBaseVolume * scale, pitch);
        }

        public void PlayWorldLand(Vector3 worldPos, float impactSpeedMps)
        {
            float scale = ComputeLandVolumeScale(impactSpeedMps);
            if (scale <= 0f) return;

            float maxDist = Mathf.Lerp(
                WorldLandMinMaxDist,
                WorldLandMaxMaxDist,
                Mathf.Clamp01((impactSpeedMps - MinLandImpactSpeedMps) / 10f));
            float atten = ComputeWorldAttenuation(worldPos, maxDist);
            if (atten <= 0.02f) return;

            AudioClip landClip = SelectNextLandClip(ref _lastWorldLandIndex, impactSpeedMps, out float pitch);
            PlayOneShotSafe(landClip, WorldLandBaseVolume * scale * atten, pitch);
        }

        private static float ComputeLandVolumeScale(float impactSpeedMps)
        {
            if (float.IsNaN(impactSpeedMps) || float.IsInfinity(impactSpeedMps) || impactSpeedMps < MinLandImpactSpeedMps)
            {
                return 0f;
            }

            // Gentle at ~2-3 m/s (~0.31-0.47x), 1.00x at normal jump landing (~6.43 m/s), capped at 1.85x for deep falls.
            return Mathf.Clamp(impactSpeedMps / ReferenceJumpLandSpeedMps, 0.24f, 1.85f);
        }

        private AudioClip SelectNextLandClip(ref int lastIndex, float impactSpeedMps, out float pitchMultiplier)
        {
            float speedNorm = Mathf.Clamp01((impactSpeedMps - MinLandImpactSpeedMps) / 10f);
            float basePitch = Mathf.Lerp(1.06f, 0.88f, speedNorm);
            pitchMultiplier = Mathf.Clamp(basePitch * UnityEngine.Random.Range(0.96f, 1.04f), 0.82f, 1.12f);

            if (_clipLands == null || _clipLands.Length == 0)
            {
                return null;
            }

            int count = _clipLands.Length;
            int nextIndex;
            if (count == 1)
            {
                nextIndex = 0;
            }
            else if (lastIndex < 0 || lastIndex >= count)
            {
                nextIndex = UnityEngine.Random.Range(0, count);
            }
            else
            {
                nextIndex = (lastIndex + UnityEngine.Random.Range(1, count)) % count;
            }

            lastIndex = nextIndex;
            return _clipLands[nextIndex];
        }

        private AudioClip SelectNextFootstepClip(ref int lastIndex, ref bool isLeftFoot, out float gainMultiplier, out float pitchMultiplier)
        {
            gainMultiplier = isLeftFoot ? 0.96f : 1.04f;
            float basePitch = isLeftFoot ? 0.97f : 1.02f;
            pitchMultiplier = Mathf.Clamp(basePitch * UnityEngine.Random.Range(0.97f, 1.03f), 0.94f, 1.05f);
            isLeftFoot = !isLeftFoot;

            if (_clipFootsteps == null || _clipFootsteps.Length == 0)
            {
                return null;
            }

            int count = _clipFootsteps.Length;
            int nextIndex;
            if (count == 1)
            {
                nextIndex = 0;
            }
            else if (lastIndex < 0 || lastIndex >= count)
            {
                nextIndex = UnityEngine.Random.Range(0, count);
            }
            else
            {
                nextIndex = (lastIndex + UnityEngine.Random.Range(1, count)) % count;
            }

            lastIndex = nextIndex;
            return _clipFootsteps[nextIndex];
        }

        public void PlayWorldHowlerScream(Vector3 worldPos)
        {
            EnsureSpatialSystemsInitialized();
            if (_clipLibrary.HasAnyLoadedClips)
            {
                bool isNight = _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
                PlayWorldZombieVocal(FallbackHowlerEntityId, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, worldPos, isNight);
                return;
            }

            float atten = ComputeWorldAttenuation(worldPos, 85f);
            if (atten <= 0.02f || _clipHowlerScream == null) return;

            LastPlayedClipName = _clipHowlerScream.name;
            LastPlayedVolume = 0.78f * atten * _effectsGain;
            _spatialPool.PlayOverlay(FallbackHowlerEntityId, _clipHowlerScream, worldPos, 0.78f, UnityEngine.Random.Range(0.95f, 1.05f), 85f, Time.timeAsDouble);
        }

        public void PlayWorldBruiserRoar(Vector3 worldPos)
        {
            EnsureSpatialSystemsInitialized();
            if (_clipLibrary.HasAnyLoadedClips)
            {
                bool isNight = _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
                PlayWorldZombieVocal(FallbackBruiserEntityId, EnemyArchetype.Bruiser, ZombieVocalKind.BruiserRoar, worldPos, isNight);
                return;
            }

            float atten = ComputeWorldAttenuation(worldPos, 52f);
            if (atten <= 0.02f || _clipBruiserRoar == null) return;

            LastPlayedClipName = _clipBruiserRoar.name;
            LastPlayedVolume = 0.72f * atten * _effectsGain;
            _spatialPool.PlayOverlay(FallbackBruiserEntityId, _clipBruiserRoar, worldPos, 0.72f, UnityEngine.Random.Range(0.92f, 1.04f), 52f, Time.timeAsDouble);
        }

        public void PlayWorldDoorKnock(Vector3 worldPos)
        {
            EnsureSpatialSystemsInitialized();
            if (_clipLibrary.HasAnyLoadedClips)
            {
                bool isNight = _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
                PlayWorldZombieVocal(FallbackDoorKnockEntityId, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, worldPos, isNight);
                return;
            }

            float atten = ComputeWorldAttenuation(worldPos, 35f);
            if (atten <= 0.02f || _clipDoorKnock == null) return;

            LastPlayedClipName = _clipDoorKnock.name;
            LastPlayedVolume = 0.56f * atten * _effectsGain;
            _spatialPool.PlayOverlay(FallbackDoorKnockEntityId, _clipDoorKnock, worldPos, 0.56f, UnityEngine.Random.Range(0.90f, 1.08f), 35f, Time.timeAsDouble);
        }

        public void PlayCombatImpact(CombatSurfaceType surface, CombatHitZone hitZone, bool isMelee, bool isKill)
        {
            if (surface == CombatSurfaceType.None && hitZone != CombatHitZone.Head)
            {
                return;
            }

            AudioClip clip = SelectCombatImpactClip(surface, hitZone, isMelee, isKill, out float vol, out float pitch);
            if (clip != null)
            {
                LastPlayedImpactClipName = clip.name;
            }
            PlayOneShotSafe(clip, vol, pitch);
        }

        public void PlayWorldCombatImpact(CombatSurfaceType surface, CombatHitZone hitZone, bool isMelee, Vector3 worldPos)
        {
            if (surface == CombatSurfaceType.None && hitZone != CombatHitZone.Head)
            {
                return;
            }

            float atten = ComputeWorldAttenuation(worldPos, 48f);
            if (atten <= 0.02f)
            {
                return;
            }

            AudioClip clip = SelectCombatImpactClip(surface, hitZone, isMelee, isKill: false, out float vol, out float pitch);
            if (clip != null)
            {
                LastPlayedImpactClipName = clip.name;
            }
            PlayOneShotSafe(clip, vol * atten, pitch);
        }

        private AudioClip SelectCombatImpactClip(
            CombatSurfaceType surface,
            CombatHitZone hitZone,
            bool isMelee,
            bool isKill,
            out float volume,
            out float pitch)
        {
            pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            if (surface == CombatSurfaceType.Flesh || surface == CombatSurfaceType.None)
            {
                if (hitZone == CombatHitZone.Head)
                {
                    volume = isKill ? 0.88f : 0.78f;
                    pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                    return _clipImpactHeadshotCrunch;
                }

                volume = isMelee ? 0.58f : 0.50f;
                return _clipImpactFlesh;
            }

            if (isMelee)
            {
                switch (surface)
                {
                    case CombatSurfaceType.Metal:
                        volume = 0.62f;
                        return _clipMeleeImpactMetal;
                    case CombatSurfaceType.Wood:
                        volume = 0.58f;
                        return _clipImpactWood;
                    case CombatSurfaceType.DirtFoliage:
                        volume = 0.48f;
                        return _clipImpactDirt;
                    default:
                        volume = 0.60f;
                        return _clipMeleeImpactHard;
                }
            }

            switch (surface)
            {
                case CombatSurfaceType.Metal:
                    volume = 0.54f;
                    return _clipImpactMetal;
                case CombatSurfaceType.Wood:
                    volume = 0.50f;
                    return _clipImpactWood;
                case CombatSurfaceType.DirtFoliage:
                    volume = 0.44f;
                    return _clipImpactDirt;
                default:
                    volume = 0.48f;
                    return _clipImpactConcrete;
            }
        }

        private float ComputeWorldAttenuation(Vector3 worldPos, float maxDistance)
        {
            Vector3 listenerPos;
            if (_spatialPool != null && _spatialPool.HasListenerOverride)
            {
                listenerPos = _spatialPool.ResolveListenerPosition();
            }
            else
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    listenerPos = mainCam.transform.position;
                }
                else if (_player != null)
                {
                    listenerPos = _player.transform.position;
                }
                else
                {
                    return 0.75f;
                }
            }

            float dist = Vector3.Distance(listenerPos, worldPos);
            if (dist <= 4.0f) return 1.0f;
            if (dist >= maxDistance) return 0f;
            float t = 1f - ((dist - 4.0f) / Mathf.Max(1f, maxDistance - 4.0f));
            return Mathf.Clamp01(t * t);
        }

        public AudioClip SelectFirearmClip(string weaponId, bool isSuppressed, out float volume)
        {
            if (isSuppressed)
            {
                volume = 0.38f;
                return _clipGunshotSuppressed;
            }

            switch (weaponId)
            {
                case "gun_shotgun_12g":
                    volume = 0.92f;
                    return _clipGunshotShotgun12g;
                case "gun_smg_9mm":
                    volume = 0.68f;
                    return _clipGunshotSmg9mm;
                case "gun_carbine_556":
                    volume = 0.84f;
                    return _clipGunshotCarbine556;
                case "gun_dmr_sks":
                    volume = 0.88f;
                    return _clipGunshotDmrSks;
                case "gun_sniper_308":
                    volume = 0.96f;
                    return _clipGunshotSniper308;
                default:
                    volume = 0.78f;
                    return _clipGunshot;
            }
        }

        public AudioClip SelectMeleeClip(string weaponId, bool hitTarget, out float volume)
        {
            switch (weaponId)
            {
                case "melee_combat_knife":
                    volume = hitTarget ? 0.58f : 0.36f;
                    return hitTarget ? _clipKnifeHit : _clipKnifeSwing;
                case "melee_machete":
                    volume = hitTarget ? 0.68f : 0.44f;
                    return hitTarget ? _clipKnifeHit : _clipKnifeSwing;
                case "melee_police_baton":
                    volume = hitTarget ? 0.62f : 0.40f;
                    return hitTarget ? _clipMeleeHit : _clipMeleeSwing;
                case "melee_pipe_wrench":
                    volume = hitTarget ? 0.78f : 0.52f;
                    return hitTarget ? _clipMeleeHit : _clipMeleeSwing;
                case "melee_baseball_bat":
                    volume = hitTarget ? 0.76f : 0.50f;
                    return hitTarget ? _clipWoodBatHit : _clipWoodBatSwing;
                case "melee_fire_axe":
                    volume = hitTarget ? 0.84f : 0.56f;
                    return hitTarget ? _clipFireAxeHit : _clipFireAxeSwing;
                case "melee_sledgehammer":
                    volume = hitTarget ? 0.90f : 0.60f;
                    return hitTarget ? _clipHeavyHammerHit : _clipHeavyHammerSwing;
                default:
                    volume = hitTarget ? 0.72f : 0.48f;
                    return hitTarget ? _clipMeleeHit : _clipMeleeSwing;
            }
        }

        private void HandleFireModeChanged(WeaponFireMode mode)
        {
            PlayFireModeClick();
        }

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            if (!result.Succeeded)
            {
                return;
            }

            if (result.WeaponSlot == ActiveWeaponSlot.Firearm)
            {
                WeaponStatsSnapshot stats = _combat != null ? _combat.ActiveFirearmStats : default;
                AudioClip clip = SelectFirearmClip(stats.WeaponId, stats.IsSuppressed, out float vol);
                float pitch = stats.IsSuppressed
                    ? UnityEngine.Random.Range(0.96f, 1.04f)
                    : UnityEngine.Random.Range(0.95f, 1.05f);
                PlayOneShotSafe(clip, vol, pitch);
            }
            else
            {
                WeaponStatsSnapshot stats = _combat != null ? _combat.ActiveMeleeStats : default;
                AudioClip clip = SelectMeleeClip(stats.WeaponId, hitTarget, out float vol);
                PlayOneShotSafe(clip, vol, UnityEngine.Random.Range(0.94f, 1.06f));
            }

            if (killedTarget)
            {
                PlayOneShotSafe(_clipKillConfirm, 0.42f, 1.0f);
            }
        }

        private void HandleGameSettingsChanged(GameSettingsState settings)
        {
            ApplyAudioSettings(settings);
        }

        private void HandlePlayerBitten(float chance, EnemyArchetype source)
        {
            PlayOneShotSafe(_clipBite, 0.76f, source == EnemyArchetype.Runner ? 1.15f : 0.92f);
        }

        private void PlayOneShotSafe(AudioClip clip, float volume, float pitch)
        {
            if (clip == null)
            {
                return;
            }

            bool isRouted = _sfxPool != null && _sfxPool.Length > 0 && _sfxPool[0] != null && _sfxPool[0].outputAudioMixerGroup != null;
            LastPlayedClipName = clip.name;
            LastPlayedVolume = AudioMixerRoutingRules.ComputeSourceVolume(volume, _effectsGain, isRouted);

            if (_sfxPool == null || _sfxPool.Length == 0 || Application.isBatchMode)
            {
                return;
            }

            AudioSource src = _sfxPool[_sfxPoolIndex];
            _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;
            if (src == null)
            {
                return;
            }

            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
        }

        private void BuildAllClips()
        {
            _clipGunshot = SynthClip("ZSE_Gunshot9mm", 0.36f, (t, rng) =>
            {
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 28f);
                float thump = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(175f, 48f, Mathf.Min(1f, t * 9f))) * Mathf.Exp(-t * 18f);
                float tail = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f * Mathf.Exp(-t * 7.5f);
                return Mathf.Clamp((crack * 0.72f + thump * 0.65f + tail) * 0.9f, -1f, 1f);
            });

            // Muted suppressed pffft: tight baffled air-puff + crisp mechanical bolt click, zero booming tail
            _clipGunshotSuppressed = SynthClip("ZSE_GunshotSuppressed", 0.14f, (t, rng) =>
            {
                float puff = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.42f * Mathf.Exp(-t * 42f);
                float bolt = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(520f, 180f, Mathf.Min(1f, t * 22f))) * 0.28f * Mathf.Exp(-t * 48f);
                return Mathf.Clamp(puff + bolt, -0.75f, 0.75f);
            });

            // Snappy 9mm SMG: tighter, higher-pitch rapid bark
            _clipGunshotSmg9mm = SynthClip("ZSE_GunshotSmg9mm", 0.24f, (t, rng) =>
            {
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 36f);
                float punch = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(230f, 75f, Mathf.Min(1f, t * 14f))) * Mathf.Exp(-t * 24f);
                float tail = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.16f * Mathf.Exp(-t * 12f);
                return Mathf.Clamp((snap * 0.68f + punch * 0.58f + tail) * 0.88f, -1f, 1f);
            });

            // Booming 12G Shotgun: deep sub-bass chest thump + wide heavy blast tail
            _clipGunshotShotgun12g = SynthClip("ZSE_GunshotShotgun12g", 0.54f, (t, rng) =>
            {
                float blast = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 15f);
                float boom = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(145f, 34f, Mathf.Min(1f, t * 6.5f))) * Mathf.Exp(-t * 9.5f);
                float tail = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.34f * Mathf.Exp(-t * 4.8f);
                return Mathf.Clamp((blast * 0.78f + boom * 0.85f + tail), -1f, 1f);
            });

            // Crisp 5.56 Carbine: sharp supersonic rifle crack + tight mid-punch
            _clipGunshotCarbine556 = SynthClip("ZSE_GunshotCarbine556", 0.38f, (t, rng) =>
            {
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 24f);
                float supersonic = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(420f, 110f, Mathf.Min(1f, t * 18f))) * 0.55f * Mathf.Exp(-t * 26f);
                float thump = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(190f, 52f, Mathf.Min(1f, t * 10f))) * 0.55f * Mathf.Exp(-t * 16f);
                float tail = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f * Mathf.Exp(-t * 7.0f);
                return Mathf.Clamp((crack * 0.75f + supersonic + thump + tail) * 0.94f, -1f, 1f);
            });

            // Punchy 7.62x39 DMR (SKS): deeper mid-low rifle bark + dry metallic receiver ring
            _clipGunshotDmrSks = SynthClip("ZSE_GunshotDmrSks", 0.48f, (t, rng) =>
            {
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 21f);
                float midLowPunch = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(210f, 42f, Mathf.Min(1f, t * 9f))) * 0.76f * Mathf.Exp(-t * 13f);
                float bark = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(330f, 95f, Mathf.Min(1f, t * 15f))) * 0.42f * Mathf.Exp(-t * 22f);
                float metalRing = (Mathf.Sin(t * 2f * Mathf.PI * 1180f) * 0.14f + Mathf.Sin(t * 2f * Mathf.PI * 760f) * 0.10f) * Mathf.Exp(-t * 26f);
                float tail = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.26f * Mathf.Exp(-t * 6.2f);
                return Mathf.Clamp((crack * 0.78f + midLowPunch + bark + metalRing + tail) * 0.95f, -1f, 1f);
            });

            // Heavy .308 Win bolt-action sniper (AWP): thunderous sub-bass crack + distinct metallic bolt cycle ("klack-klack" ~0.42-0.62s)
            _clipGunshotSniper308 = SynthClip("ZSE_GunshotSniper308", 0.78f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float blast = noise * Mathf.Exp(-t * 14f);
                float subBass = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(155f, 28f, Mathf.Min(1f, t * 6.5f))) * 0.92f * Mathf.Exp(-t * 8.2f);
                float crack = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(460f, 98f, Mathf.Min(1f, t * 16f))) * 0.58f * Mathf.Exp(-t * 17f);
                float tail = noise * 0.34f * Mathf.Exp(-t * 4.4f);

                float boltCycle = 0f;
                if (t >= 0.42f)
                {
                    float dtOpen = t - 0.42f;
                    float openMetal = (Mathf.Sin(dtOpen * 2f * Mathf.PI * 1320f) * 0.32f + Mathf.Sin(dtOpen * 2f * Mathf.PI * 860f) * 0.24f) * Mathf.Exp(-dtOpen * 68f);
                    float openSlide = noise * 0.30f * Mathf.Exp(-dtOpen * 52f);
                    boltCycle += openMetal + openSlide;
                }

                if (t >= 0.56f)
                {
                    float dtLock = t - 0.56f;
                    float lockMetal = (Mathf.Sin(dtLock * 2f * Mathf.PI * 1680f) * 0.36f + Mathf.Sin(dtLock * 2f * Mathf.PI * 980f) * 0.22f) * Mathf.Exp(-dtLock * 74f);
                    float lockSnap = noise * 0.26f * Mathf.Exp(-dtLock * 62f);
                    boltCycle += lockMetal + lockSnap;
                }

                return Mathf.Clamp((blast * 0.82f + subBass + crack + tail) * 0.96f + boltCycle, -1f, 1f);
            });

            _clipRaiderGunshot = SynthClip("ZSE_RaiderGunshot", 0.32f, (t, rng) =>
            {
                float crack = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 24f);
                float punch = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(150f, 52f, Mathf.Min(1f, t * 8f))) * Mathf.Exp(-t * 16f);
                return Mathf.Clamp((crack * 0.55f + punch * 0.55f), -1f, 1f);
            });

            _clipMeleeSwing = SynthClip("ZSE_CrowbarSwing", 0.22f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.22f) * Mathf.PI);
                float whoosh = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f * env;
                float low = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(260f, 110f, t / 0.22f)) * 0.25f * env;
                return Mathf.Clamp(whoosh + low, -1f, 1f);
            });

            _clipMeleeHit = SynthClip("ZSE_CrowbarHit", 0.24f, (t, rng) =>
            {
                float impact = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(210f, 55f, Mathf.Min(1f, t * 14f))) * Mathf.Exp(-t * 20f);
                float metallic = Mathf.Sin(t * 2f * Mathf.PI * 820f) * 0.24f * Mathf.Exp(-t * 26f);
                float crunch = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.55f * Mathf.Exp(-t * 32f);
                return Mathf.Clamp(impact * 0.8f + metallic + crunch, -1f, 1f);
            });

            // Fast Combat Knife slash/stab
            _clipKnifeSwing = SynthClip("ZSE_KnifeSwing", 0.13f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.13f) * Mathf.PI);
                float air = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.36f * env;
                float shing = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(920f, 480f, t / 0.13f)) * 0.14f * env;
                return Mathf.Clamp(air + shing, -1f, 1f);
            });

            _clipKnifeHit = SynthClip("ZSE_KnifeHit", 0.15f, (t, rng) =>
            {
                float slice = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.52f * Mathf.Exp(-t * 38f);
                float ping = Mathf.Sin(t * 2f * Mathf.PI * 1180f) * 0.20f * Mathf.Exp(-t * 32f);
                return Mathf.Clamp(slice + ping, -1f, 1f);
            });

            // Heavy Fire Axe cleave & impact
            _clipFireAxeSwing = SynthClip("ZSE_FireAxeSwing", 0.34f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.34f) * Mathf.PI);
                float heavyWhoosh = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.54f * env;
                float lowAir = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(175f, 68f, t / 0.34f)) * 0.36f * env;
                return Mathf.Clamp(heavyWhoosh + lowAir, -1f, 1f);
            });

            _clipFireAxeHit = SynthClip("ZSE_FireAxeHit", 0.30f, (t, rng) =>
            {
                float thud = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(150f, 38f, Mathf.Min(1f, t * 11f))) * Mathf.Exp(-t * 14f);
                float chop = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.65f * Mathf.Exp(-t * 24f);
                return Mathf.Clamp(thud * 0.90f + chop, -1f, 1f);
            });

            // Resonant hardwood baseball bat swing & crack
            _clipWoodBatSwing = SynthClip("ZSE_WoodBatSwing", 0.24f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.24f) * Mathf.PI);
                float whoosh = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.44f * env;
                float midAir = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(290f, 125f, t / 0.24f)) * 0.26f * env;
                return Mathf.Clamp(whoosh + midAir, -1f, 1f);
            });

            _clipWoodBatHit = SynthClip("ZSE_WoodBatHit", 0.20f, (t, rng) =>
            {
                float crack = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(480f, 170f, Mathf.Min(1f, t * 18f))) * 0.68f * Mathf.Exp(-t * 24f);
                float knock = Mathf.Sin(t * 2f * Mathf.PI * 310f) * 0.34f * Mathf.Exp(-t * 19f);
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.46f * Mathf.Exp(-t * 38f);
                return Mathf.Clamp(crack + knock + snap, -1f, 1f);
            });

            // Deep heavy sledgehammer swing & low-end impact
            _clipHeavyHammerSwing = SynthClip("ZSE_SledgeSwing", 0.40f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.40f) * Mathf.PI);
                float air = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.56f * env;
                float rumble = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(135f, 52f, t / 0.40f)) * 0.42f * env;
                return Mathf.Clamp(air + rumble, -1f, 1f);
            });

            _clipHeavyHammerHit = SynthClip("ZSE_SledgeHit", 0.36f, (t, rng) =>
            {
                float boom = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(118f, 30f, Mathf.Min(1f, t * 8f))) * Mathf.Exp(-t * 10.5f);
                float crunch = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.62f * Mathf.Exp(-t * 20f);
                return Mathf.Clamp(boom * 0.95f + crunch, -1f, 1f);
            });

            _clipKillConfirm = SynthClip("ZSE_KillThud", 0.16f, (t, _) =>
            {
                return Mathf.Sin(t * 2f * Mathf.PI * 130f) * 0.5f * Mathf.Exp(-t * 22f);
            });

            _clipFootsteps = new AudioClip[FootstepBankSize];
            for (int i = 0; i < FootstepBankSize; i++)
            {
                _clipFootsteps[i] = SynthFootstepVariant($"ZSE_Footstep_{i + 1:00}", 9001 + (i * 137), i);
            }

            _clipJumpTakeoff = SynthJumpTakeoff("ZSE_JumpTakeoff", 12071);
            _clipLands = new AudioClip[LandBankSize];
            for (int i = 0; i < LandBankSize; i++)
            {
                _clipLands[i] = SynthLandVariant($"ZSE_Land_{i + 1:00}", 14081 + (i * 193), i);
            }

            _clipFlashlightClick = SynthClip("ZSE_FlashlightClick", 0.06f, (t, rng) =>
            {
                float click = Mathf.Sin(t * 2f * Mathf.PI * 1850f) * Mathf.Exp(-t * 110f);
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f * Mathf.Exp(-t * 95f);
                return Mathf.Clamp(click * 0.55f + snap, -1f, 1f);
            });

            // Short crisp mechanical fire-mode selector lever click
            _clipFireModeClick = SynthClip("ZSE_FireModeClick", 0.048f, (t, rng) =>
            {
                float notch = Mathf.Sin(t * 2f * Mathf.PI * 1450f) * 0.55f * Mathf.Exp(-t * 130f);
                float latch = t > 0.016f
                    ? (Mathf.Sin((t - 0.016f) * 2f * Mathf.PI * 2550f) * 0.50f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f) * Mathf.Exp(-(t - 0.016f) * 145f)
                    : 0f;
                return Mathf.Clamp((notch + latch) * 0.85f, -1f, 1f);
            });

            _clipLootPickup = SynthClip("ZSE_LootLatch", 0.18f, (t, _) =>
            {
                float a = Mathf.Sin(t * 2f * Mathf.PI * 520f) * Mathf.Exp(-t * 24f);
                float b = t > 0.055f ? Mathf.Sin((t - 0.055f) * 2f * Mathf.PI * 780f) * Mathf.Exp(-(t - 0.055f) * 20f) : 0f;
                return Mathf.Clamp((a + b) * 0.45f, -1f, 1f);
            });

            _clipBite = SynthClip("ZSE_ZombieBite", 0.32f, (t, rng) =>
            {
                float growl = Mathf.Sin(t * 2f * Mathf.PI * (92f + 22f * Mathf.Sin(t * 45f))) * Mathf.Exp(-t * 7f);
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.65f * Mathf.Exp(-t * 16f);
                return Mathf.Clamp((growl * 0.6f + snap * 0.6f), -1f, 1f);
            });

            _clipAlarmPulse = SynthClip("ZSE_ExfilSiren", 0.65f, (t, _) =>
            {
                float freq = Mathf.Lerp(440f, 720f, Mathf.Sin(Mathf.Clamp01(t / 0.65f) * Mathf.PI));
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.65f) * Mathf.PI);
                float saw = (2f * ((t * freq) % 1f) - 1f) * 0.32f;
                float sine = Mathf.Sin(t * 2f * Mathf.PI * freq) * 0.45f;
                return Mathf.Clamp((saw + sine) * env, -1f, 1f);
            });

            _clipReloadClick = SynthClip("ZSE_ReloadSlide", 0.20f, (t, rng) =>
            {
                float magClick = Mathf.Sin(t * 2f * Mathf.PI * 640f) * Mathf.Exp(-t * 42f);
                float slideRack = t > 0.085f
                    ? (Mathf.Sin((t - 0.085f) * 2f * Mathf.PI * 1120f) * 0.55f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f) * Mathf.Exp(-(t - 0.085f) * 34f)
                    : 0f;
                return Mathf.Clamp((magClick * 0.50f + slideRack) * 0.72f, -1f, 1f);
            });

            _clipEmptyClick = SynthClip("ZSE_DryFireClick", 0.055f, (t, rng) =>
            {
                float pin = Mathf.Sin(t * 2f * Mathf.PI * 2250f) * Mathf.Exp(-t * 125f);
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f * Mathf.Exp(-t * 110f);
                return Mathf.Clamp((pin * 0.62f + snap) * 0.7f, -1f, 1f);
            });

            // Dull organic flesh hit thud + brief wet transient
            _clipImpactFlesh = SynthClip("ZSE_ImpactFlesh", 0.14f, (t, rng) =>
            {
                float thud = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(145f, 44f, Mathf.Min(1f, t * 14f))) * 0.72f * Mathf.Exp(-t * 28f);
                float wet = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.48f * Mathf.Exp(-t * 42f);
                float slap = Mathf.Sin(t * 2f * Mathf.PI * 380f) * 0.22f * Mathf.Exp(-t * 58f);
                return Mathf.Clamp(thud + wet + slap, -1f, 1f);
            });

            // Crisp, unmistakable headshot crunch: bony crack transient + high snap + punchy sub-thump
            _clipImpactHeadshotCrunch = SynthClip("ZSE_ImpactHeadshotCrunch", 0.19f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float crack = noise * 0.85f * Mathf.Exp(-t * 38f);
                float boneSnap = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(1480f, 320f, Mathf.Min(1f, t * 24f))) * 0.62f * Mathf.Exp(-t * 42f);
                float secondCrack = t >= 0.022f
                    ? (noise * 0.55f + Mathf.Sin((t - 0.022f) * 2f * Mathf.PI * 980f) * 0.45f) * Mathf.Exp(-(t - 0.022f) * 52f)
                    : 0f;
                float helmetThump = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(210f, 52f, Mathf.Min(1f, t * 16f))) * 0.68f * Mathf.Exp(-t * 22f);
                return Mathf.Clamp((crack + boneSnap + secondCrack + helmetThump) * 0.92f, -1f, 1f);
            });

            // Dry stone/concrete clack + fine crumbling grit tail
            _clipImpactConcrete = SynthClip("ZSE_ImpactConcrete", 0.16f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float clack = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(920f, 260f, Mathf.Min(1f, t * 28f))) * 0.48f * Mathf.Exp(-t * 58f);
                float grit = noise * 0.52f * Mathf.Exp(-t * 28f);
                float dustTail = noise * 0.18f * Mathf.Exp(-t * 14f);
                return Mathf.Clamp(clack + grit + dustTail, -1f, 1f);
            });

            // Metallic ping + brief descending ricochet chirp
            _clipImpactMetal = SynthClip("ZSE_ImpactMetal", 0.24f, (t, rng) =>
            {
                float ping = (Mathf.Sin(t * 2f * Mathf.PI * 2450f) * 0.42f + Mathf.Sin(t * 2f * Mathf.PI * 3620f) * 0.24f) * Mathf.Exp(-t * 22f);
                float chirpFreq = Mathf.Lerp(2900f, 1080f, Mathf.Clamp01(t / 0.16f));
                float ricochet = Mathf.Sin(t * 2f * Mathf.PI * chirpFreq) * 0.34f * Mathf.Exp(-t * 18f);
                float strike = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.44f * Mathf.Exp(-t * 72f);
                return Mathf.Clamp((ping + ricochet + strike) * 0.88f, -1f, 1f);
            });

            // Hollow wood knock + sharp splinter snap
            _clipImpactWood = SynthClip("ZSE_ImpactWood", 0.16f, (t, rng) =>
            {
                float knock = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(430f, 165f, Mathf.Min(1f, t * 22f))) * 0.62f * Mathf.Exp(-t * 32f);
                float hollow = Mathf.Sin(t * 2f * Mathf.PI * 285f) * 0.34f * Mathf.Exp(-t * 24f);
                float splinter = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.48f * Mathf.Exp(-t * 48f);
                return Mathf.Clamp(knock + hollow + splinter, -1f, 1f);
            });

            // Muffled soft dirt/earth thud
            _clipImpactDirt = SynthClip("ZSE_ImpactDirt", 0.14f, (t, rng) =>
            {
                float thud = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(115f, 38f, Mathf.Min(1f, t * 15f))) * 0.66f * Mathf.Exp(-t * 30f);
                float soil = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.38f * Mathf.Exp(-t * 36f);
                return Mathf.Clamp(thud + soil, -1f, 1f);
            });

            // Heavy blunt melee strike against concrete/wall
            _clipMeleeImpactHard = SynthClip("ZSE_MeleeImpactHard", 0.20f, (t, rng) =>
            {
                float boom = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(190f, 52f, Mathf.Min(1f, t * 16f))) * 0.78f * Mathf.Exp(-t * 22f);
                float stone = Mathf.Sin(t * 2f * Mathf.PI * 740f) * 0.30f * Mathf.Exp(-t * 46f);
                float crunch = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.56f * Mathf.Exp(-t * 34f);
                return Mathf.Clamp(boom + stone + crunch, -1f, 1f);
            });

            // Dull resonant metallic clang on melee wall/metal bounce
            _clipMeleeImpactMetal = SynthClip("ZSE_MeleeImpactMetal", 0.30f, (t, rng) =>
            {
                float clang1 = Mathf.Sin(t * 2f * Mathf.PI * 520f) * 0.48f * Mathf.Exp(-t * 14f);
                float clang2 = Mathf.Sin(t * 2f * Mathf.PI * 1190f) * 0.36f * Mathf.Exp(-t * 18f);
                float clang3 = Mathf.Sin(t * 2f * Mathf.PI * 1840f) * 0.20f * Mathf.Exp(-t * 26f);
                float strike = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.42f * Mathf.Exp(-t * 62f);
                return Mathf.Clamp((clang1 + clang2 + clang3 + strike) * 0.88f, -1f, 1f);
            });

            // Shrill FM-modulated Howler screech (phase-continuous 620 Hz -> 1480 Hz sweep + raspy noise)
            _clipHowlerScream = SynthClip("ZSE_HowlerScream", 0.95f, (t, rng) =>
            {
                float norm = Mathf.Clamp01(t / 0.95f);
                float env = Mathf.Min(1f, t / 0.055f) * Mathf.Exp(-Mathf.Max(0f, t - 0.30f) * 2.4f);
                float basePhase = 2f * Mathf.PI * ((620f * t) + (452.63f * t * t));
                float fmIndex = (1.6f + (1.4f * norm)) * Mathf.Sin(t * 2f * Mathf.PI * (34f + (18f * norm)));
                float screech = Mathf.Sin(basePhase + fmIndex) * 0.56f;
                float harmonic = Mathf.Sin((basePhase * 1.49f) + (fmIndex * 0.6f)) * 0.30f;
                float rasp = (float)(rng.NextDouble() * 2.0 - 1.0) * (0.32f + (0.18f * norm));
                return Mathf.Clamp((screech + harmonic + rasp) * env * 0.88f, -1f, 1f);
            });

            // Deep Bruiser charge roar (phase-continuous 95 Hz -> 62 Hz chest growl + sub-bass)
            _clipBruiserRoar = SynthClip("ZSE_BruiserRoar", 0.75f, (t, rng) =>
            {
                float env = Mathf.Min(1f, t / 0.075f) * Mathf.Exp(-Mathf.Max(0f, t - 0.26f) * 3.0f);
                float chestPhase = 2f * Mathf.PI * ((95f * t) - (22f * t * t));
                float growlMod = 0.65f + (0.35f * Mathf.Sin(t * 2f * Mathf.PI * 24f));
                float sub = Mathf.Sin(chestPhase * 0.5f) * 0.58f;
                float chest = Mathf.Sin(chestPhase) * 0.62f * growlMod;
                float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.40f;
                return Mathf.Clamp((sub + chest + grit) * env * 0.92f, -1f, 1f);
            });

            // Two dull hollow wood/door knocks (~140 Hz)
            _clipDoorKnock = SynthClip("ZSE_DoorKnock", 0.32f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float k1 = (Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(148f, 92f, Mathf.Min(1f, t * 22f))) * 0.78f +
                            Mathf.Sin(t * 2f * Mathf.PI * 245f) * 0.26f +
                            noise * 0.35f) * Mathf.Exp(-t * 34f);
                float k2 = 0f;
                if (t >= 0.17f)
                {
                    float dt2 = t - 0.17f;
                    k2 = (Mathf.Sin(dt2 * 2f * Mathf.PI * Mathf.Lerp(140f, 88f, Mathf.Min(1f, dt2 * 22f))) * 0.74f +
                          Mathf.Sin(dt2 * 2f * Mathf.PI * 232f) * 0.24f +
                          noise * 0.32f) * Mathf.Exp(-dt2 * 36f);
                }
                return Mathf.Clamp((k1 + k2) * 0.90f, -1f, 1f);
            });

            // Raider magazine swap + charging handle rack
            _clipRaiderReload = SynthClip("ZSE_RaiderReload", 0.55f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float magOut = (Mathf.Sin(t * 2f * Mathf.PI * 520f) * 0.45f + noise * 0.25f) * Mathf.Exp(-t * 36f);
                float magIn = t >= 0.20f
                    ? (Mathf.Sin((t - 0.20f) * 2f * Mathf.PI * 760f) * 0.55f + noise * 0.30f) * Mathf.Exp(-(t - 0.20f) * 34f)
                    : 0f;
                float rackBack = t >= 0.36f
                    ? (Mathf.Sin((t - 0.36f) * 2f * Mathf.PI * 1240f) * 0.42f + noise * 0.38f) * Mathf.Exp(-(t - 0.36f) * 30f)
                    : 0f;
                float rackSnap = t >= 0.46f
                    ? (Mathf.Sin((t - 0.46f) * 2f * Mathf.PI * 1620f) * 0.48f + noise * 0.32f) * Mathf.Exp(-(t - 0.46f) * 44f)
                    : 0f;
                return Mathf.Clamp((magOut + magIn + rackBack + rackSnap) * 0.85f, -1f, 1f);
            });

            // Sharp tactical radio squelch + urgent bark cadence for Raider squad callouts
            _clipRaiderCallout = SynthClip("ZSE_RaiderCallout", 0.42f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float squelch = t < 0.045f
                    ? (Mathf.Sin(t * 2f * Mathf.PI * 1880f) * 0.28f + noise * 0.34f) * Mathf.Exp(-t * 50f)
                    : 0f;
                float barkEnv = t >= 0.04f && t < 0.34f
                    ? Mathf.Sin(((t - 0.04f) / 0.30f) * Mathf.PI)
                    : 0f;
                float f0 = Mathf.Lerp(210f, 340f, Mathf.Clamp01((t - 0.04f) / 0.14f)) - (Mathf.Max(0f, t - 0.18f) * 420f);
                float bark = (Mathf.Sin(t * 2f * Mathf.PI * Mathf.Max(140f, f0)) * 0.50f +
                              Mathf.Sin(t * 2f * Mathf.PI * Mathf.Max(280f, f0 * 2.02f)) * 0.26f +
                              noise * 0.22f) * barkEnv;
                float tailSquelch = t >= 0.35f
                    ? noise * 0.28f * Mathf.Exp(-(t - 0.35f) * 58f)
                    : 0f;
                return Mathf.Clamp((squelch + bark + tailSquelch) * 0.88f, -1f, 1f);
            });

            // Clattering tin-can tripwire alarm (multiple bright metallic rings + wire twang)
            _clipTripwireRattle = SynthClip("ZSE_TripwireRattle", 0.68f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float twang = Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(420f, 260f, Mathf.Min(1f, t * 5f))) * 0.32f * Mathf.Exp(-t * 9f);
                float sum = twang;
                float t0 = 0.00f;
                float t1 = 0.07f;
                float t2 = 0.16f;
                float t3 = 0.27f;
                float t4 = 0.41f;
                if (t >= t0) { float d = t - t0; sum += (Mathf.Sin(d * 2f * Mathf.PI * 1680f) * 0.45f + Mathf.Sin(d * 2f * Mathf.PI * 2940f) * 0.26f + noise * 0.30f) * Mathf.Exp(-d * 18f); }
                if (t >= t1) { float d = t - t1; sum += (Mathf.Sin(d * 2f * Mathf.PI * 2120f) * 0.48f + Mathf.Sin(d * 2f * Mathf.PI * 3480f) * 0.25f + noise * 0.24f) * Mathf.Exp(-d * 20f); }
                if (t >= t2) { float d = t - t2; sum += (Mathf.Sin(d * 2f * Mathf.PI * 1490f) * 0.42f + Mathf.Sin(d * 2f * Mathf.PI * 2650f) * 0.24f + noise * 0.22f) * Mathf.Exp(-d * 16f); }
                if (t >= t3) { float d = t - t3; sum += (Mathf.Sin(d * 2f * Mathf.PI * 2380f) * 0.34f + Mathf.Sin(d * 2f * Mathf.PI * 3810f) * 0.20f) * Mathf.Exp(-d * 17f); }
                if (t >= t4) { float d = t - t4; sum += (Mathf.Sin(d * 2f * Mathf.PI * 1840f) * 0.28f + Mathf.Sin(d * 2f * Mathf.PI * 3090f) * 0.18f) * Mathf.Exp(-d * 15f); }
                return Mathf.Clamp(sum * 0.72f, -1f, 1f);
            });

            // Heavy steel padlock release + chest latch clunk
            _clipChestUnlock = SynthClip("ZSE_ChestUnlock", 0.48f, (t, rng) =>
            {
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float keyTurn = (Mathf.Sin(t * 2f * Mathf.PI * 1380f) * 0.34f + noise * 0.22f) * Mathf.Exp(-t * 44f);
                float shacklePop = t >= 0.11f
                    ? (Mathf.Sin((t - 0.11f) * 2f * Mathf.PI * 2140f) * 0.50f + Mathf.Sin((t - 0.11f) * 2f * Mathf.PI * 920f) * 0.35f + noise * 0.32f) * Mathf.Exp(-(t - 0.11f) * 28f)
                    : 0f;
                float heavyLid = t >= 0.24f
                    ? (Mathf.Sin((t - 0.24f) * 2f * Mathf.PI * Mathf.Lerp(185f, 74f, Mathf.Min(1f, (t - 0.24f) * 8f))) * 0.62f + noise * 0.28f) * Mathf.Exp(-(t - 0.24f) * 14f)
                    : 0f;
                return Mathf.Clamp((keyTurn + shacklePop + heavyLid) * 0.90f, -1f, 1f);
            });
        }

        private static AudioClip SynthJumpTakeoff(string name, int seed)
        {
            float dt = 1f / SampleRate;
            const float duration = 0.115f;
            int count = Mathf.Max(64, Mathf.RoundToInt(duration * SampleRate));
            float[] samples = new float[count];
            var rng = new System.Random(seed);

            const float attackDuration = 0.008f;
            const float fadeOutDuration = 0.028f;
            float alphaLp = 1f - Mathf.Exp((-2f * Mathf.PI * 820f) / SampleRate);
            float rcHp = 1f / (2f * Mathf.PI * 140f);
            float alphaHp = rcHp / (rcHp + dt);

            float pushPhase = 0f;
            float hpState = 0f;
            float prevWhite = 0f;
            float lp1 = 0f;
            float lp2 = 0f;
            float peak = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i * dt;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Band-limited scuff/cloth lift: removes sub-rumble and harsh hiss.
                hpState = alphaHp * (hpState + white - prevWhite);
                prevWhite = white;
                lp1 += alphaLp * (hpState - lp1);
                lp2 += alphaLp * (lp1 - lp2);

                // Subtle upward-lifting muffled push-off thump (~68 Hz -> ~118 Hz).
                float sweepT = Mathf.Clamp01(t / 0.068f);
                float instFreq = Mathf.Lerp(68f, 118f, sweepT);
                pushPhase += 2f * Mathf.PI * instFreq * dt;
                float pushTone = Mathf.Sin(pushPhase) * Mathf.Exp(-t * 38f) * 0.28f;
                float scuff = lp2 * Mathf.Exp(-t * 32f) * 1.45f;

                float attackEnv = 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(t / attackDuration)));
                float remaining = duration - t;
                float releaseEnv = remaining < fadeOutDuration
                    ? 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(remaining / fadeOutDuration)))
                    : 1f;

                float val = (pushTone + scuff) * attackEnv * releaseEnv;
                val = (float)Math.Tanh(val * 1.1f);
                samples[i] = val;

                float absVal = Mathf.Abs(val);
                if (absVal > peak)
                {
                    peak = absVal;
                }
            }

            const float targetPeak = 0.34f;
            float scale = peak > 0.00001f ? (targetPeak / peak) : 0f;
            for (int i = 0; i < count; i++)
            {
                samples[i] *= scale;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip SynthLandVariant(string name, int seed, int variantIndex)
        {
            float dt = 1f / SampleRate;
            float duration = 0.148f + (variantIndex * 0.008f);
            int count = Mathf.Max(64, Mathf.RoundToInt(duration * SampleRate));
            float[] samples = new float[count];
            var rng = new System.Random(seed);

            const float attackDuration = 0.0045f;
            const float fadeOutDuration = 0.026f;
            float heelStartHz = 68f + (variantIndex * 3.0f);
            float heelEndHz = 28f + (variantIndex * 1.6f);
            float heelDecay = 29f + (variantIndex * 2.2f);

            float lpHeelHz = 680f + (variantIndex * 70f);
            float lpToeHz = 560f + (variantIndex * 55f);
            float hpHz = 95f + (variantIndex * 8f);
            float alphaLpHeel = 1f - Mathf.Exp((-2f * Mathf.PI * lpHeelHz) / SampleRate);
            float alphaLpToe = 1f - Mathf.Exp((-2f * Mathf.PI * lpToeHz) / SampleRate);
            float rcHp = 1f / (2f * Mathf.PI * hpHz);
            float alphaHp = rcHp / (rcHp + dt);

            float toeDelay = 0.028f + (variantIndex * 0.004f);
            float heelPhase = 0f;
            float hpState = 0f;
            float prevWhite = 0f;
            float lpHeel1 = 0f;
            float lpHeel2 = 0f;
            float lpToe1 = 0f;
            float lpToe2 = 0f;
            float peak = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i * dt;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // 1-pole highpass (~95-111 Hz) + cascaded 2-pole lowpass for warm muffled boot impact.
                hpState = alphaHp * (hpState + white - prevWhite);
                prevWhite = white;

                lpHeel1 += alphaLpHeel * (hpState - lpHeel1);
                lpHeel2 += alphaLpHeel * (lpHeel1 - lpHeel2);

                lpToe1 += alphaLpToe * (hpState - lpToe1);
                lpToe2 += alphaLpToe * (lpToe1 - lpToe2);

                // Weightier phase-continuous dual-boot impact thump.
                float sweepT = Mathf.Clamp01(t / 0.072f);
                float instFreq = Mathf.Lerp(heelStartHz, heelEndHz, sweepT);
                heelPhase += 2f * Mathf.PI * instFreq * dt;
                float heelTone = Mathf.Sin(heelPhase) * Mathf.Exp(-t * heelDecay) * 0.56f;
                float heelGrit = lpHeel2 * Mathf.Exp(-t * 42f) * 1.60f;

                float toeSettle = 0f;
                if (t >= toeDelay)
                {
                    float dtToe = t - toeDelay;
                    float toeAttack = 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(dtToe / 0.007f)));
                    toeSettle = lpToe2 * toeAttack * Mathf.Exp(-dtToe * 44f) * 1.35f;
                }

                float attackEnv = 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(t / attackDuration)));
                float remaining = duration - t;
                float releaseEnv = remaining < fadeOutDuration
                    ? 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(remaining / fadeOutDuration)))
                    : 1f;

                float val = (heelTone + heelGrit + toeSettle) * attackEnv * releaseEnv;
                val = (float)Math.Tanh(val * 1.2f);
                samples[i] = val;

                float absVal = Mathf.Abs(val);
                if (absVal > peak)
                {
                    peak = absVal;
                }
            }

            float targetPeak = 0.46f + (variantIndex * 0.02f);
            float scale = peak > 0.00001f ? (targetPeak / peak) : 0f;
            for (int i = 0; i < count; i++)
            {
                samples[i] *= scale;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip SynthFootstepVariant(string name, int seed, int variantIndex)
        {
            float dt = 1f / SampleRate;
            float duration = 0.098f + ((variantIndex % 3) * 0.006f) + (variantIndex >= 3 ? 0.004f : 0f);
            int count = Mathf.Max(64, Mathf.RoundToInt(duration * SampleRate));
            float[] samples = new float[count];
            var rng = new System.Random(seed);

            float attackDuration = 0.0055f + ((variantIndex % 3) * 0.0006f);
            float fadeOutDuration = 0.016f + ((variantIndex % 2) * 0.003f);
            float heelStartHz = 76f + ((variantIndex % 4) * 2.5f);
            float heelEndHz = 36f + (((variantIndex * 3) % 4) * 1.8f);
            float heelDecay = 44f + ((variantIndex % 3) * 3.0f);
            float heelWeight = 0.28f + ((variantIndex % 2) * 0.04f);

            float lpHeelHz = 900f + ((variantIndex * 73) % 320);
            float lpToeHz = 760f + ((variantIndex * 59) % 240);
            float hpHz = 120f + ((variantIndex % 3) * 12f);
            float alphaLpHeel = 1f - Mathf.Exp((-2f * Mathf.PI * lpHeelHz) / SampleRate);
            float alphaLpToe = 1f - Mathf.Exp((-2f * Mathf.PI * lpToeHz) / SampleRate);
            float rcHp = 1f / (2f * Mathf.PI * hpHz);
            float alphaHp = rcHp / (rcHp + dt);

            float toeDelay = 0.026f + ((variantIndex % 4) * 0.0032f);
            float toeDecay = 60f + ((variantIndex % 3) * 4.5f);
            float toeWeight = 0.44f + ((variantIndex % 3) * 0.05f);
            float heelNoiseDecay = 54f + (((variantIndex * 5) % 4) * 3.5f);

            float heelPhase = 0f;
            float hpState = 0f;
            float prevWhite = 0f;
            float lpHeel1 = 0f;
            float lpHeel2 = 0f;
            float lpToe1 = 0f;
            float lpToe2 = 0f;
            float peak = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i * dt;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // 1-pole highpass (~120-144 Hz) removes DC drift & muddy sub-rumble.
                hpState = alphaHp * (hpState + white - prevWhite);
                prevWhite = white;

                // Cascaded 2-pole lowpass (~900-1220 Hz heel, ~760-1000 Hz toe) removes harsh static hiss.
                lpHeel1 += alphaLpHeel * (hpState - lpHeel1);
                lpHeel2 += alphaLpHeel * (lpHeel1 - lpHeel2);

                lpToe1 += alphaLpToe * (hpState - lpToe1);
                lpToe2 += alphaLpToe * (lpToe1 - lpToe2);

                // Phase-continuous damped heel thud (~78 Hz -> ~38 Hz).
                float sweepT = Mathf.Clamp01(t / 0.055f);
                float instFreq = Mathf.Lerp(heelStartHz, heelEndHz, sweepT);
                heelPhase += 2f * Mathf.PI * instFreq * dt;
                float heelTone = Mathf.Sin(heelPhase) * Mathf.Exp(-t * heelDecay) * heelWeight;

                float heelTexture = lpHeel2 * Mathf.Exp(-t * heelNoiseDecay) * 1.65f;

                float toeTexture = 0f;
                if (t >= toeDelay)
                {
                    float dtToe = t - toeDelay;
                    float toeAttack = 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(dtToe / 0.0055f)));
                    toeTexture = lpToe2 * toeAttack * Mathf.Exp(-dtToe * toeDecay) * toeWeight * 1.45f;
                }

                float attackEnv = 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(t / attackDuration)));
                float remaining = duration - t;
                float releaseEnv = remaining < fadeOutDuration
                    ? 0.5f - (0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(remaining / fadeOutDuration)))
                    : 1f;

                float val = (heelTone + heelTexture + toeTexture) * attackEnv * releaseEnv;
                val = (float)Math.Tanh(val * 1.15f);
                samples[i] = val;

                float absVal = Mathf.Abs(val);
                if (absVal > peak)
                {
                    peak = absVal;
                }
            }

            float targetPeak = 0.36f + ((variantIndex % 3) * 0.03f) + (variantIndex >= 3 ? 0.015f : 0f);
            float scale = peak > 0.00001f ? (targetPeak / peak) : 0f;
            for (int i = 0; i < count; i++)
            {
                samples[i] *= scale;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip SynthClip(string name, float durationSeconds, Func<float, System.Random, float> generator)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(durationSeconds * SampleRate));
            float[] samples = new float[count];
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                samples[i] = generator((float)i / SampleRate, rng);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
