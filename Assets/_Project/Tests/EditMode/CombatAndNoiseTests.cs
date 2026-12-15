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
    }
}
