using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Controls URP Forward+ late-autumn Day/Night lighting, Tri-light Gradient Ambient, atmospheric fog,
    /// dynamic infection/low-HP post-processing pulse, streetlamps, and the player's tactical flashlight.
    /// Reads deterministic state from <see cref="AtmosphereAndFlashlightState"/>.
    /// </summary>
    public sealed class SuburbAtmosphereController : MonoBehaviour
    {
        [SerializeField] private Light _sunLight;
        [SerializeField] private Volume _globalVolume;
        [SerializeField] private Light _playerFlashlight;
        [SerializeField] private Light[] _streetLights;
        [SerializeField] private Light _pharmacyBeaconLight;
        [SerializeField] private Light _loudExfilAlarmLight;
        [SerializeField] private Light _quietExfilBeaconLight;
        [SerializeField] private Material _skyboxMaterial;

        private AtmosphereAndFlashlightState _state;
        private RaidGameCoordinator _coordinator;
        private Material _runtimeSkyboxMaterial;
        private VolumeProfile _runtimeVolumeProfile;
        private Vignette _runtimeVignette;
        private ChromaticAberration _runtimeChromatic;
        private ColorAdjustments _runtimeColorAdj;
        private float _flickerClock;
        private RaidTimeOfDayPreset _appliedPreset = (RaidTimeOfDayPreset)(-1);
        private float _baseFlashlightRange = 48.0f;
        private bool _baseFlashlightRangeCaptured;
        private bool _tacticalLightUpgraded;
        private float _tacticalRangeMultiplier = 1.35f;
        private float _tacticalIntensityMultiplier = 1.30f;
        private bool _hasManualTacLightOverride;

        public AtmosphereAndFlashlightState State => _state;
        public Light PlayerFlashlight => _playerFlashlight;
        public bool IsTacticalLightUpgradeActive => _tacticalLightUpgraded;
        public float TacticalLightRangeMultiplier => _tacticalLightUpgraded ? _tacticalRangeMultiplier : 1.0f;
        public float TacticalLightIntensityMultiplier => _tacticalLightUpgraded ? _tacticalIntensityMultiplier : 1.0f;

        public void SetTacticalLightUpgrade(bool active, float rangeMultiplier = 1.35f, float intensityMultiplier = 1.30f)
        {
            _hasManualTacLightOverride = true;
            _tacticalLightUpgraded = active;
            _tacticalRangeMultiplier = Mathf.Max(1.0f, rangeMultiplier);
            _tacticalIntensityMultiplier = Mathf.Max(1.0f, intensityMultiplier);
            SyncFlashlightVisual();
        }

        public void ClearManualTacticalLightOverride()
        {
            _hasManualTacLightOverride = false;
        }

        public void BindState(AtmosphereAndFlashlightState state, RaidGameCoordinator coordinator)
        {
            _state = state;
            _coordinator = coordinator;
            ApplyPresetImmediate(state != null ? state.TimeOfDay : RaidTimeOfDayPreset.LateAutumnDay);
            SyncFlashlightVisual();
        }

        private void Awake()
        {
            if (_sunLight == null)
            {
                GameObject sunGo = GameObject.Find("SunLight");
                if (sunGo != null) _sunLight = sunGo.GetComponent<Light>();
            }

            if (_globalVolume == null)
            {
                Volume[] volumes = FindObjectsByType<Volume>(FindObjectsInactive.Exclude);
                for (int i = 0; i < volumes.Length; i++)
                {
                    if (volumes[i] != null && volumes[i].isGlobal)
                    {
                        _globalVolume = volumes[i];
                        break;
                    }
                }
                if (_globalVolume == null && volumes.Length > 0)
                {
                    _globalVolume = volumes[0];
                }
            }

            if (_globalVolume != null && _globalVolume.profile != null)
            {
                _runtimeVolumeProfile = _globalVolume.profile;
                _runtimeVolumeProfile.TryGet(out _runtimeVignette);
                _runtimeVolumeProfile.TryGet(out _runtimeChromatic);
                _runtimeVolumeProfile.TryGet(out _runtimeColorAdj);
            }

            if (_playerFlashlight != null && !_baseFlashlightRangeCaptured)
            {
                _baseFlashlightRange = _playerFlashlight.range > 1f ? _playerFlashlight.range : 48.0f;
                _baseFlashlightRangeCaptured = true;
            }

            ZseRenderingLayers.ConfigureFlashlight(_playerFlashlight);
            ZseRenderingLayers.ConfigureAllWorldLightsInActiveScene(_playerFlashlight);

            if (_skyboxMaterial != null)
            {
                _runtimeSkyboxMaterial = new Material(_skyboxMaterial) { name = _skyboxMaterial.name };
            }
        }

        private void OnDestroy()
        {
            if (_runtimeSkyboxMaterial != null)
            {
                if (RenderSettings.skybox == _runtimeSkyboxMaterial)
                {
                    RenderSettings.skybox = _skyboxMaterial;
                }
                Destroy(_runtimeSkyboxMaterial);
                _runtimeSkyboxMaterial = null;
            }

            if (_runtimeVolumeProfile != null)
            {
                Destroy(_runtimeVolumeProfile);
                _runtimeVolumeProfile = null;
            }
        }

        private void Update()
        {
            _flickerClock += Time.deltaTime;

            if (_state != null && _state.TimeOfDay != _appliedPreset)
            {
                ApplyPresetImmediate(_state.TimeOfDay);
            }

            SyncFlashlightVisual();
            UpdateBeaconAndLampMotion();
            UpdateInfectionAndVitalsPostFx();
        }

        public void ApplyPresetImmediate(RaidTimeOfDayPreset preset)
        {
            _appliedPreset = preset;
            bool isNight = preset == RaidTimeOfDayPreset.QuarantineNight;

            if (_sunLight != null)
            {
                _sunLight.color = isNight ? ZseArtPalette.NightMoonKey : ZseArtPalette.AutumnSunWarm;
                _sunLight.intensity = isNight ? 0.72f : 2.32f;
                _sunLight.transform.rotation = isNight
                    ? Quaternion.Euler(44f, 212f, 0f)
                    : Quaternion.Euler(28f, 224f, 0f);
                _sunLight.shadows = LightShadows.Soft;
                _sunLight.shadowStrength = isNight ? 0.62f : 0.70f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (isNight)
            {
                RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient;
                RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient;
                RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                RenderSettings.fogDensity = 0.022f;
            }
            else
            {
                RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                RenderSettings.fogDensity = 0.0048f;
            }

            Material skyMat = _runtimeSkyboxMaterial != null ? _runtimeSkyboxMaterial : _skyboxMaterial;
            if (skyMat != null)
            {
                RenderSettings.skybox = skyMat;
                if (skyMat.HasProperty("_Exposure"))
                {
                    skyMat.SetFloat("_Exposure", isNight ? 0.42f : 1.15f);
                }

                if (skyMat.HasProperty("_Tint"))
                {
                    skyMat.SetColor("_Tint", isNight
                        ? new Color(0.32f, 0.44f, 0.62f, 1f)
                        : new Color(0.62f, 0.62f, 0.60f, 1f));
                }
            }

            if (_streetLights != null)
            {
                for (int i = 0; i < _streetLights.Length; i++)
                {
                    if (_streetLights[i] == null) continue;
                    // Disable streetlamps during daytime to save Forward+ light-cluster budget on 8 GB GPUs.
                    _streetLights[i].enabled = isNight;
                    if (isNight)
                    {
                        _streetLights[i].intensity = 92.0f;
                        _streetLights[i].range = 24.0f;
                        _streetLights[i].spotAngle = 105f;
                        _streetLights[i].color = ZseArtPalette.StreetLampWarm;
                    }
                }
            }

            if (_runtimeColorAdj != null)
            {
                _runtimeColorAdj.postExposure.overrideState = true;
                _runtimeColorAdj.postExposure.value = isNight ? 0.05f : 0.28f;
            }
        }

        private void SyncFlashlightVisual()
        {
            if (_playerFlashlight == null)
            {
                return;
            }

            if (!_baseFlashlightRangeCaptured)
            {
                _baseFlashlightRange = _playerFlashlight.range > 1f ? _playerFlashlight.range : 48.0f;
                _baseFlashlightRangeCaptured = true;
            }

            ZseRenderingLayers.ConfigureFlashlight(_playerFlashlight);

            if (!_hasManualTacLightOverride && _coordinator != null && _coordinator.CombatBridge != null)
            {
                bool upgraded = _coordinator.CombatBridge.IsTacticalLightEquippedAndActive;
                _tacticalLightUpgraded = upgraded;
                _tacticalRangeMultiplier = upgraded
                    ? Mathf.Max(1.0f, _coordinator.CombatBridge.ActiveTacticalLightRangeMultiplier)
                    : 1.0f;
                _tacticalIntensityMultiplier = upgraded ? 1.22f : 1.0f;
            }

            bool shouldBeOn = _state != null && _state.IsFlashlightOn &&
                              (_coordinator == null || _coordinator.CurrentPhase == GameLoopPhase.InRaid);
            if (_playerFlashlight.enabled != shouldBeOn)
            {
                _playerFlashlight.enabled = shouldBeOn;
            }

            float rangeMul = _tacticalLightUpgraded ? _tacticalRangeMultiplier : 1.0f;
            float targetRange = _baseFlashlightRange * rangeMul;
            if (Mathf.Abs(_playerFlashlight.range - targetRange) > 0.01f)
            {
                _playerFlashlight.range = targetRange;
            }

            if (shouldBeOn)
            {
                // Crisp high-candela URP Linear HDR tactical flashlight beam (strictly 1 SpotLight; FP viewmodels excluded via Rendering Layers).
                float baseIntensity = _state.IsNight ? 122.0f : 44.0f;
                float intensity = baseIntensity * (_tacticalLightUpgraded ? _tacticalIntensityMultiplier : 1.0f);
                if (_state.BatteryPercent < 15f)
                {
                    float flicker = Mathf.PerlinNoise(_flickerClock * 18f, 0.5f) > 0.32f ? 1f : 0.25f;
                    intensity *= flicker;
                }

                _playerFlashlight.intensity = intensity;
            }
        }

        private void UpdateBeaconAndLampMotion()
        {
            // Subtle faulty-neon flicker on Linden-Apotheke red cross beacon
            if (_pharmacyBeaconLight != null)
            {
                float n = Mathf.PerlinNoise(_flickerClock * 6.5f, 1.3f);
                float baseInt = (_state != null && _state.IsNight) ? 26.0f : 9.0f;
                _pharmacyBeaconLight.intensity = n < 0.14f ? baseInt * 0.25f : baseInt;
            }

            // Quiet exfil subtle warm amber breathing flare glow
            if (_quietExfilBeaconLight != null)
            {
                float pulse = 0.80f + 0.25f * Mathf.Sin(_flickerClock * 2.6f);
                _quietExfilBeaconLight.intensity = ((_state != null && _state.IsNight) ? 24.0f : 10.0f) * pulse;
            }

            // Loud exfil red emergency alarm strobe (dramatic when extracting!)
            if (_loudExfilAlarmLight != null)
            {
                bool alarmActive = _coordinator != null && _coordinator.Extraction != null &&
                                   _coordinator.Extraction.IsExtracting &&
                                   _coordinator.Extraction.ActiveZone != null &&
                                   _coordinator.Extraction.ActiveZone.EmitsAlarmNoise;
                float speed = alarmActive ? 14.0f : 2.2f;
                float wave = 0.5f + 0.5f * Mathf.Sin(_flickerClock * speed);
                _loudExfilAlarmLight.intensity = alarmActive
                    ? Mathf.Lerp(6.0f, 55.0f, wave)
                    : Mathf.Lerp(3.5f, 14.0f, wave);
            }
        }

        private void UpdateInfectionAndVitalsPostFx()
        {
            if (_runtimeVignette == null || _coordinator == null)
            {
                return;
            }

            bool inRaid = _coordinator.CurrentPhase == GameLoopPhase.InRaid;
            bool infected = inRaid && _coordinator.Infection != null && _coordinator.Infection.IsInfected;
            bool critical = infected && _coordinator.Infection.Stage == InfectionStage.InfectedCritical;
            float hpPct = (inRaid && _coordinator.CombatBridge != null && _coordinator.CombatBridge.CombatState != null && _coordinator.CombatBridge.CombatState.MaxHp > 0)
                ? (float)_coordinator.CombatBridge.CombatState.CurrentHp / _coordinator.CombatBridge.CombatState.MaxHp
                : 1f;

            float baseVignette = (_state != null && _state.IsNight) ? 0.34f : 0.24f;
            Color targetColor = ZseArtPalette.CoolShadowBase;
            float targetIntensity = baseVignette;
            float targetChromatic = 0.03f;

            if (infected)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_flickerClock * (critical ? 7.0f : 3.2f));
                targetColor = Color.Lerp(ZseArtPalette.CoolShadowBase, ZseArtPalette.MedicalInfectionRed, critical ? 0.85f : 0.62f);
                targetIntensity = baseVignette + (critical ? 0.24f : 0.14f) * (0.65f + 0.35f * pulse);
                targetChromatic = critical ? 0.28f : 0.14f;
            }
            else if (hpPct < 0.35f)
            {
                targetColor = Color.Lerp(ZseArtPalette.CoolShadowBase, ZseArtPalette.MedicalInfectionRed, 0.55f);
                targetIntensity = baseVignette + 0.16f;
                targetChromatic = 0.10f;
            }

            _runtimeVignette.color.overrideState = true;
            _runtimeVignette.color.value = Color.Lerp(_runtimeVignette.color.value, targetColor, Time.deltaTime * 5f);
            _runtimeVignette.intensity.overrideState = true;
            _runtimeVignette.intensity.value = Mathf.Lerp(_runtimeVignette.intensity.value, targetIntensity, Time.deltaTime * 5f);

            if (_runtimeChromatic != null)
            {
                _runtimeChromatic.intensity.overrideState = true;
                _runtimeChromatic.intensity.value = Mathf.Lerp(_runtimeChromatic.intensity.value, targetChromatic, Time.deltaTime * 5f);
            }
        }
    }
}
