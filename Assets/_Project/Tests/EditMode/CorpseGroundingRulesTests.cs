using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Issue #267 regression tests for deterministic corpse grounding &amp; recycling rules.
    /// Ensures upright/kneeling frames are never buried into ground geometry, flat (and BUG-017 floating)
    /// corpses settle flush, stuck-upright Animators fall back to procedural tipping, and corpse
    /// recycling triggers cleanly once dead elapsed time or distance exceeds configured thresholds.
    /// </summary>
    [TestFixture]
    public sealed class CorpseGroundingRulesTests
    {
        [Test]
        public void UprightAndKneelingPoses_HaveZeroFlatness_AndClampDownwardSink_Issue267()
        {
            Assert.That(CorpseGroundingRules.ComputePoseFlatness01(1.40f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(CorpseGroundingRules.ComputePoseFlatness01(0.88f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(CorpseGroundingRules.ComputePoseFlatness01(float.NaN), Is.EqualTo(0f).Within(0.0001f));

            float clampedStanding = CorpseGroundingRules.ClampVerticalDeltaForPose(-0.95f, 0f);
            Assert.That(clampedStanding, Is.EqualTo(-CorpseGroundingRules.MaxUprightSinkAllowanceMeters).Within(0.0001f));

            // Small grounding adjustments and upward lifts remain untouched.
            Assert.That(CorpseGroundingRules.ClampVerticalDeltaForPose(-0.02f, 0f), Is.EqualTo(-0.02f).Within(0.0001f));
            Assert.That(CorpseGroundingRules.ClampVerticalDeltaForPose(0.22f, 0f), Is.EqualTo(0.22f).Within(0.0001f));
        }

        [Test]
        public void MidFallAndFlatFloatingCorpses_BlendAndAllowFullGrounding_Issue267_Bug017()
        {
            float midFlatness = CorpseGroundingRules.ComputePoseFlatness01(0.55f);
            Assert.That(midFlatness, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(CorpseGroundingRules.ClampVerticalDeltaForPose(-0.85f, midFlatness), Is.EqualTo(-0.45f).Within(0.001f));

            // BUG-017 floating horizontal corpse (normalSpan ~0.10m) and finished MX_Shared_Death (~0.04..0.29m)
            Assert.That(CorpseGroundingRules.ComputePoseFlatness01(0.10f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(CorpseGroundingRules.ComputePoseFlatness01(0.29f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(CorpseGroundingRules.ClampVerticalDeltaForPose(-0.95f, 1f), Is.EqualTo(-0.95f).Within(0.0001f));
        }

        [Test]
        public void ShouldFinishSettling_RespectsDeathClipWindow_AndForcesTipIfStuckUpright_Issue267()
        {
            // No animator -> procedural tip finishes immediately.
            Assert.That(CorpseGroundingRules.ShouldFinishSettling(false, 0.0f, 1f, out bool tipNoAnim), Is.True);
            Assert.That(tipNoAnim, Is.False);

            // At 1.42s (old premature cutoff before MX_Shared_Death ends at ~1.92-2.06s), keep settling!
            Assert.That(CorpseGroundingRules.ShouldFinishSettling(true, 1.42f, 1f, out bool tipEarly), Is.False);
            Assert.That(tipEarly, Is.False);

            // Flat corpse at >= 2.15s finishes cleanly with no forced procedural tip.
            Assert.That(CorpseGroundingRules.ShouldFinishSettling(true, 2.20f, 0.95f, out bool tipFlat), Is.True);
            Assert.That(tipFlat, Is.False);

            // Upright corpse at 2.20s stays settling until timeout.
            Assert.That(CorpseGroundingRules.ShouldFinishSettling(true, 2.20f, 0.0f, out bool tipWait), Is.False);
            Assert.That(tipWait, Is.False);

            // Stuck-upright corpse past 2.80s finishes with forced procedural tip fallback.
            Assert.That(CorpseGroundingRules.ShouldFinishSettling(true, 2.85f, 0.0f, out bool tipStuck), Is.True);
            Assert.That(tipStuck, Is.True);
        }

        [Test]
        public void ShouldRecycleDeadCorpse_RecyclesByElapsedTimeOrFarDistance_Issue267()
        {
            Assert.That(CorpseGroundingRules.ShouldRecycleDeadCorpse(1.42f, 15f, 20f * 20f, 75f), Is.False);
            Assert.That(CorpseGroundingRules.ShouldRecycleDeadCorpse(14.99f, 15f, 20f * 20f, 75f), Is.False);
            Assert.That(CorpseGroundingRules.ShouldRecycleDeadCorpse(15.00f, 15f, 20f * 20f, 75f), Is.True);
            Assert.That(CorpseGroundingRules.ShouldRecycleDeadCorpse(1.42f, 15f, 76f * 76f, 75f), Is.True);
        }
    }
}
