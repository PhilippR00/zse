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
        private readonly GameObject[] _coopLamps = new GameObject[4];
        private readonly GameObject[] _coopKits = new GameObject[4];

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
        private LineRenderer _routeArcLine;
        private ParticleSystem _craftSparkPs;

        private GameObject _benchWeaponInstance;
        private string _benchWeaponId = string.Empty;
        private WeaponAttachmentFlags _benchWeaponMods = WeaponAttachmentFlags.None;
        private readonly List<GameObject> _benchModInstances = new List<GameObject>(4);
        private readonly List<GameObject> _armoryWeaponInstances = new List<GameObject>(4);
        private string _armorySignature = string.Empty;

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
        public int ActiveCoopSlots { get; private set; } = 1;
        public string ShowcaseWorkbenchWeaponId => _benchWeaponId;
        public WeaponAttachmentFlags ShowcaseWorkbenchMods => _benchWeaponMods;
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
            AnimateMapSelectionHalo();
            AnimateStationAmbiences();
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
            Material matRed)
        {
            _bunkerRoot = bunkerRoot;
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

            // Curved Tactical Route Arc from Bunker 04 -> Selected Sector
            EnsureRouteArcLine();
            if (_routeArcLine != null)
            {
                Vector3 normal = GetMapSurfaceNormal();
                const int segments = 20;
                _routeArcLine.positionCount = segments;
                float dist = Vector3.Distance(homePos, selectedPos);
                float arcHeight = Mathf.Clamp(dist * 0.14f, 0.04f, 0.14f);
                for (int i = 0; i < segments; i++)
                {
                    float t = i / (float)(segments - 1);
                    Vector3 p = Vector3.Lerp(homePos, selectedPos, t);
                    float lift = 0.022f + Mathf.Sin(t * Mathf.PI) * arcHeight;
                    _routeArcLine.SetPosition(i, p + normal * lift);
                }

                bool isVehicleLocked = selectedDef.TravelMode == SectorTravelMode.Vehicle && !vehicleUnlocked;
                Color arcColor = isVehicleLocked ? new Color(0.90f, 0.28f, 0.20f, 1f) : new Color(0.95f, 0.72f, 0.18f, 1f);
                _routeArcLine.startColor = new Color(0.45f, 0.82f, 0.48f, 1f);
                _routeArcLine.endColor = arcColor;
            }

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

        private void EnsureRouteArcLine()
        {
            if (_routeArcLine != null || _mapPinsRoot == null)
            {
                return;
            }

            var lineGo = new GameObject("Map3D_RouteArc");
            lineGo.transform.SetParent(_mapPinsRoot, false);
            _routeArcLine = lineGo.AddComponent<LineRenderer>();
            _routeArcLine.useWorldSpace = true;
            _routeArcLine.widthMultiplier = 0.011f;
            _routeArcLine.numCapVertices = 4;
            _routeArcLine.numCornerVertices = 4;
            _routeArcLine.shadowCastingMode = ShadowCastingMode.Off;
            _routeArcLine.receiveShadows = false;
            if (_matLampAmber != null)
            {
                _routeArcLine.sharedMaterial = _matLampAmber;
            }
        }

        public GameObject WorkbenchWeaponInstance => _benchWeaponInstance;

        private void UpdateWorkbenchHeroWeapon(LoadoutSelection loadout)
        {
            if (_workbenchWeaponAnchor == null)
            {
                return;
            }

            string targetWeaponId = loadout.TakeFirearm && !string.IsNullOrWhiteSpace(loadout.FirearmWeaponId)
                ? loadout.FirearmWeaponId.Trim()
                : (!string.IsNullOrWhiteSpace(loadout.MeleeWeaponId) ? loadout.MeleeWeaponId.Trim() : "gun_pistol_9mm");
            WeaponAttachmentFlags targetMods = loadout.TakeFirearm ? loadout.FirearmAttachments : WeaponAttachmentFlags.None;

            if (_benchWeaponInstance != null &&
                string.Equals(_benchWeaponId, targetWeaponId, StringComparison.Ordinal) &&
                _benchWeaponMods == targetMods)
            {
                return;
            }

            ClearWorkbenchWeapon();

            // Always use the clean armless WP_*_World prefab via data-driven WeaponVisualCatalog
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            visualCatalog.TryGetWeapon(targetWeaponId, out WeaponVisualEntry visualEntry);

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

            float scale = visualEntry != null ? visualEntry.WorkbenchScale : 1.0f;
            Vector3 benchEuler = visualEntry != null ? visualEntry.WorkbenchEuler : new Vector3(0f, 8f, 90f);
            _benchWeaponInstance.transform.localScale = Vector3.one * scale;
            _benchWeaponInstance.transform.localPosition = Vector3.zero;
            _benchWeaponInstance.transform.localRotation = Quaternion.Euler(benchEuler);

            _benchWeaponId = targetWeaponId;
            _benchWeaponMods = targetMods;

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

                    string anchorName = visualCatalog.GetMountAnchorName(flag);
                    Transform modAnchor = FindDescendant(_benchWeaponInstance.transform, anchorName);
                    if (modAnchor == null) continue;

                    string modPath = visualCatalog.GetAttachmentResourcePath(flag);
                    GameObject modPrefab = !string.IsNullOrEmpty(modPath) ? Resources.Load<GameObject>(modPath) : null;
                    if (modPrefab == null) continue;

                    GameObject modInst = Instantiate(modPrefab, modAnchor, worldPositionStays: false);
                    modInst.name = $"BenchMod_{flag}";
                    modInst.transform.localPosition = Vector3.zero;
                    modInst.transform.localRotation = Quaternion.identity;
                    modInst.transform.localScale = Vector3.one;
                    StripNonVisualComponents(modInst);
                    _benchModInstances.Add(modInst);
                }
            }

            SeatInstanceFlushOnWorkbenchMat(_benchWeaponInstance, _workbenchWeaponAnchor.position);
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

            foreach (KeyValuePair<string, GameObject> kvp in _crewSpecBays)
            {
                bool hired = profile != null && profile.HasCrewRole(kvp.Key);
                SetActiveSafe(kvp.Value, hired);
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
                float boost = _craftFlashTimer > 0f ? (1f + _craftFlashTimer * 1.4f) : 1f;
                _workbenchSpotLight.intensity = 15.5f * hum * boost;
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
                float dim = AppliedCrewSupplyStatus == CrewSupplyStatus.Undersupplied ? 0.45f : 1.0f;
                _crewWarmLight.intensity = 7.5f * dim * (0.96f + 0.04f * Mathf.Sin(_clock * 1.3f));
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
