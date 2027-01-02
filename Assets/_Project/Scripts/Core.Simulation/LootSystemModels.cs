using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Semantic 3D loot container families (25 models: 21 legacy + 4 everyday residential additions).
    /// Matches Prop_Loot_*.fbx assets exported by Tools/Blender/build_loot_containers.py.
    /// </summary>
    public enum LootContainerVisualKind
    {
        CardboardBoxes = 0,
        FilingCabinet = 1,
        MedCabinet = 2,
        MedCase = 3,
        MedCooler = 4,
        MedCart = 5,
        Safe = 6,
        AmmoCrate = 7,
        WeaponLocker = 8,
        Locker = 9,
        Wardrobe = 10,
        Toolbox = 11,
        Workbench = 12,
        PartsShelf = 13,
        KitchenPantry = 14,
        PalletStack = 15,
        ChemHazardDrum = 16,
        ServerRack = 17,
        ComputerDesk = 18,
        ControlConsole = 19,
        RadioStation = 20,
        Fridge = 21,
        Dresser = 22,
        WoodShelf = 23,
        DuffelBag = 24
    }

    public enum LootContainerSizeClass
    {
        Small = 0,
        Medium = 1,
        LargeSecured = 2
    }

    public enum LootBuildingClass
    {
        Residential = 0,
        MedicalPoi = 1,
        RetailCivilPoi = 2,
        WorkshopIndustrialPoi = 3,
        SecurityMilitaryPoi = 4,
        OutdoorCheckpoint = 5,
        OutdoorConstructionLoading = 6,
        OutdoorGardenShed = 7
    }

    public enum LootRoomType
    {
        Unknown = 0,
        KitchenPantry = 1,
        LivingBedroomHall = 2,
        Bathroom = 3,
        StudyOffice = 4,
        GarageBasementShed = 5,
        MedicalTreatment = 6,
        PharmacyLab = 7,
        RetailSales = 8,
        StorageWarehouse = 9,
        WorkshopIndustrial = 10,
        TechControlRoom = 11,
        SecurityArmory = 12,
        GuardPost = 13,
        Breakroom = 14,
        OutdoorCheckpoint = 15,
        OutdoorLoading = 16,
        OutdoorShed = 17
    }

    /// <summary>
    /// Describes a candidate placement slot in a sector where the raid loot planner
    /// may deterministically spawn a logical loot container.
    /// </summary>
    public sealed class LootCandidateSlotSpec
    {
        public int SlotId { get; }
        public string BuildingId { get; }
        public LootBuildingClass BuildingClass { get; }
        public LootRoomType RoomType { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }
        public float MaxFootprintWidth { get; }
        public float MaxFootprintDepth { get; }
        public uint AllowedVisualKindsMask { get; }
        public bool IsOutdoorCurated { get; }
        public string DisplayContextLabel { get; }
        public bool AllowPrivateSafe { get; }

        public LootCandidateSlotSpec(
            int slotId,
            string buildingId,
            LootBuildingClass buildingClass,
            LootRoomType roomType,
            SimVector3 position,
            float yawDegrees,
            float maxFootprintWidth = 1.5f,
            float maxFootprintDepth = 1.0f,
            uint allowedVisualKindsMask = 0u,
            bool isOutdoorCurated = false,
            string displayContextLabel = "",
            bool allowPrivateSafe = false)
        {
            SlotId = slotId > 0 ? slotId : throw new ArgumentOutOfRangeException(nameof(slotId), "SlotId must be > 0.");
            BuildingId = buildingId ?? string.Empty;
            BuildingClass = buildingClass;
            RoomType = roomType;
            Position = position;
            YawDegrees = yawDegrees;
            MaxFootprintWidth = maxFootprintWidth > 0f ? maxFootprintWidth : 1.5f;
            MaxFootprintDepth = maxFootprintDepth > 0f ? maxFootprintDepth : 1.0f;
            AllowedVisualKindsMask = allowedVisualKindsMask;
            IsOutdoorCurated = isOutdoorCurated;
            DisplayContextLabel = displayContextLabel ?? string.Empty;
            AllowPrivateSafe = allowPrivateSafe;
        }

        public static uint BitFor(LootContainerVisualKind kind) => 1u << (int)kind;

        public bool AllowsVisualKind(LootContainerVisualKind kind)
        {
            if (AllowedVisualKindsMask == 0u)
            {
                return true;
            }

            return (AllowedVisualKindsMask & BitFor(kind)) != 0u;
        }
    }

    /// <summary>
    /// Single item slot inside a planned or active loot container (SlotIndex 0..2).
    /// </summary>
    public sealed class LootContainerSlotItem
    {
        public int SlotIndex { get; }
        public string ItemId { get; }
        public int Quantity { get; }
        public bool PreferSecure { get; }
        public WeaponAttachmentFlags Attachments { get; }
        public bool IsTaken { get; }

        public LootContainerSlotItem(
            int slotIndex,
            string itemId,
            int quantity,
            bool preferSecure = false,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            bool isTaken = false)
        {
            SlotIndex = Math.Clamp(slotIndex, 0, 2);
            ItemId = itemId ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            PreferSecure = preferSecure;
            Attachments = attachments;
            IsTaken = isTaken;
        }

        public LootContainerSlotItem WithTaken(bool isTaken)
        {
            if (IsTaken == isTaken)
            {
                return this;
            }

            return new LootContainerSlotItem(SlotIndex, ItemId, Quantity, PreferSecure, Attachments, isTaken);
        }
    }

    /// <summary>
    /// Output record describing a single spawned loot container for a specific raid seed.
    /// </summary>
    public sealed class PlannedContainerSpawn
    {
        public int SlotId { get; }
        public string BuildingId { get; }
        public LootBuildingClass BuildingClass { get; }
        public LootRoomType RoomType { get; }
        public LootContainerVisualKind VisualKind { get; }
        public LootContainerSizeClass SizeClass { get; }
        public string DisplayLabel { get; }
        public string SubtitleLabel { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }
        public float SearchDurationSeconds { get; }
        public bool IsOutdoorCurated { get; }
        public IReadOnlyList<LootContainerSlotItem> Items { get; }

        public PlannedContainerSpawn(
            int slotId,
            string buildingId,
            LootBuildingClass buildingClass,
            LootRoomType roomType,
            LootContainerVisualKind visualKind,
            LootContainerSizeClass sizeClass,
            string displayLabel,
            string subtitleLabel,
            SimVector3 position,
            float yawDegrees,
            float searchDurationSeconds,
            bool isOutdoorCurated,
            IReadOnlyList<LootContainerSlotItem> items)
        {
            SlotId = slotId;
            BuildingId = buildingId ?? string.Empty;
            BuildingClass = buildingClass;
            RoomType = roomType;
            VisualKind = visualKind;
            SizeClass = sizeClass;
            DisplayLabel = displayLabel ?? string.Empty;
            SubtitleLabel = subtitleLabel ?? string.Empty;
            Position = position;
            YawDegrees = yawDegrees;
            SearchDurationSeconds = searchDurationSeconds > 0f ? searchDurationSeconds : 0.8f;
            IsOutdoorCurated = isOutdoorCurated;
            Items = items ?? Array.Empty<LootContainerSlotItem>();
        }
    }
}
