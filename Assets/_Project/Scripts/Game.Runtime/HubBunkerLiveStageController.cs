using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Drives all live 3D progression, reactive station hardware, hero weapon bench showcase,
    /// garage shutter + Zivilschutz SUV, 3D tactical map table pins/route arc, shortwave radio
    /// trader mood, crew pantry shelves, and 4-slot Co-op airlock readiness lamps in Hub_Bunker.unity.
    /// </summary>
    public sealed class HubBunkerLiveStageController : MonoBehaviour
    {
        [Header("Bunker Root & Dynamic Props")]
        [SerializeField] private Transform _bunkerRoot;
        [SerializeField] private Transform _crewCharactersRoot;
        [SerializeField] private GameObject _garageVehicleInstance;

        [Header("Station Lights")]
        [SerializeField] private Light _workbenchSpotLight;
        [SerializeField] private Light _medbayAccentLight;
        [SerializeField] private Light _garageBayLight;
        [SerializeField] private Light _garageVehicleHeadlight;
        [SerializeField] private Light _mapTableLampLight;
        [SerializeField] private Light _radioAccentLight;
        [SerializeField] private Light _crewWarmLight;
        [SerializeField] private Light _crewWarnLight;
        [SerializeField] private Light _airlockAccentLight;

        [Header("Status Lamp Materials")]
        [SerializeField] private Material _matLampIdle;
        [SerializeField] private Material _matLampAmber;
        [SerializeField] private Material _matLampGreen;
        [SerializeField] private Material _matLampRed;

        // Resolved modular transforms inside Env_HubBunker
        private GameObject _workbenchLv1;
        private GameObject _workbenchLv2;
        private GameObject _workbenchLv3;
        private GameObject _medbayLv1;
        private GameObject _medbayLv2;
        private GameObject _medbayLv3;
        private GameObject _medbayAlarmBeacon;
        private Transform _garageShutter;
        private GameObject _garageStatusBeacon;
        private GameObject _garageLv1;
        private GameObject _garageLv2;
        private GameObject _garageLv3;
        private GameObject _garageVehicleKit;
        private Transform _radioNeedle;
        private GameObject _radioStatusLed;
        private GameObject _crewWarnBeacon;

        private readonly GameObject[] _crewFoodClusters = new GameObject[6];
        private readonly GameObject[] _crewWaterClusters = new GameObject[6];
        private readonly Dictionary<string, GameObject> _crewSpecBays = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<string, GameObject> _crewCharacters = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly List<SeatedCrewAnimState> _seatedCrewAnimStates = new List<SeatedCrewAnimState>(5);
        private readonly GameObject[] _coopLamps = new GameObject[4];
        private readonly GameObject[] _coopKits = new GameObject[4];

        private sealed class SeatedCrewAnimState
        {
            public string RoleId;
            public Transform Root;
            public Transform SpineBone;
            public Quaternion BaseSpineLocalRot;
            public Transform HeadBone;
            public Quaternion BaseHeadLocalRot;
            public SkinnedMeshRenderer FaceSmr;
            public int BlinkBlendIndex = -1;
            public float PhaseOffset;
            public float NextBlinkTime;
            public float BlinkProgress = -1f;
            public bool PoseAndBonesInitialized;
        }

        // Anchors
        private Transform _workbenchWeaponAnchor;
        private readonly Transform[] _armoryWeaponAnchors = new Transform[4];
        private Transform _mapAnchorTL;
        private Transform _mapAnchorTR;
        private Transform _mapAnchorBL;
        private Transform _mapAnchorBR;

        // Dynamic 3D instances (Map Pins, Route Arc, Workbench Hero Weapon, Armory Rack, Craft Sparks)
        private Transform _mapPinsRoot;
        private Transform _homebasePin3D;
        private readonly Dictionary<string, Transform> _sectorPins3D = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly Dictionary<string, Renderer> _sectorPinCaps = new Dictionary<string, Renderer>(StringComparer.Ordinal);
        private Transform _selectedSectorHalo;
        private Transform _routeDashRoot;
        private readonly List<LineRenderer> _routeDashLines = new List<LineRenderer>(64);
        private readonly List<Vector2> _routeWaypointsBuffer = new List<Vector2>(24);
        private readonly List<TacticalMapRoutePlanner.RouteDashSegment> _routeDashSegmentsBuffer = new List<TacticalMapRoutePlanner.RouteDashSegment>(96);
        private ParticleSystem _craftSparkPs;

        private Transform _benchInspectionPivot;
        private GameObject _benchWeaponInstance;
        private string _benchWeaponId = string.Empty;
        private WeaponAttachmentFlags _benchWeaponMods = WeaponAttachmentFlags.None;
        private bool _benchWeaponPlacedForInspection;
        private readonly List<GameObject> _benchModInstances = new List<GameObject>(4);
        private readonly List<GameObject> _armoryWeaponInstances = new List<GameObject>(4);
        private string _armorySignature = string.Empty;

        // Modding showcase & interactive inspection state
        private bool _hasModdingOverride;
        private string _moddingOverrideWeaponId = string.Empty;
        private WeaponAttachmentFlags _moddingOverrideMods = WeaponAttachmentFlags.None;
        private bool _moddingInteractiveInspection;
        private bool _moddingSpotlightBoost;
        private float _moddingOrbitTargetYaw;
        private float _moddingOrbitTargetPitch;
        private float _moddingOrbitCurrentYaw;
        private float _moddingOrbitCurrentPitch;
        private float _workbenchSpotlightBoostBlend;
        private LoadoutSelection _lastAppliedLoadout;
        private bool _hasLastAppliedLoadout;

        // Runtime animation state
        private bool _resolved;
        private float _clock;
        private float _shutterTargetScaleY = 1f;
        private float _shutterCurrentScaleY = 1f;
        private Vector3 _radioNeedleBaseLocalPos;
        private bool _radioNeedleBaseRecorded;
        private float _radioNeedleTargetOffset;
        private float _radioNeedleCurrentOffset;
        private Color _radioTargetColor = new Color(0.36f, 0.77f, 0.49f, 1f);
        private float _craftFlashTimer;
        private float _tradeFlashTimer;

        // Cached inspection state for PlayMode verification tests
        public int AppliedWorkbenchLevel { get; private set; } = 1;
        public int AppliedMedbayLevel { get; private set; } = 1;
        public int AppliedGarageLevel { get; private set; } = 0;
        public bool AppliedVehicleUnlocked { get; private set; }
        public bool AppliedInfectedInHub { get; private set; }
        public string AppliedTraderId { get; private set; } = "trader_medic";
        public string AppliedSectorId { get; private set; } = ProfileSaveRecord.DefaultSectorId;
        public CrewSupplyStatus AppliedCrewSupplyStatus { get; private set; } = CrewSupplyStatus.NoCrew;
        public int VisibleFoodClusters { get; private set; }
        public int VisibleWaterClusters { get; private set; }
        public int RegisteredCrewCharacterCount => _crewCharacters.Count;
        public int ActiveCrewCharacterCount { get; private set; }
        public bool IsCrewCharacterVisible(string roleId) =>
            !string.IsNullOrEmpty(roleId) &&
            _crewCharacters.TryGetValue(roleId, out GameObject go) &&
            go != null &&
            go.activeSelf;
        public bool IsCrewSpecBayVisible(string roleId) =>
            !string.IsNullOrEmpty(roleId) &&
            _crewSpecBays.TryGetValue(roleId, out GameObject go) &&
            go != null &&
            go.activeSelf;
        public int ActiveCoopSlots { get; private set; } = 1;
        public string ShowcaseWorkbenchWeaponId => _benchWeaponId;
        public WeaponAttachmentFlags ShowcaseWorkbenchMods => _benchWeaponMods;
        public Transform WorkbenchWeaponAnchor => _workbenchWeaponAnchor;
        public bool IsModdingInteractiveInspectionActive => _moddingInteractiveInspection;
        public float ModdingOrbitYaw => _moddingOrbitCurrentYaw;
        public float ModdingOrbitPitch => _moddingOrbitCurrentPitch;
        public float ModdingOrbitTargetYaw => _moddingOrbitTargetYaw;
        public float ModdingOrbitTargetPitch => _moddingOrbitTargetPitch;
        public float GarageShutterOpenRatio => 1f - Mathf.Clamp01((_shutterCurrentScaleY - 0.10f) / 0.90f);
        public bool IsGarageVehicleVisible => _garageVehicleInstance != null && _garageVehicleInstance.activeSelf;
        public bool HasMapTableAnchors => _mapAnchorTL != null && _mapAnchorTR != null && _mapAnchorBL != null && _mapAnchorBR != null;

        private void Awake()
        {
            ResolveHierarchyIfNeeded();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _clock += dt;

            if (_craftFlashTimer > 0f) _craftFlashTimer = Mathf.Max(0f, _craftFlashTimer - dt);
            if (_tradeFlashTimer > 0f) _tradeFlashTimer = Mathf.Max(0f, _tradeFlashTimer - dt);

            AnimateGarageShutter(dt);
            AnimateRadioNeedleAndLights(dt);
            AnimateModdingInspection(dt);
            AnimateMapSelectionHalo();
            AnimateStationAmbiences();
        }

        private void LateUpdate()
        {
            AnimateSeatedCrewCharacters(Time.deltaTime);
        }

        public void ConfigureReferences(
            Transform bunkerRoot,
            GameObject garageVehicleInstance,
            Light workbenchSpotLight,
            Light medbayAccentLight,
            Light garageBayLight,
            Light garageVehicleHeadlight,
            Light mapTableLampLight,
            Light radioAccentLight,
            Light crewWarmLight,
            Light crewWarnLight,
            Light airlockAccentLight,
            Material matIdle,
            Material matAmber,
            Material matGreen,
            Material matRed,
            Transform crewCharactersRoot = null)
        {
            _bunkerRoot = bunkerRoot;
            _crewCharactersRoot = crewCharactersRoot;
            _garageVehicleInstance = garageVehicleInstance;
            _workbenchSpotLight = workbenchSpotLight;
            _medbayAccentLight = medbayAccentLight;
            _garageBayLight = garageBayLight;
            _garageVehicleHeadlight = garageVehicleHeadlight;
            _mapTableLampLight = mapTableLampLight;
            _radioAccentLight = radioAccentLight;
            _crewWarmLight = crewWarmLight;
            _crewWarnLight = crewWarnLight;
            _airlockAccentLight = airlockAccentLight;
            _matLampIdle = matIdle;
            _matLampAmber = matAmber;
            _matLampGreen = matGreen;
            _matLampRed = matRed;
            _resolved = false;
            ResolveHierarchyIfNeeded();
        }

        public void ResolveHierarchyIfNeeded()
        {
            if (_resolved)
            {
                return;
            }

            if (_bunkerRoot == null)
            {
                GameObject env = GameObject.Find("Env_HubBunker");
                if (env != null)
                {
                    _bunkerRoot = env.transform;
                }
            }

            if (_bunkerRoot == null)
            {
                return;
            }

            if (_crewCharactersRoot == null && _bunkerRoot.parent != null)
            {
                _crewCharactersRoot = _bunkerRoot.parent.Find("CrewCharacters");
            }

            _workbenchLv1 = FindChildObj("Mod_Workbench_Lv1");
            _workbenchLv2 = FindChildObj("Mod_Workbench_Lv2");
            _workbenchLv3 = FindChildObj("Mod_Workbench_Lv3");
            _medbayLv1 = FindChildObj("Mod_Medbay_Lv1");
            _medbayLv2 = FindChildObj("Mod_Medbay_Lv2");
            _medbayLv3 = FindChildObj("Mod_Medbay_Lv3");
            _medbayAlarmBeacon = FindChildObj("Mod_Medbay_AlarmBeacon");
            _garageShutter = FindChildTransform("Mod_Garage_Shutter");
            _garageStatusBeacon = FindChildObj("Mod_Garage_StatusBeacon");
            _garageLv1 = FindChildObj("Mod_Garage_Lv1");
            _garageLv2 = FindChildObj("Mod_Garage_Lv2");
            _garageLv3 = FindChildObj("Mod_Garage_Lv3");
            _garageVehicleKit = FindChildObj("Mod_Garage_VehicleKit");
            _radioNeedle = FindChildTransform("Mod_Radio_Needle");
            _radioStatusLed = FindChildObj("Mod_Radio_StatusLed");
            _crewWarnBeacon = FindChildObj("Mod_Crew_WarnBeacon");

            if (_radioNeedle != null && !_radioNeedleBaseRecorded)
            {
                _radioNeedleBaseLocalPos = _radioNeedle.localPosition;
                _radioNeedleBaseRecorded = true;
            }

            for (int i = 0; i < 6; i++)
            {
                _crewFoodClusters[i] = FindChildObj($"Mod_Crew_Food_{i}");
                _crewWaterClusters[i] = FindChildObj($"Mod_Crew_Water_{i}");
            }

            _crewSpecBays.Clear();
            RegisterSpecBay("crew_medic", "Mod_Crew_Spec_Medic");
            RegisterSpecBay("crew_weapons", "Mod_Crew_Spec_Weapons");
            RegisterSpecBay("crew_armor", "Mod_Crew_Spec_Armor");
            RegisterSpecBay("crew_cook", "Mod_Crew_Spec_Cook");
            RegisterSpecBay("crew_mechanic", "Mod_Crew_Spec_Mechanic");

            _crewCharacters.Clear();
            _seatedCrewAnimStates.Clear();
            RegisterCrewCharacter("crew_medic", "CrewChar_Medic", 0.3f);
            RegisterCrewCharacter("crew_weapons", "CrewChar_Weapons", 1.7f);
            RegisterCrewCharacter("crew_armor", "CrewChar_Armor", 3.1f);
            RegisterCrewCharacter("crew_cook", "CrewChar_Cook", 4.5f);
            RegisterCrewCharacter("crew_mechanic", "CrewChar_Mechanic", 5.8f);

            for (int i = 0; i < 4; i++)
            {
                _coopLamps[i] = FindChildObj($"Mod_Coop_Lamp_{i}");
                _coopKits[i] = FindChildObj($"Mod_Coop_Kit_{i}");
            }

            _workbenchWeaponAnchor = FindChildTransform("Anchor_Workbench_HeroWeapon");
            for (int i = 0; i < 4; i++)
            {
                _armoryWeaponAnchors[i] = FindChildTransform($"Anchor_ArmoryWeapon_{i}");
            }

            _mapAnchorTL = FindChildTransform("Anchor_Map_TL");
            _mapAnchorTR = FindChildTransform("Anchor_Map_TR");
            _mapAnchorBL = FindChildTransform("Anchor_Map_BL");
            _mapAnchorBR = FindChildTransform("Anchor_Map_BR");

            EnsureCraftSparks();
            _resolved = true;
        }

        public void ApplyFullState(
            PlayerProfileState profile,
            LoadoutSelection loadout,
            SectorCatalogConfig sectorCatalog,
            string selectedSectorId,
            RaidTimeOfDayPreset timeOfDay,
            string selectedTraderId,
            CoopLobbyState coopLobbyState,
            bool snapAnimations = false)
        {
            ResolveHierarchyIfNeeded();

            int wbLv = profile != null ? Mathf.Clamp(profile.BunkerWorkbenchLevel, 1, 3) : 1;
            int medLv = profile != null ? Mathf.Clamp(profile.BunkerMedbayLevel, 1, 3) : 1;
            int garLv = profile != null ? Mathf.Clamp(profile.BunkerGarageLevel, 0, 3) : 0;
            bool vehUnlocked = profile != null && profile.VehicleUnlocked;
            bool infected = profile != null && profile.IsInfectedInHub;

            AppliedWorkbenchLevel = wbLv;
            AppliedMedbayLevel = medLv;
            AppliedGarageLevel = garLv;
            AppliedVehicleUnlocked = vehUnlocked;
            AppliedInfectedInHub = infected;

            // 1. Workbench Tiers + Hero Weapon Showcase + Armory Rack
            _lastAppliedLoadout = loadout;
            _hasLastAppliedLoadout = true;
            SetActiveSafe(_workbenchLv1, wbLv >= 1);
            SetActiveSafe(_workbenchLv2, wbLv >= 2);
            SetActiveSafe(_workbenchLv3, wbLv >= 3);
            UpdateWorkbenchHeroWeapon(loadout);
            UpdateArmoryWeaponRack(profile);

            // 2. Medbay Tiers + Infection Status
            SetActiveSafe(_medbayLv1, medLv >= 1);
            SetActiveSafe(_medbayLv2, medLv >= 2);
            SetActiveSafe(_medbayLv3, medLv >= 3);
            SetRendererMaterial(_medbayAlarmBeacon, infected ? _matLampRed : _matLampIdle);

            // 3. Garage Shutter + Garage Tiers + Zivilschutz SUV & Expedition Kit
            _shutterTargetScaleY = garLv >= 1 ? 0.10f : 1.0f;
            if (snapAnimations)
            {
                _shutterCurrentScaleY = _shutterTargetScaleY;
                ApplyShutterScale();
            }

            SetActiveSafe(_garageLv1, garLv >= 1);
            SetActiveSafe(_garageLv2, garLv >= 2);
            SetActiveSafe(_garageLv3, garLv >= 3);
            SetActiveSafe(_garageVehicleInstance, vehUnlocked);
            SetActiveSafe(_garageVehicleKit, vehUnlocked);

            if (_garageBayLight != null)
            {
                _garageBayLight.enabled = garLv >= 1 || vehUnlocked;
                _garageBayLight.intensity = garLv >= 3 ? 22f : (garLv == 2 ? 17f : 12.5f);
            }

            if (_garageVehicleHeadlight != null)
            {
                _garageVehicleHeadlight.enabled = vehUnlocked && garLv >= 1;
            }

            Material garBeaconMat = vehUnlocked ? _matLampGreen : (garLv >= 1 ? _matLampAmber : _matLampRed);
            SetRendererMaterial(_garageStatusBeacon, garBeaconMat);

            // 4. 3D Tactical Map Table (Pins, Route Arc, Time-of-Day Lamp)
            ApplyTacticalMapState(sectorCatalog ?? SectorCatalogConfig.Default(), selectedSectorId, vehUnlocked, timeOfDay);

            // 5. Shortwave Radio Trader Station
            ApplyTraderStationState(selectedTraderId, snapAnimations);

            // 6. Crew Pantry Shelves, Specialist Gear Bays & Supply Warning
            ApplyCrewQuartersState(profile);

            // 7. Co-op Airlock 4 Readiness Lamps & Squad Staging Kits
            ApplyCoopAirlockState(coopLobbyState, infected);
        }

        public void ApplyTraderStationState(string traderId, bool snap = false)
        {
            ResolveHierarchyIfNeeded();
            string resolved = string.IsNullOrWhiteSpace(traderId) ? "trader_medic" : traderId.Trim();
            AppliedTraderId = resolved;

            Material ledMat;
            if (string.Equals(resolved, "trader_tech", StringComparison.Ordinal))
            {
                _radioNeedleTargetOffset = -0.15f; // 88.4 MHz (left inside glass window)
                _radioTargetColor = new Color(0.95f, 0.68f, 0.18f, 1f); // Workshop Amber
                ledMat = _matLampAmber;
            }
            else if (string.Equals(resolved, "trader_quartermaster", StringComparison.Ordinal))
            {
                _radioNeedleTargetOffset = 0.14f; // 164.2 MHz (right inside glass window)
                _radioTargetColor = new Color(0.88f, 0.30f, 0.22f, 1f); // Command Rust-Red
                ledMat = _matLampRed;
            }
            else
            {
                _radioNeedleTargetOffset = 0.03f; // 142.8 MHz (center-right inside glass window)
                _radioTargetColor = new Color(0.38f, 0.80f, 0.54f, 1f); // Clinical Moss-Green
                ledMat = _matLampGreen;
            }

            if (snap)
            {
                _radioNeedleCurrentOffset = _radioNeedleTargetOffset;
                ApplyRadioNeedleTransform();
            }

            SetRendererMaterial(_radioStatusLed, ledMat);
        }

        public void TriggerCraftingPulse()
        {
            _craftFlashTimer = 0.65f;
            if (_craftSparkPs != null)
            {
                _craftSparkPs.Play();
            }
        }

        public void TriggerTradePulse()
        {
            _tradeFlashTimer = 0.45f;
        }

        public bool TryProjectMapMarkersToViewport(
            Camera cam,
            out Vector2 homeViewport01,
            Dictionary<string, Vector2> sectorViewports01)
        {
            homeViewport01 = new Vector2(0.085f, 0.50f);
            if (sectorViewports01 != null)
            {
                sectorViewports01.Clear();
            }

            if (cam == null || !HasMapTableAnchors || _homebasePin3D == null || _sectorPins3D.Count == 0)
            {
                return false;
            }

            Vector3 normal = GetMapSurfaceNormal();
            Vector3 hp = cam.WorldToViewportPoint(_homebasePin3D.position + normal * 0.072f);
            if (hp.z <= 0.1f)
            {
                return false;
            }

            homeViewport01 = new Vector2(hp.x, 1f - hp.y);
            if (sectorViewports01 != null)
            {
                foreach (KeyValuePair<string, Transform> kvp in _sectorPins3D)
                {
                    if (kvp.Value == null) continue;
                    Vector3 vp = cam.WorldToViewportPoint(kvp.Value.position + normal * 0.078f);
                    if (vp.z > 0.1f)
                    {
                        sectorViewports01[kvp.Key] = new Vector2(vp.x, 1f - vp.y);
                    }
                }
            }

            return true;
        }

        public bool TryGetMapTableCornerViewports(
            Camera cam,
            out Vector2 tlTopDown01,
            out Vector2 trTopDown01,
            out Vector2 blTopDown01,
            out Vector2 brTopDown01,
            out Vector3 surfaceNormal)
        {
            tlTopDown01 = trTopDown01 = blTopDown01 = brTopDown01 = Vector2.zero;
            surfaceNormal = Vector3.up;
            ResolveHierarchyIfNeeded();
            if (cam == null || !HasMapTableAnchors)
            {
                return false;
            }

            Vector3 pTL = cam.WorldToViewportPoint(_mapAnchorTL.position);
            Vector3 pTR = cam.WorldToViewportPoint(_mapAnchorTR.position);
            Vector3 pBL = cam.WorldToViewportPoint(_mapAnchorBL.position);
            Vector3 pBR = cam.WorldToViewportPoint(_mapAnchorBR.position);
            if (pTL.z <= 0.05f || pTR.z <= 0.05f || pBL.z <= 0.05f || pBR.z <= 0.05f)
            {
                return false;
            }

            tlTopDown01 = new Vector2(pTL.x, 1f - pTL.y);
            trTopDown01 = new Vector2(pTR.x, 1f - pTR.y);
            blTopDown01 = new Vector2(pBL.x, 1f - pBL.y);
            brTopDown01 = new Vector2(pBR.x, 1f - pBR.y);
            surfaceNormal = GetMapSurfaceNormal();
            return true;
        }

        public bool TryProjectCoopLampsToViewport(Camera cam, Vector2[] lampViewportsTopDown01)
        {
            ResolveHierarchyIfNeeded();
            if (cam == null || lampViewportsTopDown01 == null || lampViewportsTopDown01.Length < 4)
            {
                return false;
            }

            bool anyVisible = false;
            for (int i = 0; i < 4; i++)
            {
                if (_coopLamps[i] == null)
                {
                    lampViewportsTopDown01[i] = new Vector2(-1f, -1f);
                    continue;
                }

                // Project slightly above each circular lamp housing so translucent name chips float directly over it (BUG-036)
                Vector3 worldPos = _coopLamps[i].transform.position + Vector3.up * 0.145f;
                Vector3 vp = cam.WorldToViewportPoint(worldPos);
                if (vp.z > 0.1f)
                {
                    lampViewportsTopDown01[i] = new Vector2(vp.x, 1f - vp.y);
                    anyVisible = true;
                }
                else
                {
                    lampViewportsTopDown01[i] = new Vector2(-1f, -1f);
                }
            }

            return anyVisible;
        }

        public bool TryGetBunkerStationVisibility(BunkerStationType station, out bool lv1, out bool lv2, out bool lv3)
        {
            ResolveHierarchyIfNeeded();
            switch (station)
            {
                case BunkerStationType.Workbench:
                    lv1 = _workbenchLv1 != null && _workbenchLv1.activeSelf;
                    lv2 = _workbenchLv2 != null && _workbenchLv2.activeSelf;
                    lv3 = _workbenchLv3 != null && _workbenchLv3.activeSelf;
                    return true;
                case BunkerStationType.Medbay:
                    lv1 = _medbayLv1 != null && _medbayLv1.activeSelf;
                    lv2 = _medbayLv2 != null && _medbayLv2.activeSelf;
                    lv3 = _medbayLv3 != null && _medbayLv3.activeSelf;
                    return true;
                case BunkerStationType.Garage:
                    lv1 = _garageLv1 != null && _garageLv1.activeSelf;
                    lv2 = _garageLv2 != null && _garageLv2.activeSelf;
                    lv3 = _garageLv3 != null && _garageLv3.activeSelf;
                    return true;
                default:
                    lv1 = lv2 = lv3 = false;
                    return false;
            }
        }

        // =========================================================================
        // PRIVATE HELPERS — MAP TABLE, WEAPONS, CREW & CO-OP
        // =========================================================================

        private void ApplyTacticalMapState(
            SectorCatalogConfig catalog,
            string selectedSectorId,
            bool vehicleUnlocked,
            RaidTimeOfDayPreset timeOfDay)
        {
            if (!HasMapTableAnchors || catalog == null)
            {
                return;
            }

            if (_mapPinsRoot == null)
            {
                var rootGo = new GameObject("MapTable_Dynamic3DPins");
                rootGo.transform.SetParent(transform, false);
                _mapPinsRoot = rootGo.transform;
            }

            Vector3 homePos = EvalMapSurfaceWorld(catalog.HomeBaseMapX, catalog.HomeBaseMapY);
            if (_homebasePin3D == null)
            {
                _homebasePin3D = CreateMapPin3D("Pin3D_Homebase", homePos, _matLampGreen, 0.036f, 0.055f);
            }
            else
            {
                _homebasePin3D.position = homePos;
            }

            SectorDefinition selectedDef = catalog.FindById(selectedSectorId) ?? catalog.Sectors[0];
            AppliedSectorId = selectedDef.SectorId;
            Vector3 selectedPos = homePos;

            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sec = catalog.Sectors[i];
                Vector3 pinPos = EvalMapSurfaceWorld(sec.MapX, sec.MapY);
                bool isSel = string.Equals(sec.SectorId, selectedDef.SectorId, StringComparison.Ordinal);
                if (isSel)
                {
                    selectedPos = pinPos;
                }

                Material capMat;
                if (sec.IsPlayableInBuild)
                {
                    capMat = _matLampAmber;
                }
                else if (sec.TravelMode == SectorTravelMode.Vehicle)
                {
                    capMat = vehicleUnlocked ? _matLampGreen : _matLampRed;
                }
                else
                {
                    capMat = _matLampIdle;
                }

                if (!_sectorPins3D.TryGetValue(sec.SectorId, out Transform pinTf) || pinTf == null)
                {
                    pinTf = CreateMapPin3D("Pin3D_" + sec.SectorId, pinPos, capMat, 0.028f, 0.048f, out Renderer capR);
                    _sectorPins3D[sec.SectorId] = pinTf;
                    _sectorPinCaps[sec.SectorId] = capR;
                }
                else
                {
                    pinTf.position = pinPos;
                    if (_sectorPinCaps.TryGetValue(sec.SectorId, out Renderer capR) && capR != null && capMat != null)
                    {
                        capR.sharedMaterial = capMat;
                    }
                }

                pinTf.localScale = isSel ? Vector3.one * 1.28f : Vector3.one;
            }

            // Selection Halo around active sector pin
            if (_selectedSectorHalo == null)
            {
                var haloGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                haloGo.name = "Map3D_SelectionHalo";
                haloGo.transform.SetParent(_mapPinsRoot, false);
                DestroyCollider(haloGo);
                haloGo.transform.localScale = new Vector3(0.095f, 0.004f, 0.095f);
                Renderer hr = haloGo.GetComponent<Renderer>();
                if (hr != null && _matLampAmber != null)
                {
                    hr.sharedMaterial = _matLampAmber;
                    hr.shadowCastingMode = ShadowCastingMode.Off;
                }
                _selectedSectorHalo = haloGo.transform;
            }

            _selectedSectorHalo.position = selectedPos + GetMapSurfaceNormal() * 0.006f;
            _selectedSectorHalo.rotation = Quaternion.FromToRotation(Vector3.up, GetMapSurfaceNormal());

            // Google-Maps-style dashed road route from Bunker 04 -> Selected Sector (#184)
            UpdateDashedRoadRoute(catalog, selectedDef, vehicleUnlocked);

            // Subtle Day vs Night drafting lamp shift
            if (_mapTableLampLight != null)
            {
                bool isNight = timeOfDay == RaidTimeOfDayPreset.QuarantineNight;
                _mapTableLampLight.color = isNight
                    ? new Color(0.70f, 0.82f, 1.0f, 1f)
                    : new Color(1.0f, 0.88f, 0.70f, 1f);
            }
        }

        private Vector3 EvalMapSurfaceWorld(float uNorm, float vTopDown)
        {
            Vector3 top = Vector3.Lerp(_mapAnchorTL.position, _mapAnchorTR.position, Mathf.Clamp01(uNorm));
            Vector3 bot = Vector3.Lerp(_mapAnchorBL.position, _mapAnchorBR.position, Mathf.Clamp01(uNorm));
            return Vector3.Lerp(top, bot, Mathf.Clamp01(vTopDown));
        }

        private Vector3 GetMapSurfaceNormal()
        {
            Vector3 right = (_mapAnchorTR.position - _mapAnchorTL.position).normalized;
            Vector3 down = (_mapAnchorBL.position - _mapAnchorTL.position).normalized;
            Vector3 n = Vector3.Cross(down, right).normalized;
            return n.y < 0f ? -n : n;
        }

        private Transform CreateMapPin3D(string pinName, Vector3 worldPos, Material capMat, float capDiameter, float stemHeight)
        {
            return CreateMapPin3D(pinName, worldPos, capMat, capDiameter, stemHeight, out _);
        }

        private Transform CreateMapPin3D(string pinName, Vector3 worldPos, Material capMat, float capDiameter, float stemHeight, out Renderer capRenderer)
        {
            var root = new GameObject(pinName);
            root.transform.SetParent(_mapPinsRoot, false);
            root.transform.position = worldPos;
            root.transform.rotation = Quaternion.FromToRotation(Vector3.up, GetMapSurfaceNormal());

            var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "Stem";
            stem.transform.SetParent(root.transform, false);
            stem.transform.localPosition = new Vector3(0f, stemHeight * 0.5f, 0f);
            stem.transform.localScale = new Vector3(0.008f, stemHeight * 0.5f, 0.008f);
            DestroyCollider(stem);
            Renderer stemR = stem.GetComponent<Renderer>();
            if (stemR != null && _matLampIdle != null)
            {
                stemR.sharedMaterial = _matLampIdle;
                stemR.shadowCastingMode = ShadowCastingMode.Off;
            }

            var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cap.name = "Cap";
            cap.transform.SetParent(root.transform, false);
            cap.transform.localPosition = new Vector3(0f, stemHeight, 0f);
            cap.transform.localScale = Vector3.one * capDiameter;
            DestroyCollider(cap);
            capRenderer = cap.GetComponent<Renderer>();
            if (capRenderer != null && capMat != null)
            {
                capRenderer.sharedMaterial = capMat;
                capRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            return root.transform;
        }

        private void UpdateDashedRoadRoute(SectorCatalogConfig catalog, SectorDefinition selectedDef, bool vehicleUnlocked)
        {
            if (_mapPinsRoot == null || catalog == null || selectedDef == null)
            {
                return;
            }

            if (_routeDashRoot == null)
            {
                var rootGo = new GameObject("Map3D_RouteArc");
                rootGo.transform.SetParent(_mapPinsRoot, false);
                _routeDashRoot = rootGo.transform;
            }

            Vector2 homeUv = new Vector2(catalog.HomeBaseMapX, catalog.HomeBaseMapY);
            Vector2 targetUv = new Vector2(selectedDef.MapX, selectedDef.MapY);
            TacticalMapRoutePlanner.GetRouteWaypoints(selectedDef.SectorId, homeUv, targetUv, _routeWaypointsBuffer);

            float tableW = Vector3.Distance(_mapAnchorTL.position, _mapAnchorTR.position);
            float tableH = Vector3.Distance(_mapAnchorTL.position, _mapAnchorBL.position);
            float aspect = tableH > 0.001f ? (tableW / tableH) : (16f / 9f);
            TacticalMapRoutePlanner.BuildDashedSegments(
                _routeWaypointsBuffer,
                aspect,
                dashLengthNormalizedHeight: 0.026f,
                gapLengthNormalizedHeight: 0.018f,
                _routeDashSegmentsBuffer);

            Vector3 normal = GetMapSurfaceNormal();
            bool isVehicleLocked = selectedDef.TravelMode == SectorTravelMode.Vehicle && !vehicleUnlocked;
            Material dashMat = isVehicleLocked && _matLampRed != null ? _matLampRed : _matLampAmber;
            Color dashColor = isVehicleLocked ? new Color(0.90f, 0.28f, 0.20f, 1f) : new Color(0.95f, 0.72f, 0.18f, 1f);
            const float mapSurfaceLift = 0.012f;

            int needed = _routeDashSegmentsBuffer.Count;
            while (_routeDashLines.Count < needed)
            {
                var segGo = new GameObject("Dash_" + _routeDashLines.Count);
                segGo.transform.SetParent(_routeDashRoot, false);
                LineRenderer lr = segGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.widthMultiplier = 0.0085f;
                lr.numCapVertices = 3;
                lr.numCornerVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.positionCount = 2;
                _routeDashLines.Add(lr);
            }

            for (int i = 0; i < _routeDashLines.Count; i++)
            {
                LineRenderer lr = _routeDashLines[i];
                if (lr == null)
                {
                    continue;
                }

                if (i >= needed)
                {
                    lr.gameObject.SetActive(false);
                    continue;
                }

                TacticalMapRoutePlanner.RouteDashSegment seg = _routeDashSegmentsBuffer[i];
                lr.gameObject.SetActive(true);
                lr.SetPosition(0, EvalMapSurfaceWorld(seg.StartUv.x, seg.StartUv.y) + normal * mapSurfaceLift);
                lr.SetPosition(1, EvalMapSurfaceWorld(seg.EndUv.x, seg.EndUv.y) + normal * mapSurfaceLift);
                if (dashMat != null && lr.sharedMaterial != dashMat)
                {
                    lr.sharedMaterial = dashMat;
                }
                lr.startColor = dashColor;
                lr.endColor = dashColor;
            }
        }

        public GameObject WorkbenchWeaponInstance => _benchWeaponInstance;

        public void SetModdingShowcaseWeapon(string weaponId, WeaponAttachmentFlags attachments, bool interactiveInspection)
        {
            ResolveHierarchyIfNeeded();

            _hasModdingOverride = true;
            _moddingInteractiveInspection = interactiveInspection;

            if (string.IsNullOrWhiteSpace(weaponId))
            {
                _moddingOverrideWeaponId = string.Empty;
                _moddingOverrideMods = WeaponAttachmentFlags.None;
                ClearWorkbenchWeapon();
                return;
            }

            _moddingOverrideWeaponId = weaponId.Trim();
            _moddingOverrideMods = attachments;

            if (_workbenchWeaponAnchor == null)
            {
                return;
            }

            ApplyWorkbenchShowcase(_moddingOverrideWeaponId, _moddingOverrideMods, _moddingInteractiveInspection);
        }

        public void ClearModdingShowcaseOverride()
        {
            _hasModdingOverride = false;
            _moddingOverrideWeaponId = string.Empty;
            _moddingOverrideMods = WeaponAttachmentFlags.None;
            _moddingInteractiveInspection = false;
            _moddingSpotlightBoost = false;
            _moddingOrbitTargetYaw = 0f;
            _moddingOrbitTargetPitch = 0f;
            _moddingOrbitCurrentYaw = 0f;
            _moddingOrbitCurrentPitch = 0f;
            ApplyInspectionPivotRotation();

            if (_hasLastAppliedLoadout)
            {
                UpdateWorkbenchHeroWeapon(_lastAppliedLoadout);
            }
            else if (_benchWeaponInstance != null && _workbenchWeaponAnchor != null)
            {
                PositionWorkbenchWeapon(_benchWeaponInstance, _benchWeaponId, interactiveInspection: false);
            }
        }

        public void AddModdingWeaponOrbit(float yawDeltaDegrees, float pitchDeltaDegrees)
        {
            _moddingOrbitTargetYaw += yawDeltaDegrees;
            _moddingOrbitTargetPitch = Mathf.Clamp(_moddingOrbitTargetPitch + pitchDeltaDegrees, -35f, 35f);
        }

        public void ResetModdingWeaponOrbit()
        {
            _moddingOrbitTargetYaw = 0f;
            _moddingOrbitTargetPitch = 0f;
        }

        public void SetModdingSpotlightBoost(bool active)
        {
            _moddingSpotlightBoost = active;
        }

        private void UpdateWorkbenchHeroWeapon(LoadoutSelection loadout)
        {
            if (_workbenchWeaponAnchor == null)
            {
                return;
            }

            if (_hasModdingOverride)
            {
                if (string.IsNullOrWhiteSpace(_moddingOverrideWeaponId))
                {
                    ClearWorkbenchWeapon();
                    return;
                }

                ApplyWorkbenchShowcase(_moddingOverrideWeaponId, _moddingOverrideMods, _moddingInteractiveInspection);
                return;
            }

            string targetWeaponId = loadout.TakeFirearm && !string.IsNullOrWhiteSpace(loadout.FirearmWeaponId)
                ? loadout.FirearmWeaponId.Trim()
                : (!string.IsNullOrWhiteSpace(loadout.MeleeWeaponId) ? loadout.MeleeWeaponId.Trim() : "gun_pistol_9mm");
            WeaponAttachmentFlags targetMods = loadout.TakeFirearm ? loadout.FirearmAttachments : WeaponAttachmentFlags.None;

            ApplyWorkbenchShowcase(targetWeaponId, targetMods, interactiveInspection: false);
        }

        private void ApplyWorkbenchShowcase(string targetWeaponId, WeaponAttachmentFlags targetMods, bool interactiveInspection)
        {
            if (_workbenchWeaponAnchor == null)
            {
                return;
            }

            if (_benchWeaponInstance != null &&
                string.Equals(_benchWeaponId, targetWeaponId, StringComparison.Ordinal) &&
                _benchWeaponMods == targetMods)
            {
                if (_benchWeaponPlacedForInspection != interactiveInspection)
                {
                    PositionWorkbenchWeapon(_benchWeaponInstance, targetWeaponId, interactiveInspection);
                }

                return;
            }

            ClearWorkbenchWeapon();

            // Always use the clean armless WP_*_World prefab via data-driven WeaponVisualCatalog
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            string worldPath = visualCatalog.GetWorldResourcePath(targetWeaponId);
            GameObject prefab = !string.IsNullOrEmpty(worldPath) ? Resources.Load<GameObject>(worldPath) : null;
            if (prefab == null)
            {
                string resPath = visualCatalog.GetFirstPersonResourcePath(targetWeaponId);
                prefab = !string.IsNullOrEmpty(resPath) ? Resources.Load<GameObject>(resPath) : null;
            }

            if (prefab == null)
            {
                return;
            }

            _benchWeaponInstance = Instantiate(prefab, _workbenchWeaponAnchor, worldPositionStays: false);
            _benchWeaponInstance.name = $"WorkbenchShowcase_{targetWeaponId}";
            StripNonVisualComponents(_benchWeaponInstance);

            _benchWeaponId = targetWeaponId;
            _benchWeaponMods = targetMods;

            visualCatalog.SyncStandardMagazineVisibility(_benchWeaponInstance.transform, targetWeaponId, targetMods);

            if (targetMods != WeaponAttachmentFlags.None)
            {
                WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
                weaponCatalog.TryGetWeapon(targetWeaponId, out WeaponDefinition targetWeaponDef);
                WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
                for (int i = 0; i < singleFlags.Length; i++)
                {
                    WeaponAttachmentFlags flag = singleFlags[i];
                    if ((targetMods & flag) == 0) continue;
                    if (targetWeaponDef != null && !targetWeaponDef.SupportsAttachment(flag)) continue;

                    GameObject modInst = visualCatalog.MountAttachmentOnWeapon(
                        _benchWeaponInstance.transform,
                        targetWeaponId,
                        flag,
                        null,
                        "BenchMod_");
                    if (modInst == null) continue;

                    StripNonVisualComponents(modInst);
                    _benchModInstances.Add(modInst);
                }
            }

            PositionWorkbenchWeapon(_benchWeaponInstance, targetWeaponId, interactiveInspection);
        }

        private Transform EnsureBenchInspectionPivot()
        {
            if (_workbenchWeaponAnchor == null)
            {
                return null;
            }

            if (_benchInspectionPivot == null)
            {
                Transform existing = _workbenchWeaponAnchor.Find("Workbench_InspectionPivot");
                if (existing != null)
                {
                    _benchInspectionPivot = existing;
                }
                else
                {
                    var pivotGo = new GameObject("Workbench_InspectionPivot");
                    pivotGo.transform.SetParent(_workbenchWeaponAnchor, worldPositionStays: false);
                    _benchInspectionPivot = pivotGo.transform;
                }
            }

            _benchInspectionPivot.localPosition = new Vector3(0f, 0.17f, 0f);
            return _benchInspectionPivot;
        }

        private void PositionWorkbenchWeapon(GameObject instance, string weaponId, bool interactiveInspection)
        {
            if (instance == null || _workbenchWeaponAnchor == null)
            {
                return;
            }

            WeaponVisualCatalog.Shared.TryGetWeapon(weaponId, out WeaponVisualEntry visualEntry);
            float baseScale = visualEntry != null ? visualEntry.WorkbenchScale : 1.0f;

            if (interactiveInspection)
            {
                Transform pivot = EnsureBenchInspectionPivot();
                Quaternion savedPivotRot = pivot.localRotation;
                pivot.localRotation = Quaternion.identity;

                instance.transform.SetParent(pivot, worldPositionStays: false);
                instance.transform.localScale = Vector3.one * baseScale;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.Euler(0f, 168f, 0f);

                SeatInstanceCenteredOnInspectionPivot(instance, pivot);
                pivot.localRotation = savedPivotRot;
                _benchWeaponPlacedForInspection = true;
            }
            else
            {
                if (_benchInspectionPivot != null)
                {
                    _benchInspectionPivot.localRotation = Quaternion.identity;
                }

                Vector3 benchEuler = visualEntry != null ? visualEntry.WorkbenchEuler : new Vector3(0f, 8f, 90f);
                instance.transform.SetParent(_workbenchWeaponAnchor, worldPositionStays: false);
                instance.transform.localScale = Vector3.one * baseScale;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.Euler(benchEuler);

                SeatInstanceFlushOnWorkbenchMat(instance, _workbenchWeaponAnchor.position);
                _benchWeaponPlacedForInspection = false;
            }
        }

        private static void SeatInstanceCenteredOnInspectionPivot(GameObject instance, Transform pivot)
        {
            if (instance == null || pivot == null)
            {
                return;
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(includeInactive: false);
            if (!TryComputeCombinedBounds(renderers, out Bounds combined))
            {
                return;
            }

            const float maxInspectionSpan = 0.88f;
            float maxSpan = Mathf.Max(combined.size.x, combined.size.y, combined.size.z);
            if (maxSpan > maxInspectionSpan)
            {
                instance.transform.localScale *= maxInspectionSpan / Mathf.Max(0.001f, maxSpan);
                if (!TryComputeCombinedBounds(renderers, out combined))
                {
                    return;
                }
            }

            instance.transform.position += (pivot.position - combined.center);
        }

        private static bool TryComputeCombinedBounds(Renderer[] renderers, out Bounds combined)
        {
            combined = default;
            if (renderers == null)
            {
                return false;
            }

            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!hasBounds)
                {
                    combined = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            return hasBounds;
        }

        public void SetWorkbenchWeaponWearAndDirt(float wearAmount01, float dirtAmount01)
        {
            if (_benchWeaponInstance == null) return;
            var mpb = new MaterialPropertyBlock();
            mpb.SetFloat("_WearAmount", Mathf.Clamp01(wearAmount01));
            mpb.SetFloat("_DirtAmount", Mathf.Clamp01(dirtAmount01));
            ApplyWearMpbRecursive(_benchWeaponInstance, mpb);
        }

        private static void ApplyWearMpbRecursive(GameObject root, MaterialPropertyBlock mpb)
        {
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                Material[] mats = rends[i].sharedMaterials;
                bool hasWeaponPbr = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].shader != null &&
                        string.Equals(mats[m].shader.name, "ZSE/WeaponPBR", StringComparison.Ordinal))
                    {
                        hasWeaponPbr = true;
                        break;
                    }
                }
                if (hasWeaponPbr)
                {
                    rends[i].SetPropertyBlock(mpb);
                }
            }
        }

        private static void SeatInstanceFlushOnWorkbenchMat(GameObject instance, Vector3 matCenterWorldPos)
        {
            if (instance == null)
            {
                return;
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!hasBounds)
                {
                    combined = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            if (!hasBounds)
            {
                return;
            }

            // Fit strictly within the 0.58m x 1.16m GunsmithMat safe interior (0.52m x 1.08m) even with Suppressor + Optic + ExtMag!
            const float maxMatWidthX = 0.52f;
            const float maxMatLengthZ = 1.08f;
            if (combined.size.x > maxMatWidthX || combined.size.z > maxMatLengthZ)
            {
                float fitRatio = Mathf.Min(
                    maxMatWidthX / Mathf.Max(0.001f, combined.size.x),
                    maxMatLengthZ / Mathf.Max(0.001f, combined.size.z));
                instance.transform.localScale *= fitRatio;
                hasBounds = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null || !renderers[i].enabled) continue;
                    if (!hasBounds)
                    {
                        combined = renderers[i].bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderers[i].bounds);
                    }
                }
            }

            // Center horizontally over the gunsmith mat anchor and rest lowest point flush on top of mat (+2mm clearance)
            Vector3 delta = new Vector3(
                matCenterWorldPos.x - combined.center.x,
                (matCenterWorldPos.y + 0.002f) - combined.min.y,
                matCenterWorldPos.z - combined.center.z);
            instance.transform.position += delta;
        }

        private void ClearWorkbenchWeapon()
        {
            for (int i = 0; i < _benchModInstances.Count; i++)
            {
                if (_benchModInstances[i] != null)
                {
                    _benchModInstances[i].SetActive(false);
                    DestroySafe(_benchModInstances[i]);
                }
            }
            _benchModInstances.Clear();

            if (_benchWeaponInstance != null)
            {
                _benchWeaponInstance.SetActive(false);
                DestroySafe(_benchWeaponInstance);
                _benchWeaponInstance = null;
            }
            _benchWeaponId = string.Empty;
            _benchWeaponMods = WeaponAttachmentFlags.None;
            _benchWeaponPlacedForInspection = false;
        }

        private void UpdateArmoryWeaponRack(PlayerProfileState profile)
        {
            if (_armoryWeaponAnchors[0] == null)
            {
                return;
            }

            IReadOnlyList<string> candidateWeapons = WeaponVisualCatalog.Shared.ArmoryRackOrderedWeaponIds;

            var owned = new List<string>(4);
            for (int i = 0; i < candidateWeapons.Count && owned.Count < 4; i++)
            {
                if (profile != null && profile.Stash.GetCount(candidateWeapons[i]) > 0)
                {
                    owned.Add(candidateWeapons[i]);
                }
            }

            string sig = string.Join("|", owned);
            if (string.Equals(sig, _armorySignature, StringComparison.Ordinal))
            {
                return;
            }

            _armorySignature = sig;
            for (int i = 0; i < _armoryWeaponInstances.Count; i++)
            {
                if (_armoryWeaponInstances[i] != null) DestroySafe(_armoryWeaponInstances[i]);
            }
            _armoryWeaponInstances.Clear();

            for (int i = 0; i < owned.Count && i < _armoryWeaponAnchors.Length; i++)
            {
                Transform anchor = _armoryWeaponAnchors[i];
                if (anchor == null) continue;
                WeaponVisualCatalog.Shared.TryGetWeapon(owned[i], out WeaponVisualEntry entry);
                string path = WeaponVisualCatalog.Shared.GetWorldResourcePath(owned[i]);
                GameObject prefab = !string.IsNullOrEmpty(path) ? Resources.Load<GameObject>(path) : null;
                if (prefab == null) continue;

                GameObject inst = Instantiate(prefab, anchor, worldPositionStays: false);
                inst.name = $"ArmoryRack_{owned[i]}";
                inst.transform.localPosition = Vector3.zero;
                Vector3 rackEuler = entry != null
                    ? entry.ArmoryRackEuler
                    : (owned[i].StartsWith("melee_", StringComparison.Ordinal) ? new Vector3(0f, 90f, 0f) : new Vector3(-90f, 90f, 0f));
                inst.transform.localRotation = Quaternion.Euler(rackEuler);
                inst.transform.localScale = Vector3.one;
                StripNonVisualComponents(inst);
                SeatArmoryWeaponInVerticalSlot(inst, anchor);
                _armoryWeaponInstances.Add(inst);
            }
        }

        /// <summary>
        /// BUG-059: Centers each armory rack weapon cleanly in its vertical pegboard column
        /// with uniform vertical orientation, bounded within the open cabinet interior above the shelf/helmet.
        /// </summary>
        private static void SeatArmoryWeaponInVerticalSlot(GameObject instance, Transform anchor)
        {
            if (instance == null || anchor == null)
            {
                return;
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!hasBounds)
                {
                    combined = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            if (!hasBounds)
            {
                return;
            }

            // Fit cleanly inside a 0.25m wide x 1.14m tall vertical column so adjacent weapons never overlap
            const float maxSlotWidth = 0.25f;
            const float maxSlotHeight = 1.14f;
            Vector3 localSizeX = anchor.InverseTransformVector(new Vector3(combined.size.x, 0f, 0f));
            Vector3 localSizeZ = anchor.InverseTransformVector(new Vector3(0f, 0f, combined.size.z));
            float widthAcrossRack = Mathf.Abs(localSizeX.x) + Mathf.Abs(localSizeZ.x);
            float heightInRack = combined.size.y;
            if (widthAcrossRack > maxSlotWidth || heightInRack > maxSlotHeight)
            {
                float fit = Mathf.Min(
                    maxSlotWidth / Mathf.Max(0.001f, widthAcrossRack),
                    maxSlotHeight / Mathf.Max(0.001f, heightInRack));
                instance.transform.localScale *= Mathf.Clamp(fit, 0.55f, 1.0f);
                hasBounds = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null || !renderers[i].enabled) continue;
                    if (!hasBounds)
                    {
                        combined = renderers[i].bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderers[i].bounds);
                    }
                }
            }

            // Center geometric bounds on the anchor point
            Vector3 delta = anchor.position - combined.center;
            instance.transform.position += delta;

            // Clamp vertical world bounds strictly inside open pegboard interior [0.74m .. 1.94m]
            float minY = combined.min.y + delta.y;
            float maxY = combined.max.y + delta.y;
            if (minY < 0.74f)
            {
                instance.transform.position += Vector3.up * (0.74f - minY);
            }
            else if (maxY > 1.94f)
            {
                instance.transform.position -= Vector3.up * (maxY - 1.94f);
            }
        }

        private void ApplyCrewQuartersState(PlayerProfileState profile)
        {
            int foodCount = profile != null ? profile.Stash.GetCount("loot_canned_food") : 0;
            int waterCount = profile != null ? profile.Stash.GetCount("loot_water_bottle") : 0;

            int visibleFood = Mathf.Clamp(foodCount, 0, _crewFoodClusters.Length);
            int visibleWater = Mathf.Clamp(waterCount, 0, _crewWaterClusters.Length);
            VisibleFoodClusters = visibleFood;
            VisibleWaterClusters = visibleWater;

            for (int i = 0; i < _crewFoodClusters.Length; i++)
            {
                SetActiveSafe(_crewFoodClusters[i], i < visibleFood);
            }

            for (int i = 0; i < _crewWaterClusters.Length; i++)
            {
                SetActiveSafe(_crewWaterClusters[i], i < visibleWater);
            }

            int activeCrewChars = 0;
            foreach (KeyValuePair<string, GameObject> kvp in _crewCharacters)
            {
                bool hired = profile != null && profile.HasCrewRole(kvp.Key);
                SetActiveSafe(kvp.Value, hired);
                if (hired && kvp.Value != null)
                {
                    activeCrewChars++;
                    EnsureSeatedCrewAnimInitializedByRole(kvp.Key);
                }
            }
            ActiveCrewCharacterCount = activeCrewChars;

            // Hide legacy crew placeholder items (armor stand, med case, ammo crate, pot, toolbox)
            // whenever a seated V3 crew character exists for that role (Issue #202).
            foreach (KeyValuePair<string, GameObject> kvp in _crewSpecBays)
            {
                bool hasSeatedCharacter = _crewCharacters.TryGetValue(kvp.Key, out GameObject crewChar) && crewChar != null;
                bool hired = profile != null && profile.HasCrewRole(kvp.Key);
                SetActiveSafe(kvp.Value, hired && !hasSeatedCharacter);
            }

            CrewSupplyStatus status = CrewSystem.GetSupplyStatus(profile);
            AppliedCrewSupplyStatus = status;
            bool warn = status == CrewSupplyStatus.Undersupplied;
            SetRendererMaterial(_crewWarnBeacon, warn ? _matLampRed : (status == CrewSupplyStatus.Supplied ? _matLampGreen : _matLampIdle));
            if (_crewWarnLight != null)
            {
                _crewWarnLight.enabled = warn;
            }
        }

        private void ApplyCoopAirlockState(CoopLobbyState lobby, bool localInfected)
        {
            bool isActive = lobby != null && (lobby.IsHost || lobby.IsClient);
            int activeSlots = 0;

            for (int slot = 0; slot < 4; slot++)
            {
                CoopLobbyMember member = isActive ? lobby.GetSlot(slot) : null;
                bool occupied = member != null || (!isActive && slot == 0);
                bool infected = member != null ? member.IsInfectedInHub : (!isActive && slot == 0 && localInfected);
                bool ready = member != null ? member.IsReady : (!isActive && slot == 0 && !localInfected);

                if (occupied) activeSlots++;

                Material lampMat;
                if (!occupied) lampMat = _matLampIdle;
                else if (infected) lampMat = _matLampRed;
                else if (ready) lampMat = _matLampGreen;
                else lampMat = _matLampAmber;

                SetRendererMaterial(_coopLamps[slot], lampMat);
                SetActiveSafe(_coopKits[slot], occupied);
                if (occupied && _coopKits[slot] != null)
                {
                    SetBeaconSubMaterial(_coopKits[slot], lampMat);
                }
            }

            ActiveCoopSlots = activeSlots;
        }

        // =========================================================================
        // PRIVATE ANIMATIONS
        // =========================================================================

        private void AnimateGarageShutter(float dt)
        {
            if (_garageShutter == null) return;
            float speed = 3.2f;
            _shutterCurrentScaleY = Mathf.MoveTowards(_shutterCurrentScaleY, _shutterTargetScaleY, speed * dt);
            ApplyShutterScale();
        }

        private void ApplyShutterScale()
        {
            if (_garageShutter == null) return;
            Vector3 s = _garageShutter.localScale;
            s.y = _shutterCurrentScaleY;
            _garageShutter.localScale = s;
        }

        private void AnimateRadioNeedleAndLights(float dt)
        {
            if (_radioNeedle != null && _radioNeedleBaseRecorded)
            {
                float t = 1f - Mathf.Exp(-7.5f * dt);
                _radioNeedleCurrentOffset = Mathf.Lerp(_radioNeedleCurrentOffset, _radioNeedleTargetOffset, t);
                ApplyRadioNeedleTransform();
            }

            if (_radioAccentLight != null)
            {
                float t = 1f - Mathf.Exp(-6.0f * dt);
                _radioAccentLight.color = Color.Lerp(_radioAccentLight.color, _radioTargetColor, t);
                float baseI = 1.6f + (_tradeFlashTimer > 0f ? Mathf.Sin(_tradeFlashTimer * 28f) * 1.4f + 1.4f : 0f);
                _radioAccentLight.intensity = baseI * (0.94f + 0.06f * Mathf.Sin(_clock * 3.1f));
            }
        }

        private void ApplyRadioNeedleTransform()
        {
            if (_radioNeedle == null || !_radioNeedleBaseRecorded) return;
            // Slide horizontally along viewer-right axis of the radio dial (-42° yaw: viewer-right is local -X -> 80..180 MHz!)
            float rad = -42f * Mathf.Deg2Rad;
            Vector3 viewerRightAxis = new Vector3(-Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            _radioNeedle.localPosition = _radioNeedleBaseLocalPos + viewerRightAxis * _radioNeedleCurrentOffset;
        }

        private void AnimateModdingInspection(float dt)
        {
            if (_moddingInteractiveInspection ||
                Mathf.Abs(_moddingOrbitCurrentYaw - _moddingOrbitTargetYaw) > 0.001f ||
                Mathf.Abs(_moddingOrbitCurrentPitch - _moddingOrbitTargetPitch) > 0.001f)
            {
                float t = 1f - Mathf.Exp(-9f * dt);
                _moddingOrbitCurrentYaw = Mathf.Lerp(_moddingOrbitCurrentYaw, _moddingOrbitTargetYaw, t);
                _moddingOrbitCurrentPitch = Mathf.Lerp(_moddingOrbitCurrentPitch, _moddingOrbitTargetPitch, t);
                ApplyInspectionPivotRotation();
            }

            float targetBoost = _moddingSpotlightBoost ? 1f : 0f;
            float spotT = 1f - Mathf.Exp(-6f * dt);
            _workbenchSpotlightBoostBlend = Mathf.Lerp(_workbenchSpotlightBoostBlend, targetBoost, spotT);
        }

        private void ApplyInspectionPivotRotation()
        {
            if (_benchInspectionPivot == null)
            {
                return;
            }

            _benchInspectionPivot.localRotation =
                Quaternion.AngleAxis(_moddingOrbitCurrentYaw, Vector3.up) *
                Quaternion.AngleAxis(_moddingOrbitCurrentPitch, Vector3.forward);
        }

        private void AnimateMapSelectionHalo()
        {
            if (_selectedSectorHalo == null) return;
            float pulse = 0.085f + 0.022f * Mathf.Sin(_clock * 3.8f);
            _selectedSectorHalo.localScale = new Vector3(pulse, 0.004f, pulse);
        }

        private void AnimateStationAmbiences()
        {
            if (_workbenchSpotLight != null)
            {
                float hum = 0.96f + 0.04f * Mathf.PerlinNoise(_clock * 2.4f, 0.3f);
                float baseIntensity = Mathf.Lerp(15.5f, 20.5f, _workbenchSpotlightBoostBlend);
                float boost = _craftFlashTimer > 0f ? (1f + _craftFlashTimer * 1.4f) : 1f;
                _workbenchSpotLight.intensity = baseIntensity * hum * boost;
            }

            if (_medbayAccentLight != null)
            {
                float speed = AppliedInfectedInHub ? 5.0f : 1.4f;
                float amp = AppliedInfectedInHub ? 0.50f : 0.12f;
                float baseI = AppliedInfectedInHub ? 8.5f : 3.2f;
                _medbayAccentLight.intensity = baseI * (1f + amp * Mathf.Sin(_clock * speed));
            }

            if (_crewWarnLight != null && _crewWarnLight.enabled)
            {
                _crewWarnLight.intensity = 4.5f + 3.2f * Mathf.Abs(Mathf.Sin(_clock * 3.6f));
            }

            if (_crewWarmLight != null)
            {
                float dim = AppliedCrewSupplyStatus == CrewSupplyStatus.Undersupplied ? 0.50f : 1.0f;
                _crewWarmLight.intensity = 10.5f * dim * (0.96f + 0.04f * Mathf.Sin(_clock * 1.3f));
            }

            if (_airlockAccentLight != null)
            {
                _airlockAccentLight.intensity = 5.2f * (0.95f + 0.05f * Mathf.Sin(_clock * 1.9f));
            }
        }

        private void EnsureCraftSparks()
        {
            if (_craftSparkPs != null || _workbenchWeaponAnchor == null)
            {
                return;
            }

            var psGo = new GameObject("Workbench_CraftSparks");
            psGo.transform.SetParent(_workbenchWeaponAnchor, false);
            psGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            _craftSparkPs = psGo.AddComponent<ParticleSystem>();
            _craftSparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _craftSparkPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.45f;
            main.startLifetime = 0.40f;
            main.startSpeed = 1.6f;
            main.startSize = 0.022f;
            main.gravityModifier = 0.65f;
            main.startColor = new Color(1.0f, 0.78f, 0.25f, 1f);
            main.maxParticles = 32;

            var emission = _craftSparkPs.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });

            var shape = _craftSparkPs.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.16f;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null && _matLampAmber != null)
            {
                psr.sharedMaterial = _matLampAmber;
            }
        }

        // =========================================================================
        // UTILITIES
        // =========================================================================

        private void RegisterSpecBay(string roleId, string objectName)
        {
            GameObject go = FindChildObj(objectName);
            if (go != null)
            {
                _crewSpecBays[roleId] = go;
            }
        }

        private void RegisterCrewCharacter(string roleId, string objectName, float phaseOffset)
        {
            GameObject go = FindCrewCharacterObject(objectName);
            if (go == null)
            {
                return;
            }

            _crewCharacters[roleId] = go;

            var st = new SeatedCrewAnimState
            {
                RoleId = roleId,
                Root = go.transform,
                PhaseOffset = phaseOffset,
                NextBlinkTime = 1.8f + (phaseOffset * 0.7f)
            };
            _seatedCrewAnimStates.Add(st);

            // Only invoke Animator bone resolution & seated pose when active in hierarchy;
            // inactive scene instances initialize safely upon first recruitment activation.
            if (go.activeInHierarchy)
            {
                EnsureSeatedCrewAnimInitialized(st);
            }
        }

        private GameObject FindCrewCharacterObject(string objectName)
        {
            Transform found = FindDescendant(_crewCharactersRoot, objectName);
            if (found != null) return found.gameObject;

            found = FindDescendant(_bunkerRoot, objectName);
            if (found != null) return found.gameObject;

            // Hub_Bunker.unity places CrewCharacters as a sibling of Env_HubBunker under BunkerDiorama,
            // and GameObject.Find() never returns inactive GameObjects (Issue #202).
            if (_bunkerRoot != null && _bunkerRoot.parent != null)
            {
                found = FindDescendant(_bunkerRoot.parent, objectName);
                if (found != null) return found.gameObject;
            }

            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
            {
                GameObject[] roots = gameObject.scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] == null) continue;
                    found = FindDescendant(roots[i].transform, objectName);
                    if (found != null) return found.gameObject;
                }
            }

            return GameObject.Find(objectName);
        }

        private void EnsureSeatedCrewAnimInitializedByRole(string roleId)
        {
            for (int i = 0; i < _seatedCrewAnimStates.Count; i++)
            {
                if (string.Equals(_seatedCrewAnimStates[i].RoleId, roleId, StringComparison.Ordinal))
                {
                    EnsureSeatedCrewAnimInitialized(_seatedCrewAnimStates[i]);
                    return;
                }
            }
        }

        private static void EnsureSeatedCrewAnimInitialized(SeatedCrewAnimState st)
        {
            if (st == null || st.PoseAndBonesInitialized || st.Root == null || !st.Root.gameObject.activeInHierarchy)
            {
                return;
            }

            GameObject go = st.Root.gameObject;
            ApplySeatedPoseNow(go, st.RoleId);

            Animator anim = go.GetComponentInChildren<Animator>(includeInactive: true);
            Transform spine = anim != null && anim.isHuman
                ? anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine)
                : null;
            Transform head = anim != null && anim.isHuman
                ? anim.GetBoneTransform(HumanBodyBones.Head)
                : null;

            SkinnedMeshRenderer faceSmr = null;
            int blinkIdx = -1;
            SkinnedMeshRenderer[] smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
            for (int i = 0; i < smrs.Length; i++)
            {
                Mesh sm = smrs[i] != null ? smrs[i].sharedMesh : null;
                if (sm == null) continue;
                int idx = sm.GetBlendShapeIndex("Blink");
                if (idx >= 0)
                {
                    faceSmr = smrs[i];
                    blinkIdx = idx;
                    break;
                }
            }

            st.SpineBone = spine;
            st.BaseSpineLocalRot = spine != null ? spine.localRotation : Quaternion.identity;
            st.HeadBone = head;
            st.BaseHeadLocalRot = head != null ? head.localRotation : Quaternion.identity;
            st.FaceSmr = faceSmr;
            st.BlinkBlendIndex = blinkIdx;
            st.PoseAndBonesInitialized = true;
        }

        private void AnimateSeatedCrewCharacters(float dt)
        {
            for (int i = 0; i < _seatedCrewAnimStates.Count; i++)
            {
                SeatedCrewAnimState st = _seatedCrewAnimStates[i];
                if (!st.PoseAndBonesInitialized || st.Root == null || !st.Root.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float phase = _clock + st.PhaseOffset;
                if (st.SpineBone != null)
                {
                    float breathe = Mathf.Sin(phase * 1.45f) * 1.15f;
                    float sway = Mathf.Sin(phase * 0.55f) * 0.65f;
                    st.SpineBone.localRotation = st.BaseSpineLocalRot * Quaternion.Euler(breathe, sway, 0f);
                }

                if (st.HeadBone != null)
                {
                    float nod = Mathf.Sin(phase * 0.72f + 0.6f) * 1.6f;
                    float glance = Mathf.Sin(phase * 0.38f) * 4.2f;
                    st.HeadBone.localRotation = st.BaseHeadLocalRot * Quaternion.Euler(nod, glance, 0f);
                }

                if (st.FaceSmr != null && st.BlinkBlendIndex >= 0)
                {
                    if (st.BlinkProgress >= 0f)
                    {
                        st.BlinkProgress += dt * 7.2f;
                        if (st.BlinkProgress >= 1f)
                        {
                            st.FaceSmr.SetBlendShapeWeight(st.BlinkBlendIndex, 0f);
                            st.BlinkProgress = -1f;
                            st.NextBlinkTime = _clock + 3.2f + (Mathf.Repeat(st.PhaseOffset * 1.7f + _clock * 0.13f, 2.8f));
                        }
                        else
                        {
                            float w = Mathf.Sin(st.BlinkProgress * Mathf.PI) * 100f;
                            st.FaceSmr.SetBlendShapeWeight(st.BlinkBlendIndex, w);
                        }
                    }
                    else if (_clock >= st.NextBlinkTime)
                    {
                        st.BlinkProgress = 0f;
                    }
                }
            }
        }

        /// <summary>
        /// Deterministically poses a Humanoid Crew Specialist in a natural, grounded seated posture
        /// relative to its root transform (chair seat cushion at local Y = 0.0, facing local +Z).
        /// Uses world-space FromToRotation alignment so Mixamo bone rolls never twist knees or elbows.
        /// </summary>
        public static void ApplySeatedPoseNow(GameObject crewRoot, string roleId)
        {
            if (crewRoot == null) return;
            Animator anim = crewRoot.GetComponentInChildren<Animator>(includeInactive: true);
            if (anim == null || !anim.isHuman) return;

            anim.enabled = false;

            Transform rootTf = crewRoot.transform;
            Vector3 fwd = rootTf.forward;
            Vector3 right = rootTf.right;
            Vector3 up = rootTf.up;

            // Individual subtle posture personality per crew specialist
            float leanForward = 0.05f;
            float headYaw = 0f;
            float spreadX = 0.12f;
            float armTable = 0.72f;
            switch (roleId)
            {
                case "crew_medic":    leanForward = 0.08f; headYaw = -6f; spreadX = 0.11f; armTable = 0.85f; break;
                case "crew_weapons":  leanForward = 0.04f; headYaw =  0f; spreadX = 0.10f; armTable = 0.78f; break;
                case "crew_armor":    leanForward = 0.02f; headYaw =  8f; spreadX = 0.16f; armTable = 0.62f; break;
                case "crew_cook":     leanForward = 0.10f; headYaw = 12f; spreadX = 0.09f; armTable = 0.88f; break;
                case "crew_mechanic": leanForward = 0.06f; headYaw = -12f; spreadX = 0.15f; armTable = 0.68f; break;
            }

            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            Transform lUpLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform lLoLeg = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform lToes = anim.GetBoneTransform(HumanBodyBones.LeftToes);
            Transform rUpLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform rLoLeg = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform rToes = anim.GetBoneTransform(HumanBodyBones.RightToes);
            Transform lUpArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lLoArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rUpArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform rLoArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

            if (hips != null)
            {
                // Place hips cleanly onto the padded seat cushion (+0.085m center height above cushion surface)
                hips.position = rootTf.position + up * 0.085f - fwd * 0.03f;
                AlignBoneSegment(hips, spine, (up + fwd * leanForward).normalized);
            }

            if (spine != null && chest != null)
            {
                AlignBoneSegment(spine, chest, (up + fwd * (leanForward * 0.8f)).normalized);
            }

            if (head != null)
            {
                Vector3 targetHeadFwd = (Quaternion.AngleAxis(headYaw, up) * fwd).normalized;
                Vector3 curHeadFwd = head.forward;
                if (curHeadFwd.sqrMagnitude > 0.0001f)
                {
                    head.rotation = Quaternion.FromToRotation(curHeadFwd.normalized, targetHeadFwd) * head.rotation;
                }
            }

            // Legs: thighs forward horizontal along cushion, shins straight down onto wool rug, feet flat!
            if (lUpLeg != null && lLoLeg != null)
            {
                AlignBoneSegment(lUpLeg, lLoLeg, (fwd * 0.98f - right * spreadX - up * 0.05f).normalized);
            }
            if (rUpLeg != null && rLoLeg != null)
            {
                AlignBoneSegment(rUpLeg, rLoLeg, (fwd * 0.98f + right * spreadX - up * 0.05f).normalized);
            }
            if (lLoLeg != null && lFoot != null)
            {
                AlignBoneSegment(lLoLeg, lFoot, (-up * 0.98f + fwd * 0.14f - right * 0.03f).normalized);
            }
            if (rLoLeg != null && rFoot != null)
            {
                AlignBoneSegment(rLoLeg, rFoot, (-up * 0.98f + fwd * 0.14f + right * 0.03f).normalized);
            }
            if (lFoot != null && lToes != null)
            {
                AlignBoneSegment(lFoot, lToes, (fwd * 0.99f - right * 0.08f).normalized);
            }
            if (rFoot != null && rToes != null)
            {
                AlignBoneSegment(rFoot, rToes, (fwd * 0.99f + right * 0.08f).normalized);
            }

            // Arms: elbows lowered gently & forearms resting naturally forward toward table edge / lap!
            if (lUpArm != null && lLoArm != null)
            {
                AlignBoneSegment(lUpArm, lLoArm, (-up * 0.86f + fwd * 0.42f - right * 0.24f).normalized);
            }
            if (rUpArm != null && rLoArm != null)
            {
                AlignBoneSegment(rUpArm, rLoArm, (-up * 0.86f + fwd * 0.42f + right * 0.24f).normalized);
            }
            if (lLoArm != null && lHand != null)
            {
                AlignBoneSegment(lLoArm, lHand, (fwd * 0.88f + right * 0.36f + up * (armTable - 0.65f) * 0.38f).normalized);
            }
            if (rLoArm != null && rHand != null)
            {
                AlignBoneSegment(rLoArm, rHand, (fwd * 0.88f - right * 0.36f + up * (armTable - 0.65f) * 0.38f).normalized);
            }
        }

        private static void AlignBoneSegment(Transform bone, Transform child, Vector3 targetWorldDir)
        {
            if (bone == null || child == null || targetWorldDir.sqrMagnitude < 0.0001f) return;
            Vector3 curDir = child.position - bone.position;
            if (curDir.sqrMagnitude < 0.0001f) return;
            Quaternion delta = Quaternion.FromToRotation(curDir.normalized, targetWorldDir.normalized);
            bone.rotation = delta * bone.rotation;
        }

        private GameObject FindChildObj(string targetName)
        {
            Transform t = FindChildTransform(targetName);
            return t != null ? t.gameObject : null;
        }

        private Transform FindChildTransform(string targetName)
        {
            return FindDescendant(_bunkerRoot, targetName);
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
            return null;
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
            {
                go.SetActive(active);
            }
        }

        private static void SetRendererMaterial(GameObject go, Material mat)
        {
            if (go == null || mat == null) return;
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < rends.Length; i++)
            {
                Material[] shared = rends[i].sharedMaterials;
                bool changed = false;
                for (int m = 0; m < shared.Length; m++)
                {
                    if (shared[m] == null) continue;
                    string n = shared[m].name;
                    if (n.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Emissive", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Tritium", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        shared[m] = mat;
                        changed = true;
                    }
                }
                if (changed)
                {
                    rends[i].sharedMaterials = shared;
                }
                else if (shared.Length == 1)
                {
                    rends[i].sharedMaterial = mat;
                }
            }
        }

        private static void SetBeaconSubMaterial(GameObject kitRoot, Material mat)
        {
            if (kitRoot == null || mat == null) return;
            SetRendererMaterial(kitRoot, mat);
        }

        private static void StripNonVisualComponents(GameObject root)
        {
            if (root == null) return;
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                DestroySafe(c);
            }
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                DestroySafe(l);
            }
            foreach (AudioSource a in root.GetComponentsInChildren<AudioSource>(true))
            {
                DestroySafe(a);
            }
        }

        private static void DestroyCollider(GameObject go)
        {
            if (go == null) return;
            Collider c = go.GetComponent<Collider>();
            if (c != null) DestroySafe(c);
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
