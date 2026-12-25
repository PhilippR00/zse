using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class JumpAndLegStaminaTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static CombatAndNoiseConfig LoadCombatConfigFromJson()
        {
            string json = File.ReadAllText(GetDataPath("combat_and_noise.json"));
            CombatAndNoiseConfigData data = JsonSerializer.Deserialize<CombatAndNoiseConfigData>(json, JsonOptions);
            return CombatAndNoiseConfig.FromData(data);
        }

        private static CrewAndSkillsConfig LoadCrewConfigFromJson()
        {
            string json = File.ReadAllText(GetDataPath("crew_and_skills.json"));
            CrewAndSkillsConfigData data = JsonSerializer.Deserialize<CrewAndSkillsConfigData>(json, JsonOptions);
            return CrewAndSkillsConfig.FromData(data);
        }

        private static void UnlockSkillsToLevel(PlayerProfileState profile, CrewAndSkillsConfig csCfg, int level = 50)
        {
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(level));
        }

        private static void InvestRanks(PlayerProfileState profile, string skillId, int ranks, CrewAndSkillsConfig csCfg)
        {
            for (int i = 0; i < ranks; i++)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, skillId, csCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate rank {i + 1} of '{skillId}': {res.MessageDe}");
            }
        }

        [Test]
        public void NoiseSourceType_AddsJumpAndLandWithUniqueValuesAfterHowlerScream()
        {
            Assert.That((int)NoiseSourceType.HowlerScream, Is.EqualTo(5));
            Assert.That((int)NoiseSourceType.FootstepJump, Is.EqualTo(6));
            Assert.That((int)NoiseSourceType.FootstepLand, Is.EqualTo(7));
            Assert.That(NoiseSourceType.FootstepJump, Is.Not.EqualTo(NoiseSourceType.FootstepLand));
        }

        [Test]
        public void CombatAndNoiseConfig_LoadsJumpAndLandValues_AndDefaultsBackwardCompatibly()
        {
            CombatAndNoiseConfig fromJson = LoadCombatConfigFromJson();
            CombatAndNoiseConfig fromDefault = CombatAndNoiseConfig.Default();

            Assert.That(fromJson.JumpStaminaCost, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(fromJson.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseRadiusMeters, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(fromJson.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(fromJson.LandNoiseIntensity, Is.EqualTo(0.52f).Within(0.0001f));

            Assert.That(fromJson.JumpStaminaCost, Is.EqualTo(fromDefault.JumpStaminaCost).Within(0.0001f));
            Assert.That(fromJson.JumpCooldownSeconds, Is.EqualTo(fromDefault.JumpCooldownSeconds).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseRadiusMeters, Is.EqualTo(fromDefault.JumpNoiseRadiusMeters).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseIntensity, Is.EqualTo(fromDefault.JumpNoiseIntensity).Within(0.0001f));
            Assert.That(fromJson.LandNoiseRadiusMeters, Is.EqualTo(fromDefault.LandNoiseRadiusMeters).Within(0.0001f));
            Assert.That(fromJson.LandNoiseIntensity, Is.EqualTo(fromDefault.LandNoiseIntensity).Within(0.0001f));

            // Older JSON without any jump/land fields retains safe defaults
            const string legacyJson = @"{
                ""playerMaxHp"": 100,
                ""playerMaxMoveStamina"": 100.0,
                ""sprintStaminaPerSecond"": 15.0,
                ""moveStaminaRegenPerSecond"": 20.0,
                ""moveStaminaRegenDelaySeconds"": 0.65,
                ""sprintMinStaminaToStart"": 10.0,
                ""playerMaxCombatStamina"": 100.0,
                ""combatStaminaRegenPerSecond"": 20.0,
                ""combatStaminaRegenDelaySeconds"": 0.65,
                ""walkNoiseRadiusMeters"": 5.0,
                ""walkNoiseIntensity"": 0.25,
                ""sprintNoiseRadiusMeters"": 15.0,
                ""sprintNoiseIntensity"": 0.62,
                ""footstepNoiseIntervalSeconds"": 0.55
            }";
            CombatAndNoiseConfigData legacyData = JsonSerializer.Deserialize<CombatAndNoiseConfigData>(legacyJson, JsonOptions);
            CombatAndNoiseConfig legacyCfg = CombatAndNoiseConfig.FromData(legacyData);

            Assert.That(legacyCfg.JumpStaminaCost, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(legacyCfg.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(legacyCfg.JumpNoiseRadiusMeters, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(legacyCfg.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(legacyCfg.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(legacyCfg.LandNoiseIntensity, Is.EqualTo(0.52f).Within(0.0001f));

            // Non-finite and invalid values sanitize safely
            var invalidData = new CombatAndNoiseConfigData
            {
                jumpStaminaCost = float.NaN,
                jumpCooldownSeconds = -2.0f,
                jumpNoiseRadiusMeters = float.PositiveInfinity,
                jumpNoiseIntensity = float.NaN,
                landNoiseRadiusMeters = -5.0f,
                landNoiseIntensity = 2.5f
            };
            CombatAndNoiseConfig sanitized = CombatAndNoiseConfig.FromData(invalidData);
            Assert.That(sanitized.JumpStaminaCost, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(sanitized.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(sanitized.JumpNoiseRadiusMeters, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(sanitized.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(sanitized.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(sanitized.LandNoiseIntensity, Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void LegStaminaRules_TryConsumeJump_EnforcesCostCooldownCarryWeightSkillAndDeath()
        {
            CombatAndNoiseConfig cfg = LoadCombatConfigFromJson();

            float stamina = 100f;
            float delay = 0f;
            float cooldown = 0f;

            Assert.That(LegStaminaRules.TryConsumeJump(
                cfg, isAlive: false, 1.0f, 1.0f, 1.0f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(100f).Within(0.0001f));

            Assert.That(LegStaminaRules.TryConsumeJump(
                null, isAlive: true, 1.0f, 1.0f, 1.0f, ref stamina, ref delay, ref cooldown), Is.False);

            Assert.That(LegStaminaRules.TryConsumeJump(
                cfg, isAlive: true, 1.0f, 1.0f, 1.0f, ref stamina, ref delay, ref cooldown), Is.True);
            Assert.That(stamina, Is.EqualTo(82.0f).Within(0.0001f));
            Assert.That(delay, Is.EqualTo(cfg.MoveStaminaRegenDelaySeconds).Within(0.0001f));
            Assert.That(cooldown, Is.EqualTo(cfg.JumpCooldownSeconds).Within(0.0001f));

            // Cooldown blocks immediate bunny-hop spam
            Assert.That(LegStaminaRules.TryConsumeJump(
                cfg, isAlive: true, 1.0f, 1.0f, 1.0f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(82.0f).Within(0.0001f));

            // Carry-weight + skill multiplier + regen delay multiplier
            cooldown = 0f;
            float expectedCost = 18.0f * 1.5f * 0.48f; // 12.96f
            Assert.That(LegStaminaRules.ComputeEffectiveJumpStaminaCost(cfg, 1.5f, 0.48f), Is.EqualTo(expectedCost).Within(0.0001f));
            Assert.That(LegStaminaRules.TryConsumeJump(
                cfg, isAlive: true, 1.5f, 0.48f, 0.60f, ref stamina, ref delay, ref cooldown), Is.True);
            Assert.That(stamina, Is.EqualTo(82.0f - expectedCost).Within(0.001f));
            Assert.That(delay, Is.EqualTo(cfg.MoveStaminaRegenDelaySeconds * 0.60f).Within(0.0001f));

            // Insufficient stamina blocks jump
            stamina = 10.0f;
            cooldown = 0f;
            Assert.That(LegStaminaRules.TryConsumeJump(
                cfg, isAlive: true, 1.0f, 1.0f, 1.0f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(10.0f).Within(0.0001f));

            // Non-finite multipliers sanitize safely
            Assert.That(LegStaminaRules.ComputeEffectiveJumpStaminaCost(cfg, float.NaN, float.PositiveInfinity),
                Is.EqualTo(18.0f).Within(0.0001f));
        }

        [Test]
        public void PlayerCombatState_TryJump_Prediction_Cooldown_Regen_AndNoAirborneFootstepsOrSprintDrain()
        {
            CombatAndNoiseConfig cfg = LoadCombatConfigFromJson();
            var bus = new NoiseEventBus();
            var combat = new PlayerCombatState(cfg);

            // Start sprinting on ground
            Assert.That(combat.Tick(0.1, isMoving: true, wantsSprint: true, SimVector3.Zero, bus, isGrounded: true), Is.True);
            Assert.That(combat.IsSprinting, Is.True);
            float staminaBeforeJump = combat.CurrentMoveStamina;
            int busCountBeforeJump = bus.EventCount;

            // Jump consumes 18 stamina, emits FootstepJump, clears sprint, starts cooldown
            Assert.That(combat.TryJump(new SimVector3(1f, 0f, 2f), bus), Is.True);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaBeforeJump - 18.0f).Within(0.001f));
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(combat.IsSprinting, Is.False);
            Assert.That(combat.LastNoiseSource, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(bus.EventCount, Is.EqualTo(busCountBeforeJump + 1));
            Assert.That(bus.TryGetLatest(out NoiseEvent jumpEvt), Is.True);
            Assert.That(jumpEvt.SourceType, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(jumpEvt.RadiusMeters, Is.EqualTo(8.0f).Within(0.001f));
            Assert.That(jumpEvt.Intensity, Is.EqualTo(0.38f).Within(0.001f));

            // Second jump immediately blocked by cooldown
            Assert.That(combat.TryJump(new SimVector3(1f, 0.5f, 2f), bus), Is.False);

            // Airborne tick during regen delay: cooldown decays, NO sprint drain, NO regen yet, NO footsteps
            float staminaAfterJump = combat.CurrentMoveStamina;
            int busCountAirborneStart = bus.EventCount;
            Assert.That(combat.Tick(0.25, isMoving: true, wantsSprint: true, new SimVector3(2f, 1f, 2f), bus, isGrounded: false), Is.False);
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaAfterJump).Within(0.001f));
            Assert.That(bus.EventCount, Is.EqualTo(busCountAirborneStart));

            // Airborne tick past regen delay (0.40s left + 0.20s regen): regens 4.0 stamina, still NO footsteps
            Assert.That(combat.Tick(0.60, isMoving: true, wantsSprint: true, new SimVector3(3f, 0.5f, 2f), bus, isGrounded: false), Is.False);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaAfterJump + 4.0f).Within(0.01f));
            Assert.That(bus.EventCount, Is.EqualTo(busCountAirborneStart));

            // Null noiseBus does not throw
            Assert.That(combat.TryJump(SimVector3.Zero, null), Is.True);
            Assert.That(combat.LastNoiseSource, Is.EqualTo(NoiseSourceType.FootstepJump));

            // ResetForRaid clears jump cooldown
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 24);
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));

            // TryJumpPrediction + TickLocomotionPrediction match Solo stamina/cooldown without emitting noise
            var pred = new PlayerCombatState(cfg);
            var predBus = new NoiseEventBus();
            Assert.That(pred.TryJumpPrediction(), Is.True);
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(82.0f).Within(0.001f));
            Assert.That(pred.JumpCooldownRemaining, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(predBus.EventCount, Is.EqualTo(0));
            Assert.That(pred.LastNoiseSource, Is.EqualTo(NoiseSourceType.FootstepWalk));
            Assert.That(pred.TryJumpPrediction(), Is.False);
            Assert.That(pred.TickLocomotionPrediction(0.25, isMoving: true, wantsSprint: true, isGrounded: false), Is.False);
            Assert.That(pred.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(82.0f).Within(0.001f));
            Assert.That(pred.TickLocomotionPrediction(0.60, isMoving: true, wantsSprint: true, isGrounded: false), Is.False);
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(86.0f).Within(0.01f));

            // Dead player cannot jump or land-emit
            pred.ApplyDamage(1000);
            Assert.That(pred.IsDead, Is.True);
            Assert.That(pred.TryJump(SimVector3.Zero, predBus), Is.False);
            Assert.That(pred.TryJumpPrediction(), Is.False);
            Assert.That(pred.NotifyLanded(SimVector3.Zero, 8.0f, predBus), Is.False);
        }

        [Test]
        public void PlayerCombatState_AirborneSpread_AndNotifyLandedScaling()
        {
            CombatAndNoiseConfig cfg = LoadCombatConfigFromJson();
            var combat = new PlayerCombatState(cfg);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);

            float groundHip = combat.GetEffectiveSpreadDegrees(0f, isCrouching: false, isAirborne: false);
            float airHip = combat.GetEffectiveSpreadDegrees(0f, isCrouching: false, isAirborne: true);
            Assert.That(groundHip, Is.GreaterThan(0f));
            Assert.That(airHip, Is.EqualTo(groundHip * 1.40f).Within(0.001f));

            float groundAds = combat.GetEffectiveSpreadDegrees(1f, isCrouching: true, isAirborne: false);
            float airAds = combat.GetEffectiveSpreadDegrees(1f, isCrouching: true, isAirborne: true);
            Assert.That(airAds, Is.EqualTo(groundAds * 1.40f).Within(0.001f));

            // NotifyLanded ignores negative, NaN, Infinity, and tiny speeds
            var bus = new NoiseEventBus();
            Assert.That(combat.NotifyLanded(SimVector3.Zero, -5.0f, bus), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, float.NaN, bus), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, float.PositiveInfinity, bus), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, 0.8f, bus), Is.False);
            Assert.That(bus.EventCount, Is.EqualTo(0));

            // Normal jump landing speed (~sqrt(2 * 18 * 1.15) = 6.434 m/s) => ~1.0x base land noise
            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(combat.NotifyLanded(new SimVector3(4f, 0f, 5f), normalImpact, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent normalLand), Is.True);
            Assert.That(normalLand.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(normalLand.RadiusMeters, Is.EqualTo(11.5f).Within(0.02f));
            Assert.That(normalLand.Intensity, Is.EqualTo(0.52f).Within(0.01f));
            Assert.That(combat.LastNoiseSource, Is.EqualTo(NoiseSourceType.FootstepLand));

            // Higher drop produces louder and wider landing noise
            Assert.That(combat.NotifyLanded(new SimVector3(4f, 0f, 5f), 11.0f, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent hardLand), Is.True);
            Assert.That(hardLand.RadiusMeters, Is.GreaterThan(normalLand.RadiusMeters));
            Assert.That(hardLand.Intensity, Is.GreaterThan(normalLand.Intensity));

            // Null noiseBus does not throw on NotifyLanded
            Assert.That(combat.NotifyLanded(SimVector3.Zero, normalImpact, null), Is.True);
        }

        [Test]
        public void SkillTree_JumpStaminaAndSilentStep_ParityFormattingAndSaveV6Roundtrip()
        {
            CrewAndSkillsConfig fromJson = LoadCrewConfigFromJson();
            CrewAndSkillsConfig fromDefault = CrewAndSkillsConfig.Default();
            CombatAndNoiseConfig combatCfg = LoadCombatConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            // 44 skills / 141 ranks preserved and exact parity on jump fields + texts
            Assert.That(fromJson.Skills.Count, Is.EqualTo(44));
            int totalRanks = 0;
            for (int i = 0; i < fromDefault.Skills.Count; i++)
            {
                SkillDefinition exp = fromDefault.Skills[i];
                SkillDefinition act = fromJson.FindSkillById(exp.SkillId);
                Assert.That(act, Is.Not.Null, exp.SkillId);
                Assert.That(act.MaxRank, Is.EqualTo(exp.MaxRank), exp.SkillId);
                Assert.That(act.JumpStaminaReductionPerRank, Is.EqualTo(exp.JumpStaminaReductionPerRank).Within(0.0001f), exp.SkillId);
                Assert.That(act.Description, Is.EqualTo(exp.Description), exp.SkillId);
                Assert.That(act.EffectPerRankDe, Is.EqualTo(exp.EffectPerRankDe), exp.SkillId);
                totalRanks += act.MaxRank;
            }
            Assert.That(totalRanks, Is.EqualTo(141));

            SkillDefinition staminaEco = fromJson.FindSkillById("skill_stamina_economy");
            SkillDefinition secondWind = fromJson.FindSkillById("skill_second_wind");
            Assert.That(staminaEco.JumpStaminaReductionPerRank, Is.EqualTo(0.08f).Within(0.0001f));
            Assert.That(secondWind.JumpStaminaReductionPerRank, Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(staminaEco.FormatRankEffectDe(1), Is.EqualTo("-8 % Sprint-Stamina · -8 % Sprung-Stamina"));
            Assert.That(secondWind.FormatRankEffectDe(1), Is.EqualTo("+10 % Ausdauer-Regen · -10 % Ausdauer-Verzögerung · -5 % Sprung-Stamina"));

            // Clamping check on SkillDefinitionConfigData
            var overSkill = new SkillDefinition(new SkillDefinitionConfigData
            {
                skillId = "skill_test_clamp",
                jumpStaminaReductionPerRank = 0.90f
            });
            Assert.That(overSkill.JumpStaminaReductionPerRank, Is.EqualTo(0.30f).Within(0.0001f));

            // Progression ranks 1..4 for skill_stamina_economy
            var ecoProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(ecoProfile, fromJson, 30);
            for (int r = 1; r <= 4; r++)
            {
                InvestRanks(ecoProfile, "skill_stamina_economy", 1, fromJson);
                PlayerProgressionModifiers m = SkillTreeSystem.ComputeModifiers(ecoProfile, fromJson);
                Assert.That(m.JumpStaminaCostMultiplier, Is.EqualTo(1.0f - (0.08f * r)).Within(0.0001f));
            }

            // Combined skill_stamina_economy (4) + skill_second_wind (4) = -52 % (0.48f)
            var fullProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(fullProfile, fromJson, 40);
            InvestRanks(fullProfile, "skill_silent_step", 4, fromJson); // -32% movement noise
            InvestRanks(fullProfile, "skill_stamina_economy", 4, fromJson); // -32% jump stamina
            InvestRanks(fullProfile, "skill_metabolism", 2, fromJson); // prereq for second wind
            for (int r = 1; r <= 4; r++)
            {
                InvestRanks(fullProfile, "skill_second_wind", 1, fromJson);
                PlayerProgressionModifiers m = SkillTreeSystem.ComputeModifiers(fullProfile, fromJson);
                Assert.That(m.JumpStaminaCostMultiplier, Is.EqualTo(1.0f - 0.32f - (0.05f * r)).Within(0.0001f));
            }

            PlayerProgressionModifiers fullMods = SkillTreeSystem.ComputeModifiers(fullProfile, fromJson);
            Assert.That(fullMods.JumpStaminaCostMultiplier, Is.EqualTo(0.48f).Within(0.0001f));
            Assert.That(fullMods.MovementNoiseRadiusMultiplier, Is.EqualTo(0.68f).Within(0.0001f));

            List<ActiveBonusEntry> bonusEntries = fullMods.BuildActiveBonusEntriesDe();
            Assert.That(bonusEntries.Exists(e =>
                e.CategoryDe == "Überleben" &&
                e.SourceTag == "SKILL" &&
                e.TextDe == "Sprung-Stamina: -52 %"), Is.True);

            // Apply to combat state: cost = 18 * 0.48 = 8.64, jump/land noise radii scaled by 0.68
            var combat = new PlayerCombatState(combatCfg);
            combat.ApplyProgressionModifiers(fullMods);
            Assert.That(combat.ComputeEffectiveJumpStaminaCost(), Is.EqualTo(18.0f * 0.48f).Within(0.001f));

            var bus = new NoiseEventBus();
            Assert.That(combat.TryJump(SimVector3.Zero, bus), Is.True);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(100f - (18.0f * 0.48f)).Within(0.001f));
            Assert.That(bus.TryGetLatest(out NoiseEvent jumpEvt), Is.True);
            Assert.That(jumpEvt.RadiusMeters, Is.EqualTo(8.0f * 0.68f).Within(0.001f));

            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, normalImpact, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent landEvt), Is.True);
            Assert.That(landEvt.RadiusMeters, Is.EqualTo(11.5f * 0.68f).Within(0.02f));

            // Schema-v6 savegame roundtrip preserves allocated ranks without respec
            DateTime nowUtc = new DateTime(2026, 12, 22, 23, 0, 0, DateTimeKind.Utc);
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord seed = catalog.CreateProfile("Runner", itemsCfg, nowUtc);
            HubRaidSession session = catalog.ApplyProfileToSession(seed, itemsCfg);
            session.ConfigureCrewAndSkills(fromJson);
            UnlockSkillsToLevel(session.Profile, fromJson, 40);
            InvestRanks(session.Profile, "skill_stamina_economy", 4, fromJson);
            InvestRanks(session.Profile, "skill_metabolism", 3, fromJson);
            InvestRanks(session.Profile, "skill_second_wind", 3, fromJson);
            Assert.That(catalog.UpdateProfileFromSession(
                seed.ProfileId,
                session,
                seed.LastLoadout,
                seed.SelectedSectorId,
                seed.PreferredTimeOfDay,
                nowUtc), Is.True);

            string jsonV6 = ProfileSaveSerializer.SerializeProfile(catalog.FindById(seed.ProfileId));
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(jsonV6, out ProfileSaveRecord reloaded, out string err), Is.True, err);
            Assert.That(reloaded.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(reloaded.PendingSkillTreeMigrationNotice, Is.False);

            var restoredProfile = new PlayerProfileState(itemsCfg);
            restoredProfile.RestoreFromSave(reloaded);
            Assert.That(restoredProfile.GetSkillRank("skill_stamina_economy"), Is.EqualTo(4));
            Assert.That(restoredProfile.GetSkillRank("skill_second_wind"), Is.EqualTo(3));

            // Legacy skill JSON lacking jumpStaminaReductionPerRank defaults to 0f
            const string oldSkillJson = @"{ ""skillId"": ""skill_old"", ""discipline"": ""StealthAndSurvival"", ""maxRank"": 4, ""sprintStaminaReductionPerRank"": 0.05 }";
            SkillDefinitionConfigData oldSkillData = JsonSerializer.Deserialize<SkillDefinitionConfigData>(oldSkillJson, JsonOptions);
            Assert.That(new SkillDefinition(oldSkillData).JumpStaminaReductionPerRank, Is.EqualTo(0f));
        }

        [Test]
        public void CoopRaidParticipantSystem_JumpAndLandAuthority_MatchesSoloRuleAndRespectsModifiers()
        {
            CombatAndNoiseConfig combatCfg = LoadCombatConfigFromJson();
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(profile, csCfg, 40);
            InvestRanks(profile, "skill_silent_step", 4, csCfg);
            InvestRanks(profile, "skill_stamina_economy", 4, csCfg);
            InvestRanks(profile, "skill_metabolism", 2, csCfg);
            InvestRanks(profile, "skill_second_wind", 4, csCfg);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), itemsCfg);
            CoopRaidParticipantState host = coop.RegisterParticipant(1, "Host");
            CoopRaidParticipantState remote = coop.RegisterParticipant(2, "Client");
            remote.ApplyProgressionModifiers(mods);

            // Simulate heavy carry weight on remote client
            remote.Loadout.TryAddInitialBackpackItem("loot_scrap_metal", 20);
            remote.Survival.TickRemoteParticipant(0.0, remote.Loadout, remote.Infection, itemsCfg);
            float weightMul = remote.Survival.CurrentSprintStaminaMultiplier;
            Assert.That(weightMul, Is.GreaterThan(1.0f));

            // Mirror same modifiers + carry weight onto Solo PlayerCombatState and compare exact jump result
            var solo = new PlayerCombatState(combatCfg);
            solo.ApplyProgressionModifiers(mods);
            solo.ApplySurvivalModifiers(100, 100f, 100f, weightMul);

            var soloBus = new NoiseEventBus();
            var coopBus = new NoiseEventBus();

            Assert.That(solo.TryJump(new SimVector3(2f, 0f, 3f), soloBus), Is.True);
            Assert.That(coop.TryConsumeParticipantJump(2, combatCfg, new SimVector3(2f, 0f, 3f), coopBus, timestampSeconds: 1.5, tick: 42), Is.True);

            Assert.That(remote.LegStamina, Is.EqualTo(solo.CurrentMoveStamina).Within(0.0001f));
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(solo.JumpCooldownRemaining).Within(0.0001f));
            Assert.That(remote.LegStaminaRegenDelayRemaining,
                Is.EqualTo(combatCfg.MoveStaminaRegenDelaySeconds * mods.LegStaminaRegenDelayMultiplier).Within(0.0001f));
            Assert.That(remote.IsSprinting, Is.False);
            Assert.That(coopBus.TryGetLatest(out NoiseEvent remoteJumpEvt), Is.True);
            Assert.That(soloBus.TryGetLatest(out NoiseEvent soloJumpEvt), Is.True);
            Assert.That(remoteJumpEvt.SourceType, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(remoteJumpEvt.RadiusMeters, Is.EqualTo(soloJumpEvt.RadiusMeters).Within(0.0001f));
            Assert.That(remoteJumpEvt.Intensity, Is.EqualTo(soloJumpEvt.Intensity).Within(0.0001f));
            Assert.That(remoteJumpEvt.TimestampSeconds, Is.EqualTo(1.5).Within(0.0001));
            Assert.That(remoteJumpEvt.Tick, Is.EqualTo(42));

            // Cooldown blocks second immediate remote jump
            Assert.That(coop.TryConsumeParticipantJump(2, combatCfg, new SimVector3(2f, 0f, 3f), coopBus), Is.False);

            // Airborne locomotion intent prevents sprint drain while cooldown decays and regen starts after delay
            float staminaAfterJump = remote.LegStamina;
            Assert.That(coop.ReportLocomotionIntent(2, sprintRequested: true, isGrounded: false), Is.True);
            Assert.That(remote.ReportedIsGrounded, Is.False);
            Assert.That(coop.TickRemoteLegStamina(host.ClientId, 0.25, combatCfg), Is.EqualTo(0));
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(remote.LegStamina, Is.EqualTo(staminaAfterJump).Within(0.001f));

            // Tick past remaining regen delay (0.65 * 0.60 = 0.39 -> 0.14 left; 0.34s leaves 0.20s regen)
            Assert.That(coop.TickRemoteLegStamina(host.ClientId, 0.34, combatCfg), Is.EqualTo(0));
            Assert.That(remote.LegStamina, Is.GreaterThan(staminaAfterJump));

            // Landing emits FootstepLand matching Solo
            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(solo.NotifyLanded(new SimVector3(5f, 0f, 6f), normalImpact, soloBus), Is.True);
            Assert.That(coop.NotifyParticipantLanded(2, combatCfg, new SimVector3(5f, 0f, 6f), normalImpact, coopBus, timestampSeconds: 2.1, tick: 77), Is.True);
            Assert.That(soloBus.TryGetLatest(out NoiseEvent soloLandEvt), Is.True);
            Assert.That(coopBus.TryGetLatest(out NoiseEvent coopLandEvt), Is.True);
            Assert.That(coopLandEvt.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(coopLandEvt.RadiusMeters, Is.EqualTo(soloLandEvt.RadiusMeters).Within(0.0001f));
            Assert.That(coopLandEvt.Intensity, Is.EqualTo(soloLandEvt.Intensity).Within(0.0001f));
            Assert.That(coopLandEvt.TimestampSeconds, Is.EqualTo(2.1).Within(0.0001));
            Assert.That(coopLandEvt.Tick, Is.EqualTo(77));

            // Tiny impact ignored
            int countBeforeTiny = coopBus.EventCount;
            Assert.That(coop.NotifyParticipantLanded(2, combatCfg, SimVector3.Zero, 0.5f, coopBus), Is.False);
            Assert.That(coopBus.EventCount, Is.EqualTo(countBeforeTiny));

            // Dead/downed participant cannot jump or emit landing noise, and MarkDead resets jump cooldown & grounded
            Assert.That(coop.TryConsumeParticipantJump(2, combatCfg, SimVector3.Zero, null), Is.True);
            Assert.That(remote.JumpCooldownRemaining, Is.GreaterThan(0f));
            coop.MarkDead(2);
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(0f));
            Assert.That(remote.ReportedIsGrounded, Is.True);
            Assert.That(coop.TryConsumeParticipantJump(2, combatCfg, SimVector3.Zero, coopBus), Is.False);
            Assert.That(coop.NotifyParticipantLanded(2, combatCfg, SimVector3.Zero, normalImpact, coopBus), Is.False);
        }
    }
}
