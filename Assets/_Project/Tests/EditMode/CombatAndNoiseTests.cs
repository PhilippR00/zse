using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CombatAndNoiseTests
    {
        [Test]
        public void MeleeAttack_ConsumesStamina_EnforcesCooldown_AndEmitsQuietNoise()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            var bus = new NoiseEventBus();

            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));

            AttackAttemptResult first = combat.TryAttack(new SimVector3(1f, 0f, 2f), bus);
            Assert.That(first.Succeeded, Is.True);
            Assert.That(first.Damage, Is.EqualTo(cfg.MeleeDamage));
            Assert.That(first.RangeMeters, Is.EqualTo(cfg.MeleeRangeMeters));
            Assert.That(first.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.MeleeSwing));
            Assert.That(first.EmittedNoise.RadiusMeters, Is.EqualTo(cfg.MeleeNoiseRadiusMeters));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(cfg.PlayerMaxCombatStamina - cfg.MeleeStaminaCost).Within(0.01f));
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(cfg.PlayerMaxMoveStamina).Within(0.01f), "Melee must not drain movement stamina.");

            // Cooldown blocks immediate second swing
            AttackAttemptResult blocked = combat.TryAttack(new SimVector3(1f, 0f, 2f), bus);
            Assert.That(blocked.Succeeded, Is.False);
            Assert.That(blocked.FailureReason, Is.EqualTo(AttackFailureReason.Cooldown));

            // Advance past cooldown -> next swing succeeds
            combat.Tick(cfg.MeleeCooldownSeconds + 0.05, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            AttackAttemptResult second = combat.TryAttack(new SimVector3(1f, 0f, 2f), bus);
            Assert.That(second.Succeeded, Is.True);
        }

        [Test]
        public void FirearmAttack_ConsumesAmmo_EmitsLoudGunshotNoise_AndSupportsReload()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 15);
            var bus = new NoiseEventBus();

            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(12));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(3));

            AttackAttemptResult shot = combat.TryAttack(new SimVector3(5f, 0f, 5f), bus);
            Assert.That(shot.Succeeded, Is.True);
            Assert.That(shot.Damage, Is.EqualTo(cfg.FirearmDamage));
            Assert.That(shot.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));
            Assert.That(shot.EmittedNoise.RadiusMeters, Is.EqualTo(cfg.FirearmNoiseRadiusMeters));
            Assert.That(shot.EmittedNoise.RadiusMeters, Is.GreaterThan(cfg.MeleeNoiseRadiusMeters * 3f));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(11));

            // Empty magazine completely
            for (int i = 0; i < 11; i++)
            {
                combat.Tick(cfg.FirearmCooldownSeconds + 0.01, false, false, SimVector3.Zero, bus);
                Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            }

            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            combat.Tick(cfg.FirearmCooldownSeconds + 0.01, false, false, SimVector3.Zero, bus);
            AttackAttemptResult emptyShot = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(emptyShot.Succeeded, Is.False);
            Assert.That(emptyShot.FailureReason, Is.EqualTo(AttackFailureReason.OutOfAmmo));

            // Reload transfers remaining 3 reserve rounds
            Assert.That(combat.TryStartReload(), Is.True);
            Assert.That(combat.IsReloading, Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).FailureReason, Is.EqualTo(AttackFailureReason.Reloading));

            combat.Tick(cfg.FirearmReloadSeconds + 0.05, false, false, SimVector3.Zero, bus);
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(3));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
        }

        [Test]
        public void Sprint_DrainsMoveStaminaOnly_LeavesCombatStaminaFull_AndRegeneratesAfterDelay()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            var bus = new NoiseEventBus();

            bool sprinting = combat.Tick(1.0, isMoving: true, wantsSprint: true, new SimVector3(0, 0, 1), bus);
            Assert.That(sprinting, Is.True);
            Assert.That(combat.CurrentMoveStamina, Is.LessThan(cfg.PlayerMaxMoveStamina));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(cfg.PlayerMaxCombatStamina).Within(0.01f), "Sprinting must not drain combat stamina.");
            Assert.That(bus.TryGetLatest(out NoiseEvent latest), Is.True);
            Assert.That(latest.SourceType, Is.EqualTo(NoiseSourceType.FootstepSprint));

            // Player can still swing melee even after exhausting movement stamina
            AttackAttemptResult meleeAfterSprint = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(meleeAfterSprint.Succeeded, Is.True);

            float moveStaminaAfterSprint = combat.CurrentMoveStamina;
            // During regen delay, movement stamina should not increase yet
            combat.Tick(cfg.MoveStaminaRegenDelaySeconds * 0.5, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(moveStaminaAfterSprint).Within(0.01f));

            // After delay expires, movement stamina regenerates
            combat.Tick(cfg.MoveStaminaRegenDelaySeconds + 1.0, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            Assert.That(combat.CurrentMoveStamina, Is.GreaterThan(moveStaminaAfterSprint));
        }

        [Test]
        public void NoiseEventBus_FiltersByRadiusAgeAndHearingMultiplier()
        {
            var bus = new NoiseEventBus();
            bus.Emit(new SimVector3(0f, 0f, 0f), radiusMeters: 5.5f, intensity: 0.35f, NoiseSourceType.MeleeSwing, timestampSeconds: 10.0, tick: 100);
            bus.Emit(new SimVector3(0f, 0f, 0f), radiusMeters: 30.0f, intensity: 1.0f, NoiseSourceType.Gunshot, timestampSeconds: 11.0, tick: 120);

            // Listener 20m away hears gunshot, not quiet melee
            bool heard = bus.TryFindStrongestAudibleEvent(new SimVector3(20f, 0f, 0f), currentTimeSeconds: 12.0, maxAgeSeconds: 3.0, listenerHearingMultiplier: 1.0f, out NoiseEvent heardEvt);
            Assert.That(heard, Is.True);
            Assert.That(heardEvt.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));

            // Listener 50m away hears nothing at 1.0x hearing
            bool tooFar = bus.TryFindStrongestAudibleEvent(new SimVector3(50f, 0f, 0f), currentTimeSeconds: 12.0, maxAgeSeconds: 3.0, listenerHearingMultiplier: 1.0f, out _);
            Assert.That(tooFar, Is.False);

            // Expired event (> maxAgeSeconds) is ignored
            bool expired = bus.TryFindStrongestAudibleEvent(new SimVector3(10f, 0f, 0f), currentTimeSeconds: 20.0, maxAgeSeconds: 3.0, listenerHearingMultiplier: 1.0f, out _);
            Assert.That(expired, Is.False);
        }

        [Test]
        public void ApplyDamage_KillsPlayerAtZeroHpAndBlocksFurtherAttacks()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var bus = new NoiseEventBus();

            Assert.That(combat.ApplyDamage(40), Is.EqualTo(40));
            Assert.That(combat.CurrentHp, Is.EqualTo(60));
            Assert.That(combat.IsDead, Is.False);

            Assert.That(combat.ApplyDamage(80), Is.EqualTo(60));
            Assert.That(combat.CurrentHp, Is.EqualTo(0));
            Assert.That(combat.IsDead, Is.True);

            AttackAttemptResult res = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(res.Succeeded, Is.False);
            Assert.That(res.FailureReason, Is.EqualTo(AttackFailureReason.Dead));
        }

        private static string FindDataFilePath(string fileName)
        {
            string[] roots =
            {
                Directory.GetCurrentDirectory(),
                TestContext.CurrentContext.TestDirectory
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string dir = roots[r];
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(dir, "Assets", "_Project", "Data", fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }

                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }

            return Path.Combine("Assets", "_Project", "Data", fileName);
        }

        private static T DeserializeJson<T>(string json)
        {
#if UNITY_5_3_OR_NEWER
            return UnityEngine.JsonUtility.FromJson<T>(json);
#else
            return System.Text.Json.JsonSerializer.Deserialize<T>(
                json,
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true });
#endif
        }

        [Test]
        public void CombatAndNoiseConfig_JumpAndLandDefaults_JsonValues_AndLegacyFallback()
        {
            CombatAndNoiseConfig def = CombatAndNoiseConfig.Default();
            Assert.That(def.JumpStaminaCost, Is.EqualTo(18f).Within(0.0001f));
            Assert.That(def.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(def.JumpNoiseRadiusMeters, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(def.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(def.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(def.LandNoiseIntensity, Is.EqualTo(0.52f).Within(0.0001f));

            string jsonPath = FindDataFilePath("combat_and_noise.json");
            Assert.That(File.Exists(jsonPath), Is.True, $"Missing config file at {jsonPath}");
            CombatAndNoiseConfigData jsonData = DeserializeJson<CombatAndNoiseConfigData>(File.ReadAllText(jsonPath));
            Assert.That(jsonData, Is.Not.Null);
            CombatAndNoiseConfig fromJson = CombatAndNoiseConfig.FromData(jsonData);

            Assert.That(fromJson.JumpStaminaCost, Is.EqualTo(18f).Within(0.0001f));
            Assert.That(fromJson.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseRadiusMeters, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(fromJson.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(fromJson.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(fromJson.LandNoiseIntensity, Is.EqualTo(0.52f).Within(0.0001f));

            // Legacy JSON without jump/land fields falls back cleanly via field initializers
            const string legacyJson = @"{
                ""playerMaxHp"": 100,
                ""playerMaxMoveStamina"": 100.0,
                ""sprintStaminaPerSecond"": 15.0,
                ""moveStaminaRegenPerSecond"": 20.0,
                ""moveStaminaRegenDelaySeconds"": 0.65,
                ""sprintMinStaminaToStart"": 10.0,
                ""walkNoiseRadiusMeters"": 5.0,
                ""walkNoiseIntensity"": 0.25,
                ""sprintNoiseRadiusMeters"": 15.0,
                ""sprintNoiseIntensity"": 0.62,
                ""footstepNoiseIntervalSeconds"": 0.55
            }";
            CombatAndNoiseConfigData legacyData = DeserializeJson<CombatAndNoiseConfigData>(legacyJson);
            Assert.That(legacyData, Is.Not.Null);
            CombatAndNoiseConfig legacyCfg = CombatAndNoiseConfig.FromData(legacyData);

            Assert.That(legacyCfg.JumpStaminaCost, Is.EqualTo(18f).Within(0.0001f));
            Assert.That(legacyCfg.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(legacyCfg.JumpNoiseRadiusMeters, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(legacyCfg.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(legacyCfg.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(legacyCfg.LandNoiseIntensity, Is.EqualTo(0.52f).Within(0.0001f));

            // Non-finite and out-of-range values sanitize safely
            var invalidData = new CombatAndNoiseConfigData
            {
                jumpStaminaCost = float.NaN,
                jumpCooldownSeconds = -1.5f,
                jumpNoiseRadiusMeters = float.PositiveInfinity,
                jumpNoiseIntensity = float.NaN,
                landNoiseRadiusMeters = -4.0f,
                landNoiseIntensity = 2.0f
            };
            CombatAndNoiseConfig sanitized = CombatAndNoiseConfig.FromData(invalidData);
            Assert.That(sanitized.JumpStaminaCost, Is.EqualTo(18f).Within(0.0001f));
            Assert.That(sanitized.JumpCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(sanitized.JumpNoiseRadiusMeters, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(sanitized.JumpNoiseIntensity, Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(sanitized.LandNoiseRadiusMeters, Is.EqualTo(11.5f).Within(0.0001f));
            Assert.That(sanitized.LandNoiseIntensity, Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void Jump_LegStaminaRulesAndPlayerCombatState_EnforceCostCooldownRegenCarryWeightAndDeath()
        {
            CombatAndNoiseConfig cfg = CombatAndNoiseConfig.Default();

            float stamina = 100f;
            float delay = 0f;
            float cooldown = 0f;

            Assert.That(LegStaminaRules.TryConsumeJump(cfg, isAlive: false, 1f, 1f, 1f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(LegStaminaRules.TryConsumeJump(null, isAlive: true, 1f, 1f, 1f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(100f).Within(0.0001f));

            Assert.That(LegStaminaRules.TryConsumeJump(cfg, isAlive: true, 1f, 1f, 1f, ref stamina, ref delay, ref cooldown), Is.True);
            Assert.That(stamina, Is.EqualTo(82f).Within(0.0001f));
            Assert.That(delay, Is.EqualTo(cfg.MoveStaminaRegenDelaySeconds).Within(0.0001f));
            Assert.That(cooldown, Is.EqualTo(cfg.JumpCooldownSeconds).Within(0.0001f));

            // Cooldown blocks immediate bunny-hop spam
            Assert.That(LegStaminaRules.TryConsumeJump(cfg, isAlive: true, 1f, 1f, 1f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(82f).Within(0.0001f));

            // Carry-weight + skill multiplier + regen delay multiplier
            cooldown = 0f;
            float expectedCost = 18f * 1.5f * 0.48f;
            Assert.That(LegStaminaRules.ComputeEffectiveJumpStaminaCost(cfg, 1.5f, 0.48f), Is.EqualTo(expectedCost).Within(0.0001f));
            Assert.That(LegStaminaRules.TryConsumeJump(cfg, isAlive: true, 1.5f, 0.48f, 0.60f, ref stamina, ref delay, ref cooldown), Is.True);
            Assert.That(stamina, Is.EqualTo(82f - expectedCost).Within(0.001f));
            Assert.That(delay, Is.EqualTo(cfg.MoveStaminaRegenDelaySeconds * 0.60f).Within(0.0001f));

            // Insufficient stamina blocks jump without touching pool
            stamina = 10f;
            cooldown = 0f;
            Assert.That(LegStaminaRules.TryConsumeJump(cfg, isAlive: true, 1f, 1f, 1f, ref stamina, ref delay, ref cooldown), Is.False);
            Assert.That(stamina, Is.EqualTo(10f).Within(0.0001f));

            // PlayerCombatState.TryJump: drains leg stamina only, leaves arm stamina untouched, emits FootstepJump
            var combat = new PlayerCombatState(cfg);
            var bus = new NoiseEventBus();
            combat.ApplySurvivalModifiers(100, 100f, 100f, sprintStaminaCostMultiplier: 1.25f);
            float expectedCombatCost = 18f * 1.25f;
            Assert.That(combat.ComputeEffectiveJumpStaminaCost(), Is.EqualTo(expectedCombatCost).Within(0.001f));

            Assert.That(combat.TryJump(new SimVector3(1f, 0f, 2f), bus), Is.True);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(100f - expectedCombatCost).Within(0.001f));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(cfg.PlayerMaxCombatStamina).Within(0.001f), "Jumping must not drain arm/combat stamina.");
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(combat.LastNoiseSource, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(bus.TryGetLatest(out NoiseEvent jumpEvt), Is.True);
            Assert.That(jumpEvt.SourceType, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(jumpEvt.RadiusMeters, Is.EqualTo(8f).Within(0.001f));
            Assert.That(jumpEvt.Intensity, Is.EqualTo(0.38f).Within(0.001f));

            // Cooldown blocks second immediate jump
            Assert.That(combat.TryJump(new SimVector3(1f, 0.5f, 2f), bus), Is.False);

            // ResetForRaid clears cooldown
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 12);
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));

            // Low stamina blocks jump in PlayerCombatState
            var tired = new PlayerCombatState(cfg);
            for (int i = 0; i < 5; i++)
            {
                Assert.That(tired.TryJump(SimVector3.Zero, null), Is.True);
                tired.Tick(0.26, isMoving: false, wantsSprint: false, SimVector3.Zero, null, isGrounded: false);
            }
            Assert.That(tired.CurrentMoveStamina, Is.EqualTo(10f).Within(0.01f));
            Assert.That(tired.TryJump(SimVector3.Zero, bus), Is.False);
            Assert.That(tired.CurrentCombatStamina, Is.EqualTo(cfg.PlayerMaxCombatStamina).Within(0.001f));

            // Death blocks jump and landing noise
            combat.ApplyDamage(1000);
            Assert.That(combat.IsDead, Is.True);
            Assert.That(combat.TryJump(SimVector3.Zero, bus), Is.False);
            Assert.That(combat.TryJumpPrediction(), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, 7f, bus), Is.False);
        }

        [Test]
        public void AirborneTickAndPrediction_DecayCooldown_SkipSprintDrainAndFootsteps_AndRegenAfterDelay()
        {
            CombatAndNoiseConfig cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            var bus = new NoiseEventBus();

            Assert.That(combat.Tick(0.10, isMoving: true, wantsSprint: true, SimVector3.Zero, bus, isGrounded: true), Is.True);
            Assert.That(combat.IsSprinting, Is.True);
            float staminaBeforeJump = combat.CurrentMoveStamina;
            int busCountBeforeJump = bus.EventCount;

            Assert.That(combat.TryJump(new SimVector3(0f, 0f, 1f), bus), Is.True);
            Assert.That(combat.IsSprinting, Is.False);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaBeforeJump - 18f).Within(0.001f));
            Assert.That(bus.EventCount, Is.EqualTo(busCountBeforeJump + 1));

            float staminaAfterJump = combat.CurrentMoveStamina;
            int busCountAirStart = bus.EventCount;

            // During regen delay in the air: cooldown decays, no sprint drain, no regen yet, no footsteps
            Assert.That(combat.Tick(0.25, isMoving: true, wantsSprint: true, new SimVector3(0f, 1f, 2f), bus, isGrounded: false), Is.False);
            Assert.That(combat.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaAfterJump).Within(0.001f));
            Assert.That(bus.EventCount, Is.EqualTo(busCountAirStart));

            // Past regen delay (0.40s remaining + 0.20s regen): regens 4.0 stamina, still no footsteps
            Assert.That(combat.Tick(0.60, isMoving: true, wantsSprint: true, new SimVector3(0f, 0.5f, 3f), bus, isGrounded: false), Is.False);
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(staminaAfterJump + 4.0f).Within(0.01f));
            Assert.That(bus.EventCount, Is.EqualTo(busCountAirStart));

            // Client-side prediction behaves identically without emitting noise
            var pred = new PlayerCombatState(cfg);
            Assert.That(pred.TryJumpPrediction(), Is.True);
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(82f).Within(0.001f));
            Assert.That(pred.JumpCooldownRemaining, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(pred.TryJumpPrediction(), Is.False);

            Assert.That(pred.TickLocomotionPrediction(0.25, isMoving: true, wantsSprint: true, isGrounded: false), Is.False);
            Assert.That(pred.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(82f).Within(0.001f));

            Assert.That(pred.TickLocomotionPrediction(0.60, isMoving: true, wantsSprint: true, isGrounded: false), Is.False);
            Assert.That(pred.CurrentMoveStamina, Is.EqualTo(86f).Within(0.01f));
        }

        [Test]
        public void NotifyLanded_ScalesWithImpactSpeedAndMovementNoiseMultiplier_AndAirborneSpreadAdds40Percent()
        {
            CombatAndNoiseConfig cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            var bus = new NoiseEventBus();

            // Airborne spread multiplier is 1.40x for hip-fire and ADS/crouch
            float hipGround = combat.GetEffectiveSpreadDegrees(0f, isCrouching: false, isAirborne: false);
            float hipAir = combat.GetEffectiveSpreadDegrees(0f, isCrouching: false, isAirborne: true);
            Assert.That(hipGround, Is.GreaterThan(0f));
            Assert.That(hipAir, Is.EqualTo(hipGround * 1.40f).Within(0.001f));

            float adsGround = combat.GetEffectiveSpreadDegrees(1f, isCrouching: true, isAirborne: false);
            float adsAir = combat.GetEffectiveSpreadDegrees(1f, isCrouching: true, isAirborne: true);
            Assert.That(adsAir, Is.EqualTo(adsGround * 1.40f).Within(0.001f));

            // Invalid or tiny impact speeds are ignored
            Assert.That(combat.NotifyLanded(SimVector3.Zero, -3f, bus), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, float.NaN, bus), Is.False);
            Assert.That(combat.NotifyLanded(SimVector3.Zero, 0.9f, bus), Is.False);
            Assert.That(bus.EventCount, Is.EqualTo(0));

            // Normal jump landing speed (~sqrt(2 * 18 * 1.15) = 6.434 m/s) => ~1.0x land radius/intensity
            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(combat.NotifyLanded(new SimVector3(2f, 0f, 3f), normalImpact, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent normalLand), Is.True);
            Assert.That(normalLand.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(normalLand.RadiusMeters, Is.EqualTo(11.5f).Within(0.02f));
            Assert.That(normalLand.Intensity, Is.EqualTo(0.52f).Within(0.01f));

            // Higher drop produces louder and wider noise
            Assert.That(combat.NotifyLanded(new SimVector3(2f, 0f, 3f), 11.0f, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent hardLand), Is.True);
            Assert.That(hardLand.RadiusMeters, Is.GreaterThan(normalLand.RadiusMeters));
            Assert.That(hardLand.Intensity, Is.GreaterThan(normalLand.Intensity));

            // MovementNoiseRadiusMultiplier (skill_silent_step rank 4 -> 0.68x) scales FootstepLand radius
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(ItemsAndLoadoutsConfig.Default());
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(10));
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            }
            PlayerProgressionModifiers silentMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(silentMods.MovementNoiseRadiusMultiplier, Is.EqualTo(0.68f).Within(0.0001f));

            combat.ApplyProgressionModifiers(silentMods);
            Assert.That(combat.NotifyLanded(new SimVector3(2f, 0f, 3f), normalImpact, bus), Is.True);
            Assert.That(bus.TryGetLatest(out NoiseEvent quietLand), Is.True);
            Assert.That(quietLand.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(quietLand.RadiusMeters, Is.EqualTo(11.5f * 0.68f).Within(0.02f));
        }
    }
}
