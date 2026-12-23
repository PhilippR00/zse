using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum SectorTravelMode
    {
        Foot = 0,
        Vehicle = 1
    }

    [Serializable]
    public sealed class SectorDefinitionData
    {
        public string sectorId = "";
        public string code = "";
        public string displayName = "";
        public string subtitle = "";
        public string sceneName = "";
        public string travelMode = "Foot";
        public bool isPlayableInBuild = false;
        public int riskLevel = 1;
        public string riskLabel = "";
        public string raidTempoLabel = "";
        public int raidDurationSeconds = 480;
        public string lootFocus = "";
        public string exfilSummary = "";
        public string description = "";
        public float mapX = 0.5f;
        public float mapY = 0.5f;
        public float xpMultiplier = 1.0f;
        public int requiredFuelCanisters = 0;
        public List<string> allowedZombieArchetypes = new List<string>();
        public string loadingKeyArtResource = "";
    }

    [Serializable]
    public sealed class SectorCatalogConfigData
    {
        public string homeBaseName = "ZIVILSCHUTZ-BUNKER 04";
        public float homeBaseMapX = 0.085f;
        public float homeBaseMapY = 0.50f;
        public List<SectorDefinitionData> sectors = new List<SectorDefinitionData>();
    }

    /// <summary>
    /// Immutable sector dossier entry for the tactical deployment map.
    /// </summary>
    public sealed class SectorDefinition
    {
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<EnemyArchetype> _allowedZombieArchetypes;

        public string SectorId { get; }
        public string Code { get; }
        public string DisplayName { get; }
        public string Subtitle { get; }
        public string SceneName { get; }
        public SectorTravelMode TravelMode { get; }
        public bool IsPlayableInBuild { get; }
        public int RiskLevel { get; }
        public string RiskLabel { get; }
        public string RaidTempoLabel { get; }
        public int RaidDurationSeconds { get; }
        public string LootFocus { get; }
        public string ExfilSummary { get; }
        public string Description { get; }
        public float MapX { get; }
        public float MapY { get; }
        public float XpMultiplier { get; }
        public int RequiredFuelCanisters { get; }
        public EnemyArchetypeMask AllowedZombieArchetypesMask { get; }
        public IReadOnlyList<EnemyArchetype> AllowedZombieArchetypes => _allowedZombieArchetypes;
        public string LoadingKeyArtResource { get; }

        public bool AllowsArchetype(EnemyArchetype archetype) => AllowedZombieArchetypesMask.Contains(archetype);
        public bool HasFullArchetypeEscalation => AllowedZombieArchetypesMask == EnemyArchetypeMask.All;
        public string FormatAllowedArchetypesSummaryDe() => EnemyArchetypeMaskHelper.FormatThreatSummaryDe(AllowedZombieArchetypesMask);

        public SectorDefinition(
            string sectorId,
            string code,
            string displayName,
            string subtitle,
            string sceneName,
            SectorTravelMode travelMode,
            bool isPlayableInBuild,
            int riskLevel,
            string riskLabel,
            string raidTempoLabel,
            int raidDurationSeconds,
            string lootFocus,
            string exfilSummary,
            string description,
            float mapX,
            float mapY,
            float xpMultiplier = 1.0f,
            int requiredFuelCanisters = 0,
            EnemyArchetypeMask allowedZombieArchetypesMask = EnemyArchetypeMask.All,
            string loadingKeyArtResource = null)
        {
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                throw new ArgumentException("SectorId must not be null or whitespace.", nameof(sectorId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("DisplayName must not be null or whitespace.", nameof(displayName));
            }

            SectorId = sectorId.Trim();
            Code = string.IsNullOrWhiteSpace(code) ? SectorId : code.Trim();
            DisplayName = displayName.Trim();
            Subtitle = subtitle != null ? subtitle.Trim() : string.Empty;
            SceneName = sceneName != null ? sceneName.Trim() : string.Empty;
            TravelMode = travelMode;
            IsPlayableInBuild = isPlayableInBuild;
            RiskLevel = Math.Clamp(riskLevel, 1, 5);
            RiskLabel = riskLabel != null ? riskLabel.Trim() : string.Empty;
            RaidTempoLabel = raidTempoLabel != null ? raidTempoLabel.Trim() : string.Empty;
            RaidDurationSeconds = Math.Max(60, raidDurationSeconds);
            LootFocus = lootFocus != null ? lootFocus.Trim() : string.Empty;
            ExfilSummary = exfilSummary != null ? exfilSummary.Trim() : string.Empty;
            Description = description != null ? description.Trim() : string.Empty;
            MapX = Math.Clamp(mapX, 0f, 1f);
            MapY = Math.Clamp(mapY, 0f, 1f);
            XpMultiplier = SimMath.ClampFinite(xpMultiplier, 0.5f, 5.0f, 1.0f);
            RequiredFuelCanisters = Math.Max(0, requiredFuelCanisters);
            AllowedZombieArchetypesMask = EnemyArchetypeMaskHelper.Sanitize(allowedZombieArchetypesMask);
            _allowedZombieArchetypes = EnemyArchetypeMaskHelper.ToCanonicalList(AllowedZombieArchetypesMask).AsReadOnly();
            LoadingKeyArtResource = string.IsNullOrWhiteSpace(loadingKeyArtResource)
                ? SectorCatalogConfig.DefaultLoadingKeyArtResource
                : loadingKeyArtResource.Trim();
        }
    }

    /// <summary>
    /// Deterministic result of evaluating whether a player can deploy into a sector.
    /// </summary>
    public sealed class SectorDeployCheck
    {
        public const string CodeOk = "OK";
        public const string CodeSectorNotFound = "SECTOR_NOT_FOUND";
        public const string CodeInfectedInHub = "INFECTED_IN_HUB";
        public const string CodeVehicleRequired = "VEHICLE_REQUIRED";
        public const string CodeFuelRequired = "FUEL_REQUIRED";
        public const string CodeNotPlayableInBuild = "NOT_PLAYABLE_IN_BUILD";

        public bool CanDeploy { get; }
        public string ReasonCode { get; }
        public string ReasonMessageDe { get; }

        public SectorDeployCheck(bool canDeploy, string reasonCode, string reasonMessageDe)
        {
            CanDeploy = canDeploy;
            ReasonCode = reasonCode ?? string.Empty;
            ReasonMessageDe = reasonMessageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Text-first catalog of all deployment sectors around the Civil Defense Bunker.
    /// Pure C#, zero UnityEngine dependencies.
    /// </summary>
    public sealed class SectorCatalogConfig
    {
        public const string DefaultHomeBaseName = "ZIVILSCHUTZ-BUNKER 04";
        public const float DefaultHomeBaseMapX = 0.085f;
        public const float DefaultHomeBaseMapY = 0.50f;
        public const string FuelCanisterItemId = "loot_fuel_canister";
        public const string DefaultLoadingKeyArtResource = "UI/T_UI_LoadingKeyArt";

        public string HomeBaseName { get; }
        public float HomeBaseMapX { get; }
        public float HomeBaseMapY { get; }
        public List<SectorDefinition> Sectors { get; }

        public SectorCatalogConfig(
            string homeBaseName,
            float homeBaseMapX,
            float homeBaseMapY,
            IReadOnlyList<SectorDefinition> sectors)
        {
            if (sectors == null || sectors.Count == 0)
            {
                throw new ArgumentException("Sector catalog must contain at least one sector.", nameof(sectors));
            }

            HomeBaseName = string.IsNullOrWhiteSpace(homeBaseName) ? DefaultHomeBaseName : homeBaseName.Trim();
            HomeBaseMapX = Math.Clamp(homeBaseMapX, 0f, 1f);
            HomeBaseMapY = Math.Clamp(homeBaseMapY, 0f, 1f);

            var uniqueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Sectors = new List<SectorDefinition>(sectors.Count);
            for (int i = 0; i < sectors.Count; i++)
            {
                SectorDefinition sector = sectors[i];
                if (sector == null)
                {
                    continue;
                }

                if (!uniqueIds.Add(sector.SectorId))
                {
                    throw new ArgumentException($"Duplicate sector id '{sector.SectorId}'.", nameof(sectors));
                }

                Sectors.Add(sector);
            }

            if (Sectors.Count == 0)
            {
                throw new ArgumentException("Sector catalog must contain at least one valid sector.", nameof(sectors));
            }
        }

        public SectorDefinition FindById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            string trimmed = id.Trim();
            for (int i = 0; i < Sectors.Count; i++)
            {
                if (string.Equals(Sectors[i].SectorId, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return Sectors[i];
                }
            }

            return null;
        }

        public static int GetFuelCanisterCount(ProfileSaveRecord profile)
        {
            return profile != null ? profile.GetStashItemCount(FuelCanisterItemId) : 0;
        }

        public static int GetFuelCanisterCount(PlayerProfileState profile)
        {
            return profile != null && profile.Stash != null ? profile.Stash.GetCount(FuelCanisterItemId) : 0;
        }

        public static bool TryConsumeFuelForDeployment(PlayerProfileState profile, SectorDefinition sector)
        {
            if (sector == null || sector.RequiredFuelCanisters <= 0)
            {
                return true;
            }

            if (profile == null)
            {
                return false;
            }

            profile.ReconcileStashGridWithLegacyContainer();
            if (profile.Stash.GetCount(FuelCanisterItemId) < sector.RequiredFuelCanisters)
            {
                return false;
            }

            return profile.TryRemoveFromStash(FuelCanisterItemId, sector.RequiredFuelCanisters);
        }

        public SectorDeployCheck EvaluateDeployment(string sectorId, PlayerProfileState profile, bool isInfectedInHub)
        {
            bool hasVehicle = profile != null && profile.VehicleUnlocked;
            int availableFuel = GetFuelCanisterCount(profile);
            return EvaluateDeploymentCore(sectorId, hasVehicle, availableFuel, isInfectedInHub);
        }

        public SectorDefinition FindBySceneName(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return null;
            }

            string trimmed = sceneName.Trim();
            for (int i = 0; i < Sectors.Count; i++)
            {
                if (string.Equals(Sectors[i].SceneName, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return Sectors[i];
                }
            }

            return null;
        }

        public EnemyArchetypeMask ResolveAllowedArchetypesMask(string sectorId, string sceneName = null)
        {
            SectorDefinition sector = FindById(sectorId) ?? FindBySceneName(sceneName);
            return sector != null ? sector.AllowedZombieArchetypesMask : EnemyArchetypeMask.All;
        }

        public SectorDeployCheck EvaluateDeployment(string sectorId, ProfileSaveRecord profile, bool isInfectedInHub)
        {
            bool hasVehicle = profile != null && profile.VehicleUnlocked;
            int availableFuel = GetFuelCanisterCount(profile);
            return EvaluateDeploymentCore(sectorId, hasVehicle, availableFuel, isInfectedInHub);
        }

        private SectorDeployCheck EvaluateDeploymentCore(
            string sectorId,
            bool hasVehicle,
            int availableFuelCanisters,
            bool isInfectedInHub)
        {
            SectorDefinition sector = FindById(sectorId);
            if (sector == null)
            {
                return new SectorDeployCheck(
                    canDeploy: false,
                    reasonCode: SectorDeployCheck.CodeSectorNotFound,
                    reasonMessageDe: "Unbekannter Sektor ausgewählt.");
            }

            if (isInfectedInHub)
            {
                return new SectorDeployCheck(
                    canDeploy: false,
                    reasonCode: SectorDeployCheck.CodeInfectedInHub,
                    reasonMessageDe: "Quarantäne-Sperre aktiv: Infektion muss erst in der Sanitätsstation behandelt werden.");
            }

            if (sector.TravelMode == SectorTravelMode.Vehicle && !hasVehicle)
            {
                return new SectorDeployCheck(
                    canDeploy: false,
                    reasonCode: SectorDeployCheck.CodeVehicleRequired,
                    reasonMessageDe: "Fahrzeug benötigt: Garage im Bunker ausbauen und Einsatzfahrzeug freischalten.");
            }

            if (sector.RequiredFuelCanisters > 0 && availableFuelCanisters < sector.RequiredFuelCanisters)
            {
                return new SectorDeployCheck(
                    canDeploy: false,
                    reasonCode: SectorDeployCheck.CodeFuelRequired,
                    reasonMessageDe: string.Format(
                        CultureInfo.InvariantCulture,
                        "Benzinkanister benötigt: {0}× Benzinkanister im Stash für die Fahrt in diesen Sektor erforderlich ({1}/{0} vorhanden).",
                        sector.RequiredFuelCanisters,
                        Math.Max(0, availableFuelCanisters)));
            }

            if (!sector.IsPlayableInBuild)
            {
                return new SectorDeployCheck(
                    canDeploy: false,
                    reasonCode: SectorDeployCheck.CodeNotPlayableInBuild,
                    reasonMessageDe: "Abgeriegelt · Aufklärung ausstehend — Sektor noch nicht zugänglich.");
            }

            return new SectorDeployCheck(
                canDeploy: true,
                reasonCode: SectorDeployCheck.CodeOk,
                reasonMessageDe: "Einsatzbereit · Sektor freigegeben.");
        }

        public static SectorCatalogConfig FromData(SectorCatalogConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var list = new List<SectorDefinition>();
            if (data.sectors != null)
            {
                for (int i = 0; i < data.sectors.Count; i++)
                {
                    SectorDefinitionData raw = data.sectors[i];
                    if (raw == null)
                    {
                        continue;
                    }

                    if (!Enum.TryParse(raw.travelMode, ignoreCase: true, out SectorTravelMode travelMode))
                    {
                        throw new ArgumentException($"Unknown sector travelMode '{raw.travelMode}' for sector '{raw.sectorId}'.");
                    }

                    EnemyArchetypeMask allowedMask = EnemyArchetypeMaskHelper.FromNames(raw.allowedZombieArchetypes);

                    list.Add(new SectorDefinition(
                        raw.sectorId,
                        raw.code,
                        raw.displayName,
                        raw.subtitle,
                        raw.sceneName,
                        travelMode,
                        raw.isPlayableInBuild,
                        raw.riskLevel,
                        raw.riskLabel,
                        raw.raidTempoLabel,
                        raw.raidDurationSeconds,
                        raw.lootFocus,
                        raw.exfilSummary,
                        raw.description,
                        raw.mapX,
                        raw.mapY,
                        raw.xpMultiplier,
                        raw.requiredFuelCanisters,
                        allowedMask,
                        raw.loadingKeyArtResource));
                }
            }

            return new SectorCatalogConfig(
                data.homeBaseName,
                data.homeBaseMapX,
                data.homeBaseMapY,
                list);
        }

        public static SectorCatalogConfig FromJson(string json)
        {
            if (!TryFromJson(json, out SectorCatalogConfig config, out string error))
            {
                throw new FormatException(error);
            }

            return config;
        }

        public static bool TryFromJson(string json, out SectorCatalogConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid sectors JSON: " + parseError;
                return false;
            }

            if (!SimpleJsonCodec.TryGetArray(root, "sectors", out List<object> rawSectors) || rawSectors.Count == 0)
            {
                error = "sectors JSON must contain a non-empty 'sectors' array.";
                return false;
            }

            var data = new SectorCatalogConfigData
            {
                homeBaseName = SimpleJsonCodec.TryGetString(root, "homeBaseName", out string baseName) ? baseName : DefaultHomeBaseName,
                homeBaseMapX = SimpleJsonCodec.TryGetFloat(root, "homeBaseMapX", out float baseX) ? baseX : DefaultHomeBaseMapX,
                homeBaseMapY = SimpleJsonCodec.TryGetFloat(root, "homeBaseMapY", out float baseY) ? baseY : DefaultHomeBaseMapY,
                sectors = new List<SectorDefinitionData>(rawSectors.Count)
            };

            for (int i = 0; i < rawSectors.Count; i++)
            {
                if (!(rawSectors[i] is Dictionary<string, object> obj))
                {
                    error = $"Sector entry at index {i} is not a JSON object.";
                    return false;
                }

                var item = new SectorDefinitionData
                {
                    sectorId = SimpleJsonCodec.TryGetString(obj, "sectorId", out string id) ? id : string.Empty,
                    code = SimpleJsonCodec.TryGetString(obj, "code", out string code) ? code : string.Empty,
                    displayName = SimpleJsonCodec.TryGetString(obj, "displayName", out string displayName) ? displayName : string.Empty,
                    subtitle = SimpleJsonCodec.TryGetString(obj, "subtitle", out string subtitle) ? subtitle : string.Empty,
                    sceneName = SimpleJsonCodec.TryGetString(obj, "sceneName", out string sceneName) ? sceneName : string.Empty,
                    travelMode = SimpleJsonCodec.TryGetString(obj, "travelMode", out string travelMode) ? travelMode : "Foot",
                    isPlayableInBuild = SimpleJsonCodec.TryGetBool(obj, "isPlayableInBuild", out bool playable) && playable,
                    riskLevel = SimpleJsonCodec.TryGetInt(obj, "riskLevel", out int riskLevel) ? riskLevel : 1,
                    riskLabel = SimpleJsonCodec.TryGetString(obj, "riskLabel", out string riskLabel) ? riskLabel : string.Empty,
                    raidTempoLabel = SimpleJsonCodec.TryGetString(obj, "raidTempoLabel", out string tempo) ? tempo : string.Empty,
                    raidDurationSeconds = SimpleJsonCodec.TryGetInt(obj, "raidDurationSeconds", out int duration) ? duration : 480,
                    lootFocus = SimpleJsonCodec.TryGetString(obj, "lootFocus", out string loot) ? loot : string.Empty,
                    exfilSummary = SimpleJsonCodec.TryGetString(obj, "exfilSummary", out string exfil) ? exfil : string.Empty,
                    description = SimpleJsonCodec.TryGetString(obj, "description", out string desc) ? desc : string.Empty,
                    mapX = SimpleJsonCodec.TryGetFloat(obj, "mapX", out float mapX) ? mapX : 0.5f,
                    mapY = SimpleJsonCodec.TryGetFloat(obj, "mapY", out float mapY) ? mapY : 0.5f,
                    xpMultiplier = SimpleJsonCodec.TryGetFloat(obj, "xpMultiplier", out float xpMul) ? xpMul : 1.0f,
                    requiredFuelCanisters = SimpleJsonCodec.TryGetInt(obj, "requiredFuelCanisters", out int reqFuel)
                        ? reqFuel
                        : (string.Equals(travelMode, "Vehicle", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                };

                if (obj.ContainsKey("allowedZombieArchetypes"))
                {
                    if (!SimpleJsonCodec.TryGetArray(obj, "allowedZombieArchetypes", out List<object> rawAllowed) ||
                        rawAllowed.Count == 0)
                    {
                        error = $"Sector '{item.sectorId}' property 'allowedZombieArchetypes' must be a non-empty array of strings.";
                        return false;
                    }

                    item.allowedZombieArchetypes = new List<string>(rawAllowed.Count);
                    for (int a = 0; a < rawAllowed.Count; a++)
                    {
                        if (!(rawAllowed[a] is string archetypeName) || string.IsNullOrWhiteSpace(archetypeName))
                        {
                            error = $"Sector '{item.sectorId}' property 'allowedZombieArchetypes[{a}]' must be a non-empty string.";
                            return false;
                        }

                        item.allowedZombieArchetypes.Add(archetypeName);
                    }
                }

                if (obj.ContainsKey("loadingKeyArtResource"))
                {
                    if (!SimpleJsonCodec.TryGetString(obj, "loadingKeyArtResource", out string keyArtResource) ||
                        string.IsNullOrWhiteSpace(keyArtResource))
                    {
                        error = $"Sector '{item.sectorId}' property 'loadingKeyArtResource' must be a non-empty string.";
                        return false;
                    }

                    item.loadingKeyArtResource = keyArtResource.Trim();
                }
                else
                {
                    item.loadingKeyArtResource = DefaultLoadingKeyArtResource;
                }

                data.sectors.Add(item);
            }

            try
            {
                config = FromData(data);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static SectorCatalogConfig Default()
        {
            var data = new SectorCatalogConfigData
            {
                homeBaseName = DefaultHomeBaseName,
                homeBaseMapX = DefaultHomeBaseMapX,
                homeBaseMapY = DefaultHomeBaseMapY,
                sectors = new List<SectorDefinitionData>
                {
                    new SectorDefinitionData
                    {
                        sectorId = "sector_01_lindenstrasse",
                        code = "SEKTOR 01",
                        displayName = "Lindenstraße",
                        subtitle = "600×600 m Vorstadt · Reihenhäuser, Eck-Apotheke, Park & Gewerbehof",
                        sceneName = "Map01_Lindenstrasse",
                        travelMode = "Foot",
                        isPlayableInBuild = true,
                        riskLevel = 2,
                        riskLabel = "NIEDRIG–MITTEL",
                        raidTempoLabel = "Entspannt (25:00 Min)",
                        raidDurationSeconds = 1500,
                        lootFocus = "Vorräte, Basis-Medizin, Kleinteile",
                        exfilSummary = "Nordpark / Gewerbe-Ost (Ruhig · 8s) · Kreuzung / Checkpoint (Laut · 10s)",
                        description = "600×600 m Vorstadt-Quarantäne östlich des Bunkers mit 10 begehbaren POIs: Linden-Apotheke, Nahkauf, Arztpraxis Dr. Weber, KFZ-Werkstatt, Wohnsiedlung und Süd-Checkpoint.",
                        mapX = 0.26f,
                        mapY = 0.54f,
                        xpMultiplier = 1.00f,
                        requiredFuelCanisters = 0,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser" },
                        loadingKeyArtResource = DefaultLoadingKeyArtResource
                    },
                    new SectorDefinitionData
                    {
                        sectorId = "sector_02_altstadt",
                        code = "SEKTOR 02",
                        displayName = "Altstadt-Markt & Schule",
                        subtitle = "600×600 m Ortskern · Marktplatz, Grundschule, Turnhalle & Kirchhügel",
                        sceneName = "Map02_Altstadt",
                        travelMode = "Foot",
                        isPlayableInBuild = true,
                        riskLevel = 3,
                        riskLabel = "MITTEL",
                        raidTempoLabel = "Ausgewogen (28:00 Min)",
                        raidDurationSeconds = 1680,
                        lootFocus = "Elektronik, Werkzeuge, Konserven, Lazarett-Medizin",
                        exfilSummary = "Schulhof West / Nordwall (Ruhig · 8s) · Marktbrunnen / Kirchplatz (Laut · 10s)",
                        description = "Dicht bebauter 600×600 m Altstadtkern mit engen Gassen, gepflastertem Marktplatz, verschanzter Grundschule, Not-Lazarett in der Turnhalle und erhöhtem Kirchviertel.",
                        mapX = 0.43f,
                        mapY = 0.31f,
                        xpMultiplier = 1.20f,
                        requiredFuelCanisters = 0,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser" },
                        loadingKeyArtResource = "UI/T_UI_LoadingKeyArt_Sector02"
                    },
                    new SectorDefinitionData
                    {
                        sectorId = "sector_03_klaerwerk",
                        code = "SEKTOR 03",
                        displayName = "Klärwerk & Kleingärten",
                        subtitle = "Flussufer, Becken-Anlage & Parzellen",
                        sceneName = "Map03_Klaerwerk",
                        travelMode = "Foot",
                        isPlayableInBuild = true,
                        riskLevel = 3,
                        riskLabel = "MITTEL–HOCH",
                        raidTempoLabel = "Taktisch (30:00 Min)",
                        raidDurationSeconds = 1800,
                        lootFocus = "Ersatzteile, Chemikalien, Werkbank-Material",
                        exfilSummary = "Uferpfad Süd (Ruhig · 8s) · Schleusenbrücke (Laut/Alarm · 10s)",
                        description = "Verwucherte Kleingärten am Fluss und ein stillgelegtes Klärwerk vor der Sperrlinie. Unübersichtliches Gelände mit wichtigen Teilen für Bunker und Garage.",
                        mapX = 0.50f,
                        mapY = 0.81f,
                        xpMultiplier = 1.35f,
                        requiredFuelCanisters = 0,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser" },
                        loadingKeyArtResource = "UI/T_UI_LoadingKeyArt_Sector03"
                    },
                    new SectorDefinitionData
                    {
                        sectorId = "sector_04_klinik",
                        code = "SEKTOR 04",
                        displayName = "St. Elisabeth Klinik & Gewerbe",
                        subtitle = "Krankenhaus-Komplex & Gewerbepark Ost",
                        sceneName = "Map04_Klinik",
                        travelMode = "Vehicle",
                        isPlayableInBuild = true,
                        riskLevel = 4,
                        riskLabel = "HOCH",
                        raidTempoLabel = "Straff (35:00 Min)",
                        raidDurationSeconds = 2100,
                        lootFocus = "Gegenmittel, Chirurgie-Medkits, Labor-Proben",
                        exfilSummary = "Laderampe Nord (Fahrzeug · 9s) · Helipad (Laut/Alarm · 12s)",
                        description = "Jenseits des Quarantäne-Flusses liegt der abgeriegelte Klinik-Komplex. Extrem wertvolle medizinische Bestände, aber dichte Infizierten-Schwärme in den Fluren.",
                        mapX = 0.79f,
                        mapY = 0.27f,
                        xpMultiplier = 1.50f,
                        requiredFuelCanisters = 1,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser", "Crawler", "Howler", "Riot" },
                        loadingKeyArtResource = "UI/T_UI_LoadingKeyArt_Sector04"
                    },
                    new SectorDefinitionData
                    {
                        sectorId = "sector_05_bahnhof",
                        code = "SEKTOR 05",
                        displayName = "Güterbahnhof & Sperr-Checkpoint",
                        subtitle = "Gleisfeld, Rangierhallen & Militär-Posten",
                        sceneName = "Map05_Bahnhof",
                        travelMode = "Vehicle",
                        isPlayableInBuild = true,
                        riskLevel = 4,
                        riskLabel = "SEHR HOCH",
                        raidTempoLabel = "Hochdruck (35:00 Min)",
                        raidDurationSeconds = 2100,
                        lootFocus = "Schusswaffen, 9mm-Munition, Schutzwesten",
                        exfilSummary = "Rangiergleis Ost (Fahrzeug · 10s) · Checkpoint-Tor (Laut/Alarm · 12s)",
                        description = "Aufgegebener Evakuierungs-Checkpoint direkt am Güterbahnhof. Zwischen Waggons und Sandsack-Stellungen lagern taktische Ausrüstung und Munitionskisten.",
                        mapX = 0.69f,
                        mapY = 0.51f,
                        xpMultiplier = 1.65f,
                        requiredFuelCanisters = 1,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser", "Crawler", "Howler", "Riot" },
                        loadingKeyArtResource = "UI/T_UI_LoadingKeyArt_Sector05"
                    },
                    new SectorDefinitionData
                    {
                        sectorId = "sector_06_chemiepark",
                        code = "SEKTOR 06",
                        displayName = "Chemiepark & B54",
                        subtitle = "Industrie-Silos, Rohrbrücken & Fernstraße",
                        sceneName = "Map06_Chemiepark",
                        travelMode = "Vehicle",
                        isPlayableInBuild = true,
                        riskLevel = 5,
                        riskLabel = "EXTREM",
                        raidTempoLabel = "Brutal (40:00 Min)",
                        raidDurationSeconds = 2400,
                        lootFocus = "High-End-Technik, Serum-Reagenzien, Fahrzeug-Upgrades",
                        exfilSummary = "Fernstraße B54 (Fahrzeug · 11s) · Werkstor Süd (Laut/Alarm · 14s)",
                        description = "Tiefe Sperrzone im Industriegebiet an der B54. Maximales Risiko durch aggressive Infizierten-Wellen, aber unverzichtbare Komponenten für Endspiel-Upgrades.",
                        mapX = 0.83f,
                        mapY = 0.71f,
                        xpMultiplier = 1.85f,
                        requiredFuelCanisters = 1,
                        allowedZombieArchetypes = new List<string> { "Walker", "Runner", "Bruiser", "Crawler", "Howler", "Riot" },
                        loadingKeyArtResource = "UI/T_UI_LoadingKeyArt_Sector06"
                    }
                }
            };

            return FromData(data);
        }
    }
}
