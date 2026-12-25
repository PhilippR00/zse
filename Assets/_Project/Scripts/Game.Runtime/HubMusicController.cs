using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Thin persistent Unity runtime controller for the Bunker Hub soundtrack.
    /// Delegates fade, loop-pause, and effective volume math to <see cref="HubMusicStateMachine"/>.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class HubMusicController : MonoBehaviour
    {
        public const string SoundtrackResourcePath = "Audio/ZSE_Hub_Soundtrack";
        private const string AudioSourceChildName = "HubMusicAudioSource";

        private ZseGameApp _app;
        private HubMusicStateMachine _stateMachine;
        private AudioSettingsState _audioSettings;
        private AudioSource _musicAudioSource;
        private AudioClip _loadedSoundtrackClip;
        private AudioClip _clipOverride;
        private bool _attemptedResourceLoad;
        private bool _sceneLoadedSubscribed;
        private bool _settingsSubscribed;
        private bool _useVirtualPlayback;
        private bool _virtualPlaying;
        private float _virtualPlaybackTimeSeconds;

        public AudioClip SoundtrackClip => ResolveActiveClip();
        public AudioSource MusicAudioSource => _musicAudioSource;
        public HubMusicPlaybackPhase CurrentPhase => EnsureStateMachine().Phase;
        public float CurrentFadeEnvelope01 => EnsureStateMachine().FadeEnvelope01;
        public float CurrentSourceVolume { get; private set; }
        public bool IsHubMusicDesired => EnsureStateMachine().TargetActive;
        public HubMusicConfig Config => EnsureStateMachine().Config;

        private void Awake()
        {
            EnsureStateMachine();
            EnsureAudioSource();
        }

        private void Start()
        {
            RefreshMixerRouting(_app != null ? _app.MasterMixer : null);
        }

        private void OnEnable()
        {
            SubscribeSceneEvents();
            SubscribeAppSettings();
        }

        private void OnDisable()
        {
            UnsubscribeSceneEvents();
            UnsubscribeAppSettings();
        }

        private void OnDestroy()
        {
            UnbindGameApp();
            if (_musicAudioSource != null && _musicAudioSource.isPlaying)
            {
                _musicAudioSource.Stop();
            }

            _virtualPlaying = false;
            _virtualPlaybackTimeSeconds = 0f;
            _stateMachine?.ResetToStopped();
            CurrentSourceVolume = 0f;
        }

        public void BindGameApp(ZseGameApp app)
        {
            UnsubscribeAppSettings();
            _app = app;

            EnsureStateMachine();
            EnsureAudioSource();
            RefreshMixerRouting(_app != null ? _app.MasterMixer : null);
            SubscribeSceneEvents();
            SubscribeAppSettings();

            ResolveActiveClip();
            ApplyAudioSettings(_app != null ? _app.GameSettings : null);
            NotifySceneChanged(SceneManager.GetActiveScene().name);
        }

        public void UnbindGameApp()
        {
            UnsubscribeSceneEvents();
            UnsubscribeAppSettings();
            StopAudioSourceImmediate();
            _stateMachine?.ResetToStopped();
            _app = null;
        }

        public void SetClipOverrideForTests(AudioClip clipOverride)
        {
            _clipOverride = clipOverride;
            if (_musicAudioSource != null && clipOverride != null && _stateMachine != null && _stateMachine.Phase == HubMusicPlaybackPhase.Stopped)
            {
                _musicAudioSource.clip = clipOverride;
            }
        }

        public void BeginFadeOutForRaidDeploy()
        {
            HubMusicStateMachine sm = EnsureStateMachine();
            sm.SetTargetActive(false);

            if (sm.Phase == HubMusicPlaybackPhase.Stopped)
            {
                StopAudioSourceImmediate();
            }
            else
            {
                ApplyComputedVolumeImmediate();
            }
        }

        public void NotifySceneChanged(string sceneName)
        {
            string configuredHubScene = _app != null ? _app.HubSceneName : HubMusicConfig.DefaultHubSceneName;
            bool isHub = HubMusicStateMachine.IsHubMusicScene(sceneName, configuredHubScene);

            HubMusicStateMachine sm = EnsureStateMachine();
            sm.SetTargetActive(isHub);

            if (sm.Phase == HubMusicPlaybackPhase.Stopped)
            {
                StopAudioSourceImmediate();
            }
            else
            {
                ApplyComputedVolumeImmediate();
            }
        }

        public void RefreshMixerRouting(AudioMixer mixerOverride = null)
        {
            AudioSource source = EnsureAudioSource();
            if (source != null)
            {
                source.outputAudioMixerGroup = AudioSettingsApplier.ResolveMixerGroup(
                    AudioMixerRoutingRules.MusicGroupName,
                    mixerOverride);
            }

            ApplyComputedVolumeImmediate();
        }

        public void ApplyAudioSettings(GameSettingsState settings)
        {
            AudioSettingsState source = settings != null && settings.Audio != null
                ? settings.Audio
                : (_app != null && _app.GameSettings != null && _app.GameSettings.Audio != null
                    ? _app.GameSettings.Audio
                    : null);

            _audioSettings = source != null ? source.Clone() : AudioSettingsState.CreateDefault();
            _audioSettings.Normalize();

            ApplyComputedVolumeImmediate();
        }

        private void Update()
        {
            HubMusicStateMachine sm = EnsureStateMachine();
            EnsureAudioSource();

            float dt = Time.unscaledDeltaTime;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
            {
                dt = 0f;
            }

            AudioClip clip = ResolveActiveClip();
            float clipLength = clip != null ? clip.length : 0f;
            float playbackTime = 0f;
            bool isPlaying = false;

            if (clip != null && clipLength > 0f)
            {
                if (_useVirtualPlayback && !Application.isBatchMode && _musicAudioSource != null && _musicAudioSource.isPlaying)
                {
                    _useVirtualPlayback = false;
                }

                if (_useVirtualPlayback || Application.isBatchMode)
                {
                    if (_virtualPlaying)
                    {
                        _virtualPlaybackTimeSeconds += dt;
                        if (_virtualPlaybackTimeSeconds >= clipLength)
                        {
                            _virtualPlaybackTimeSeconds = clipLength;
                            _virtualPlaying = false;
                        }
                    }

                    playbackTime = _virtualPlaybackTimeSeconds;
                    isPlaying = _virtualPlaying;
                }
                else
                {
                    bool sourcePlaying = _musicAudioSource != null && _musicAudioSource.isPlaying;
                    if (sourcePlaying)
                    {
                        playbackTime = _musicAudioSource.time;
                        _virtualPlaybackTimeSeconds = playbackTime;
                        isPlaying = true;
                    }
                    else if (_virtualPlaying && clip.loadState == AudioDataLoadState.Loading)
                    {
                        // Keep streaming clip alive while initial background load finishes.
                        playbackTime = _virtualPlaybackTimeSeconds;
                        isPlaying = true;
                    }
                    else
                    {
                        playbackTime = _virtualPlaybackTimeSeconds;
                        isPlaying = false;
                    }
                }
            }

            HubMusicTickCommand command = sm.Step(dt, clipLength, playbackTime, isPlaying);
            bool isRouted = _musicAudioSource != null && _musicAudioSource.outputAudioMixerGroup != null;
            float effectiveVolume = sm.ComputeEffectiveSourceVolume(EnsureAudioSettings(), isRouted);

            switch (command)
            {
                case HubMusicTickCommand.StartFromBeginning:
                    HandleStartFromBeginning(clip, effectiveVolume);
                    break;
                case HubMusicTickCommand.StopPlayback:
                    StopAudioSourceImmediate();
                    effectiveVolume = 0f;
                    break;
                default:
                    if (_musicAudioSource != null)
                    {
                        _musicAudioSource.volume = effectiveVolume;
                    }

                    break;
            }

            CurrentSourceVolume = effectiveVolume;
        }

        private void HandleStartFromBeginning(AudioClip clip, float effectiveVolume)
        {
            _virtualPlaying = clip != null && clip.length > 0f;
            _virtualPlaybackTimeSeconds = 0f;

            if (_musicAudioSource == null || clip == null)
            {
                return;
            }

            _musicAudioSource.clip = clip;
            _musicAudioSource.volume = effectiveVolume;

            if (Application.isBatchMode)
            {
                _useVirtualPlayback = true;
                return;
            }

            _musicAudioSource.time = 0f;
            _musicAudioSource.Play();
            _useVirtualPlayback = !_musicAudioSource.isPlaying && clip.loadState != AudioDataLoadState.Loading;
        }

        private void StopAudioSourceImmediate()
        {
            _virtualPlaying = false;
            _virtualPlaybackTimeSeconds = 0f;

            if (_musicAudioSource != null)
            {
                if (_musicAudioSource.isPlaying)
                {
                    _musicAudioSource.Stop();
                }

                _musicAudioSource.volume = 0f;
            }

            CurrentSourceVolume = 0f;
        }

        private void ApplyComputedVolumeImmediate()
        {
            bool isRouted = _musicAudioSource != null && _musicAudioSource.outputAudioMixerGroup != null;
            float effectiveVolume = EnsureStateMachine().ComputeEffectiveSourceVolume(EnsureAudioSettings(), isRouted);
            CurrentSourceVolume = effectiveVolume;
            if (_musicAudioSource != null)
            {
                _musicAudioSource.volume = effectiveVolume;
            }
        }

        private HubMusicStateMachine EnsureStateMachine()
        {
            if (_stateMachine == null)
            {
                _stateMachine = new HubMusicStateMachine(HubMusicConfig.CreateDefault());
            }

            return _stateMachine;
        }

        private AudioSettingsState EnsureAudioSettings()
        {
            if (_audioSettings == null)
            {
                _audioSettings = _app != null && _app.GameSettings != null && _app.GameSettings.Audio != null
                    ? _app.GameSettings.Audio.Clone()
                    : AudioSettingsState.CreateDefault();
                _audioSettings.Normalize();
            }

            return _audioSettings;
        }

        private AudioSource EnsureAudioSource()
        {
            if (_musicAudioSource != null)
            {
                return _musicAudioSource;
            }

            Transform existingChild = transform.Find(AudioSourceChildName);
            GameObject childGo = existingChild != null
                ? existingChild.gameObject
                : new GameObject(AudioSourceChildName);

            if (existingChild == null)
            {
                childGo.transform.SetParent(transform, worldPositionStays: false);
            }

            AudioSource source = childGo.GetComponent<AudioSource>();
            if (source == null)
            {
                source = childGo.AddComponent<AudioSource>();
            }

            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.bypassEffects = true;
            source.bypassListenerEffects = true;
            source.bypassReverbZones = true;
            source.priority = 0;
            source.volume = 0f;

            _musicAudioSource = source;
            _musicAudioSource.outputAudioMixerGroup = AudioSettingsApplier.ResolveMixerGroup(
                AudioMixerRoutingRules.MusicGroupName,
                _app != null ? _app.MasterMixer : null);
            return _musicAudioSource;
        }

        private AudioClip ResolveActiveClip()
        {
            if (_clipOverride != null)
            {
                return _clipOverride;
            }

            if (!_attemptedResourceLoad)
            {
                _attemptedResourceLoad = true;
                _loadedSoundtrackClip = Resources.Load<AudioClip>(SoundtrackResourcePath);
            }

            return _loadedSoundtrackClip;
        }

        private void SubscribeSceneEvents()
        {
            if (_sceneLoadedSubscribed)
            {
                return;
            }

            SceneManager.sceneLoaded += HandleSceneLoaded;
            _sceneLoadedSubscribed = true;
        }

        private void UnsubscribeSceneEvents()
        {
            if (!_sceneLoadedSubscribed)
            {
                return;
            }

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _sceneLoadedSubscribed = false;
        }

        private void SubscribeAppSettings()
        {
            if (_settingsSubscribed || _app == null)
            {
                return;
            }

            _app.SettingsChanged += HandleSettingsChanged;
            _settingsSubscribed = true;
        }

        private void UnsubscribeAppSettings()
        {
            if (!_settingsSubscribed)
            {
                return;
            }

            if (_app != null)
            {
                _app.SettingsChanged -= HandleSettingsChanged;
            }

            _settingsSubscribed = false;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            NotifySceneChanged(scene.name);
        }

        private void HandleSettingsChanged(GameSettingsState settings)
        {
            ApplyAudioSettings(settings);
        }
    }
}
