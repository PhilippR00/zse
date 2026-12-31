using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Audio playback host for ZSE combat, weapon, impact, jump/land, world, and procedural
    /// fallback footstep SFX. Loads all 45 combat/world SFX clips as 44.1 kHz WAV assets from
    /// Resources/Audio/Combat/ while preserving the 6 procedural fallback footstep clips and
    /// 6 direct non-looping AudioSources required by Issue #90 and Issue #137.
    /// </summary>
    public sealed class ZseProceduralAudio : MonoBehaviour
    {
        public const int ExpectedCombatWavClipCount = 45;
        private const int SampleRate = 22050;
        private const int SfxPoolSize = 6;
        private const int GunshotPoolSize = 6;
        private const int GunshotVoicePriority = 0;
        private const int SfxVoicePriority = 64;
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
        private GameObject _gunshotPoolRoot;
        private AudioSource[] _gunshotPool;
        private float[] _gunshotVoiceBaseVolumes;
        private int _gunshotPoolIndex;
        private int _pendingGunshotEventCount;
        private readonly Dictionary<AudioClip, float> _clipOnsetSeconds = new Dictionary<AudioClip, float>();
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
        private readonly List<AudioClip> _ownedFallbackClips = new List<AudioClip>();

        public string LastPlayedClipName { get; private set; } = string.Empty;
        public string LastPlayedImpactClipName { get; private set; } = string.Empty;
        public float LastPlayedVolume { get; private set; }
        public string LastPlayedGunshotClipName { get; private set; } = string.Empty;
        public float LastPlayedGunshotVolume { get; private set; }
        public float LastPlayedImpactVolume { get; private set; }
        public int LastPlayedGunshotVoiceIndex { get; private set; } = -1;
        public int LastPlayedImpactVoiceIndex { get; private set; } = -1;
        public int GunshotPlayCount { get; private set; }
        public int ImpactPlayCount { get; private set; }
        public int GunshotVoicePoolSize => GunshotPoolSize;
        public GameObject GunshotAudioPoolRoot
        {
            get
            {
                EnsureGunshotPoolInitialized();
                return _gunshotPoolRoot;
            }
        }
        public int LoadedCombatWavClipCount { get; private set; }
        public bool AllCombatClipsLoadedFromWav => LoadedCombatWavClipCount == ExpectedCombatWavClipCount;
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

        public AudioSource GetGunshotPoolSource(int index)
        {
            EnsureGunshotPoolInitialized();
            if (_gunshotPool == null || index < 0 || index >= _gunshotPool.Length)
            {
                return null;
            }

            return _gunshotPool[index];
        }

        public float ResolveGunshotOnsetSeconds(string weaponId, bool isSuppressed)
        {
            AudioClip clip = SelectFirearmClip(weaponId, isSuppressed, out _);
            return ResolveClipOnsetOffsetSeconds(clip);
        }

        public bool IsSubscribedToCombat(PlayerCombatBridge combat)
        {
            return combat != null && ReferenceEquals(_combat, combat);
        }

        public void EnsureCombatBound(PlayerCombatBridge combat)
        {
            if (combat == null)
            {
                return;
            }

            if (_combat != null && !ReferenceEquals(_combat, combat))
            {
                _combat.AttackResolved -= HandleAttackResolved;
                _combat.FireModeChanged -= HandleFireModeChanged;
            }

            _combat = combat;
            _combat.AttackResolved -= HandleAttackResolved;
            _combat.AttackResolved += HandleAttackResolved;
            _combat.FireModeChanged -= HandleFireModeChanged;
            _combat.FireModeChanged += HandleFireModeChanged;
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

            if (_gunshotPool != null && _gunshotVoiceBaseVolumes != null)
            {
                for (int i = 0; i < _gunshotPool.Length; i++)
                {
                    AudioSource gSrc = _gunshotPool[i];
                    if (gSrc != null && gSrc.isPlaying)
                    {
                        gSrc.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                            Mathf.Clamp01(BaseSfxSourceVolume * _gunshotVoiceBaseVolumes[i]),
                            _effectsGain,
                            gSrc.outputAudioMixerGroup != null);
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

            if (_gunshotPool != null && _gunshotVoiceBaseVolumes != null)
            {
                bool isRouted = effectsGroup != null;
                for (int i = 0; i < _gunshotPool.Length; i++)
                {
                    AudioSource gSrc = _gunshotPool[i];
                    if (gSrc != null)
                    {
                        gSrc.outputAudioMixerGroup = effectsGroup;
                        if (gSrc.isPlaying)
                        {
                            gSrc.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                                Mathf.Clamp01(BaseSfxSourceVolume * _gunshotVoiceBaseVolumes[i]),
                                _effectsGain,
                                isRouted);
                        }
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

        private void EnsureGunshotPoolInitialized()
        {
            if (_gunshotPoolRoot != null && _gunshotPool != null && _gunshotPool.Length == GunshotPoolSize)
            {
                return;
            }

            // Managed sibling GameObject keeps ZseProceduralAudio's direct child AudioSource count at 6 (Issue #90/#137)
            // while isolating player gunshots on dedicated priority-0 voices with per-voice pitch & onset seeking.
            if (_gunshotPoolRoot == null)
            {
                _gunshotPoolRoot = new GameObject("ZSE_GunshotAudioPool");
                if (transform.parent != null)
                {
                    _gunshotPoolRoot.transform.SetParent(transform.parent, worldPositionStays: false);
                }
                else if (gameObject.scene.IsValid() && _gunshotPoolRoot.scene != gameObject.scene)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_gunshotPoolRoot, gameObject.scene);
                }
            }

            AudioMixerGroup effectsGroup = AudioSettingsApplier.ResolveMixerGroup(AudioMixerRoutingRules.EffectsGroupName);
            _gunshotPool = new AudioSource[GunshotPoolSize];
            _gunshotVoiceBaseVolumes = new float[GunshotPoolSize];
            for (int i = 0; i < GunshotPoolSize; i++)
            {
                string childName = $"ZSE_GunshotVoice_{i:00}";
                Transform existing = _gunshotPoolRoot.transform.Find(childName);
                GameObject voiceGo = existing != null ? existing.gameObject : new GameObject(childName);
                if (existing == null)
                {
                    voiceGo.transform.SetParent(_gunshotPoolRoot.transform, worldPositionStays: false);
                }

                AudioSource src = voiceGo.GetComponent<AudioSource>();
                if (src == null)
                {
                    src = voiceGo.AddComponent<AudioSource>();
                }

                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.priority = GunshotVoicePriority;
                src.outputAudioMixerGroup = effectsGroup;
                src.volume = 0f;
                _gunshotPool[i] = src;
                _gunshotVoiceBaseVolumes[i] = 0f;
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
                src.priority = SfxVoicePriority;
                src.outputAudioMixerGroup = effectsGroup;
                src.volume = AudioMixerRoutingRules.ComputeSourceVolume(BaseSfxSourceVolume, _effectsGain, isRouted);
                _sfxPool[i] = src;
            }

            BuildAllClips();
            EnsureGunshotPoolInitialized();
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

            if (_gunshotPool != null)
            {
                for (int i = 0; i < _gunshotPool.Length; i++)
                {
                    if (_gunshotPool[i] != null && _gunshotPool[i].isPlaying)
                    {
                        _gunshotPool[i].Stop();
                    }
                }
            }

            _pendingGunshotEventCount = 0;
        }

        private void OnDestroy()
        {
            if (_gunshotPoolRoot != null)
            {
                Destroy(_gunshotPoolRoot);
                _gunshotPoolRoot = null;
            }

            _gunshotPool = null;
            _gunshotVoiceBaseVolumes = null;
            _clipOnsetSeconds.Clear();
            _pendingGunshotEventCount = 0;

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

            if (_clipFootsteps != null)
            {
                for (int i = 0; i < _clipFootsteps.Length; i++)
                {
                    DestroyClip(ref _clipFootsteps[i]);
                }

                _clipFootsteps = null;
            }

            DestroyOwnedFallbackClips();

            _clipGunshot = null;
            _clipGunshotSuppressed = null;
            _clipGunshotSmg9mm = null;
            _clipGunshotShotgun12g = null;
            _clipGunshotCarbine556 = null;
            _clipGunshotDmrSks = null;
            _clipGunshotSniper308 = null;
            _clipRaiderGunshot = null;
            _clipMeleeSwing = null;
            _clipMeleeHit = null;
            _clipKnifeSwing = null;
            _clipKnifeHit = null;
            _clipFireAxeSwing = null;
            _clipFireAxeHit = null;
            _clipWoodBatSwing = null;
            _clipWoodBatHit = null;
            _clipHeavyHammerSwing = null;
            _clipHeavyHammerHit = null;
            _clipKillConfirm = null;
            _clipJumpTakeoff = null;
            _clipLands = null;
            _clipFlashlightClick = null;
            _clipFireModeClick = null;
            _clipLootPickup = null;
            _clipBite = null;
            _clipAlarmPulse = null;
            _clipReloadClick = null;
            _clipEmptyClick = null;
            _clipImpactFlesh = null;
            _clipImpactHeadshotCrunch = null;
            _clipImpactConcrete = null;
            _clipImpactMetal = null;
            _clipImpactWood = null;
            _clipImpactDirt = null;
            _clipMeleeImpactHard = null;
            _clipMeleeImpactMetal = null;
            _clipHowlerScream = null;
            _clipBruiserRoar = null;
            _clipDoorKnock = null;
            _clipRaiderReload = null;
            _clipRaiderCallout = null;
            _clipTripwireRattle = null;
            _clipChestUnlock = null;
            LoadedCombatWavClipCount = 0;
        }

        private void DestroyOwnedFallbackClips()
        {
            for (int i = 0; i < _ownedFallbackClips.Count; i++)
            {
                AudioClip fallback = _ownedFallbackClips[i];
                if (fallback != null)
                {
                    Destroy(fallback);
                }
            }

            _ownedFallbackClips.Clear();
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null)
            {
                Destroy(clip);
                clip = null;
            }
        }

        private float _nextRebindAttemptTime;

        private void TryLazyRebindRuntimeRefs()
        {
            if (_coordinator != null && _combat != null && _player != null)
            {
                return;
            }

            if (Time.unscaledTime < _nextRebindAttemptTime)
            {
                return;
            }

            _nextRebindAttemptTime = Time.unscaledTime + 0.5f;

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

            TryLazyRebindRuntimeRefs();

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
            PlayImpactOneShotSafe(clip, vol, pitch);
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
            PlayImpactOneShotSafe(clip, vol * atten, pitch);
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
            volume = CombatAudioMixingRules.ResolveCombatImpactVolume(surface, hitZone, isMelee, isKill);
            if (surface == CombatSurfaceType.Flesh || surface == CombatSurfaceType.None)
            {
                if (hitZone == CombatHitZone.Head)
                {
                    pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                    return _clipImpactHeadshotCrunch;
                }

                return _clipImpactFlesh;
            }

            if (isMelee)
            {
                switch (surface)
                {
                    case CombatSurfaceType.Metal:
                        return _clipMeleeImpactMetal;
                    case CombatSurfaceType.Wood:
                        return _clipImpactWood;
                    case CombatSurfaceType.DirtFoliage:
                        return _clipImpactDirt;
                    default:
                        return _clipMeleeImpactHard;
                }
            }

            switch (surface)
            {
                case CombatSurfaceType.Metal:
                    return _clipImpactMetal;
                case CombatSurfaceType.Wood:
                    return _clipImpactWood;
                case CombatSurfaceType.DirtFoliage:
                    return _clipImpactDirt;
                default:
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
            volume = CombatAudioMixingRules.ResolveFirearmShotVolume(weaponId, isSuppressed);
            if (isSuppressed)
            {
                return _clipGunshotSuppressed;
            }

            switch (weaponId)
            {
                case "gun_shotgun_12g":
                    return _clipGunshotShotgun12g;
                case "gun_smg_9mm":
                    return _clipGunshotSmg9mm;
                case "gun_carbine_556":
                    return _clipGunshotCarbine556;
                case "gun_dmr_sks":
                    return _clipGunshotDmrSks;
                case "gun_sniper_308":
                    return _clipGunshotSniper308;
                default:
                    return _clipGunshot;
            }
        }

        public bool PlayLocalFirearmShot(string weaponId, bool isSuppressed, bool markPendingAttackEvent = false)
        {
            EnsureGunshotPoolInitialized();
            AudioClip clip = SelectFirearmClip(weaponId, isSuppressed, out float vol);
            if (clip == null)
            {
                return false;
            }

            float pitch;
            if (isSuppressed)
            {
                CombatAudioMixingRules.ResolveFirearmSuppressedPitchRange(weaponId, out float minPitch, out float maxPitch);
                pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            }
            else
            {
                pitch = UnityEngine.Random.Range(0.95f, 1.05f);
            }

            int chosenIndex = SelectGunshotVoiceIndex();
            AudioSource src = _gunshotPool != null && chosenIndex >= 0 && chosenIndex < _gunshotPool.Length
                ? _gunshotPool[chosenIndex]
                : null;
            bool isRouted = src != null && src.outputAudioMixerGroup != null;
            float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(vol, _effectsGain, isRouted);

            LastPlayedGunshotClipName = clip.name;
            LastPlayedGunshotVolume = computedVol;
            LastPlayedGunshotVoiceIndex = chosenIndex;
            LastPlayedClipName = clip.name;
            LastPlayedVolume = computedVol;
            GunshotPlayCount++;

            if (markPendingAttackEvent)
            {
                _pendingGunshotEventCount++;
            }

            if (src == null || Application.isBatchMode)
            {
                return true;
            }

            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }

            if (src.isPlaying)
            {
                src.Stop();
            }

            _gunshotVoiceBaseVolumes[chosenIndex] = vol;
            src.clip = clip;
            src.pitch = pitch;
            src.priority = GunshotVoicePriority;
            src.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                Mathf.Clamp01(BaseSfxSourceVolume * vol),
                _effectsGain,
                isRouted);
            float startOffsetSec = ResolveClipOnsetOffsetSeconds(clip);
            src.time = (startOffsetSec > 0f && startOffsetSec < clip.length - CombatAudioMixingRules.MinRemainingClipDurationSeconds)
                ? startOffsetSec
                : 0f;
            src.Play();
            return true;
        }

        private int SelectGunshotVoiceIndex()
        {
            if (_gunshotPool == null || _gunshotPool.Length == 0)
            {
                return -1;
            }

            for (int i = 0; i < _gunshotPool.Length; i++)
            {
                int candidate = (_gunshotPoolIndex + i) % _gunshotPool.Length;
                if (_gunshotPool[candidate] != null && !_gunshotPool[candidate].isPlaying)
                {
                    _gunshotPoolIndex = (candidate + 1) % _gunshotPool.Length;
                    return candidate;
                }
            }

            int chosen = _gunshotPoolIndex;
            _gunshotPoolIndex = (_gunshotPoolIndex + 1) % _gunshotPool.Length;
            return chosen;
        }

        private float ResolveClipOnsetOffsetSeconds(AudioClip clip)
        {
            if (clip == null)
            {
                return 0f;
            }

            if (_clipOnsetSeconds.TryGetValue(clip, out float cached))
            {
                return cached;
            }

            if (Application.isBatchMode ||
                clip.loadState != AudioDataLoadState.Loaded ||
                clip.loadType != AudioClipLoadType.DecompressOnLoad ||
                clip.samples <= 0 ||
                clip.channels <= 0)
            {
                return 0f;
            }

            int framesToInspect = Mathf.Min(clip.samples, Mathf.CeilToInt(clip.frequency * 0.30f));
            if (framesToInspect <= 0)
            {
                return 0f;
            }

            float[] samples = new float[framesToInspect * clip.channels];
            if (!clip.GetData(samples, 0))
            {
                return 0f;
            }

            float offset = CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(
                samples,
                clip.channels,
                clip.frequency);
            if (offset >= clip.length - CombatAudioMixingRules.MinRemainingClipDurationSeconds)
            {
                offset = 0f;
            }

            _clipOnsetSeconds[clip] = offset;
            return offset;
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
                if (_pendingGunshotEventCount > 0)
                {
                    _pendingGunshotEventCount--;
                    LastPlayedClipName = LastPlayedGunshotClipName;
                    LastPlayedVolume = LastPlayedGunshotVolume;
                }
                else
                {
                    WeaponStatsSnapshot stats = _combat != null ? _combat.ActiveFirearmStats : default;
                    PlayLocalFirearmShot(stats.WeaponId, stats.IsSuppressed, markPendingAttackEvent: false);
                }

                if (killedTarget)
                {
                    PlayAuxOneShotSafe(_clipKillConfirm, CombatAudioMixingRules.KillConfirmVolume, 1.0f);
                }

                return;
            }

            string meleeId = result.WeaponSlot == ActiveWeaponSlot.Unarmed
                ? "unarmed"
                : (_combat != null ? _combat.ActiveMeleeStats.WeaponId : string.Empty);
            AudioClip meleeClip = SelectMeleeClip(meleeId, hitTarget, out float meleeVol);
            PlayOneShotSafe(meleeClip, meleeVol, UnityEngine.Random.Range(0.94f, 1.06f));

            if (killedTarget)
            {
                PlayAuxOneShotSafe(_clipKillConfirm, CombatAudioMixingRules.KillConfirmVolume, 1.0f);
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

        private void PlayImpactOneShotSafe(AudioClip clip, float volume, float pitch)
        {
            if (clip == null)
            {
                return;
            }

            bool isRouted = _sfxPool != null && _sfxPool.Length > 0 && _sfxPool[0] != null && _sfxPool[0].outputAudioMixerGroup != null;
            float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(volume, _effectsGain, isRouted);
            LastPlayedImpactClipName = clip.name;
            LastPlayedImpactVolume = computedVol;
            ImpactPlayCount++;

            if (_pendingGunshotEventCount == 0)
            {
                LastPlayedClipName = clip.name;
                LastPlayedVolume = computedVol;
            }

            if (_sfxPool == null || _sfxPool.Length == 0)
            {
                LastPlayedImpactVoiceIndex = -1;
                return;
            }

            int chosenIndex = _sfxPoolIndex;
            _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;
            LastPlayedImpactVoiceIndex = chosenIndex;
            if (Application.isBatchMode)
            {
                return;
            }

            AudioSource src = _sfxPool[chosenIndex];
            if (src == null)
            {
                return;
            }

            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
        }

        private void PlayAuxOneShotSafe(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || _sfxPool == null || _sfxPool.Length == 0 || Application.isBatchMode)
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
            DestroyOwnedFallbackClips();
            int loadedCombatWavs = 0;

            _clipGunshot = LoadCombatWavClip("ZSE_Gunshot9mm", ref loadedCombatWavs);
            _clipGunshotSuppressed = LoadCombatWavClip("ZSE_GunshotSuppressed", ref loadedCombatWavs);
            _clipGunshotSmg9mm = LoadCombatWavClip("ZSE_GunshotSmg9mm", ref loadedCombatWavs);
            _clipGunshotShotgun12g = LoadCombatWavClip("ZSE_GunshotShotgun12g", ref loadedCombatWavs);
            _clipGunshotCarbine556 = LoadCombatWavClip("ZSE_GunshotCarbine556", ref loadedCombatWavs);
            _clipGunshotDmrSks = LoadCombatWavClip("ZSE_GunshotDmrSks", ref loadedCombatWavs);
            _clipGunshotSniper308 = LoadCombatWavClip("ZSE_GunshotSniper308", ref loadedCombatWavs);
            _clipRaiderGunshot = LoadCombatWavClip("ZSE_RaiderGunshot", ref loadedCombatWavs);
            _clipMeleeSwing = LoadCombatWavClip("ZSE_CrowbarSwing", ref loadedCombatWavs);
            _clipMeleeHit = LoadCombatWavClip("ZSE_CrowbarHit", ref loadedCombatWavs);
            _clipKnifeSwing = LoadCombatWavClip("ZSE_KnifeSwing", ref loadedCombatWavs);
            _clipKnifeHit = LoadCombatWavClip("ZSE_KnifeHit", ref loadedCombatWavs);
            _clipFireAxeSwing = LoadCombatWavClip("ZSE_FireAxeSwing", ref loadedCombatWavs);
            _clipFireAxeHit = LoadCombatWavClip("ZSE_FireAxeHit", ref loadedCombatWavs);
            _clipWoodBatSwing = LoadCombatWavClip("ZSE_WoodBatSwing", ref loadedCombatWavs);
            _clipWoodBatHit = LoadCombatWavClip("ZSE_WoodBatHit", ref loadedCombatWavs);
            _clipHeavyHammerSwing = LoadCombatWavClip("ZSE_SledgeSwing", ref loadedCombatWavs);
            _clipHeavyHammerHit = LoadCombatWavClip("ZSE_SledgeHit", ref loadedCombatWavs);
            _clipKillConfirm = LoadCombatWavClip("ZSE_KillThud", ref loadedCombatWavs);

            _clipFootsteps = new AudioClip[FootstepBankSize];
            for (int i = 0; i < FootstepBankSize; i++)
            {
                _clipFootsteps[i] = SynthFootstepVariant($"ZSE_Footstep_{i + 1:00}", 9001 + (i * 137), i);
            }

            _clipJumpTakeoff = LoadCombatWavClip("ZSE_JumpTakeoff", ref loadedCombatWavs);
            _clipLands = new AudioClip[LandBankSize];
            for (int i = 0; i < LandBankSize; i++)
            {
                _clipLands[i] = LoadCombatWavClip($"ZSE_Land_{i + 1:00}", ref loadedCombatWavs);
            }

            _clipFlashlightClick = LoadCombatWavClip("ZSE_FlashlightClick", ref loadedCombatWavs);
            _clipFireModeClick = LoadCombatWavClip("ZSE_FireModeClick", ref loadedCombatWavs);
            _clipLootPickup = LoadCombatWavClip("ZSE_LootLatch", ref loadedCombatWavs);
            _clipBite = LoadCombatWavClip("ZSE_ZombieBite", ref loadedCombatWavs);
            _clipAlarmPulse = LoadCombatWavClip("ZSE_ExfilSiren", ref loadedCombatWavs);
            _clipReloadClick = LoadCombatWavClip("ZSE_ReloadSlide", ref loadedCombatWavs);
            _clipEmptyClick = LoadCombatWavClip("ZSE_DryFireClick", ref loadedCombatWavs);
            _clipImpactFlesh = LoadCombatWavClip("ZSE_ImpactFlesh", ref loadedCombatWavs);
            _clipImpactHeadshotCrunch = LoadCombatWavClip("ZSE_ImpactHeadshotCrunch", ref loadedCombatWavs);
            _clipImpactConcrete = LoadCombatWavClip("ZSE_ImpactConcrete", ref loadedCombatWavs);
            _clipImpactMetal = LoadCombatWavClip("ZSE_ImpactMetal", ref loadedCombatWavs);
            _clipImpactWood = LoadCombatWavClip("ZSE_ImpactWood", ref loadedCombatWavs);
            _clipImpactDirt = LoadCombatWavClip("ZSE_ImpactDirt", ref loadedCombatWavs);
            _clipMeleeImpactHard = LoadCombatWavClip("ZSE_MeleeImpactHard", ref loadedCombatWavs);
            _clipMeleeImpactMetal = LoadCombatWavClip("ZSE_MeleeImpactMetal", ref loadedCombatWavs);
            _clipHowlerScream = LoadCombatWavClip("ZSE_HowlerScream", ref loadedCombatWavs);
            _clipBruiserRoar = LoadCombatWavClip("ZSE_BruiserRoar", ref loadedCombatWavs);
            _clipDoorKnock = LoadCombatWavClip("ZSE_DoorKnock", ref loadedCombatWavs);
            _clipRaiderReload = LoadCombatWavClip("ZSE_RaiderReload", ref loadedCombatWavs);
            _clipRaiderCallout = LoadCombatWavClip("ZSE_RaiderCallout", ref loadedCombatWavs);
            _clipTripwireRattle = LoadCombatWavClip("ZSE_TripwireRattle", ref loadedCombatWavs);
            _clipChestUnlock = LoadCombatWavClip("ZSE_ChestUnlock", ref loadedCombatWavs);

            LoadedCombatWavClipCount = loadedCombatWavs;
            PreloadCombatClipAudioData(_clipGunshot);
            PreloadCombatClipAudioData(_clipGunshotSuppressed);
            PreloadCombatClipAudioData(_clipGunshotSmg9mm);
            PreloadCombatClipAudioData(_clipGunshotShotgun12g);
            PreloadCombatClipAudioData(_clipGunshotCarbine556);
            PreloadCombatClipAudioData(_clipGunshotDmrSks);
            PreloadCombatClipAudioData(_clipGunshotSniper308);
            PreloadCombatClipAudioData(_clipRaiderGunshot);
            PreloadCombatClipAudioData(_clipImpactFlesh);
            PreloadCombatClipAudioData(_clipImpactHeadshotCrunch);
            PreloadCombatClipAudioData(_clipImpactConcrete);
            PreloadCombatClipAudioData(_clipImpactMetal);
            PreloadCombatClipAudioData(_clipImpactWood);
            PreloadCombatClipAudioData(_clipImpactDirt);
            PreloadCombatClipAudioData(_clipKillConfirm);
        }

        private static void PreloadCombatClipAudioData(AudioClip clip)
        {
            if (Application.isBatchMode || clip == null)
            {
                return;
            }

            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        private AudioClip LoadCombatWavClip(string clipName, ref int loadedFromWav)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/Combat/" + clipName);
            if (clip != null)
            {
                loadedFromWav++;
                return clip;
            }

            AudioClip fallback = AudioClip.Create(clipName, 64, 1, SampleRate, false);
            _ownedFallbackClips.Add(fallback);
            return fallback;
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
    }
}
