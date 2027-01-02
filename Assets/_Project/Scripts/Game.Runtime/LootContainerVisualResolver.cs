using System;
using System.Collections.Generic;
using System.IO;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public readonly struct LootContainerVisualSpec
    {
        public LootContainerVisualKind Kind { get; }
        public string AssetFileName { get; }
        public string AssetPath { get; }
        public string ResourcesPrefabPath { get; }
        public string PrefabAssetPath { get; }
        public string Category { get; }
        public string DisplayTypeDe { get; }
        public LootContainerSizeClass SizeClass { get; }
        public float FootprintWidthMeters { get; }
        public float FootprintDepthMeters { get; }

        public LootContainerVisualSpec(
            LootContainerVisualKind kind,
            string assetFileName,
            string category,
            string displayTypeDe)
        {
            Kind = kind;
            AssetFileName = assetFileName;
            AssetPath = LootContainerVisualResolver.ModelsFolder + "/" + assetFileName;
            string baseName = Path.GetFileNameWithoutExtension(assetFileName);
            ResourcesPrefabPath = LootContainerVisualResolver.ResourcesPrefabsFolder + "/" + baseName;
            PrefabAssetPath = LootContainerVisualResolver.PrefabsFolder + "/" + baseName + ".prefab";
            Category = category;
            DisplayTypeDe = displayTypeDe;
            SizeClass = LootSystemConfig.GetSizeClass(kind);
            (float width, float depth) = LootSystemConfig.GetFootprintMeters(kind);
            FootprintWidthMeters = width;
            FootprintDepthMeters = depth;
        }
    }

    /// <summary>
    /// Pure deterministic resolver mapping every ZSE loot container label and crateKind
    /// (LOOT_MED, LOOT_TECH, LOOT_SUPPLY) to one of the 25 realistic 3D container FBXs under
    /// Assets/_Project/Art/Models/Props/Prop_Loot_*.fbx (reusing ZSE.Core.Simulation.LootContainerVisualKind).
    /// Zero UnityEngine dependencies, zero mutable static state, zero GetHashCode() drift.
    /// </summary>
    public static class LootContainerVisualResolver
    {
        public const string ModelsFolder = "Assets/_Project/Art/Models/Props";
        public const string ResourcesPrefabsFolder = "Props/Loot";
        public const string PrefabsFolder = "Assets/_Project/Resources/Props/Loot";
        public const string AtlasTexturePrefix = "Assets/_Project/Art/Textures/Props/T_Prop_Loot_Atlas";
        public const string AtlasMaterialName = "Mat_Prop_Loot_Atlas";
        public const int SpecCount = 25;

        public static IReadOnlyList<LootContainerVisualSpec> AllSpecs => new[]
        {
            GetSpec(LootContainerVisualKind.CardboardBoxes),
            GetSpec(LootContainerVisualKind.FilingCabinet),
            GetSpec(LootContainerVisualKind.MedCabinet),
            GetSpec(LootContainerVisualKind.MedCase),
            GetSpec(LootContainerVisualKind.MedCooler),
            GetSpec(LootContainerVisualKind.MedCart),
            GetSpec(LootContainerVisualKind.Safe),
            GetSpec(LootContainerVisualKind.AmmoCrate),
            GetSpec(LootContainerVisualKind.WeaponLocker),
            GetSpec(LootContainerVisualKind.Locker),
            GetSpec(LootContainerVisualKind.Wardrobe),
            GetSpec(LootContainerVisualKind.Toolbox),
            GetSpec(LootContainerVisualKind.Workbench),
            GetSpec(LootContainerVisualKind.PartsShelf),
            GetSpec(LootContainerVisualKind.KitchenPantry),
            GetSpec(LootContainerVisualKind.PalletStack),
            GetSpec(LootContainerVisualKind.ChemHazardDrum),
            GetSpec(LootContainerVisualKind.ServerRack),
            GetSpec(LootContainerVisualKind.ComputerDesk),
            GetSpec(LootContainerVisualKind.ControlConsole),
            GetSpec(LootContainerVisualKind.RadioStation),
            GetSpec(LootContainerVisualKind.Fridge),
            GetSpec(LootContainerVisualKind.Dresser),
            GetSpec(LootContainerVisualKind.WoodShelf),
            GetSpec(LootContainerVisualKind.DuffelBag)
        };

        public static LootContainerVisualSpec GetSpecByIndex(int index)
        {
            if (index < 0 || index >= SpecCount)
            {
                return GetSpec(LootContainerVisualKind.CardboardBoxes);
            }

            return GetSpec((LootContainerVisualKind)index);
        }

        public static LootContainerVisualSpec GetSpec(LootContainerVisualKind kind)
        {
            switch (kind)
            {
                case LootContainerVisualKind.FilingCabinet:
                    return new LootContainerVisualSpec(LootContainerVisualKind.FilingCabinet, "Prop_Loot_FilingCabinet.fbx", "office", "Aktenschrank");
                case LootContainerVisualKind.MedCabinet:
                    return new LootContainerVisualSpec(LootContainerVisualKind.MedCabinet, "Prop_Loot_MedCabinet.fbx", "medical", "Medizinschrank");
                case LootContainerVisualKind.MedCase:
                    return new LootContainerVisualSpec(LootContainerVisualKind.MedCase, "Prop_Loot_MedCase.fbx", "medical", "Verbandkasten");
                case LootContainerVisualKind.MedCooler:
                    return new LootContainerVisualSpec(LootContainerVisualKind.MedCooler, "Prop_Loot_MedCooler.fbx", "medical", "Medizin-Kühlschrank");
                case LootContainerVisualKind.MedCart:
                    return new LootContainerVisualSpec(LootContainerVisualKind.MedCart, "Prop_Loot_MedCart.fbx", "medical", "Behandlungswagen");
                case LootContainerVisualKind.Safe:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Safe, "Prop_Loot_Safe.fbx", "security", "Tresor");
                case LootContainerVisualKind.AmmoCrate:
                    return new LootContainerVisualSpec(LootContainerVisualKind.AmmoCrate, "Prop_Loot_AmmoCrate.fbx", "military", "Munitionskiste");
                case LootContainerVisualKind.WeaponLocker:
                    return new LootContainerVisualSpec(LootContainerVisualKind.WeaponLocker, "Prop_Loot_WeaponLocker.fbx", "military", "Waffenschrank");
                case LootContainerVisualKind.Locker:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Locker, "Prop_Loot_Locker.fbx", "industrial", "Spind");
                case LootContainerVisualKind.Wardrobe:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Wardrobe, "Prop_Loot_Wardrobe.fbx", "residential", "Kleiderschrank");
                case LootContainerVisualKind.Toolbox:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Toolbox, "Prop_Loot_Toolbox.fbx", "workshop", "Werkzeugwagen");
                case LootContainerVisualKind.Workbench:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Workbench, "Prop_Loot_Workbench.fbx", "workshop", "Werkbank");
                case LootContainerVisualKind.PartsShelf:
                    return new LootContainerVisualSpec(LootContainerVisualKind.PartsShelf, "Prop_Loot_PartsShelf.fbx", "industrial", "Teile-Regal");
                case LootContainerVisualKind.KitchenPantry:
                    return new LootContainerVisualSpec(LootContainerVisualKind.KitchenPantry, "Prop_Loot_KitchenPantry.fbx", "residential", "Vorratsschrank");
                case LootContainerVisualKind.PalletStack:
                    return new LootContainerVisualSpec(LootContainerVisualKind.PalletStack, "Prop_Loot_PalletStack.fbx", "storage", "Palettenlager");
                case LootContainerVisualKind.ChemHazardDrum:
                    return new LootContainerVisualSpec(LootContainerVisualKind.ChemHazardDrum, "Prop_Loot_ChemHazardDrum.fbx", "hazmat", "Gefahrgut-Fass");
                case LootContainerVisualKind.ServerRack:
                    return new LootContainerVisualSpec(LootContainerVisualKind.ServerRack, "Prop_Loot_ServerRack.fbx", "tech", "Server- & Schaltschrank");
                case LootContainerVisualKind.ComputerDesk:
                    return new LootContainerVisualSpec(LootContainerVisualKind.ComputerDesk, "Prop_Loot_ComputerDesk.fbx", "office", "PC-Arbeitsplatz");
                case LootContainerVisualKind.ControlConsole:
                    return new LootContainerVisualSpec(LootContainerVisualKind.ControlConsole, "Prop_Loot_ControlConsole.fbx", "tech", "Steuerpult");
                case LootContainerVisualKind.RadioStation:
                    return new LootContainerVisualSpec(LootContainerVisualKind.RadioStation, "Prop_Loot_RadioStation.fbx", "comms", "Funkstation");
                case LootContainerVisualKind.Fridge:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Fridge, "Prop_Loot_Fridge.fbx", "residential", "Kühlschrank");
                case LootContainerVisualKind.Dresser:
                    return new LootContainerVisualSpec(LootContainerVisualKind.Dresser, "Prop_Loot_Dresser.fbx", "residential", "Kommode");
                case LootContainerVisualKind.WoodShelf:
                    return new LootContainerVisualSpec(LootContainerVisualKind.WoodShelf, "Prop_Loot_WoodShelf.fbx", "residential", "Holzregal");
                case LootContainerVisualKind.DuffelBag:
                    return new LootContainerVisualSpec(LootContainerVisualKind.DuffelBag, "Prop_Loot_DuffelBag.fbx", "storage", "Reisetasche");
                case LootContainerVisualKind.CardboardBoxes:
                default:
                    return new LootContainerVisualSpec(LootContainerVisualKind.CardboardBoxes, "Prop_Loot_CardboardBoxes.fbx", "storage", "Lagerkisten");
            }
        }

        public static LootContainerVisualSpec Resolve(string containerLabel, string crateKind = null)
        {
            return GetSpec(ResolveKind(containerLabel, crateKind));
        }

        public static string ResolveAssetPath(string containerLabel, string crateKind = null)
        {
            return Resolve(containerLabel, crateKind).AssetPath;
        }

        public static LootContainerVisualKind ResolveKind(string containerLabel, string crateKind = null)
        {
            string label = (containerLabel ?? string.Empty).Trim();
            string kind = (crateKind ?? string.Empty).Trim();
            bool isMed = IsMedKind(kind);
            bool isTech = IsTechKind(kind);

            if (label.Length > 0)
            {
                // 1a. Household kitchen refrigerators (medical/serum/antidote coolers stay strictly on MedCooler)
                if (ContainsAny(label, "haushalts-kühlschrank", "haushalts-kuehlschrank", "küchen-kühlschrank", "kuechen-kuehlschrank", "wohnungs-kühlschrank", "wohnungs-kuehlschrank"))
                {
                    return LootContainerVisualKind.Fridge;
                }

                if (!isMed &&
                    ContainsAny(label, "kühlschrank", "kuehlschrank") &&
                    !ContainsAny(label, "medizin", "serum", "antidot", "impf", "labor", "probe", "apotheke", "klinik"))
                {
                    return LootContainerVisualKind.Fridge;
                }

                // 1b. Refrigerated medical / serum / antidote vaults (check before generic Safe/Tresor & Antidot; exclude cooling-tower tools)
                if (ContainsAny(label, "kühlschrank", "kuehlschrank", "kühlraum", "kuehlraum", "kühlbox", "kuehlbox", "kühltresor", "kuehltresor", "proben-kühler", "proben-kuehler"))
                {
                    return LootContainerVisualKind.MedCooler;
                }

                // 2. Armored safes & strongboxes
                if (ContainsAny(label, "tresor", "asservaten", "kassette", "schlüsselkarten", "schluesselkarten"))
                {
                    return LootContainerVisualKind.Safe;
                }

                // 3. Weapon racks / armory cabinets (before generic Ammo)
                if (ContainsAny(label, "waffen-rack", "waffenschrank", "waffen-schrank", "waffenkammer"))
                {
                    if (ContainsAny(label, "munitionskiste", "munition"))
                    {
                        return LootContainerVisualKind.AmmoCrate;
                    }

                    return LootContainerVisualKind.WeaponLocker;
                }

                // 4. Rolling medical carts, ambulance depots & surgical instrument trays
                if (ContainsAny(label, "behandlungs-wagen", "notfall-wagen", "op-besteck", "sektions-besteck"))
                {
                    return LootContainerVisualKind.MedCart;
                }
                if (ContainsAny(label, "rettungswagen", "sanitäts-proviant", "sanitaets-proviant"))
                {
                    return LootContainerVisualKind.MedCase;
                }

                // 5. Radio / dispatch comms stations
                if (ContainsAny(label, "funk"))
                {
                    if (ContainsAny(label, "munition"))
                    {
                        return LootContainerVisualKind.AmmoCrate;
                    }

                    return LootContainerVisualKind.RadioStation;
                }

                // 6. Military / ammo / tactical crates
                if (ContainsAny(label, "munition", "militär", "militaer", "taktik-koffer", "späh-ausrüstung", "wach-ausrüstung"))
                {
                    return LootContainerVisualKind.AmmoCrate;
                }

                // 7. Archive / filing cabinets & official document drawers (avoid hijacking "Archiv-Kiste" or "Archiv-Terminals")
                if (ContainsAny(label, "aktenschrank", "akte", "dokument", "labor-archiv", "home-office-schrank"))
                {
                    return LootContainerVisualKind.FilingCabinet;
                }

                // 8. Server racks, network racks, electrical switchgear & relay cabinets
                if (ContainsAny(label, "server", "netzwerk-rack", "usv-schrank", "schaltschrank", "schaltwarten", "schaltkasten", "relais", "steuer-modul", "schalt-elektronik"))
                {
                    return LootContainerVisualKind.ServerRack;
                }

                // 9. Industrial operator control consoles & terminals
                if (ContainsAny(label, "leitstand", "leitwarten", "warten-konsole", "steuerpult", "abschalt-pult", "schaltpult", "schranken-pult", "meister-pult", "kran-steuerung", "röntgen-konsole", "stellpult", "satelliten-terminal"))
                {
                    return LootContainerVisualKind.ControlConsole;
                }

                // 10. Office / lab / diagnostic PC workstations & electronics desks (exclude shipping "Terminal-Kisten")
                if (!ContainsAny(label, "terminal-kiste") &&
                    ContainsAny(label, "-pc", "rechner", "terminal", "schreibtisch", "büro-elektronik", "buero-elektronik", "studio-elektronik", "post-elektronik", "kran-elektronik", "praxis-edv", "forschungsdaten", "chromatograph", "labor-analyse", "versand-scanner"))
                {
                    return LootContainerVisualKind.ComputerDesk;
                }

                // 11. Hazmat chemical drums, IBC tanks, oil & fuel canisters
                if (ContainsAny(label, "chemikalien", "reagenzien-fass", "fässer", "faesser", "ibc", "kanister", "chemie"))
                {
                    return LootContainerVisualKind.ChemHazardDrum;
                }

                // 12. Portable first-aid cases / medkits / trauma packs
                if (ContainsAny(label, "verbandkasten", "verbandskasten", "sanikasten", "medikoffer", "medkit", "notfall-rucksack", "triage-set", "sanitäts-pack", "sanitaets-pack", "feldsanität", "feldverbänd", "röntgen-koffer", "altar-koffer", "feldbett-med", "op-medizinkiste"))
                {
                    return LootContainerVisualKind.MedCase;
                }

                // 13. Antidote / vaccine refrigerators (default realistic location for unlabelled/named antidote)
                if (ContainsAny(label, "antidot", "gegenmittel"))
                {
                    return LootContainerVisualKind.MedCooler;
                }

                // 14. Standing medical / pharmacy / lab cabinets
                if (ContainsAny(label, "medizinschrank", "hausapotheke", "badschrank", "labor-schrank", "stations-medizin", "offizin-medizin", "reagenzien-bank", "lazarett-arzneimittel", "praxis-bedarf", "sanitäts-bedarf", "sanitaets-bedarf", "verbands-lager"))
                {
                    return LootContainerVisualKind.MedCabinet;
                }

                // 15. Personnel & guard steel lockers
                if (ContainsAny(label, "spind", "umkleide", "schutzausrüstung", "schutzausruestung", "dienst-vorr", "wach-vorr"))
                {
                    return LootContainerVisualKind.Locker;
                }

                // 16a. Residential dressers & sideboards
                if (ContainsAny(label, "kommode", "sideboard"))
                {
                    return LootContainerVisualKind.Dresser;
                }

                // 16b. Residential wooden wardrobes
                if (ContainsAny(label, "kleiderschrank", "schlafzimmer-schrank", "kinder-schrank", "parkblick-schrank"))
                {
                    return LootContainerVisualKind.Wardrobe;
                }

                // 16c. Everyday duffel / travel / sports bags (before generic "kiste"/"lager"/"sperrposten")
                if (ContainsAny(label, "reisetasche", "sporttasche", "duffel", "seesack"))
                {
                    return LootContainerVisualKind.DuffelBag;
                }

                // 17. Workbenches
                if (ContainsAny(label, "werkbank"))
                {
                    return LootContainerVisualKind.Workbench;
                }

                // 18a. Residential wooden bookshelves & living-room shelves (before generic industrial "regal")
                if (ContainsAny(label, "holzregal", "bücherregal", "buecherregal", "wohnregal"))
                {
                    return LootContainerVisualKind.WoodShelf;
                }

                // 18b. Heavy shelving / racks
                if (ContainsAny(label, "regal"))
                {
                    return LootContainerVisualKind.PartsShelf;
                }

                // 19. Euro-pallets & freight stacks
                if (ContainsAny(label, "palette"))
                {
                    return LootContainerVisualKind.PalletStack;
                }

                // 20. Kitchen pantries, bakeries, breakrooms & domestic provisions
                if (ContainsAny(label, "küchen", "kuechen", "speisekammer", "vorratsschrank", "haus-vorrat", "wohnungs-vorrat", "wohnung", "backofen", "konserven", "vereins-vorr", "vereinsstuben", "pausen-vorrat", "schul-vorrat", "laden-vorrat", "notration", "gartenvorr", "gartenbedarf", "vorrat og"))
                {
                    return LootContainerVisualKind.KitchenPantry;
                }

                // 21. Workshop tool chests, tools & spare parts
                if (ContainsAny(label, "werkzeug", "ersatzteil", "teile", "kfz", "schlosser", "batterien", "kabel", "mess-koffer", "gartengeräte", "kofferraum", "wartungs-kiste", "diesel-", "lieferfahrzeug", "versorgungsbox"))
                {
                    return LootContainerVisualKind.Toolbox;
                }

                // 22. Shipping cartons, archives boxes, market/bakery/book crates, parcel depots
                if (ContainsAny(label, "kiste", "paket", "lager", "mehl", "buch", "bäcker", "baecker", "markt", "container", "sammelbox", "stadtmauer", "waldlager", "sperrposten", "straßenrand", "strassenrand", "parkplatz", "parkbank", "bushaltestelle", "parzellen"))
                {
                    if (isMed)
                    {
                        return LootContainerVisualKind.MedCase;
                    }

                    return LootContainerVisualKind.CardboardBoxes;
                }
            }

            // Semantic fallback strictly matching crateKind (LOOT_MED / LOOT_TECH / LOOT_SUPPLY)
            if (isMed)
            {
                return LootContainerVisualKind.MedCase;
            }

            if (isTech)
            {
                return LootContainerVisualKind.Toolbox;
            }

            return LootContainerVisualKind.CardboardBoxes;
        }

        private static bool IsMedKind(string crateKind)
        {
            return string.Equals(crateKind, "LOOT_MED", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(crateKind, "Med", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTechKind(string crateKind)
        {
            return string.Equals(crateKind, "LOOT_TECH", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(crateKind, "Tech", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ContainsAny(string text, params string[] terms)
        {
            for (int i = 0; i < terms.Length; i++)
            {
                if (text.IndexOf(terms[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
