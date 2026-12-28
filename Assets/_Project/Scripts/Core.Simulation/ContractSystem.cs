using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum ContractObjectiveType
    {
        VisitPoi = 0,
        DeliverItems = 1,
        KillZombies = 2,
        KillRaiders = 3,
        OpenOutpostChest = 4,
        ExtractFromSector = 5
    }

    public enum ContractFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        ContractNotFound = 2,
        AlreadyActive = 3,
        AlreadyCompleted = 4,
        MaxActiveReached = 5,
        PrerequisiteNotMet = 6,
        VehicleRequired = 7,
        NotActive = 8,
        ObjectivesIncomplete = 9,
        InsufficientDeliveryItems = 10,
        InsufficientStashSpace = 11
    }

    public enum ContractAvailabilityStatus
    {
        Locked = 0,
        Available = 1,
        Active = 2,
        ReadyToClaim = 3,
        Completed = 4
    }

    [Serializable]
    public sealed class ContractObjectiveData
    {
        public string objectiveId = "";
        public string type = "VisitPoi";
        public string descriptionDe = "";
        public string targetId = "";
        public string targetDisplayName = "";
        public string sectorId = "";
        public int minSectorRiskLevel = 0;
        public string enemyArchetype = "";
        public string raiderRole = "";
        public bool requireExtract = false;
        public bool requireNight = false;
        public int requiredCount = 1;
    }

    [Serializable]
    public sealed class ContractRewardItemData
    {
        public string itemId = "";
        public int quantity = 1;
    }

    [Serializable]
    public sealed class ContractDefinitionData
    {
        public string contractId = "";
        public string traderId = "";
        public string titleDe = "";
        public string descriptionDe = "";
        public bool isRepeatable = false;
        public int chainOrder = 0;
        public string prerequisiteContractId = "";
        public string primarySectorId = "";
        public bool requiresVehicle = false;
        public bool isNightContract = false;
        public int rewardCredits = 0;
        public int rewardXp = 0;
        public int rewardReputationPoints = 20;
        public string unlocksTraderOfferId = "";
        public List<ContractRewardItemData> rewardItems = new List<ContractRewardItemData>();
        public List<ContractObjectiveData> objectives = new List<ContractObjectiveData>();
    }

    [Serializable]
    public sealed class RepeatableContractTemplateData
    {
        public string templateId = "";
        public string traderId = "";
        public string titleDe = "";
        public string descriptionDe = "";
        public string primarySectorId = "";
        public bool requiresVehicle = false;
        public bool allowNightVariant = true;
        public int baseRewardCredits = 160;
        public int baseRewardXp = 120;
        public int rewardReputationPoints = 0;
        public List<ContractRewardItemData> rewardItems = new List<ContractRewardItemData>();
        public List<ContractObjectiveData> objectives = new List<ContractObjectiveData>();
    }

    [Serializable]
    public sealed class ContractCatalogConfigData
    {
        public List<ContractDefinitionData> storyContracts = new List<ContractDefinitionData>();
        public List<RepeatableContractTemplateData> repeatableTemplates = new List<RepeatableContractTemplateData>();
    }

    public sealed class ContractObjectiveDefinition
    {
        public string ObjectiveId { get; }
        public ContractObjectiveType Type { get; }
        public string DescriptionDe { get; }
        public string TargetId { get; }
        public string NormalizedTargetPoiId { get; }
        public string TargetDisplayName { get; }
        public string SectorId { get; }
        public int MinSectorRiskLevel { get; }
        public string EnemyArchetype { get; }
        public string RaiderRole { get; }
        public bool RequireExtract { get; }
        public bool RequireNight { get; }
        public int RequiredCount { get; }

        public bool IsDeliverObjective => Type == ContractObjectiveType.DeliverItems;
        public bool IsFieldObjective => Type != ContractObjectiveType.DeliverItems;
        public bool IsExtractBound => Type == ContractObjectiveType.ExtractFromSector || RequireExtract;

        public ContractObjectiveDefinition(
            string objectiveId,
            ContractObjectiveType type,
            string descriptionDe,
            string targetId,
            string targetDisplayName,
            string sectorId,
            int minSectorRiskLevel,
            string enemyArchetype,
            string raiderRole,
            bool requireExtract,
            bool requireNight,
            int requiredCount)
        {
            if (string.IsNullOrWhiteSpace(objectiveId))
            {
                throw new ArgumentException("ObjectiveId must not be empty.", nameof(objectiveId));
            }

            ObjectiveId = objectiveId.Trim();
            Type = type;
            DescriptionDe = descriptionDe != null ? descriptionDe.Trim() : string.Empty;
            TargetId = targetId != null ? targetId.Trim() : string.Empty;
            NormalizedTargetPoiId = type == ContractObjectiveType.VisitPoi
                ? ContractService.NormalizePoiId(TargetId)
                : string.Empty;
            TargetDisplayName = targetDisplayName != null ? targetDisplayName.Trim() : string.Empty;
            SectorId = sectorId != null ? sectorId.Trim() : string.Empty;
            MinSectorRiskLevel = Math.Max(0, minSectorRiskLevel);
            EnemyArchetype = enemyArchetype != null ? enemyArchetype.Trim() : string.Empty;
            RaiderRole = raiderRole != null ? raiderRole.Trim() : string.Empty;
            RequireExtract = type == ContractObjectiveType.ExtractFromSector || requireExtract;
            RequireNight = requireNight;
            RequiredCount = Math.Max(1, requiredCount);
        }

        public bool MatchesSectorAndNight(string sectorId, int sectorRiskLevel, bool isNight)
        {
            if (!string.IsNullOrEmpty(SectorId) &&
                !string.Equals(SectorId, sectorId != null ? sectorId.Trim() : string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (MinSectorRiskLevel > 0 && sectorRiskLevel < MinSectorRiskLevel)
            {
                return false;
            }

            if (RequireNight && !isNight)
            {
                return false;
            }

            return true;
        }

        public ContractObjectiveData ToData()
        {
            return new ContractObjectiveData
            {
                objectiveId = ObjectiveId,
                type = Type.ToString(),
                descriptionDe = DescriptionDe,
                targetId = TargetId,
                targetDisplayName = TargetDisplayName,
                sectorId = SectorId,
                minSectorRiskLevel = MinSectorRiskLevel,
                enemyArchetype = EnemyArchetype,
                raiderRole = RaiderRole,
                requireExtract = RequireExtract,
                requireNight = RequireNight,
                requiredCount = RequiredCount
            };
        }

        public static ContractObjectiveDefinition FromData(ContractObjectiveData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (!Enum.TryParse(data.type, ignoreCase: true, out ContractObjectiveType objType))
            {
                throw new ArgumentException($"Unknown contract objective type '{data.type}' for '{data.objectiveId}'.");
            }

            return new ContractObjectiveDefinition(
                data.objectiveId,
                objType,
                data.descriptionDe,
                data.targetId,
                data.targetDisplayName,
                data.sectorId,
                data.minSectorRiskLevel,
                data.enemyArchetype,
                data.raiderRole,
                data.requireExtract,
                data.requireNight,
                data.requiredCount);
        }
    }

    public sealed class ContractDefinition
    {
        public string ContractId { get; }
        public string TraderId { get; }
        public string TitleDe { get; }
        public string DescriptionDe { get; }
        public bool IsRepeatable { get; }
        public int ChainOrder { get; }
        public string PrerequisiteContractId { get; }
        public string PrimarySectorId { get; }
        public bool RequiresVehicle { get; }
        public bool IsNightContract { get; }
        public int RewardCredits { get; }
        public int RewardXp { get; }
        public int RewardReputationPoints { get; }
        public string UnlocksTraderOfferId { get; }
        public IReadOnlyList<ItemStack> RewardItems { get; }
        public IReadOnlyList<ContractObjectiveDefinition> Objectives { get; }

        public ContractDefinition(
            string contractId,
            string traderId,
            string titleDe,
            string descriptionDe,
            bool isRepeatable,
            int chainOrder,
            string prerequisiteContractId,
            string primarySectorId,
            bool requiresVehicle,
            bool isNightContract,
            int rewardCredits,
            int rewardXp,
            int rewardReputationPoints,
            string unlocksTraderOfferId,
            IReadOnlyList<ItemStack> rewardItems,
            IReadOnlyList<ContractObjectiveDefinition> objectives)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                throw new ArgumentException("ContractId must not be empty.", nameof(contractId));
            }

            if (string.IsNullOrWhiteSpace(traderId))
            {
                throw new ArgumentException("TraderId must not be empty.", nameof(traderId));
            }

            if (objectives == null || objectives.Count == 0)
            {
                throw new ArgumentException($"Contract '{contractId}' must define at least one objective.", nameof(objectives));
            }

            ContractId = contractId.Trim();
            TraderId = traderId.Trim();
            TitleDe = string.IsNullOrWhiteSpace(titleDe) ? ContractId : titleDe.Trim();
            DescriptionDe = descriptionDe != null ? descriptionDe.Trim() : string.Empty;
            IsRepeatable = isRepeatable;
            ChainOrder = Math.Max(0, chainOrder);
            PrerequisiteContractId = prerequisiteContractId != null ? prerequisiteContractId.Trim() : string.Empty;
            PrimarySectorId = primarySectorId != null ? primarySectorId.Trim() : string.Empty;
            RequiresVehicle = requiresVehicle;
            IsNightContract = isNightContract;
            RewardCredits = Math.Max(0, rewardCredits);
            RewardXp = Math.Max(0, rewardXp);
            RewardReputationPoints = isRepeatable ? 0 : Math.Max(0, rewardReputationPoints);
            UnlocksTraderOfferId = unlocksTraderOfferId != null ? unlocksTraderOfferId.Trim() : string.Empty;

            var rewardsCopy = new List<ItemStack>();
            if (rewardItems != null)
            {
                for (int i = 0; i < rewardItems.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(rewardItems[i].ItemId) && rewardItems[i].Quantity > 0)
                    {
                        rewardsCopy.Add(rewardItems[i]);
                    }
                }
            }
            RewardItems = rewardsCopy;

            var seenObjectiveIds = new HashSet<string>(StringComparer.Ordinal);
            var objCopy = new List<ContractObjectiveDefinition>(objectives.Count);
            for (int i = 0; i < objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = objectives[i];
                if (obj == null) continue;
                if (!seenObjectiveIds.Add(obj.ObjectiveId))
                {
                    throw new ArgumentException($"Duplicate objectiveId '{obj.ObjectiveId}' on contract '{ContractId}'.");
                }

                objCopy.Add(obj);
            }

            if (objCopy.Count == 0)
            {
                throw new ArgumentException($"Contract '{ContractId}' must define at least one valid objective.", nameof(objectives));
            }

            Objectives = objCopy;
        }

        public ContractObjectiveDefinition FindObjective(string objectiveId)
        {
            if (string.IsNullOrWhiteSpace(objectiveId))
            {
                return null;
            }

            string trimmed = objectiveId.Trim();
            for (int i = 0; i < Objectives.Count; i++)
            {
                if (string.Equals(Objectives[i].ObjectiveId, trimmed, StringComparison.Ordinal))
                {
                    return Objectives[i];
                }
            }

            return null;
        }

        public ContractDefinitionData ToData()
        {
            var rItems = new List<ContractRewardItemData>(RewardItems.Count);
            for (int i = 0; i < RewardItems.Count; i++)
            {
                rItems.Add(new ContractRewardItemData
                {
                    itemId = RewardItems[i].ItemId,
                    quantity = RewardItems[i].Quantity
                });
            }

            var objs = new List<ContractObjectiveData>(Objectives.Count);
            for (int i = 0; i < Objectives.Count; i++)
            {
                objs.Add(Objectives[i].ToData());
            }

            return new ContractDefinitionData
            {
                contractId = ContractId,
                traderId = TraderId,
                titleDe = TitleDe,
                descriptionDe = DescriptionDe,
                isRepeatable = IsRepeatable,
                chainOrder = ChainOrder,
                prerequisiteContractId = PrerequisiteContractId,
                primarySectorId = PrimarySectorId,
                requiresVehicle = RequiresVehicle,
                isNightContract = IsNightContract,
                rewardCredits = RewardCredits,
                rewardXp = RewardXp,
                rewardReputationPoints = RewardReputationPoints,
                unlocksTraderOfferId = UnlocksTraderOfferId,
                rewardItems = rItems,
                objectives = objs
            };
        }

        public static ContractDefinition FromData(ContractDefinitionData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var rewards = new List<ItemStack>();
            if (data.rewardItems != null)
            {
                for (int i = 0; i < data.rewardItems.Count; i++)
                {
                    ContractRewardItemData raw = data.rewardItems[i];
                    if (raw != null && !string.IsNullOrWhiteSpace(raw.itemId) && raw.quantity > 0)
                    {
                        rewards.Add(new ItemStack(raw.itemId.Trim(), raw.quantity));
                    }
                }
            }

            var objectives = new List<ContractObjectiveDefinition>();
            if (data.objectives != null)
            {
                for (int i = 0; i < data.objectives.Count; i++)
                {
                    ContractObjectiveData rawObj = data.objectives[i];
                    if (rawObj != null)
                    {
                        objectives.Add(ContractObjectiveDefinition.FromData(rawObj));
                    }
                }
            }

            return new ContractDefinition(
                data.contractId,
                data.traderId,
                data.titleDe,
                data.descriptionDe,
                data.isRepeatable,
                data.chainOrder,
                data.prerequisiteContractId,
                data.primarySectorId,
                data.requiresVehicle,
                data.isNightContract,
                data.rewardCredits,
                data.rewardXp,
                data.rewardReputationPoints,
                data.unlocksTraderOfferId,
                rewards,
                objectives);
        }

        public static ContractDefinitionData CloneData(ContractDefinitionData source)
        {
            if (source == null)
            {
                return null;
            }

            var rCopy = new List<ContractRewardItemData>(source.rewardItems != null ? source.rewardItems.Count : 0);
            if (source.rewardItems != null)
            {
                for (int i = 0; i < source.rewardItems.Count; i++)
                {
                    ContractRewardItemData r = source.rewardItems[i];
                    if (r != null && !string.IsNullOrWhiteSpace(r.itemId) && r.quantity > 0)
                    {
                        rCopy.Add(new ContractRewardItemData
                        {
                            itemId = r.itemId.Trim(),
                            quantity = r.quantity
                        });
                    }
                }
            }

            var oCopy = new List<ContractObjectiveData>(source.objectives != null ? source.objectives.Count : 0);
            if (source.objectives != null)
            {
                for (int i = 0; i < source.objectives.Count; i++)
                {
                    ContractObjectiveData o = source.objectives[i];
                    if (o == null) continue;
                    oCopy.Add(new ContractObjectiveData
                    {
                        objectiveId = o.objectiveId ?? string.Empty,
                        type = o.type ?? "VisitPoi",
                        descriptionDe = o.descriptionDe ?? string.Empty,
                        targetId = o.targetId ?? string.Empty,
                        targetDisplayName = o.targetDisplayName ?? string.Empty,
                        sectorId = o.sectorId ?? string.Empty,
                        minSectorRiskLevel = Math.Max(0, o.minSectorRiskLevel),
                        enemyArchetype = o.enemyArchetype ?? string.Empty,
                        raiderRole = o.raiderRole ?? string.Empty,
                        requireExtract = o.requireExtract,
                        requireNight = o.requireNight,
                        requiredCount = Math.Max(1, o.requiredCount)
                    });
                }
            }

            return new ContractDefinitionData
            {
                contractId = source.contractId ?? string.Empty,
                traderId = source.traderId ?? string.Empty,
                titleDe = source.titleDe ?? string.Empty,
                descriptionDe = source.descriptionDe ?? string.Empty,
                isRepeatable = source.isRepeatable,
                chainOrder = Math.Max(0, source.chainOrder),
                prerequisiteContractId = source.prerequisiteContractId ?? string.Empty,
                primarySectorId = source.primarySectorId ?? string.Empty,
                requiresVehicle = source.requiresVehicle,
                isNightContract = source.isNightContract,
                rewardCredits = Math.Max(0, source.rewardCredits),
                rewardXp = Math.Max(0, source.rewardXp),
                rewardReputationPoints = source.isRepeatable ? 0 : Math.Max(0, source.rewardReputationPoints),
                unlocksTraderOfferId = source.unlocksTraderOfferId ?? string.Empty,
                rewardItems = rCopy,
                objectives = oCopy
            };
        }
    }

    public sealed class RepeatableContractTemplate
    {
        public string TemplateId { get; }
        public string TraderId { get; }
        public string TitleDe { get; }
        public string DescriptionDe { get; }
        public string PrimarySectorId { get; }
        public bool RequiresVehicle { get; }
        public bool AllowNightVariant { get; }
        public int BaseRewardCredits { get; }
        public int BaseRewardXp { get; }
        public int RewardReputationPoints { get; }
        public IReadOnlyList<ItemStack> RewardItems { get; }
        public IReadOnlyList<ContractObjectiveDefinition> Objectives { get; }

        public RepeatableContractTemplate(
            string templateId,
            string traderId,
            string titleDe,
            string descriptionDe,
            string primarySectorId,
            bool requiresVehicle,
            bool allowNightVariant,
            int baseRewardCredits,
            int baseRewardXp,
            int rewardReputationPoints,
            IReadOnlyList<ItemStack> rewardItems,
            IReadOnlyList<ContractObjectiveDefinition> objectives)
        {
            if (string.IsNullOrWhiteSpace(templateId))
            {
                throw new ArgumentException("TemplateId must not be empty.", nameof(templateId));
            }

            if (string.IsNullOrWhiteSpace(traderId))
            {
                throw new ArgumentException("TraderId must not be empty.", nameof(traderId));
            }

            if (objectives == null || objectives.Count == 0)
            {
                throw new ArgumentException($"Template '{templateId}' must define at least one objective.", nameof(objectives));
            }

            TemplateId = templateId.Trim();
            TraderId = traderId.Trim();
            TitleDe = string.IsNullOrWhiteSpace(titleDe) ? TemplateId : titleDe.Trim();
            DescriptionDe = descriptionDe != null ? descriptionDe.Trim() : string.Empty;
            PrimarySectorId = primarySectorId != null ? primarySectorId.Trim() : string.Empty;
            RequiresVehicle = requiresVehicle;
            AllowNightVariant = allowNightVariant;
            BaseRewardCredits = Math.Max(0, baseRewardCredits);
            BaseRewardXp = Math.Max(0, baseRewardXp);
            // Issue #138: Repeatable contracts never contribute to trader reputation.
            RewardReputationPoints = 0;

            var rCopy = new List<ItemStack>();
            if (rewardItems != null)
            {
                for (int i = 0; i < rewardItems.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(rewardItems[i].ItemId) && rewardItems[i].Quantity > 0)
                    {
                        rCopy.Add(rewardItems[i]);
                    }
                }
            }
            RewardItems = rCopy;

            var oCopy = new List<ContractObjectiveDefinition>(objectives.Count);
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i] != null)
                {
                    oCopy.Add(objectives[i]);
                }
            }
            Objectives = oCopy;
        }

        public bool HasFieldObjective()
        {
            for (int i = 0; i < Objectives.Count; i++)
            {
                if (Objectives[i].IsFieldObjective)
                {
                    return true;
                }
            }

            return false;
        }

        public ContractDefinition Instantiate(string contractId, bool asNightVariant)
        {
            bool effectiveNight = asNightVariant && AllowNightVariant && HasFieldObjective();
            int credits = effectiveNight
                ? (int)Math.Round(BaseRewardCredits * ContractService.NightRewardMultiplier, MidpointRounding.AwayFromZero)
                : BaseRewardCredits;
            int xp = effectiveNight
                ? (int)Math.Round(BaseRewardXp * ContractService.NightRewardMultiplier, MidpointRounding.AwayFromZero)
                : BaseRewardXp;

            string title = effectiveNight && !TitleDe.StartsWith("[NACHT]", StringComparison.OrdinalIgnoreCase)
                ? "[NACHT] " + TitleDe
                : TitleDe;
            string desc = effectiveNight && DescriptionDe.IndexOf("Nacht", StringComparison.OrdinalIgnoreCase) < 0
                ? DescriptionDe + " (Nacht-Einsatz: +35 % Credits & XP.)"
                : DescriptionDe;

            var objs = new List<ContractObjectiveDefinition>(Objectives.Count);
            for (int i = 0; i < Objectives.Count; i++)
            {
                ContractObjectiveDefinition src = Objectives[i];
                bool reqNight = src.RequireNight || (effectiveNight && src.IsFieldObjective);
                string objDesc = src.DescriptionDe;
                if (effectiveNight && src.IsFieldObjective && !src.RequireNight &&
                    objDesc.IndexOf("Nacht", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    objDesc += " (bei Nacht)";
                }

                objs.Add(new ContractObjectiveDefinition(
                    src.ObjectiveId,
                    src.Type,
                    objDesc,
                    src.TargetId,
                    src.TargetDisplayName,
                    src.SectorId,
                    src.MinSectorRiskLevel,
                    src.EnemyArchetype,
                    src.RaiderRole,
                    src.RequireExtract,
                    reqNight,
                    src.RequiredCount));
            }

            return new ContractDefinition(
                contractId,
                TraderId,
                title,
                desc,
                isRepeatable: true,
                chainOrder: 0,
                prerequisiteContractId: string.Empty,
                primarySectorId: PrimarySectorId,
                requiresVehicle: RequiresVehicle,
                isNightContract: effectiveNight,
                rewardCredits: credits,
                rewardXp: xp,
                rewardReputationPoints: 0,
                unlocksTraderOfferId: string.Empty,
                rewardItems: RewardItems,
                objectives: objs);
        }

        public static RepeatableContractTemplate FromData(RepeatableContractTemplateData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var rewards = new List<ItemStack>();
            if (data.rewardItems != null)
            {
                for (int i = 0; i < data.rewardItems.Count; i++)
                {
                    ContractRewardItemData raw = data.rewardItems[i];
                    if (raw != null && !string.IsNullOrWhiteSpace(raw.itemId) && raw.quantity > 0)
                    {
                        rewards.Add(new ItemStack(raw.itemId.Trim(), raw.quantity));
                    }
                }
            }

            var objectives = new List<ContractObjectiveDefinition>();
            if (data.objectives != null)
            {
                for (int i = 0; i < data.objectives.Count; i++)
                {
                    if (data.objectives[i] != null)
                    {
                        objectives.Add(ContractObjectiveDefinition.FromData(data.objectives[i]));
                    }
                }
            }

            return new RepeatableContractTemplate(
                data.templateId,
                data.traderId,
                data.titleDe,
                data.descriptionDe,
                data.primarySectorId,
                data.requiresVehicle,
                data.allowNightVariant,
                data.baseRewardCredits,
                data.baseRewardXp,
                data.rewardReputationPoints,
                rewards,
                objectives);
        }
    }

    public sealed class ActiveContractObjectiveState
    {
        public string ObjectiveId { get; set; } = string.Empty;
        public int CurrentCount { get; set; }
        public int PendingExtractCount { get; set; }

        public ActiveContractObjectiveState()
        {
        }

        public ActiveContractObjectiveState(string objectiveId, int currentCount = 0, int pendingExtractCount = 0)
        {
            ObjectiveId = string.IsNullOrWhiteSpace(objectiveId) ? string.Empty : objectiveId.Trim();
            CurrentCount = Math.Max(0, currentCount);
            PendingExtractCount = Math.Max(0, pendingExtractCount);
        }

        public ActiveContractObjectiveState Clone()
        {
            return new ActiveContractObjectiveState(ObjectiveId, CurrentCount, PendingExtractCount);
        }
    }

    public sealed class ActiveContractState
    {
        public string ContractId { get; set; } = string.Empty;
        public string TraderId { get; set; } = string.Empty;
        public bool IsRepeatable { get; set; }
        public List<ActiveContractObjectiveState> Objectives { get; set; } = new List<ActiveContractObjectiveState>();
        public ContractDefinitionData SnapshotDefinitionData { get; set; }

        public ActiveContractObjectiveState FindObjective(string objectiveId)
        {
            if (Objectives == null || string.IsNullOrWhiteSpace(objectiveId))
            {
                return null;
            }

            string trimmed = objectiveId.Trim();
            for (int i = 0; i < Objectives.Count; i++)
            {
                if (Objectives[i] != null && string.Equals(Objectives[i].ObjectiveId, trimmed, StringComparison.Ordinal))
                {
                    return Objectives[i];
                }
            }

            return null;
        }

        public ActiveContractState Clone()
        {
            var objsCopy = new List<ActiveContractObjectiveState>(Objectives != null ? Objectives.Count : 0);
            if (Objectives != null)
            {
                for (int i = 0; i < Objectives.Count; i++)
                {
                    if (Objectives[i] != null && !string.IsNullOrWhiteSpace(Objectives[i].ObjectiveId))
                    {
                        objsCopy.Add(Objectives[i].Clone());
                    }
                }
            }

            return new ActiveContractState
            {
                ContractId = ContractId ?? string.Empty,
                TraderId = TraderId ?? string.Empty,
                IsRepeatable = IsRepeatable,
                Objectives = objsCopy,
                SnapshotDefinitionData = ContractDefinition.CloneData(SnapshotDefinitionData)
            };
        }
    }

    public sealed class ContractEvaluation
    {
        public ContractAvailabilityStatus Status { get; }
        public bool CanAccept { get; }
        public bool CanClaim { get; }
        public ContractFailureReason FailureReason { get; }
        public string ReasonMessageDe { get; }

        public ContractEvaluation(
            ContractAvailabilityStatus status,
            bool canAccept,
            bool canClaim,
            ContractFailureReason failureReason,
            string reasonMessageDe)
        {
            Status = status;
            CanAccept = canAccept;
            CanClaim = canClaim;
            FailureReason = failureReason;
            ReasonMessageDe = reasonMessageDe ?? string.Empty;
        }
    }

    public sealed class ContractActionResult
    {
        public bool Succeeded { get; }
        public ContractFailureReason FailureReason { get; }
        public string ContractId { get; }
        public string TraderId { get; }
        public int CreditsAwarded { get; }
        public int XpAwarded { get; }
        public int ReputationPointsAwarded { get; }
        public int RepLevelBefore { get; }
        public int RepLevelAfter { get; }
        public bool RepLeveledUp => RepLevelAfter > RepLevelBefore;
        public string UnlockedOfferId { get; }
        public string MessageDe { get; }

        public ContractActionResult(
            bool succeeded,
            ContractFailureReason failureReason,
            string contractId,
            string traderId,
            int creditsAwarded,
            int xpAwarded,
            int reputationPointsAwarded,
            int repLevelBefore,
            int repLevelAfter,
            string unlockedOfferId,
            string messageDe)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            ContractId = contractId ?? string.Empty;
            TraderId = traderId ?? string.Empty;
            CreditsAwarded = Math.Max(0, creditsAwarded);
            XpAwarded = Math.Max(0, xpAwarded);
            ReputationPointsAwarded = Math.Max(0, reputationPointsAwarded);
            RepLevelBefore = Math.Max(1, repLevelBefore);
            RepLevelAfter = Math.Max(1, repLevelAfter);
            UnlockedOfferId = unlockedOfferId ?? string.Empty;
            MessageDe = messageDe ?? string.Empty;
        }
    }

    public sealed class RaidContractProgressSummaryEntry
    {
        public string ContractId { get; }
        public string TraderId { get; }
        public string TitleDe { get; }
        public string ObjectiveId { get; }
        public string ObjectiveTextDe { get; }
        public int PreviousCount { get; }
        public int NewCount { get; }
        public int RequiredCount { get; }
        public int DeltaCommitted { get; }
        public bool LostOnDeath { get; }
        public bool CompletedNow { get; }
        public string StatusLabelDe { get; }

        public RaidContractProgressSummaryEntry(
            string contractId,
            string traderId,
            string titleDe,
            string objectiveId,
            string objectiveTextDe,
            int previousCount,
            int newCount,
            int requiredCount,
            int deltaCommitted,
            bool lostOnDeath,
            bool completedNow,
            string statusLabelDe)
        {
            ContractId = contractId ?? string.Empty;
            TraderId = traderId ?? string.Empty;
            TitleDe = titleDe ?? string.Empty;
            ObjectiveId = objectiveId ?? string.Empty;
            ObjectiveTextDe = objectiveTextDe ?? string.Empty;
            PreviousCount = Math.Max(0, previousCount);
            NewCount = Math.Max(0, newCount);
            RequiredCount = Math.Max(1, requiredCount);
            DeltaCommitted = Math.Max(0, deltaCommitted);
            LostOnDeath = lostOnDeath;
            CompletedNow = completedNow;
            StatusLabelDe = statusLabelDe ?? string.Empty;
        }
    }

    public sealed class RaidContractTrackerEntry
    {
        public string ContractId { get; }
        public string TraderId { get; }
        public string TitleDe { get; }
        public bool IsNightContract { get; }
        public string ObjectiveId { get; }
        public string ObjectiveTextDe { get; }
        public int CurrentCount { get; }
        public int PendingExtractCount { get; }
        public int RequiredCount { get; }
        public bool IsCompleted { get; }
        public bool IsPendingExtract { get; }
        public string StatusBadgeDe { get; }

        public RaidContractTrackerEntry(
            string contractId,
            string traderId,
            string titleDe,
            bool isNightContract,
            string objectiveId,
            string objectiveTextDe,
            int currentCount,
            int pendingExtractCount,
            int requiredCount,
            bool isCompleted,
            bool isPendingExtract,
            string statusBadgeDe)
        {
            ContractId = contractId ?? string.Empty;
            TraderId = traderId ?? string.Empty;
            TitleDe = titleDe ?? string.Empty;
            IsNightContract = isNightContract;
            ObjectiveId = objectiveId ?? string.Empty;
            ObjectiveTextDe = objectiveTextDe ?? string.Empty;
            CurrentCount = Math.Max(0, currentCount);
            PendingExtractCount = Math.Max(0, pendingExtractCount);
            RequiredCount = Math.Max(1, requiredCount);
            IsCompleted = isCompleted;
            IsPendingExtract = isPendingExtract;
            StatusBadgeDe = statusBadgeDe ?? string.Empty;
        }
    }

    public sealed class ContractCompassPoiTarget
    {
        public string ContractId { get; }
        public string TraderId { get; }
        public string TitleDe { get; }
        public string ObjectiveId { get; }
        public string PoiId { get; }
        public string TargetDisplayName { get; }
        public bool IsPendingExtract { get; }

        public ContractCompassPoiTarget(
            string contractId,
            string traderId,
            string titleDe,
            string objectiveId,
            string poiId,
            string targetDisplayName,
            bool isPendingExtract)
        {
            ContractId = contractId ?? string.Empty;
            TraderId = traderId ?? string.Empty;
            TitleDe = titleDe ?? string.Empty;
            ObjectiveId = objectiveId ?? string.Empty;
            PoiId = poiId ?? string.Empty;
            TargetDisplayName = targetDisplayName ?? string.Empty;
            IsPendingExtract = isPendingExtract;
        }
    }

    public sealed class ContractCatalogConfig
    {
        private readonly Dictionary<string, ContractDefinition> _storyById;

        public IReadOnlyList<ContractDefinition> StoryContracts { get; }
        public IReadOnlyList<RepeatableContractTemplate> RepeatableTemplates { get; }

        public ContractCatalogConfig(
            IReadOnlyList<ContractDefinition> storyContracts,
            IReadOnlyList<RepeatableContractTemplate> repeatableTemplates)
        {
            _storyById = new Dictionary<string, ContractDefinition>(StringComparer.Ordinal);
            var stories = new List<ContractDefinition>(storyContracts != null ? storyContracts.Count : 0);
            if (storyContracts != null)
            {
                for (int i = 0; i < storyContracts.Count; i++)
                {
                    ContractDefinition c = storyContracts[i];
                    if (c == null) continue;
                    if (_storyById.ContainsKey(c.ContractId))
                    {
                        throw new ArgumentException($"Duplicate story contractId '{c.ContractId}'.", nameof(storyContracts));
                    }

                    _storyById.Add(c.ContractId, c);
                    stories.Add(c);
                }
            }

            if (stories.Count == 0)
            {
                throw new ArgumentException("Contract catalog must contain at least one story contract.", nameof(storyContracts));
            }

            var seenTemplates = new HashSet<string>(StringComparer.Ordinal);
            var templates = new List<RepeatableContractTemplate>(repeatableTemplates != null ? repeatableTemplates.Count : 0);
            if (repeatableTemplates != null)
            {
                for (int i = 0; i < repeatableTemplates.Count; i++)
                {
                    RepeatableContractTemplate t = repeatableTemplates[i];
                    if (t == null) continue;
                    if (!seenTemplates.Add(t.TemplateId))
                    {
                        throw new ArgumentException($"Duplicate repeatable templateId '{t.TemplateId}'.", nameof(repeatableTemplates));
                    }

                    templates.Add(t);
                }
            }

            StoryContracts = stories;
            RepeatableTemplates = templates;
        }

        public ContractDefinition FindStoryById(string contractId)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return null;
            }

            return _storyById.TryGetValue(contractId.Trim(), out ContractDefinition def) ? def : null;
        }

        public List<ContractDefinition> GetStoryContractsForTrader(string traderId)
        {
            var result = new List<ContractDefinition>();
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return result;
            }

            string trimmed = traderId.Trim();
            for (int i = 0; i < StoryContracts.Count; i++)
            {
                if (string.Equals(StoryContracts[i].TraderId, trimmed, StringComparison.Ordinal))
                {
                    result.Add(StoryContracts[i]);
                }
            }

            result.Sort((a, b) =>
            {
                int co = a.ChainOrder.CompareTo(b.ChainOrder);
                return co != 0 ? co : string.Compare(a.ContractId, b.ContractId, StringComparison.Ordinal);
            });
            return result;
        }

        public List<RepeatableContractTemplate> GetTemplatesForTrader(string traderId)
        {
            var result = new List<RepeatableContractTemplate>();
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return result;
            }

            string trimmed = traderId.Trim();
            for (int i = 0; i < RepeatableTemplates.Count; i++)
            {
                if (string.Equals(RepeatableTemplates[i].TraderId, trimmed, StringComparison.Ordinal))
                {
                    result.Add(RepeatableTemplates[i]);
                }
            }

            result.Sort((a, b) => string.Compare(a.TemplateId, b.TemplateId, StringComparison.Ordinal));
            return result;
        }

        public List<string> GetTraderIds()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ids = new List<string>();
            for (int i = 0; i < StoryContracts.Count; i++)
            {
                if (seen.Add(StoryContracts[i].TraderId))
                {
                    ids.Add(StoryContracts[i].TraderId);
                }
            }

            for (int i = 0; i < RepeatableTemplates.Count; i++)
            {
                if (seen.Add(RepeatableTemplates[i].TraderId))
                {
                    ids.Add(RepeatableTemplates[i].TraderId);
                }
            }

            return ids;
        }

        public static ContractCatalogConfig FromData(ContractCatalogConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var stories = new List<ContractDefinition>();
            if (data.storyContracts != null)
            {
                for (int i = 0; i < data.storyContracts.Count; i++)
                {
                    if (data.storyContracts[i] != null)
                    {
                        stories.Add(ContractDefinition.FromData(data.storyContracts[i]));
                    }
                }
            }

            var templates = new List<RepeatableContractTemplate>();
            if (data.repeatableTemplates != null)
            {
                for (int i = 0; i < data.repeatableTemplates.Count; i++)
                {
                    if (data.repeatableTemplates[i] != null)
                    {
                        templates.Add(RepeatableContractTemplate.FromData(data.repeatableTemplates[i]));
                    }
                }
            }

            return new ContractCatalogConfig(stories, templates);
        }

        public static ContractCatalogConfig FromJson(string json)
        {
            if (!TryFromJson(json, out ContractCatalogConfig config, out string error))
            {
                throw new FormatException(error);
            }

            return config;
        }

        public static bool TryFromJson(string json, out ContractCatalogConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid contracts JSON: " + parseError;
                return false;
            }

            var data = new ContractCatalogConfigData();
            if (SimpleJsonCodec.TryGetArray(root, "storyContracts", out List<object> rawStories))
            {
                for (int i = 0; i < rawStories.Count; i++)
                {
                    if (!(rawStories[i] is Dictionary<string, object> obj))
                    {
                        error = $"storyContracts[{i}] is not a JSON object.";
                        return false;
                    }

                    data.storyContracts.Add(ParseContractDataObject(obj));
                }
            }

            if (SimpleJsonCodec.TryGetArray(root, "repeatableTemplates", out List<object> rawTemplates))
            {
                for (int i = 0; i < rawTemplates.Count; i++)
                {
                    if (!(rawTemplates[i] is Dictionary<string, object> obj))
                    {
                        error = $"repeatableTemplates[{i}] is not a JSON object.";
                        return false;
                    }

                    data.repeatableTemplates.Add(ParseTemplateDataObject(obj));
                }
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

        internal static ContractDefinitionData ParseContractDataObject(Dictionary<string, object> obj)
        {
            bool isRepeatable = SimpleJsonCodec.TryGetBool(obj, "isRepeatable", out bool rep) && rep;
            var data = new ContractDefinitionData
            {
                contractId = SimpleJsonCodec.TryGetString(obj, "contractId", out string id) ? id : string.Empty,
                traderId = SimpleJsonCodec.TryGetString(obj, "traderId", out string tid) ? tid : string.Empty,
                titleDe = SimpleJsonCodec.TryGetString(obj, "titleDe", out string title) ? title : string.Empty,
                descriptionDe = SimpleJsonCodec.TryGetString(obj, "descriptionDe", out string desc) ? desc : string.Empty,
                isRepeatable = isRepeatable,
                chainOrder = SimpleJsonCodec.TryGetInt(obj, "chainOrder", out int order) ? order : 0,
                prerequisiteContractId = SimpleJsonCodec.TryGetString(obj, "prerequisiteContractId", out string prereq) ? prereq : string.Empty,
                primarySectorId = SimpleJsonCodec.TryGetString(obj, "primarySectorId", out string sec) ? sec : string.Empty,
                requiresVehicle = SimpleJsonCodec.TryGetBool(obj, "requiresVehicle", out bool veh) && veh,
                isNightContract = SimpleJsonCodec.TryGetBool(obj, "isNightContract", out bool night) && night,
                rewardCredits = SimpleJsonCodec.TryGetInt(obj, "rewardCredits", out int rc) ? rc : 0,
                rewardXp = SimpleJsonCodec.TryGetInt(obj, "rewardXp", out int rx) ? rx : 0,
                rewardReputationPoints = isRepeatable
                    ? 0
                    : (SimpleJsonCodec.TryGetInt(obj, "rewardReputationPoints", out int rr) ? rr : 20),
                unlocksTraderOfferId = SimpleJsonCodec.TryGetString(obj, "unlocksTraderOfferId", out string uo) ? uo : string.Empty,
                rewardItems = ParseRewardItems(obj),
                objectives = ParseObjectives(obj)
            };
            return data;
        }

        private static RepeatableContractTemplateData ParseTemplateDataObject(Dictionary<string, object> obj)
        {
            return new RepeatableContractTemplateData
            {
                templateId = SimpleJsonCodec.TryGetString(obj, "templateId", out string id) ? id : string.Empty,
                traderId = SimpleJsonCodec.TryGetString(obj, "traderId", out string tid) ? tid : string.Empty,
                titleDe = SimpleJsonCodec.TryGetString(obj, "titleDe", out string title) ? title : string.Empty,
                descriptionDe = SimpleJsonCodec.TryGetString(obj, "descriptionDe", out string desc) ? desc : string.Empty,
                primarySectorId = SimpleJsonCodec.TryGetString(obj, "primarySectorId", out string sec) ? sec : string.Empty,
                requiresVehicle = SimpleJsonCodec.TryGetBool(obj, "requiresVehicle", out bool veh) && veh,
                allowNightVariant = !SimpleJsonCodec.TryGetBool(obj, "allowNightVariant", out bool anv) || anv,
                baseRewardCredits = SimpleJsonCodec.TryGetInt(obj, "baseRewardCredits", out int rc) ? rc : 160,
                baseRewardXp = SimpleJsonCodec.TryGetInt(obj, "baseRewardXp", out int rx) ? rx : 120,
                rewardReputationPoints = 0,
                rewardItems = ParseRewardItems(obj),
                objectives = ParseObjectives(obj)
            };
        }

        private static List<ContractRewardItemData> ParseRewardItems(Dictionary<string, object> obj)
        {
            var list = new List<ContractRewardItemData>();
            if (SimpleJsonCodec.TryGetArray(obj, "rewardItems", out List<object> rawRewards))
            {
                for (int i = 0; i < rawRewards.Count; i++)
                {
                    if (rawRewards[i] is Dictionary<string, object> rObj &&
                        SimpleJsonCodec.TryGetString(rObj, "itemId", out string itemId) &&
                        !string.IsNullOrWhiteSpace(itemId))
                    {
                        int qty = SimpleJsonCodec.TryGetInt(rObj, "quantity", out int q) ? Math.Max(1, q) : 1;
                        list.Add(new ContractRewardItemData
                        {
                            itemId = itemId.Trim(),
                            quantity = qty
                        });
                    }
                }
            }

            return list;
        }

        private static List<ContractObjectiveData> ParseObjectives(Dictionary<string, object> obj)
        {
            var list = new List<ContractObjectiveData>();
            if (SimpleJsonCodec.TryGetArray(obj, "objectives", out List<object> rawObjs))
            {
                for (int i = 0; i < rawObjs.Count; i++)
                {
                    if (rawObjs[i] is Dictionary<string, object> oObj)
                    {
                        list.Add(new ContractObjectiveData
                        {
                            objectiveId = SimpleJsonCodec.TryGetString(oObj, "objectiveId", out string oid) ? oid : string.Empty,
                            type = SimpleJsonCodec.TryGetString(oObj, "type", out string type) ? type : "VisitPoi",
                            descriptionDe = SimpleJsonCodec.TryGetString(oObj, "descriptionDe", out string desc) ? desc : string.Empty,
                            targetId = SimpleJsonCodec.TryGetString(oObj, "targetId", out string targetId) ? targetId : string.Empty,
                            targetDisplayName = SimpleJsonCodec.TryGetString(oObj, "targetDisplayName", out string tName) ? tName : string.Empty,
                            sectorId = SimpleJsonCodec.TryGetString(oObj, "sectorId", out string sec) ? sec : string.Empty,
                            minSectorRiskLevel = SimpleJsonCodec.TryGetInt(oObj, "minSectorRiskLevel", out int risk) ? Math.Max(0, risk) : 0,
                            enemyArchetype = SimpleJsonCodec.TryGetString(oObj, "enemyArchetype", out string ea) ? ea : string.Empty,
                            raiderRole = SimpleJsonCodec.TryGetString(oObj, "raiderRole", out string rr) ? rr : string.Empty,
                            requireExtract = SimpleJsonCodec.TryGetBool(oObj, "requireExtract", out bool re) && re,
                            requireNight = SimpleJsonCodec.TryGetBool(oObj, "requireNight", out bool rn) && rn,
                            requiredCount = SimpleJsonCodec.TryGetInt(oObj, "requiredCount", out int rc) ? Math.Max(1, rc) : 1
                        });
                    }
                }
            }

            return list;
        }

        public static ContractCatalogConfig Default()
        {
            var data = new ContractCatalogConfigData
            {
                storyContracts = new List<ContractDefinitionData>
                {
                    // Dr. Mara Lindner (trader_medic) — 6 story contracts
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_01",
                        traderId = "trader_medic",
                        titleDe = "Inventur in der Linden-Apotheke",
                        descriptionDe = "Prüfe den Zustand der Linden-Apotheke in Sektor 01 und kehre lebend mit den Aufzeichnungen zurück.",
                        isRepeatable = false,
                        chainOrder = 1,
                        prerequisiteContractId = "",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 160,
                        rewardXp = 120,
                        rewardReputationPoints = 25,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "med_bandage", quantity = 2 },
                            new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_apotheke",
                                type = "VisitPoi",
                                descriptionDe = "Linden-Apotheke in Sektor 01 aufsuchen und lebend extrahieren",
                                targetId = "poi_linden_apotheke",
                                targetDisplayName = "Linden-Apotheke",
                                sectorId = "sector_01_lindenstrasse",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_02",
                        traderId = "trader_medic",
                        titleDe = "Grundversorgung für den Sanitätsraum",
                        descriptionDe = "Die Vorräte schwinden. Liefere steriles Material und Verbandszeug direkt aus deinem Stash ab.",
                        isRepeatable = false,
                        chainOrder = 2,
                        prerequisiteContractId = "contract_medic_01",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 220,
                        rewardXp = 160,
                        rewardReputationPoints = 35,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_med_supplies",
                                type = "DeliverItems",
                                descriptionDe = "2× Medizin-Chemikalien abgeben",
                                targetId = "loot_med_supplies",
                                targetDisplayName = "Medizin-Chemikalien",
                                requiredCount = 2
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_bandages",
                                type = "DeliverItems",
                                descriptionDe = "2× Verband abgeben",
                                targetId = "med_bandage",
                                targetDisplayName = "Verband",
                                requiredCount = 2
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_03",
                        traderId = "trader_medic",
                        titleDe = "Das Not-Lazarett in der Turnhalle",
                        descriptionDe = "In der Altstadt gab es ein Feldlazarett. Sichere den Weg und schau in der Turnhalle nach intakten Seren.",
                        isRepeatable = false,
                        chainOrder = 3,
                        prerequisiteContractId = "contract_medic_02",
                        primarySectorId = "sector_02_altstadt",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 310,
                        rewardXp = 240,
                        rewardReputationPoints = 45,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_med_supplies", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_lazarett",
                                type = "VisitPoi",
                                descriptionDe = "Turnhalle (Not-Lazarett) in Sektor 02 erreichen und extrahieren",
                                targetId = "poi_turnhalle_lazarett",
                                targetDisplayName = "Turnhalle (Not-Lazarett)",
                                sectorId = "sector_02_altstadt",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_zombies_s02",
                                type = "KillZombies",
                                descriptionDe = "8 Infizierte in Sektor 02 ausschalten",
                                sectorId = "sector_02_altstadt",
                                requiredCount = 8
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_04",
                        traderId = "trader_medic",
                        titleDe = "Proben aus dem Klärwerk-Labor",
                        descriptionDe = "Wir brauchen Wasser- und Gewebeproben vom Klärwerk. Achte auf schwere Bruiser vor dem Betriebsgebäude.",
                        isRepeatable = false,
                        chainOrder = 4,
                        prerequisiteContractId = "contract_medic_03",
                        primarySectorId = "sector_03_klaerwerk",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 420,
                        rewardXp = 320,
                        rewardReputationPoints = 55,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "med_antidote", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_klaerwerk_labor",
                                type = "VisitPoi",
                                descriptionDe = "Klärwerk Betriebsgebäude & Labor aufsuchen und extrahieren",
                                targetId = "poi_klaerwerk_labor",
                                targetDisplayName = "Klärwerk Betriebsgebäude & Labor",
                                sectorId = "sector_03_klaerwerk",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_bruisers_s03",
                                type = "KillZombies",
                                descriptionDe = "2 Bruiser in Sektor 03 ausschalten",
                                sectorId = "sector_03_klaerwerk",
                                enemyArchetype = "Bruiser",
                                requiredCount = 2
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_05",
                        traderId = "trader_medic",
                        titleDe = "St. Elisabeth: Hochrisiko-Daten",
                        descriptionDe = "Fahre mit dem Einsatzfahrzeug zur Klinik. Im Hauptbau liegen Patientenakten über die neuen Mutationen.",
                        isRepeatable = false,
                        chainOrder = 5,
                        prerequisiteContractId = "contract_medic_04",
                        primarySectorId = "sector_04_klinik",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 580,
                        rewardXp = 440,
                        rewardReputationPoints = 70,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "med_antidote", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_med_supplies", quantity = 2 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_klinik_hauptbau",
                                type = "VisitPoi",
                                descriptionDe = "St. Elisabeth Hauptbau in Sektor 04 aufsuchen und extrahieren",
                                targetId = "poi_klinik_hauptbau",
                                targetDisplayName = "St. Elisabeth Hauptbau",
                                sectorId = "sector_04_klinik",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_howlers_s04",
                                type = "KillZombies",
                                descriptionDe = "2 Howler in Sektor 04 ausschalten",
                                sectorId = "sector_04_klinik",
                                enemyArchetype = "Howler",
                                requiredCount = 2
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_crawlers_s04",
                                type = "KillZombies",
                                descriptionDe = "3 Crawler in Sektor 04 ausschalten",
                                sectorId = "sector_04_klinik",
                                enemyArchetype = "Crawler",
                                requiredCount = 3
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_medic_06",
                        traderId = "trader_medic",
                        titleDe = "Serum-Synthese im Chemiepark",
                        descriptionDe = "Der letzte Schritt für eine stabile Gegenmittel-Charge: Dringe ins Synthese-Labor vor und entkomme aus Sektor 06.",
                        isRepeatable = false,
                        chainOrder = 6,
                        prerequisiteContractId = "contract_medic_05",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 850,
                        rewardXp = 650,
                        rewardReputationPoints = 100,
                        unlocksTraderOfferId = "medic_serum_bundle",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "med_antidote", quantity = 2 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_serum_labor",
                                type = "VisitPoi",
                                descriptionDe = "Synthese- & Serum-Labor in Sektor 06 erreichen und extrahieren",
                                targetId = "poi_serum_labor",
                                targetDisplayName = "Synthese- & Serum-Labor",
                                sectorId = "sector_06_chemiepark",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_extract_s06_medic",
                                type = "ExtractFromSector",
                                descriptionDe = "Lebend aus Sektor 06 (Chemiepark) extrahieren",
                                sectorId = "sector_06_chemiepark",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },

                    // Tarek Novak (trader_tech) — 6 story contracts
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_01",
                        traderId = "trader_tech",
                        titleDe = "Werkzeug-Inspektion an der Lindenstraße",
                        descriptionDe = "Sieh in der KFZ-Werkstatt nach der Hebebühne und bring mir brauchbaren Metallschrott für den Bunker.",
                        isRepeatable = false,
                        chainOrder = 1,
                        prerequisiteContractId = "",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 180,
                        rewardXp = 130,
                        rewardReputationPoints = 25,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_9mm", quantity = 12 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_kfz",
                                type = "VisitPoi",
                                descriptionDe = "KFZ-Werkstatt & Gewerbehof in Sektor 01 aufsuchen und extrahieren",
                                targetId = "poi_kfz_werkstatt",
                                targetDisplayName = "KFZ-Werkstatt & Gewerbehof",
                                sectorId = "sector_01_lindenstrasse",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_scrap",
                                type = "DeliverItems",
                                descriptionDe = "3× Metallschrott abgeben",
                                targetId = "loot_scrap_metal",
                                targetDisplayName = "Metallschrott",
                                requiredCount = 3
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_02",
                        traderId = "trader_tech",
                        titleDe = "Schaltkreise vom Schlosser-Hof",
                        descriptionDe = "Prüfe das Eisenwarengeschäft im Süden der Altstadt und liefere Elektronik-Teile für unsere Messgeräte.",
                        isRepeatable = false,
                        chainOrder = 2,
                        prerequisiteContractId = "contract_tech_01",
                        primarySectorId = "sector_02_altstadt",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 290,
                        rewardXp = 220,
                        rewardReputationPoints = 35,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "mod_red_dot", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_eisenwaren",
                                type = "VisitPoi",
                                descriptionDe = "Eisenwaren & Schlosser-Hof in Sektor 02 erreichen und extrahieren",
                                targetId = "poi_eisenwaren_sued",
                                targetDisplayName = "Eisenwaren & Schlosser-Hof",
                                sectorId = "sector_02_altstadt",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_electronics_02",
                                type = "DeliverItems",
                                descriptionDe = "2× Elektronik-Teile abgeben",
                                targetId = "loot_electronics",
                                targetDisplayName = "Elektronik-Teile",
                                requiredCount = 2
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_03",
                        traderId = "trader_tech",
                        titleDe = "Notstrom-Brücke im Klärwerk",
                        descriptionDe = "Kartiere Pumpwerk und Trafohaus im Klärwerk. Danach besorge ich dir Kraftstoff und Fahrzeugteile für die Außen-Sektoren.",
                        isRepeatable = false,
                        chainOrder = 3,
                        prerequisiteContractId = "contract_tech_02",
                        primarySectorId = "sector_03_klaerwerk",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 380,
                        rewardXp = 290,
                        rewardReputationPoints = 50,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_fuel_canister", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_vehicle_parts", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_pumpwerk",
                                type = "VisitPoi",
                                descriptionDe = "Pumpwerk & Rechenhalle in Sektor 03 aufsuchen und extrahieren",
                                targetId = "poi_pumpwerk_rechen",
                                targetDisplayName = "Pumpwerk & Rechenhalle",
                                sectorId = "sector_03_klaerwerk",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_trafo_nord",
                                type = "VisitPoi",
                                descriptionDe = "Trafo- & Notstromhaus Nord in Sektor 03 aufsuchen und extrahieren",
                                targetId = "poi_trafo_nord",
                                targetDisplayName = "Trafo- & Notstromhaus Nord",
                                sectorId = "sector_03_klaerwerk",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_04",
                        traderId = "trader_tech",
                        titleDe = "Die Plünderer horten unsere Ersatzteile",
                        descriptionDe = "Irgendwo in den Sperrzonen haben Raider unsere Technik in einer verschlossenen Truhe versteckt. Knack ihren Außenposten.",
                        isRepeatable = false,
                        chainOrder = 4,
                        prerequisiteContractId = "contract_tech_03",
                        primarySectorId = "",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 460,
                        rewardXp = 340,
                        rewardReputationPoints = 60,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_electronics", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_scrap_metal", quantity = 3 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_open_chest_any",
                                type = "OpenOutpostChest",
                                descriptionDe = "1 verschlossene Raider-Truhe in einem beliebigen Sektor öffnen",
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_05",
                        traderId = "trader_tech",
                        titleDe = "Funkrelais am Güterbahnhof",
                        descriptionDe = "Erreiche den Stellwerk-Turm in Sektor 05 und liefere Elektronik sowie Fahrzeugteile für das Langstrecken-Relais.",
                        isRepeatable = false,
                        chainOrder = 5,
                        prerequisiteContractId = "contract_tech_04",
                        primarySectorId = "sector_05_bahnhof",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 640,
                        rewardXp = 480,
                        rewardReputationPoints = 75,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_fuel_canister", quantity = 1 },
                            new ContractRewardItemData { itemId = "mod_suppressor", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_stellwerk",
                                type = "VisitPoi",
                                descriptionDe = "Stellwerk-Turm & Funkzentrale in Sektor 05 aufsuchen und extrahieren",
                                targetId = "poi_stellwerk",
                                targetDisplayName = "Stellwerk-Turm & Funkzentrale",
                                sectorId = "sector_05_bahnhof",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_electronics_05",
                                type = "DeliverItems",
                                descriptionDe = "2× Elektronik-Teile abgeben",
                                targetId = "loot_electronics",
                                targetDisplayName = "Elektronik-Teile",
                                requiredCount = 2
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_deliver_veh_parts_05",
                                type = "DeliverItems",
                                descriptionDe = "1× Fahrzeugteile abgeben",
                                targetId = "loot_vehicle_parts",
                                targetDisplayName = "Fahrzeugteile",
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_tech_06",
                        traderId = "trader_tech",
                        titleDe = "Reaktor-Telemetrie im Chemiepark",
                        descriptionDe = "Kundschafte Reaktorhalle und Leitstand in Sektor 06 aus, um unsere Treibstoff-Reserven dauerhaft zu sichern.",
                        isRepeatable = false,
                        chainOrder = 6,
                        prerequisiteContractId = "contract_tech_05",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 900,
                        rewardXp = 700,
                        rewardReputationPoints = 100,
                        unlocksTraderOfferId = "tech_fuel_bundle",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "loot_fuel_canister", quantity = 1 },
                            new ContractRewardItemData { itemId = "loot_vehicle_parts", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_reaktorhalle",
                                type = "VisitPoi",
                                descriptionDe = "Reaktorhalle & Prozess-Anlage in Sektor 06 aufsuchen und extrahieren",
                                targetId = "poi_reaktorhalle",
                                targetDisplayName = "Reaktorhalle & Prozess-Anlage",
                                sectorId = "sector_06_chemiepark",
                                requireExtract = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_leitstand",
                                type = "VisitPoi",
                                descriptionDe = "Werks-Leitstand & Kontrollzentrum in Sektor 06 aufsuchen und extrahieren",
                                targetId = "poi_leitstand",
                                targetDisplayName = "Werks-Leitstand & Kontrollzentrum",
                                sectorId = "sector_06_chemiepark",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },

                    // Hagen Brandt (trader_quartermaster) — 6 story contracts
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_01",
                        traderId = "trader_quartermaster",
                        titleDe = "Säuberung an der Lindenstraße",
                        descriptionDe = "Beweise, dass du einen Korridor offen halten kannst: Dezimiere die Infizierten in Sektor 01 und melde dich zurück.",
                        isRepeatable = false,
                        chainOrder = 1,
                        prerequisiteContractId = "",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 190,
                        rewardXp = 140,
                        rewardReputationPoints = 25,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_9mm", quantity = 24 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_zombies_s01",
                                type = "KillZombies",
                                descriptionDe = "8 Infizierte in Sektor 01 ausschalten",
                                sectorId = "sector_01_lindenstrasse",
                                requiredCount = 8
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_extract_s01_qm",
                                type = "ExtractFromSector",
                                descriptionDe = "Lebend aus Sektor 01 extrahieren",
                                sectorId = "sector_01_lindenstrasse",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_02",
                        traderId = "trader_quartermaster",
                        titleDe = "Schnelle Ziele in der Altstadt",
                        descriptionDe = "Runner machen den Spähern die Hölle heiß, und Raider bedrängen unsere Routen. Räum auf.",
                        isRepeatable = false,
                        chainOrder = 2,
                        prerequisiteContractId = "contract_qm_01",
                        primarySectorId = "sector_02_altstadt",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 320,
                        rewardXp = 250,
                        rewardReputationPoints = 40,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_12g", quantity = 12 },
                            new ContractRewardItemData { itemId = "ammo_9mm", quantity = 24 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_runners_s02",
                                type = "KillZombies",
                                descriptionDe = "5 Runner in Sektor 02 ausschalten",
                                sectorId = "sector_02_altstadt",
                                enemyArchetype = "Runner",
                                requiredCount = 5
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_raiders_02",
                                type = "KillRaiders",
                                descriptionDe = "2 Raider (beliebiger Sektor) ausschalten",
                                requiredCount = 2
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_03",
                        traderId = "trader_quartermaster",
                        titleDe = "Enthauptungsschlag gegen Plünderer",
                        descriptionDe = "Ohne ihre Anführer bricht die Koordination der Raider zusammen. Schalte einen Leader und seinen Trupp aus.",
                        isRepeatable = false,
                        chainOrder = 3,
                        prerequisiteContractId = "contract_qm_02",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        isNightContract = false,
                        rewardCredits = 450,
                        rewardXp = 340,
                        rewardReputationPoints = 55,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_556", quantity = 24 },
                            new ContractRewardItemData { itemId = "mod_muzzle_brake", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_leader_03",
                                type = "KillRaiders",
                                descriptionDe = "1 Raider-Anführer (Leader) ausschalten",
                                raiderRole = "Leader",
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_raiders_03",
                                type = "KillRaiders",
                                descriptionDe = "4 Raider (beliebiger Sektor) ausschalten",
                                requiredCount = 4
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_04",
                        traderId = "trader_quartermaster",
                        titleDe = "Gepanzerte Bedrohung am Checkpoint",
                        descriptionDe = "Am Güterbahnhof patrouillieren gepanzerte Riot-Infizierte. Brich sie und erkunde das Militär-Kommando.",
                        isRepeatable = false,
                        chainOrder = 4,
                        prerequisiteContractId = "contract_qm_03",
                        primarySectorId = "sector_05_bahnhof",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 620,
                        rewardXp = 460,
                        rewardReputationPoints = 70,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_762", quantity = 20 },
                            new ContractRewardItemData { itemId = "mod_scope_3x", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_riot_r4",
                                type = "KillZombies",
                                descriptionDe = "3 Riot-Infizierte in Hochrisiko-Sektoren (Risiko 4+) ausschalten",
                                minSectorRiskLevel = 4,
                                enemyArchetype = "Riot",
                                requiredCount = 3
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_visit_checkpoint_cmd",
                                type = "VisitPoi",
                                descriptionDe = "Militär-Checkpoint Kommando in Sektor 05 aufsuchen und extrahieren",
                                targetId = "poi_checkpoint_kommando",
                                targetDisplayName = "Militär-Checkpoint Kommando",
                                sectorId = "sector_05_bahnhof",
                                requireExtract = true,
                                requiredCount = 1
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_05",
                        traderId = "trader_quartermaster",
                        titleDe = "[NACHT] Schwarze Operation",
                        descriptionDe = "Die Infizierten sind nachts aggressiver, doch wir brauchen Kampferfahrung im Dunkeln. Überlebe einen Nacht-Einsatz in Sektor 04–06.",
                        isRepeatable = false,
                        chainOrder = 5,
                        prerequisiteContractId = "contract_qm_04",
                        primarySectorId = "sector_04_klinik",
                        requiresVehicle = true,
                        isNightContract = true,
                        rewardCredits = 780,
                        rewardXp = 600,
                        rewardReputationPoints = 85,
                        unlocksTraderOfferId = "",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_556", quantity = 30 },
                            new ContractRewardItemData { itemId = "med_antidote", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_extract_night_r4",
                                type = "ExtractFromSector",
                                descriptionDe = "Nachts aus einem Hochrisiko-Sektor (Risiko 4+) extrahieren",
                                minSectorRiskLevel = 4,
                                requireExtract = true,
                                requireNight = true,
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_zombies_night_r4",
                                type = "KillZombies",
                                descriptionDe = "10 Infizierte nachts in Hochrisiko-Sektoren (Risiko 4+) ausschalten",
                                minSectorRiskLevel = 4,
                                requireNight = true,
                                requiredCount = 10
                            }
                        }
                    },
                    new ContractDefinitionData
                    {
                        contractId = "contract_qm_06",
                        traderId = "trader_quartermaster",
                        titleDe = "Endgültige Bereinigung der Außenlinie",
                        descriptionDe = "Stelle einen Raider-Anführer in den äußeren Sektoren und sichere seine Beutetruhe. Das schaltet meine .308-Reservepakete frei.",
                        isRepeatable = false,
                        chainOrder = 6,
                        prerequisiteContractId = "contract_qm_05",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        isNightContract = false,
                        rewardCredits = 980,
                        rewardXp = 760,
                        rewardReputationPoints = 100,
                        unlocksTraderOfferId = "qm_sniper_ammo_pack",
                        rewardItems = new List<ContractRewardItemData>
                        {
                            new ContractRewardItemData { itemId = "ammo_308", quantity = 15 },
                            new ContractRewardItemData { itemId = "mod_scope_6x", quantity = 1 }
                        },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_kill_leader_r4",
                                type = "KillRaiders",
                                descriptionDe = "1 Raider-Anführer (Leader) in Sektor Risiko 4+ ausschalten",
                                minSectorRiskLevel = 4,
                                raiderRole = "Leader",
                                requiredCount = 1
                            },
                            new ContractObjectiveData
                            {
                                objectiveId = "obj_open_chest_r4",
                                type = "OpenOutpostChest",
                                descriptionDe = "1 Raider-Truhe in einem Sektor Risiko 4+ öffnen",
                                minSectorRiskLevel = 4,
                                requiredCount = 1
                            }
                        }
                    }
                },
                repeatableTemplates = new List<RepeatableContractTemplateData>
                {
                    // Dr. Mara Lindner (trader_medic) — 3 Foot/Global + 3 Vehicle
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s01_chem_delivery",
                        traderId = "trader_medic",
                        titleDe = "Sterile Reagenzien gesucht",
                        descriptionDe = "Liefere 2× Medizin-Chemikalien aus dem Stash für laufende Serum-Tests.",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        allowNightVariant = false,
                        baseRewardCredits = 165,
                        baseRewardXp = 115,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "med_bandage", quantity = 2 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_del_chem", type = "DeliverItems", descriptionDe = "2× Medizin-Chemikalien abgeben", targetId = "loot_med_supplies", targetDisplayName = "Medizin-Chemikalien", requiredCount = 2 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s02_markt_apotheke",
                        traderId = "trader_medic",
                        titleDe = "Apotheken-Kontrolle Altstadt",
                        descriptionDe = "Sieh in der Markt-Apotheke nach frischen Vorräten und extrahiere lebend.",
                        primarySectorId = "sector_02_altstadt",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 220,
                        baseRewardXp = 165,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_markt_apo", type = "VisitPoi", descriptionDe = "Markt-Apotheke & Drogerie aufsuchen und extrahieren", targetId = "poi_markt_apotheke", targetDisplayName = "Markt-Apotheke & Drogerie", sectorId = "sector_02_altstadt", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s03_triage_clear",
                        traderId = "trader_medic",
                        titleDe = "Triage-Route sichern",
                        descriptionDe = "Erreiche das Kleingarten-Vereinsheim in Sektor 03 und dezimiere die Infizierten.",
                        primarySectorId = "sector_03_klaerwerk",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 260,
                        baseRewardXp = 195,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_water_bottle", quantity = 2 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_triage", type = "VisitPoi", descriptionDe = "Kleingarten-Vereinsheim & Sanitätszelt aufsuchen und extrahieren", targetId = "poi_vereinsheim_triage", targetDisplayName = "Kleingarten-Vereinsheim & Sanitätszelt", sectorId = "sector_03_klaerwerk", requireExtract = true, requiredCount = 1 },
                            new ContractObjectiveData { objectiveId = "rep_kill_s03", type = "KillZombies", descriptionDe = "5 Infizierte in Sektor 03 ausschalten", sectorId = "sector_03_klaerwerk", requiredCount = 5 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s04_pathologie",
                        traderId = "trader_medic",
                        titleDe = "Isolations-Abstrich Klinik",
                        descriptionDe = "Sammle Diagnosedaten in der Pathologie von Sektor 04 und kehre lebend zurück.",
                        primarySectorId = "sector_04_klinik",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 360,
                        baseRewardXp = 270,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_med_kit", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_patho", type = "VisitPoi", descriptionDe = "Pathologie & Isolations-Labor aufsuchen und extrahieren", targetId = "poi_pathologie_labor", targetDisplayName = "Pathologie & Isolations-Labor", sectorId = "sector_04_klinik", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s05_feldlazarett",
                        traderId = "trader_medic",
                        titleDe = "Feld-Lazarett Güterbahnhof",
                        descriptionDe = "Überprüfe die Triage am Güterbahnhof und entkomme sicher aus Sektor 05.",
                        primarySectorId = "sector_05_bahnhof",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 390,
                        baseRewardXp = 290,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "med_bandage", quantity = 3 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_feldlaz", type = "VisitPoi", descriptionDe = "Feld-Lazarett & Evakuierungs-Triage aufsuchen und extrahieren", targetId = "poi_feldlazarett", targetDisplayName = "Feld-Lazarett & Evakuierungs-Triage", sectorId = "sector_05_bahnhof", requireExtract = true, requiredCount = 1 },
                            new ContractObjectiveData { objectiveId = "rep_ext_s05", type = "ExtractFromSector", descriptionDe = "Lebend aus Sektor 05 extrahieren", sectorId = "sector_05_bahnhof", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_medic_s06_dekon",
                        traderId = "trader_medic",
                        titleDe = "Dekon-Station im Chemiepark",
                        descriptionDe = "Prüfe die Werksfeuerwehr in Sektor 06 auf versiegelte Schutz-Bestände.",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 450,
                        baseRewardXp = 340,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "med_antidote", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_dekon", type = "VisitPoi", descriptionDe = "Werksfeuerwehr & Dekon-Station aufsuchen und extrahieren", targetId = "poi_werksfeuerwehr", targetDisplayName = "Werksfeuerwehr & Dekon-Station", sectorId = "sector_06_chemiepark", requireExtract = true, requiredCount = 1 }
                        }
                    },

                    // Tarek Novak (trader_tech) — 3 Foot/Global + 3 Vehicle
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_s01_scrap_delivery",
                        traderId = "trader_tech",
                        titleDe = "Schrott für die Werkbank",
                        descriptionDe = "Liefere 4× Metallschrott für Reparaturen an Generatoren und Toren.",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        allowNightVariant = false,
                        baseRewardCredits = 175,
                        baseRewardXp = 110,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_9mm", quantity = 12 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_del_scrap", type = "DeliverItems", descriptionDe = "4× Metallschrott abgeben", targetId = "loot_scrap_metal", targetDisplayName = "Metallschrott", requiredCount = 4 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_s01_sanitaets_check",
                        traderId = "trader_tech",
                        titleDe = "Kabelprüfung am Süd-Checkpoint",
                        descriptionDe = "Erkunde die Sanitätsstation am Checkpoint in Sektor 01 und extrahiere sicher.",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 195,
                        baseRewardXp = 150,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_canned_food", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_sani_sued", type = "VisitPoi", descriptionDe = "Sanitätsstation Checkpoint in Sektor 01 aufsuchen und extrahieren", targetId = "poi_sanitaetszelt_sued", targetDisplayName = "Sanitätsstation Checkpoint", sectorId = "sector_01_lindenstrasse", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_any_outpost_salvage",
                        traderId = "trader_tech",
                        titleDe = "Bergung aus Raider-Truhe",
                        descriptionDe = "Öffne eine verschlossene Außenposten-Truhe der Plünderer für wertvolle Bauteile.",
                        primarySectorId = "",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 285,
                        baseRewardXp = 215,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_electronics", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_chest_any", type = "OpenOutpostChest", descriptionDe = "1 Raider-Außenposten-Truhe öffnen", requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_s04_energiezentrale",
                        traderId = "trader_tech",
                        titleDe = "Notstrom-Check in der Klinik",
                        descriptionDe = "Untersuche die Technikzentrale in Sektor 04 und kehre lebend zurück.",
                        primarySectorId = "sector_04_klinik",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 370,
                        baseRewardXp = 275,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_scrap_metal", quantity = 4 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_energie", type = "VisitPoi", descriptionDe = "Technikzentrale & Notstrom-Kesselhaus aufsuchen und extrahieren", targetId = "poi_energiezentrale", targetDisplayName = "Technikzentrale & Notstrom-Kesselhaus", sectorId = "sector_04_klinik", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_s05_lokschuppen",
                        traderId = "trader_tech",
                        titleDe = "Antriebs-Ersatzteile im Lokschuppen",
                        descriptionDe = "Sichtprüfung im Lokschuppen Süd (Sektor 05) plus Extraktion.",
                        primarySectorId = "sector_05_bahnhof",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 410,
                        baseRewardXp = 305,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_electronics", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_lokschuppen", type = "VisitPoi", descriptionDe = "Lokschuppen & Wartungsgrube Süd aufsuchen und extrahieren", targetId = "poi_lokschuppen", targetDisplayName = "Lokschuppen & Wartungsgrube Süd", sectorId = "sector_05_bahnhof", requireExtract = true, requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_tech_s06_kuehlwerk",
                        traderId = "trader_tech",
                        titleDe = "Umspannwerk Chemiepark",
                        descriptionDe = "Erkunde Kühlwerk & Umspannstation NO in Sektor 06 und entkomme.",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 470,
                        baseRewardXp = 355,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "loot_fuel_canister", quantity = 1 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_visit_kuehlwerk", type = "VisitPoi", descriptionDe = "Kühlwerk & Umspannstation NO aufsuchen und extrahieren", targetId = "poi_kuehlwerk_no", targetDisplayName = "Kühlwerk & Umspannstation NO", sectorId = "sector_06_chemiepark", requireExtract = true, requiredCount = 1 }
                        }
                    },

                    // Hagen Brandt (trader_quartermaster) — 3 Foot/Global + 3 Vehicle
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s01_patrol_kill",
                        traderId = "trader_quartermaster",
                        titleDe = "Patrouille Lindenstraße",
                        descriptionDe = "Schalte Infizierte in Sektor 01 aus, um die Versorgungswege frei zu halten.",
                        primarySectorId = "sector_01_lindenstrasse",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 185,
                        baseRewardXp = 140,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_9mm", quantity = 18 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_kill_s01_qm", type = "KillZombies", descriptionDe = "6 Infizierte in Sektor 01 ausschalten", sectorId = "sector_01_lindenstrasse", requiredCount = 6 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s02_raider_hunt",
                        traderId = "trader_quartermaster",
                        titleDe = "Kopfgeld: Plünderer-Trupps",
                        descriptionDe = "Schalte 2 Raider in einem beliebigen Sektor aus.",
                        primarySectorId = "",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 275,
                        baseRewardXp = 210,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_12g", quantity = 8 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_raiders_any", type = "KillRaiders", descriptionDe = "2 Raider ausschalten", requiredCount = 2 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s03_extract_sweep",
                        traderId = "trader_quartermaster",
                        titleDe = "Aufklärung am Klärwerk",
                        descriptionDe = "Schalte 6 Infizierte in Sektor 03 aus und extrahiere lebend aus dem Klärwerk.",
                        primarySectorId = "sector_03_klaerwerk",
                        requiresVehicle = false,
                        allowNightVariant = true,
                        baseRewardCredits = 290,
                        baseRewardXp = 220,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_9mm", quantity = 24 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_extract_s03", type = "ExtractFromSector", descriptionDe = "Lebend aus Sektor 03 extrahieren", sectorId = "sector_03_klaerwerk", requireExtract = true, requiredCount = 1 },
                            new ContractObjectiveData { objectiveId = "rep_kill_s03_qm", type = "KillZombies", descriptionDe = "6 Infizierte in Sektor 03 ausschalten", sectorId = "sector_03_klaerwerk", requiredCount = 6 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s04_highrisk_sweep",
                        traderId = "trader_quartermaster",
                        titleDe = "Gefahrenabwehr Risiko 4+",
                        descriptionDe = "Beseitige 8 Infizierte in einem Hochrisiko-Sektor (04–06).",
                        primarySectorId = "sector_04_klinik",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 385,
                        baseRewardXp = 295,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_556", quantity = 20 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_kill_r4", type = "KillZombies", descriptionDe = "8 Infizierte in Sektor Risiko 4+ ausschalten", minSectorRiskLevel = 4, requiredCount = 8 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s05_raider_leader_r4",
                        traderId = "trader_quartermaster",
                        titleDe = "Schwerer Kopfgeld-Auftrag",
                        descriptionDe = "Schalte einen Raider-Anführer in den äußeren Sperrzonen (Risiko 4+) aus.",
                        primarySectorId = "sector_05_bahnhof",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 460,
                        baseRewardXp = 350,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_762", quantity = 15 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_leader_r4", type = "KillRaiders", descriptionDe = "1 Raider-Anführer (Leader) in Sektor Risiko 4+ ausschalten", minSectorRiskLevel = 4, raiderRole = "Leader", requiredCount = 1 }
                        }
                    },
                    new RepeatableContractTemplateData
                    {
                        templateId = "tpl_qm_s06_extract_b54",
                        traderId = "trader_quartermaster",
                        titleDe = "Durchbruch im Chemiepark",
                        descriptionDe = "Übernimm einen Hochrisiko-Einsatz in Sektor 06 und kehre lebend in den Bunker zurück.",
                        primarySectorId = "sector_06_chemiepark",
                        requiresVehicle = true,
                        allowNightVariant = true,
                        baseRewardCredits = 490,
                        baseRewardXp = 375,
                        rewardReputationPoints = 0,
                        rewardItems = new List<ContractRewardItemData> { new ContractRewardItemData { itemId = "ammo_308", quantity = 10 } },
                        objectives = new List<ContractObjectiveData>
                        {
                            new ContractObjectiveData { objectiveId = "rep_ext_s06", type = "ExtractFromSector", descriptionDe = "Lebend aus Sektor 06 extrahieren", sectorId = "sector_06_chemiepark", requireExtract = true, requiredCount = 1 },
                            new ContractObjectiveData { objectiveId = "rep_chest_s06", type = "OpenOutpostChest", descriptionDe = "1 Raider-Truhe in Sektor 06 öffnen", sectorId = "sector_06_chemiepark", requiredCount = 1 }
                        }
                    }
                }
            };

            return FromData(data);
        }
    }

    /// <summary>
    /// Deterministic trader contract service managing story chains, repeatable offer rotation,
    /// max-3 active slots, atomic StashGrid-validated claims, and Dual-Gate reputation hooks.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class ContractService
    {
        public const int MaxActiveContracts = 3;
        public const int RepeatableOffersPerTrader = 2;
        public const double NightVariantChance = 0.28;
        public const double NightRewardMultiplier = 1.35;

        public static string NormalizePoiId(string rawPoiId)
        {
            if (string.IsNullOrWhiteSpace(rawPoiId))
            {
                return string.Empty;
            }

            string id = rawPoiId.Trim().ToLowerInvariant();
            if (id.EndsWith(".json", StringComparison.Ordinal))
            {
                id = id.Substring(0, id.Length - 5);
            }

            int slash = id.LastIndexOf('/');
            if (slash >= 0)
            {
                id = id.Substring(slash + 1);
            }

            int bslash = id.LastIndexOf('\\');
            if (bslash >= 0)
            {
                id = id.Substring(bslash + 1);
            }

            if (id.StartsWith("building_", StringComparison.Ordinal))
            {
                id = "poi_" + id.Substring("building_".Length);
            }

            if (string.Equals(id, "poi_sanitaetsstation_sued", StringComparison.Ordinal))
            {
                return "poi_sanitaetszelt_sued";
            }

            return id;
        }

        public static uint DeriveRotationSeed(string profileId)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string src = string.IsNullOrWhiteSpace(profileId) ? "default_profile" : profileId.Trim();
                for (int i = 0; i < src.Length; i++)
                {
                    hash ^= src[i];
                    hash *= 16777619u;
                }

                return DeterministicRng.MixSeed((int)hash, 0xC047AC71u);
            }
        }

        public static bool IsSectorVehicleRequired(string sectorId, SectorCatalogConfig sectors)
        {
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                return false;
            }

            SectorCatalogConfig sCfg = sectors ?? SectorCatalogConfig.Default();
            SectorDefinition def = sCfg.FindById(sectorId);
            return def != null && def.TravelMode == SectorTravelMode.Vehicle;
        }

        public static ContractDefinition ResolveContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return null;
            }

            string trimmed = contractId.Trim();
            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            ContractDefinition story = cCfg.FindStoryById(trimmed);
            if (story != null)
            {
                return story;
            }

            if (profile != null)
            {
                ContractDefinition offered = profile.FindOfferedRepeatableContract(trimmed);
                if (offered != null)
                {
                    return offered;
                }

                ActiveContractState active = profile.FindActiveContract(trimmed);
                if (active != null && active.SnapshotDefinitionData != null)
                {
                    return ContractDefinition.FromData(active.SnapshotDefinitionData);
                }
            }

            return null;
        }

        public static void EnsureRepeatableOffersInitialized(
            PlayerProfileState profile,
            ContractCatalogConfig catalog,
            SectorCatalogConfig sectors = null)
        {
            if (profile == null)
            {
                return;
            }

            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            if (profile.ContractRotationSeed == 0u)
            {
                profile.SetContractRotationState(DeriveRotationSeed("zse_profile"), profile.ContractRotationCounter);
            }

            List<string> traderIds = cCfg.GetTraderIds();
            bool needsRoll = profile.OfferedRepeatableContracts.Count == 0;
            if (!needsRoll)
            {
                for (int i = 0; i < traderIds.Count; i++)
                {
                    int count = 0;
                    for (int j = 0; j < profile.OfferedRepeatableContracts.Count; j++)
                    {
                        if (string.Equals(profile.OfferedRepeatableContracts[j].traderId, traderIds[i], StringComparison.Ordinal))
                        {
                            count++;
                        }
                    }

                    if (count == 0)
                    {
                        needsRoll = true;
                        break;
                    }
                }
            }

            if (needsRoll)
            {
                RollRepeatableOffers(profile, cCfg, sectors ?? SectorCatalogConfig.Default());
            }
        }

        public static void RotateRepeatableOffersAfterRaid(
            PlayerProfileState profile,
            ContractCatalogConfig catalog,
            SectorCatalogConfig sectors = null)
        {
            if (profile == null)
            {
                return;
            }

            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            if (profile.ContractRotationSeed == 0u)
            {
                profile.SetContractRotationState(DeriveRotationSeed("zse_profile"), profile.ContractRotationCounter);
            }

            profile.SetContractRotationState(profile.ContractRotationSeed, profile.ContractRotationCounter + 1);
            profile.ClearClaimedRepeatableContracts();
            RollRepeatableOffers(profile, cCfg, sectors ?? SectorCatalogConfig.Default());
        }

        public static bool DoesContractMatchSector(ContractDefinition def, string sectorId, int sectorRiskLevel)
        {
            if (def == null || string.IsNullOrWhiteSpace(sectorId))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(def.PrimarySectorId) &&
                string.Equals(def.PrimarySectorId, sectorId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                if (!obj.IsFieldObjective)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(obj.SectorId) &&
                    string.Equals(obj.SectorId, sectorId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (string.IsNullOrEmpty(obj.SectorId) &&
                    (obj.MinSectorRiskLevel == 0 || sectorRiskLevel >= obj.MinSectorRiskLevel))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RollRepeatableOffers(
            PlayerProfileState profile,
            ContractCatalogConfig catalog,
            SectorCatalogConfig sectors)
        {
            uint rngState = DeterministicRng.MixSeed(
                unchecked((int)profile.ContractRotationSeed),
                unchecked((uint)(profile.ContractRotationCounter * 0x9E3779B9u + 0x51A7F31Bu)));

            var rolled = new List<ContractDefinitionData>();
            List<string> traderIds = catalog.GetTraderIds();
            traderIds.Sort(StringComparer.Ordinal);

            for (int t = 0; t < traderIds.Count; t++)
            {
                string traderId = traderIds[t];
                List<RepeatableContractTemplate> allTemplates = catalog.GetTemplatesForTrader(traderId);
                var eligible = new List<RepeatableContractTemplate>(allTemplates.Count);
                for (int i = 0; i < allTemplates.Count; i++)
                {
                    RepeatableContractTemplate tpl = allTemplates[i];
                    bool requiresVeh = tpl.RequiresVehicle || IsSectorVehicleRequired(tpl.PrimarySectorId, sectors);
                    if (requiresVeh && !profile.VehicleUnlocked)
                    {
                        continue;
                    }

                    eligible.Add(tpl);
                }

                if (eligible.Count == 0)
                {
                    continue;
                }

                // Fisher-Yates shuffle for deterministic distinct selection per trader
                for (int i = eligible.Count - 1; i > 0; i--)
                {
                    int swapIdx = (int)(DeterministicRng.NextUInt(ref rngState) % (uint)(i + 1));
                    RepeatableContractTemplate tmp = eligible[i];
                    eligible[i] = eligible[swapIdx];
                    eligible[swapIdx] = tmp;
                }

                int takeCount = Math.Min(RepeatableOffersPerTrader, eligible.Count);
                string shortTrader = traderId.StartsWith("trader_", StringComparison.Ordinal)
                    ? traderId.Substring("trader_".Length)
                    : traderId;

                for (int slot = 0; slot < takeCount; slot++)
                {
                    RepeatableContractTemplate picked = eligible[slot];
                    bool asNight = picked.AllowNightVariant &&
                                   picked.HasFieldObjective() &&
                                   DeterministicRng.NextUnitDouble(ref rngState) < NightVariantChance;

                    string generatedId = string.Format(
                        CultureInfo.InvariantCulture,
                        "rep_{0}_r{1}_{2}_{3}",
                        shortTrader,
                        profile.ContractRotationCounter,
                        slot,
                        picked.TemplateId);

                    ContractDefinition instance = picked.Instantiate(generatedId, asNight);
                    rolled.Add(instance.ToData());
                }
            }

            profile.SetOfferedRepeatableContracts(rolled);
        }

        public static List<ContractDefinition> GetStoryContractsForTrader(
            PlayerProfileState profile,
            string traderId,
            ContractCatalogConfig catalog)
        {
            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            return cCfg.GetStoryContractsForTrader(traderId);
        }

        public static List<ContractDefinition> GetOfferedRepeatablesForTrader(
            PlayerProfileState profile,
            string traderId,
            ContractCatalogConfig catalog,
            SectorCatalogConfig sectors = null)
        {
            var result = new List<ContractDefinition>();
            if (profile == null || string.IsNullOrWhiteSpace(traderId))
            {
                return result;
            }

            EnsureRepeatableOffersInitialized(profile, catalog, sectors);
            string trimmed = traderId.Trim();
            for (int i = 0; i < profile.OfferedRepeatableContracts.Count; i++)
            {
                ContractDefinitionData raw = profile.OfferedRepeatableContracts[i];
                if (raw != null && string.Equals(raw.traderId, trimmed, StringComparison.Ordinal))
                {
                    result.Add(ContractDefinition.FromData(raw));
                }
            }

            return result;
        }

        public static ContractEvaluation EvaluateContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog,
            TraderCatalogConfig traders = null,
            ItemsAndLoadoutsConfig items = null)
        {
            if (profile == null)
            {
                return new ContractEvaluation(ContractAvailabilityStatus.Locked, false, false, ContractFailureReason.InvalidProfile, "Kein aktives Profil geladen.");
            }

            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = items ?? ItemsAndLoadoutsConfig.Default();
            ContractDefinition def = ResolveContract(profile, contractId, cCfg);
            if (def == null)
            {
                return new ContractEvaluation(ContractAvailabilityStatus.Locked, false, false, ContractFailureReason.ContractNotFound, "Kontrakt nicht gefunden.");
            }

            if (!def.IsRepeatable && profile.HasCompletedStoryContract(def.ContractId))
            {
                return new ContractEvaluation(ContractAvailabilityStatus.Completed, false, false, ContractFailureReason.AlreadyCompleted, "Bereits abgeschlossen.");
            }

            if (def.IsRepeatable && profile.HasClaimedRepeatableContract(def.ContractId))
            {
                return new ContractEvaluation(
                    ContractAvailabilityStatus.Completed,
                    false,
                    false,
                    ContractFailureReason.AlreadyCompleted,
                    "In dieser Rotation bereits abgeschlossen.");
            }

            ActiveContractState active = profile.FindActiveContract(def.ContractId);
            if (active != null)
            {
                if (CanClaimContract(profile, def.ContractId, cCfg, iCfg, out ContractFailureReason claimFail, out string claimMsg))
                {
                    return new ContractEvaluation(ContractAvailabilityStatus.ReadyToClaim, false, true, ContractFailureReason.None, "Abgabebereit!");
                }

                return new ContractEvaluation(ContractAvailabilityStatus.Active, false, false, claimFail, claimMsg);
            }

            if (!string.IsNullOrWhiteSpace(def.PrerequisiteContractId) &&
                !profile.HasCompletedStoryContract(def.PrerequisiteContractId))
            {
                ContractDefinition prereq = cCfg.FindStoryById(def.PrerequisiteContractId);
                string prereqLabel = prereq != null ? prereq.TitleDe : def.PrerequisiteContractId;
                return new ContractEvaluation(
                    ContractAvailabilityStatus.Locked,
                    false,
                    false,
                    ContractFailureReason.PrerequisiteNotMet,
                    string.Format(CultureInfo.InvariantCulture, "Benötigt zuerst: {0}", prereqLabel));
            }

            if (def.RequiresVehicle && !profile.VehicleUnlocked)
            {
                return new ContractEvaluation(
                    ContractAvailabilityStatus.Locked,
                    false,
                    false,
                    ContractFailureReason.VehicleRequired,
                    "Benötigt Einsatzfahrzeug (Garage Stufe 2).");
            }

            if (profile.ActiveContracts.Count >= MaxActiveContracts)
            {
                return new ContractEvaluation(
                    ContractAvailabilityStatus.Available,
                    false,
                    false,
                    ContractFailureReason.MaxActiveReached,
                    string.Format(CultureInfo.InvariantCulture, "Maximal {0} aktive Kontrakte gleichzeitig.", MaxActiveContracts));
            }

            return new ContractEvaluation(ContractAvailabilityStatus.Available, true, false, ContractFailureReason.None, "Verfügbar.");
        }

        public static ContractActionResult TryAcceptContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog)
        {
            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            ContractDefinition def = ResolveContract(profile, contractId, cCfg);
            ContractEvaluation eval = EvaluateContract(profile, contractId, cCfg);
            if (profile == null || def == null || !eval.CanAccept)
            {
                return new ContractActionResult(
                    succeeded: false,
                    failureReason: eval.FailureReason,
                    contractId: contractId,
                    traderId: def != null ? def.TraderId : string.Empty,
                    creditsAwarded: 0,
                    xpAwarded: 0,
                    reputationPointsAwarded: 0,
                    repLevelBefore: 1,
                    repLevelAfter: 1,
                    unlockedOfferId: string.Empty,
                    messageDe: eval.ReasonMessageDe);
            }

            var active = new ActiveContractState
            {
                ContractId = def.ContractId,
                TraderId = def.TraderId,
                IsRepeatable = def.IsRepeatable,
                SnapshotDefinitionData = def.IsRepeatable ? def.ToData() : null,
                Objectives = new List<ActiveContractObjectiveState>(def.Objectives.Count)
            };

            for (int i = 0; i < def.Objectives.Count; i++)
            {
                active.Objectives.Add(new ActiveContractObjectiveState(def.Objectives[i].ObjectiveId, 0, 0));
            }

            profile.AddActiveContract(active);
            return new ContractActionResult(
                succeeded: true,
                failureReason: ContractFailureReason.None,
                contractId: def.ContractId,
                traderId: def.TraderId,
                creditsAwarded: 0,
                xpAwarded: 0,
                reputationPointsAwarded: 0,
                repLevelBefore: 1,
                repLevelAfter: 1,
                unlockedOfferId: string.Empty,
                messageDe: string.Format(CultureInfo.InvariantCulture, "Kontrakt angenommen: {0}.", def.TitleDe));
        }

        public static ContractActionResult TryAbandonContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog = null)
        {
            if (profile == null)
            {
                return new ContractActionResult(false, ContractFailureReason.InvalidProfile, contractId, string.Empty, 0, 0, 0, 1, 1, string.Empty, "Kein aktives Profil geladen.");
            }

            ActiveContractState active = profile.FindActiveContract(contractId);
            if (active == null)
            {
                return new ContractActionResult(false, ContractFailureReason.NotActive, contractId, string.Empty, 0, 0, 0, 1, 1, string.Empty, "Kontrakt ist nicht aktiv.");
            }

            ContractDefinition def = ResolveContract(profile, contractId, catalog);
            string title = def != null ? def.TitleDe : active.ContractId;
            profile.RemoveActiveContract(active.ContractId);

            return new ContractActionResult(
                succeeded: true,
                failureReason: ContractFailureReason.None,
                contractId: active.ContractId,
                traderId: active.TraderId,
                creditsAwarded: 0,
                xpAwarded: 0,
                reputationPointsAwarded: 0,
                repLevelBefore: 1,
                repLevelAfter: 1,
                unlockedOfferId: string.Empty,
                messageDe: string.Format(CultureInfo.InvariantCulture, "Kontrakt abgebrochen: {0}.", title));
        }

        public static bool CanClaimContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog,
            ItemsAndLoadoutsConfig items,
            out ContractFailureReason failureReason,
            out string reasonDe)
        {
            failureReason = ContractFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                failureReason = ContractFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = items ?? ItemsAndLoadoutsConfig.Default();
            ContractDefinition def = ResolveContract(profile, contractId, cCfg);
            if (def == null)
            {
                failureReason = ContractFailureReason.ContractNotFound;
                reasonDe = "Kontrakt nicht gefunden.";
                return false;
            }

            ActiveContractState active = profile.FindActiveContract(def.ContractId);
            if (active == null)
            {
                failureReason = ContractFailureReason.NotActive;
                reasonDe = "Kontrakt ist nicht aktiv.";
                return false;
            }

            profile.ReconcileStashGridWithLegacyContainer();

            // 1) Check all field objectives
            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                if (!obj.IsFieldObjective)
                {
                    continue;
                }

                ActiveContractObjectiveState state = active.FindObjective(obj.ObjectiveId);
                int current = state != null ? state.CurrentCount : 0;
                if (current < obj.RequiredCount)
                {
                    failureReason = ContractFailureReason.ObjectivesIncomplete;
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Ziel offen: {0} ({1}/{2}).",
                        obj.DescriptionDe,
                        current,
                        obj.RequiredCount);
                    return false;
                }
            }

            // 2) Check all DeliverItems objectives against Stash
            var requiredDeliveries = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                if (!obj.IsDeliverObjective)
                {
                    continue;
                }

                requiredDeliveries.TryGetValue(obj.TargetId, out int existing);
                requiredDeliveries[obj.TargetId] = existing + obj.RequiredCount;
            }

            foreach (KeyValuePair<string, int> pair in requiredDeliveries)
            {
                int owned = profile.Stash.GetCount(pair.Key);
                if (owned < pair.Value)
                {
                    failureReason = ContractFailureReason.InsufficientDeliveryItems;
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Es fehlen Items im Stash: {0}/{1}× {2}.",
                        owned,
                        pair.Value,
                        iCfg.GetDisplayName(pair.Key));
                    return false;
                }
            }

            // 3) Atomically verify all reward items fit AFTER removing delivered items (always fits when StashGrid is unlimited)
            if (def.RewardItems.Count > 0 && !profile.StashGrid.IsUnlimitedList)
            {
                var simulatedGrid = new InventoryGrid(profile.StashGrid.Width, profile.StashGrid.Height);
                simulatedGrid.ImportPlacements(profile.StashGrid.ExportPlacements(), null, iCfg);

                foreach (KeyValuePair<string, int> pair in requiredDeliveries)
                {
                    if (!simulatedGrid.TryRemoveByItemId(pair.Key, pair.Value))
                    {
                        failureReason = ContractFailureReason.InsufficientDeliveryItems;
                        reasonDe = string.Format(
                            CultureInfo.InvariantCulture,
                            "Liefer-Item {0} konnte im Stash-Raster nicht geprüft werden.",
                            iCfg.GetDisplayName(pair.Key));
                        return false;
                    }
                }

                for (int i = 0; i < def.RewardItems.Count; i++)
                {
                    ItemStack reward = def.RewardItems[i];
                    if (!simulatedGrid.TryAutoAdd(reward.ItemId, reward.Quantity, iCfg))
                    {
                        failureReason = ContractFailureReason.InsufficientStashSpace;
                        reasonDe = string.Format(
                            CultureInfo.InvariantCulture,
                            "Kein Platz im Stash-Raster für Belohnung {0}× {1}.",
                            reward.Quantity,
                            iCfg.GetDisplayName(reward.ItemId));
                        return false;
                    }
                }
            }

            return true;
        }

        public static ContractActionResult TryClaimContract(
            PlayerProfileState profile,
            string contractId,
            ContractCatalogConfig catalog,
            TraderCatalogConfig traders,
            ItemsAndLoadoutsConfig items)
        {
            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            TraderCatalogConfig tCfg = traders ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = items ?? ItemsAndLoadoutsConfig.Default();
            ContractDefinition def = ResolveContract(profile, contractId, cCfg);
            TraderDefinition trader = def != null ? tCfg.FindById(def.TraderId) : null;
            int repBefore = (profile != null && trader != null) ? trader.GetReputationLevel(profile) : 1;

            if (!CanClaimContract(profile, contractId, cCfg, iCfg, out ContractFailureReason fail, out string reasonDe))
            {
                return new ContractActionResult(
                    succeeded: false,
                    failureReason: fail,
                    contractId: contractId,
                    traderId: def != null ? def.TraderId : string.Empty,
                    creditsAwarded: 0,
                    xpAwarded: 0,
                    reputationPointsAwarded: 0,
                    repLevelBefore: repBefore,
                    repLevelAfter: repBefore,
                    unlockedOfferId: string.Empty,
                    messageDe: reasonDe);
            }

            // Atomic commit using saved grid/stash snapshot in case of any unexpected mutation issue
            var removedDeliveries = new List<ItemStack>();
            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                if (!obj.IsDeliverObjective)
                {
                    continue;
                }

                if (!profile.TryRemoveFromStash(obj.TargetId, obj.RequiredCount))
                {
                    for (int r = 0; r < removedDeliveries.Count; r++)
                    {
                        profile.AddToStash(removedDeliveries[r].ItemId, removedDeliveries[r].Quantity);
                    }

                    return new ContractActionResult(false, ContractFailureReason.InsufficientDeliveryItems,
                        def.ContractId, def.TraderId, 0, 0, 0, repBefore, repBefore, string.Empty,
                        "Liefergegenstände konnten nicht abgezogen werden.");
                }

                removedDeliveries.Add(new ItemStack(obj.TargetId, obj.RequiredCount));
            }

            var addedRewards = new List<ItemStack>();
            for (int i = 0; i < def.RewardItems.Count; i++)
            {
                ItemStack reward = def.RewardItems[i];
                if (!profile.TryAddToStashAtomic(reward.ItemId, reward.Quantity))
                {
                    for (int a = 0; a < addedRewards.Count; a++)
                    {
                        profile.TryRemoveFromStash(addedRewards[a].ItemId, addedRewards[a].Quantity);
                    }

                    for (int r = 0; r < removedDeliveries.Count; r++)
                    {
                        profile.AddToStash(removedDeliveries[r].ItemId, removedDeliveries[r].Quantity);
                    }

                    return new ContractActionResult(false, ContractFailureReason.InsufficientStashSpace,
                        def.ContractId, def.TraderId, 0, 0, 0, repBefore, repBefore, string.Empty,
                        "Nicht genug Platz im Stash-Raster für alle Belohnungen.");
                }

                addedRewards.Add(reward);
            }

            ActiveContractState activeBeforeClaim = profile.FindActiveContract(def.ContractId);
            bool isRepeatable = def.IsRepeatable ||
                                (activeBeforeClaim != null && activeBeforeClaim.IsRepeatable) ||
                                profile.FindOfferedRepeatableContract(def.ContractId) != null;
            int repPointsAwarded = isRepeatable ? 0 : def.RewardReputationPoints;

            profile.AddCredits(def.RewardCredits);
            profile.AddXp(def.RewardXp);
            if (!isRepeatable)
            {
                profile.AddTraderContractCompletion(def.TraderId, repPointsAwarded);
            }
            profile.RemoveActiveContract(def.ContractId);
            if (!isRepeatable)
            {
                profile.MarkStoryContractCompleted(def.ContractId);
            }
            else
            {
                profile.MarkRepeatableContractClaimed(def.ContractId);
            }

            int repAfter = trader != null ? trader.GetReputationLevel(profile) : repBefore;
            string traderName = trader != null ? trader.DisplayName : def.TraderId;

            string msg = isRepeatable
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "Kontrakt abgeschlossen: {0} (+{1} CR, +{2} XP, kein Händler-Ruf).",
                    def.TitleDe,
                    def.RewardCredits,
                    def.RewardXp)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "Kontrakt abgeschlossen: {0} (+{1} CR, +{2} XP, +{3} Ruf).",
                    def.TitleDe,
                    def.RewardCredits,
                    def.RewardXp,
                    repPointsAwarded);

            if (repAfter > repBefore)
            {
                msg += string.Format(
                    CultureInfo.InvariantCulture,
                    " RUF-AUFSTIEG STUFE {0} bei {1}!",
                    repAfter,
                    traderName);
            }

            if (!string.IsNullOrWhiteSpace(def.UnlocksTraderOfferId))
            {
                string unlockedName = def.UnlocksTraderOfferId;
                TraderOfferDefinition offer = trader != null ? trader.FindOffer(def.UnlocksTraderOfferId) : null;
                if (offer != null)
                {
                    unlockedName = iCfg.GetDisplayName(offer.ItemId);
                }

                msg += string.Format(
                    CultureInfo.InvariantCulture,
                    " Neues Angebot freigeschaltet: {0}!",
                    unlockedName);
            }

            return new ContractActionResult(
                succeeded: true,
                failureReason: ContractFailureReason.None,
                contractId: def.ContractId,
                traderId: def.TraderId,
                creditsAwarded: def.RewardCredits,
                xpAwarded: def.RewardXp,
                reputationPointsAwarded: repPointsAwarded,
                repLevelBefore: repBefore,
                repLevelAfter: repAfter,
                unlockedOfferId: def.UnlocksTraderOfferId,
                messageDe: msg);
        }

        public static int CountReadyToClaimContracts(
            PlayerProfileState profile,
            string traderId,
            ContractCatalogConfig catalog,
            ItemsAndLoadoutsConfig items)
        {
            if (profile == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < profile.ActiveContracts.Count; i++)
            {
                ActiveContractState active = profile.ActiveContracts[i];
                if (!string.IsNullOrWhiteSpace(traderId) &&
                    !string.Equals(active.TraderId, traderId.Trim(), StringComparison.Ordinal))
                {
                    continue;
                }

                if (CanClaimContract(profile, active.ContractId, catalog, items, out _, out _))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// Tracks active contract progress across a single raid without mutating committed profile counters
    /// until CommitRaidEnd. Enforces cumulative combat/chest progress vs extract-bound POI/Exfil goals.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class RaidContractTracker
    {
        private sealed class TrackedObjective
        {
            public ContractObjectiveDefinition Definition;
            public int StartCommittedCount;
            public int RaidDeltaNonExtract;
            public int PendingExtractCount;
        }

        private sealed class TrackedContract
        {
            public ContractDefinition Definition;
            public List<TrackedObjective> Objectives = new List<TrackedObjective>();
        }

        private readonly PlayerProfileState _profile;
        private readonly List<TrackedContract> _tracked = new List<TrackedContract>();

        public bool IsCommitted { get; private set; }

        public RaidContractTracker(PlayerProfileState profile, ContractCatalogConfig catalog)
        {
            _profile = profile;
            if (profile == null)
            {
                return;
            }

            ContractCatalogConfig cCfg = catalog ?? ContractCatalogConfig.Default();
            for (int i = 0; i < profile.ActiveContracts.Count; i++)
            {
                ActiveContractState active = profile.ActiveContracts[i];
                ContractDefinition def = ContractService.ResolveContract(profile, active.ContractId, cCfg);
                if (def == null)
                {
                    continue;
                }

                var entry = new TrackedContract { Definition = def };
                for (int o = 0; o < def.Objectives.Count; o++)
                {
                    ContractObjectiveDefinition objDef = def.Objectives[o];
                    ActiveContractObjectiveState objState = active.FindObjective(objDef.ObjectiveId);
                    int startCommitted = objState != null ? Math.Clamp(objState.CurrentCount, 0, objDef.RequiredCount) : 0;
                    entry.Objectives.Add(new TrackedObjective
                    {
                        Definition = objDef,
                        StartCommittedCount = startCommitted,
                        RaidDeltaNonExtract = 0,
                        PendingExtractCount = 0
                    });
                }

                _tracked.Add(entry);
            }
        }

        public static RaidContractTracker CreateForRaid(PlayerProfileState profile, ContractCatalogConfig catalog)
        {
            return new RaidContractTracker(profile, catalog);
        }

        public int RecordZombieKill(EnemyArchetype archetype, string sectorId, int sectorRiskLevel, bool isNight)
        {
            if (IsCommitted)
            {
                return 0;
            }

            int updated = 0;
            string archName = archetype.ToString();
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    if (def.Type != ContractObjectiveType.KillZombies) continue;
                    if (!def.MatchesSectorAndNight(sectorId, sectorRiskLevel, isNight)) continue;
                    if (!string.IsNullOrEmpty(def.EnemyArchetype) &&
                        !string.Equals(def.EnemyArchetype, archName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (TryIncrement(to))
                    {
                        updated++;
                    }
                }
            }

            return updated;
        }

        public int RecordRaiderKill(RaiderRole role, string sectorId, int sectorRiskLevel, bool isNight)
        {
            if (IsCommitted)
            {
                return 0;
            }

            int updated = 0;
            string roleName = role.ToString();
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    if (def.Type != ContractObjectiveType.KillRaiders) continue;
                    if (!def.MatchesSectorAndNight(sectorId, sectorRiskLevel, isNight)) continue;
                    if (!string.IsNullOrEmpty(def.RaiderRole) &&
                        !string.Equals(def.RaiderRole, roleName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (TryIncrement(to))
                    {
                        updated++;
                    }
                }
            }

            return updated;
        }

        public int RecordOutpostChestOpened(string sectorId, int sectorRiskLevel, bool isNight)
        {
            if (IsCommitted)
            {
                return 0;
            }

            int updated = 0;
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    if (def.Type != ContractObjectiveType.OpenOutpostChest) continue;
                    if (!def.MatchesSectorAndNight(sectorId, sectorRiskLevel, isNight)) continue;

                    if (TryIncrement(to))
                    {
                        updated++;
                    }
                }
            }

            return updated;
        }

        public int RecordPoiVisited(string rawPoiId, string sectorId, int sectorRiskLevel, bool isNight)
        {
            if (IsCommitted || string.IsNullOrWhiteSpace(rawPoiId))
            {
                return 0;
            }

            string normalized = ContractService.NormalizePoiId(rawPoiId);
            if (string.IsNullOrEmpty(normalized))
            {
                return 0;
            }

            int updated = 0;
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    if (def.Type != ContractObjectiveType.VisitPoi) continue;
                    if (!def.MatchesSectorAndNight(sectorId, sectorRiskLevel, isNight)) continue;
                    if (!string.Equals(def.NormalizedTargetPoiId, normalized, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (TryIncrement(to))
                    {
                        updated++;
                    }
                }
            }

            return updated;
        }

        private static bool TryIncrement(TrackedObjective to)
        {
            int total = to.StartCommittedCount + to.RaidDeltaNonExtract + to.PendingExtractCount;
            if (total >= to.Definition.RequiredCount)
            {
                return false;
            }

            if (to.Definition.IsExtractBound)
            {
                to.PendingExtractCount++;
            }
            else
            {
                to.RaidDeltaNonExtract++;
            }

            return true;
        }

        public List<RaidContractProgressSummaryEntry> CommitRaidEnd(
            bool survived,
            string sectorId,
            int sectorRiskLevel,
            bool isNight)
        {
            var summaries = new List<RaidContractProgressSummaryEntry>();
            if (IsCommitted)
            {
                return summaries;
            }

            IsCommitted = true;

            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                ActiveContractState active = _profile != null ? _profile.FindActiveContract(tc.Definition.ContractId) : null;

                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    if (def.IsDeliverObjective)
                    {
                        continue;
                    }

                    ActiveContractObjectiveState objState = EnsureObjectiveState(active, def.ObjectiveId);

                    if (def.Type == ContractObjectiveType.ExtractFromSector &&
                        def.MatchesSectorAndNight(sectorId, sectorRiskLevel, isNight) &&
                        to.StartCommittedCount + to.PendingExtractCount < def.RequiredCount)
                    {
                        if (survived)
                        {
                            to.PendingExtractCount++;
                        }
                        else
                        {
                            if (objState != null)
                            {
                                objState.PendingExtractCount = 0;
                            }

                            summaries.Add(new RaidContractProgressSummaryEntry(
                                tc.Definition.ContractId,
                                tc.Definition.TraderId,
                                tc.Definition.TitleDe,
                                def.ObjectiveId,
                                def.DescriptionDe,
                                to.StartCommittedCount,
                                to.StartCommittedCount,
                                def.RequiredCount,
                                deltaCommitted: 0,
                                lostOnDeath: true,
                                completedNow: false,
                                statusLabelDe: "BEI TOD VERFALLEN"));
                            continue;
                        }
                    }

                    if (def.IsExtractBound)
                    {
                        if (to.PendingExtractCount <= 0)
                        {
                            if (objState != null) objState.PendingExtractCount = 0;
                            continue;
                        }

                        if (survived)
                        {
                            int newCount = Math.Min(def.RequiredCount, to.StartCommittedCount + to.PendingExtractCount);
                            int committed = Math.Max(0, newCount - to.StartCommittedCount);
                            if (objState != null)
                            {
                                objState.CurrentCount = newCount;
                                objState.PendingExtractCount = 0;
                            }

                            bool completedNow = to.StartCommittedCount < def.RequiredCount && newCount >= def.RequiredCount;
                            summaries.Add(new RaidContractProgressSummaryEntry(
                                tc.Definition.ContractId,
                                tc.Definition.TraderId,
                                tc.Definition.TitleDe,
                                def.ObjectiveId,
                                def.DescriptionDe,
                                to.StartCommittedCount,
                                newCount,
                                def.RequiredCount,
                                deltaCommitted: committed,
                                lostOnDeath: false,
                                completedNow: completedNow,
                                statusLabelDe: completedNow ? "ERFÜLLT" : "FORTSCHRITT"));
                        }
                        else
                        {
                            to.PendingExtractCount = 0;
                            if (objState != null)
                            {
                                objState.PendingExtractCount = 0;
                            }

                            summaries.Add(new RaidContractProgressSummaryEntry(
                                tc.Definition.ContractId,
                                tc.Definition.TraderId,
                                tc.Definition.TitleDe,
                                def.ObjectiveId,
                                def.DescriptionDe,
                                to.StartCommittedCount,
                                to.StartCommittedCount,
                                def.RequiredCount,
                                deltaCommitted: 0,
                                lostOnDeath: true,
                                completedNow: false,
                                statusLabelDe: "BEI TOD VERFALLEN"));
                        }
                    }
                    else
                    {
                        if (to.RaidDeltaNonExtract <= 0)
                        {
                            continue;
                        }

                        int newCount = Math.Min(def.RequiredCount, to.StartCommittedCount + to.RaidDeltaNonExtract);
                        int committed = Math.Max(0, newCount - to.StartCommittedCount);
                        if (objState != null)
                        {
                            objState.CurrentCount = newCount;
                            objState.PendingExtractCount = 0;
                        }

                        bool completedNow = to.StartCommittedCount < def.RequiredCount && newCount >= def.RequiredCount;
                        summaries.Add(new RaidContractProgressSummaryEntry(
                            tc.Definition.ContractId,
                            tc.Definition.TraderId,
                            tc.Definition.TitleDe,
                            def.ObjectiveId,
                            def.DescriptionDe,
                            to.StartCommittedCount,
                            newCount,
                            def.RequiredCount,
                            deltaCommitted: committed,
                            lostOnDeath: false,
                            completedNow: completedNow,
                            statusLabelDe: completedNow ? "ERFÜLLT" : (survived ? "FORTSCHRITT" : "GESICHERT")));
                    }
                }
            }

            return summaries;
        }

        private static ActiveContractObjectiveState EnsureObjectiveState(ActiveContractState active, string objectiveId)
        {
            if (active == null || string.IsNullOrWhiteSpace(objectiveId))
            {
                return null;
            }

            ActiveContractObjectiveState found = active.FindObjective(objectiveId);
            if (found != null)
            {
                return found;
            }

            if (active.Objectives == null)
            {
                active.Objectives = new List<ActiveContractObjectiveState>();
            }

            var created = new ActiveContractObjectiveState(objectiveId, 0, 0);
            active.Objectives.Add(created);
            return created;
        }

        public List<RaidContractTrackerEntry> GetRelevantTrackerEntries(
            string sectorId,
            int sectorRiskLevel,
            int maxEntries = 3)
        {
            var result = new List<RaidContractTrackerEntry>();
            if (maxEntries <= 0)
            {
                return result;
            }

            var prioritized = new List<TrackedContract>();
            var fallback = new List<TrackedContract>();
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                bool matchesSector = ContractService.DoesContractMatchSector(tc.Definition, sectorId, sectorRiskLevel);

                if (matchesSector) prioritized.Add(tc);
                else fallback.Add(tc);
            }

            AppendTrackerEntries(result, prioritized, sectorId, sectorRiskLevel, maxEntries);
            if (result.Count < maxEntries)
            {
                AppendTrackerEntries(result, fallback, sectorId, sectorRiskLevel, maxEntries);
            }

            return result;
        }

        private void AppendTrackerEntries(
            List<RaidContractTrackerEntry> target,
            List<TrackedContract> contracts,
            string sectorId,
            int sectorRiskLevel,
            int maxEntries)
        {
            for (int c = 0; c < contracts.Count && target.Count < maxEntries; c++)
            {
                TrackedContract tc = contracts[c];
                TrackedObjective chosen = null;

                // Prefer first incomplete field objective matching this sector
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    if (!to.Definition.IsFieldObjective) continue;
                    int effective = to.StartCommittedCount + to.RaidDeltaNonExtract;
                    if (effective < to.Definition.RequiredCount &&
                        (string.IsNullOrEmpty(to.Definition.SectorId) ||
                         string.Equals(to.Definition.SectorId, sectorId, StringComparison.OrdinalIgnoreCase)) &&
                        (to.Definition.MinSectorRiskLevel == 0 || sectorRiskLevel >= to.Definition.MinSectorRiskLevel))
                    {
                        chosen = to;
                        break;
                    }
                }

                // Fallback: any incomplete field objective, then delivery objective
                if (chosen == null)
                {
                    for (int o = 0; o < tc.Objectives.Count; o++)
                    {
                        TrackedObjective to = tc.Objectives[o];
                        if (to.Definition.IsFieldObjective && to.StartCommittedCount + to.RaidDeltaNonExtract < to.Definition.RequiredCount)
                        {
                            chosen = to;
                            break;
                        }
                    }
                }

                if (chosen == null && tc.Objectives.Count > 0)
                {
                    chosen = tc.Objectives[0];
                }

                if (chosen == null)
                {
                    continue;
                }

                ContractObjectiveDefinition def = chosen.Definition;
                int current = def.IsDeliverObjective
                    ? Math.Min(def.RequiredCount, _profile != null ? _profile.Stash.GetCount(def.TargetId) : 0)
                    : Math.Min(def.RequiredCount, chosen.StartCommittedCount + chosen.RaidDeltaNonExtract);
                int pending = chosen.PendingExtractCount;
                bool isCompleted = current >= def.RequiredCount;
                bool isPendingExtract = def.IsExtractBound && !isCompleted && pending > 0;

                string badge;
                if (isCompleted)
                {
                    badge = "ERFÜLLT";
                }
                else if (isPendingExtract && current + pending >= def.RequiredCount)
                {
                    badge = "erreicht — extrahiere lebend!";
                }
                else if (isPendingExtract)
                {
                    badge = string.Format(CultureInfo.InvariantCulture, "{0}+{1}/{2}", current, pending, def.RequiredCount);
                }
                else
                {
                    badge = string.Format(CultureInfo.InvariantCulture, "{0}/{1}", current, def.RequiredCount);
                }

                target.Add(new RaidContractTrackerEntry(
                    tc.Definition.ContractId,
                    tc.Definition.TraderId,
                    tc.Definition.TitleDe,
                    tc.Definition.IsNightContract,
                    def.ObjectiveId,
                    def.DescriptionDe,
                    current,
                    pending,
                    def.RequiredCount,
                    isCompleted,
                    isPendingExtract,
                    badge));
            }
        }

        public List<ContractCompassPoiTarget> GetCompassPoiTargets(string sectorId)
        {
            var targets = new List<ContractCompassPoiTarget>();
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                return targets;
            }

            string trimmedSector = sectorId.Trim();
            for (int c = 0; c < _tracked.Count; c++)
            {
                TrackedContract tc = _tracked[c];
                for (int o = 0; o < tc.Objectives.Count; o++)
                {
                    TrackedObjective to = tc.Objectives[o];
                    ContractObjectiveDefinition def = to.Definition;
                    // Strictly known fixed VisitPoi objectives only — NEVER raider outposts/chests!
                    if (def.Type != ContractObjectiveType.VisitPoi)
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(def.SectorId) &&
                        !string.Equals(def.SectorId, trimmedSector, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (to.StartCommittedCount >= def.RequiredCount)
                    {
                        continue;
                    }

                    targets.Add(new ContractCompassPoiTarget(
                        tc.Definition.ContractId,
                        tc.Definition.TraderId,
                        tc.Definition.TitleDe,
                        def.ObjectiveId,
                        def.NormalizedTargetPoiId,
                        string.IsNullOrWhiteSpace(def.TargetDisplayName) ? def.NormalizedTargetPoiId : def.TargetDisplayName,
                        to.PendingExtractCount > 0));
                }
            }

            return targets;
        }
    }
}
