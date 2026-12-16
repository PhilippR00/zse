using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class Pass4BugfixSimulationTests
    {
        [Test]
        public void Bug048_ApplyReplicatedParticipantSnapshot_MirrorsVitalsAmmoAndWeaponSlotDeterministically()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 36);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));

            bool slotChanged = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 64,
                maxHp: 100,
                legStamina: 42.5f,
                armStamina: 77.0f,
                ammoInMag: 9,
                ammoReserve: 24,
                targetSlot: ActiveWeaponSlot.Firearm);

            Assert.That(slotChanged, Is.True);
            Assert.That(combat.CurrentHp, Is.EqualTo(64));
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100));
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(42.5f).Within(0.01f));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(77.0f).Within(0.01f));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(9));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(24));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Firearm));

            // Repeated identical slot reports slotChanged == false
            bool unchanged = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 64,
                maxHp: 100,
                legStamina: 42.5f,
                armStamina: 77.0f,
                ammoInMag: 8,
                ammoReserve: 24,
                targetSlot: ActiveWeaponSlot.Firearm);
            Assert.That(unchanged, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(8));
        }
    }
}
