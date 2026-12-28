using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class AudioMixerAndDirectorsTests
    {
        [Test]
        public void LinearGainAndDecibels_HandleThresholdsBoundariesAndNonFiniteValues()
        {
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(0f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(-1f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(0.0001f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(float.NaN), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(float.NegativeInfinity), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(float.PositiveInfinity), Is.EqualTo(-80f).Within(0.0001f));

            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(0.5f), Is.EqualTo(-6.0206f).Within(0.01f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(1f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(2f), Is.EqualTo(0f).Within(0.0001f));

            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(-80f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(-120f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(float.NaN), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(float.NegativeInfinity), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(float.PositiveInfinity), Is.EqualTo(0f).Within(0.0001f));

            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(0f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.DecibelsToLinearGain(6f), Is.EqualTo(1f).Within(0.0001f));

            float[] samples = { 0.001f, 0.05f, 0.25f, 0.5f, 0.75f, 1.0f };
            for (int i = 0; i < samples.Length; i++)
            {
                float db = AudioMixerRoutingRules.LinearGainToDecibels(samples[i]);
                float roundTrip = AudioMixerRoutingRules.DecibelsToLinearGain(db);
                Assert.That(roundTrip, Is.EqualTo(samples[i]).Within(0.001f));
            }
        }

        [Test]
        public void ComputeSourceVolume_NeverDoubleScalesWhenRoutedToMixer()
        {
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, 0.25f, isRoutedToMixer: true), Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, 0f, isRoutedToMixer: true), Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(1.5f, 0.2f, isRoutedToMixer: true), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(-0.2f, 0.8f, isRoutedToMixer: true), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(float.NaN, 0.8f, isRoutedToMixer: true), Is.EqualTo(0f).Within(0.0001f));

            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, 0.25f, isRoutedToMixer: false), Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, 0f, isRoutedToMixer: false), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, float.NaN, isRoutedToMixer: false), Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, 2.0f, isRoutedToMixer: false), Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.6f, -0.5f, isRoutedToMixer: false), Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void HubMusicSystem_ComputeEffectiveSourceVolume_SupportsMixerRoutingWithoutDoubleScaling()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);
            machine.Step(HubMusicConfig.DefaultEnterHubFadeInSeconds, 120f, 0f, false);

            var settings = AudioSettingsState.CreateDefault();
            settings.MusicVolume = 0.25f;
            settings.Muted = false;

            const float baseVol = HubMusicConfig.DefaultBaseHubMusicVolume;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(baseVol * 0.25f).Within(0.0001f));
            Assert.That(machine.ComputeEffectiveSourceVolume(settings, isRoutedToMixer: false), Is.EqualTo(baseVol * 0.25f).Within(0.0001f));
            Assert.That(machine.ComputeEffectiveSourceVolume(settings, isRoutedToMixer: true), Is.EqualTo(baseVol).Within(0.0001f));

            settings.Muted = true;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings, isRoutedToMixer: false), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.ComputeEffectiveSourceVolume(settings, isRoutedToMixer: true), Is.EqualTo(baseVol).Within(0.0001f));
        }

        [Test]
        public void AmbientSoundscapeDirector_EnforcesGraceDelayAndClampsSubSixSecondConfig()
        {
            var tooShort = new AmbientSoundscapeConfig
            {
                InitialGraceDelaySeconds = 1.5f,
                MinIntervalSeconds = 2.0f,
                MaxIntervalSeconds = 1.0f
            };
            var director = new AmbientSoundscapeDirector(42u, tooShort);

            Assert.That(director.Config.InitialGraceDelaySeconds, Is.EqualTo(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds).Within(0.0001f));
            Assert.That(director.Config.MinIntervalSeconds, Is.EqualTo(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds).Within(0.0001f));
            Assert.That(director.Config.MaxIntervalSeconds, Is.EqualTo(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds).Within(0.0001f));

            // Outside raid: stays silent and never counts down grace delay.
            for (int i = 0; i < 20; i++)
            {
                AmbientStingerDecision hubDecision = director.Step(1.0f, inRaid: false, isNight: false, isIndoor: false);
                Assert.That(hubDecision.ShouldPlay, Is.False);
            }
            Assert.That(director.ElapsedRaidSeconds, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(director.TimeUntilNextStingerSeconds, Is.GreaterThanOrEqualTo(6.0f));

            // Inside raid: no stinger before 6.0s.
            for (int i = 0; i < 59; i++)
            {
                AmbientStingerDecision d = director.Step(0.1f, inRaid: true, isNight: false, isIndoor: false);
                Assert.That(d.ShouldPlay, Is.False, $"Played prematurely at {director.ElapsedRaidSeconds:0.00}s.");
            }

            // At 6.0s, first stinger is permitted.
            AmbientStingerDecision first = director.Step(0.1f, inRaid: true, isNight: false, isIndoor: false);
            Assert.That(first.ShouldPlay, Is.True);

            // Leaving and re-entering raid resets full grace delay.
            Assert.That(director.Step(1.0f, inRaid: false, isNight: false, isIndoor: false).ShouldPlay, Is.False);
            for (int i = 0; i < 59; i++)
            {
                Assert.That(director.Step(0.1f, inRaid: true, isNight: false, isIndoor: false).ShouldPlay, Is.False);
            }
            Assert.That(director.Step(0.1f, inRaid: true, isNight: false, isIndoor: false).ShouldPlay, Is.True);
        }

        [Test]
        public void AmbientSoundscapeDirector_UsesOrganicIntervalsDayNightPoolsNoRepeatIndoorFilterAndDeterminism()
        {
            var cfg = AmbientSoundscapeConfig.CreateDefault();
            var dirA = new AmbientSoundscapeDirector(1337u, cfg);
            var dirB = new AmbientSoundscapeDirector(1337u, cfg);

            var dayCats = new HashSet<AmbientStingerCategory>();
            var nightCats = new HashSet<AmbientStingerCategory>();

            AmbientStingerCategory prevCat = AmbientStingerCategory.None;
            int prevVar = -1;
            float elapsedSinceLast = 0f;
            int stingerCount = 0;

            for (int step = 0; step < 3000; step++)
            {
                bool isNight = step >= 1500;
                bool isIndoor = (step % 4) == 0;

                AmbientStingerDecision dA = dirA.Step(0.5f, inRaid: true, isNight: isNight, isIndoor: isIndoor);
                AmbientStingerDecision dB = dirB.Step(0.5f, inRaid: true, isNight: isNight, isIndoor: isIndoor);

                Assert.That(dA.ShouldPlay, Is.EqualTo(dB.ShouldPlay));
                Assert.That(dA.Category, Is.EqualTo(dB.Category));
                Assert.That(dA.VariantIndex, Is.EqualTo(dB.VariantIndex));
                Assert.That(dA.BaseVolume, Is.EqualTo(dB.BaseVolume).Within(0.0001f));
                Assert.That(dA.Pitch, Is.EqualTo(dB.Pitch).Within(0.0001f));
                Assert.That(dA.LowPassCutoffHz, Is.EqualTo(dB.LowPassCutoffHz).Within(0.01f));

                elapsedSinceLast += 0.5f;
                if (!dA.ShouldPlay)
                {
                    continue;
                }

                if (stingerCount == 0)
                {
                    Assert.That(dirA.ElapsedRaidSeconds, Is.GreaterThanOrEqualTo(cfg.InitialGraceDelaySeconds - 0.001f));
                }
                else
                {
                    Assert.That(elapsedSinceLast, Is.InRange(cfg.MinIntervalSeconds - 0.001f, cfg.MaxIntervalSeconds + 0.501f));
                    Assert.That(
                        dA.Category != prevCat || dA.VariantIndex != prevVar,
                        Is.True,
                        $"Repeated ({dA.Category}, {dA.VariantIndex}) consecutively.");
                }

                if (isNight)
                {
                    Assert.That(
                        dA.Category,
                        Is.AnyOf(
                            AmbientStingerCategory.NightGateCreak,
                            AmbientStingerCategory.NightDistantThud,
                            AmbientStingerCategory.NightDraftHush));
                    nightCats.Add(dA.Category);
                }
                else
                {
                    Assert.That(
                        dA.Category,
                        Is.AnyOf(
                            AmbientStingerCategory.DayGustFoliage,
                            AmbientStingerCategory.DayMetalRattle,
                            AmbientStingerCategory.DayBranchCreak));
                    dayCats.Add(dA.Category);
                }

                float expectedVol = cfg.BaseVolume * (isIndoor ? 0.45f : 1.0f);
                float expectedCutoff = isIndoor ? 1600f : 22000f;
                Assert.That(dA.BaseVolume, Is.EqualTo(expectedVol).Within(0.0001f));
                Assert.That(dA.LowPassCutoffHz, Is.EqualTo(expectedCutoff).Within(0.01f));

                prevCat = dA.Category;
                prevVar = dA.VariantIndex;
                elapsedSinceLast = 0f;
                stingerCount++;
            }

            Assert.That(dayCats.Count, Is.EqualTo(3));
            Assert.That(nightCats.Count, Is.EqualTo(3));
            Assert.That(AmbientSoundscapeDirector.ResolveIndoorVolumeScale(true), Is.EqualTo(0.45f).Within(0.0001f));
            Assert.That(AmbientSoundscapeDirector.ResolveIndoorVolumeScale(false), Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(AmbientSoundscapeDirector.ResolveTargetLowPassCutoffHz(true), Is.EqualTo(1600f).Within(0.01f));
            Assert.That(AmbientSoundscapeDirector.ResolveTargetLowPassCutoffHz(false), Is.EqualTo(22000f).Within(0.01f));
        }

        [Test]
        public void SurvivalFoleyDirector_HeartbeatScalesAndSilencesOnHealAndDeath()
        {
            var director = new SurvivalFoleyDirector(777u);

            // Above threshold -> silent
            SurvivalFoleyFrameEvents healthy = director.Step(0.5f, true, 0.50f, 1f, false, false, null, 0f, 0f);
            Assert.That(healthy.PlayHeartbeat, Is.False);
            Assert.That(healthy.PlayHeavyBreath, Is.False);

            // At 35% threshold -> immediate heartbeat with 0.95s interval and ~0.34 volume
            SurvivalFoleyFrameEvents beat1 = director.Step(0.016f, true, 0.35f, 1f, false, false, null, 0f, 0f);
            Assert.That(beat1.PlayHeartbeat, Is.True);
            Assert.That(beat1.HeartbeatVolume, Is.EqualTo(0.34f).Within(0.01f));

            Assert.That(director.Step(0.90f, true, 0.35f, 1f, false, false, null, 0f, 0f).PlayHeartbeat, Is.False);
            SurvivalFoleyFrameEvents beat2 = director.Step(0.06f, true, 0.35f, 1f, false, false, null, 0f, 0f);
            Assert.That(beat2.PlayHeartbeat, Is.True);
            Assert.That(beat2.HeartbeatVariantIndex, Is.Not.EqualTo(beat1.HeartbeatVariantIndex));

            // Drop to critical 15% HP -> faster 0.55s interval and ~0.70 volume
            Assert.That(director.Step(0.50f, true, 0.15f, 1f, false, false, null, 0f, 0f).PlayHeartbeat, Is.False);
            SurvivalFoleyFrameEvents critBeat = director.Step(0.06f, true, 0.15f, 1f, false, false, null, 0f, 0f);
            Assert.That(critBeat.PlayHeartbeat, Is.True);
            Assert.That(critBeat.HeartbeatVolume, Is.EqualTo(0.70f).Within(0.01f));

            // Heal above 35% -> stops immediately
            SurvivalFoleyFrameEvents healed = director.Step(0.5f, true, 0.36f, 1f, false, false, null, 0f, 0f);
            Assert.That(healed.PlayHeartbeat, Is.False);
            Assert.That(healed.PlayHeavyBreath, Is.False);

            // Low HP then death -> immediately silent
            Assert.That(director.Step(0.016f, true, 0.10f, 1f, false, false, null, 0f, 0f).PlayHeartbeat, Is.True);
            SurvivalFoleyFrameEvents dead = director.Step(0.6f, false, 0.0f, 0f, false, false, null, 0f, 0f);
            Assert.That(dead.PlayHeartbeat, Is.False);
            Assert.That(dead.PlayHeavyBreath, Is.False);
        }

        [Test]
        public void SurvivalFoleyDirector_HeavyBreathTriggersOnSprintExhaustionWithHysteresis()
        {
            var director = new SurvivalFoleyDirector(909u);

            // Walking with low stamina without prior sprint does not trigger exhaustion breathing.
            SurvivalFoleyFrameEvents walkLow = director.Step(0.5f, true, 1.0f, 0.05f, false, false, null, 0f, 0f);
            Assert.That(director.IsStaminaExhausted, Is.False);
            Assert.That(walkLow.PlayHeavyBreath, Is.False);

            // Sprint below 12% triggers exhaustion and heavy breathing.
            SurvivalFoleyFrameEvents sprintExhaust = director.Step(0.1f, true, 1.0f, 0.11f, true, false, null, 0f, 0f);
            Assert.That(director.IsStaminaExhausted, Is.True);
            Assert.That(sprintExhaust.PlayHeavyBreath, Is.True);

            // Stops sprinting, recovers to 20% (< 25%) -> stays exhausted.
            director.Step(2.5f, true, 1.0f, 0.20f, false, false, null, 0f, 0f);
            Assert.That(director.IsStaminaExhausted, Is.True);

            // Recovers to 25% -> clears exhaustion and heavy breathing stops immediately.
            SurvivalFoleyFrameEvents recovered = director.Step(2.5f, true, 1.0f, 0.25f, false, false, null, 0f, 0f);
            Assert.That(director.IsStaminaExhausted, Is.False);
            Assert.That(recovered.PlayHeavyBreath, Is.False);
        }

        [Test]
        public void SurvivalFoleyDirector_ItemUseFoleyCoversAllFiveKindsStagesCancelAndDeath()
        {
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("med_bandage"), Is.EqualTo(ItemUseFoleyKind.Bandage));
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("loot_med_kit"), Is.EqualTo(ItemUseFoleyKind.Medkit));
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("med_antidote"), Is.EqualTo(ItemUseFoleyKind.Antidote));
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("loot_canned_food"), Is.EqualTo(ItemUseFoleyKind.Food));
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("loot_water_bottle"), Is.EqualTo(ItemUseFoleyKind.Drink));
            Assert.That(SurvivalFoleyDirector.ResolveItemUseKind("unknown_item"), Is.EqualTo(ItemUseFoleyKind.None));

            var director = new SurvivalFoleyDirector(2026u);

            // Long item (loot_med_kit, 3.0s): Start -> Mid -> Complete
            SurvivalFoleyFrameEvents medStart = director.Step(0.05f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.05f);
            Assert.That(medStart.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(medStart.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Medkit));

            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.40f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.None));

            SurvivalFoleyFrameEvents medMid = director.Step(0.5f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.50f);
            Assert.That(medMid.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Mid));
            Assert.That(medMid.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Medkit));

            // Mid fires only once per use.
            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.75f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.None));

            SurvivalFoleyFrameEvents medComplete = director.Step(0.5f, true, 1f, 1f, false, false, null, 0f, 0f, itemUseCompletedThisFrame: true);
            Assert.That(medComplete.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Complete));
            Assert.That(medComplete.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Medkit));
            Assert.That(medComplete.StopItemUseAudio, Is.False);

            // Long item (loot_canned_food, 2.2s): Mid fires at 50%, completion via progress fallback >= 0.92.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "loot_canned_food", 2.2f, 0.10f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "loot_canned_food", 2.2f, 0.55f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Mid));
            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "loot_canned_food", 2.2f, 0.95f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.None));
            SurvivalFoleyFrameEvents foodDone = director.Step(0.05f, true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(foodDone.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Complete));
            Assert.That(foodDone.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Food));

            // Short items (< 2.0s): no Mid cue.
            string[] shortItems = { "med_bandage", "med_antidote", "loot_water_bottle" };
            float[] shortDurations = { 1.8f, 1.2f, 1.8f };
            for (int i = 0; i < shortItems.Length; i++)
            {
                Assert.That(
                    director.Step(0.05f, true, 1f, 1f, false, true, shortItems[i], shortDurations[i], 0.1f).ItemUseStage,
                    Is.EqualTo(ItemUseFoleyStage.Start));
                Assert.That(
                    director.Step(0.5f, true, 1f, 1f, false, true, shortItems[i], shortDurations[i], 0.6f).ItemUseStage,
                    Is.EqualTo(ItemUseFoleyStage.None));
                Assert.That(
                    director.Step(0.5f, true, 1f, 1f, false, false, null, 0f, 0f, itemUseCompletedThisFrame: true).ItemUseStage,
                    Is.EqualTo(ItemUseFoleyStage.Complete));
            }

            // Cancel mid-use stops item audio.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "med_bandage", 1.8f, 0.25f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            SurvivalFoleyFrameEvents cancelled = director.Step(0.05f, true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(cancelled.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Cancel));
            Assert.That(cancelled.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Bandage));
            Assert.That(cancelled.StopItemUseAudio, Is.True);

            // Death during item use emits Cancel + StopItemUseAudio.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "loot_water_bottle", 1.8f, 0.30f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            SurvivalFoleyFrameEvents deathCancel = director.Step(0.05f, false, 0f, 0f, false, true, "loot_water_bottle", 1.8f, 0.35f);
            Assert.That(deathCancel.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Cancel));
            Assert.That(deathCancel.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Drink));
            Assert.That(deathCancel.StopItemUseAudio, Is.True);

            // Item switch mid-use cleanly restarts with Start + StopItemUseAudio for the old clip.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "med_bandage", 1.8f, 0.20f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            SurvivalFoleyFrameEvents switched = director.Step(0.05f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.05f);
            Assert.That(switched.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(switched.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Medkit));
            Assert.That(switched.StopItemUseAudio, Is.True);
        }

        [Test]
        public void SurvivalFoleyDirector_CancelItemUseAtHighProgress_SuppressesBogusComplete_AndExplicitCompletedFlagWorksBelowFallback()
        {
            var director = new SurvivalFoleyDirector(4242u);

            // (a) Cancel at high progress (0.96 >= 0.92 fallback) must never emit a bogus Complete cue next step.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.05f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.96f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Mid));
            Assert.That(director.IsItemUseActive, Is.True);

            director.CancelItemUse();
            Assert.That(director.IsItemUseActive, Is.False);

            SurvivalFoleyFrameEvents afterCancel = director.Step(
                0.05f,
                true,
                1f,
                1f,
                false,
                isUsingItem: false,
                usingItemId: null,
                useDurationSeconds: 0f,
                useProgress01: 0.96f,
                itemUseCompletedThisFrame: false);
            Assert.That(afterCancel.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.None));
            Assert.That(afterCancel.StopItemUseAudio, Is.False);

            // (b) Explicit itemUseCompletedThisFrame=true below fallback (0.80 < 0.92) still emits Complete cleanly.
            Assert.That(
                director.Step(0.05f, true, 1f, 1f, false, true, "med_bandage", 1.8f, 0.05f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(
                director.Step(0.5f, true, 1f, 1f, false, true, "med_bandage", 1.8f, 0.80f).ItemUseStage,
                Is.EqualTo(ItemUseFoleyStage.None));

            SurvivalFoleyFrameEvents completed = director.Step(
                0.05f,
                true,
                1f,
                1f,
                false,
                isUsingItem: false,
                usingItemId: null,
                useDurationSeconds: 0f,
                useProgress01: 0.80f,
                itemUseCompletedThisFrame: true);
            Assert.That(completed.ItemUseStage, Is.EqualTo(ItemUseFoleyStage.Complete));
            Assert.That(completed.ItemUseKind, Is.EqualTo(ItemUseFoleyKind.Bandage));
            Assert.That(completed.StopItemUseAudio, Is.False);
        }

        [Test]
        public void AmbientSoundscapeDirector_ResolvesAllSixSectorProfilesCaseInsensitively()
        {
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile(null), Is.EqualTo(AmbientSectorProfile.Generic));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile(string.Empty), Is.EqualTo(AmbientSectorProfile.Generic));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("   "), Is.EqualTo(AmbientSectorProfile.Generic));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Hub_Bunker"), Is.EqualTo(AmbientSectorProfile.Generic));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("UnknownScene"), Is.EqualTo(AmbientSectorProfile.Generic));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map01_Lindenstrasse"), Is.EqualTo(AmbientSectorProfile.Lindenstrasse));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("map01"), Is.EqualTo(AmbientSectorProfile.Lindenstrasse));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("lindenstrasse"), Is.EqualTo(AmbientSectorProfile.Lindenstrasse));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("SECTOR_01"), Is.EqualTo(AmbientSectorProfile.Lindenstrasse));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map02_Altstadt"), Is.EqualTo(AmbientSectorProfile.Altstadt));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("MAP02"), Is.EqualTo(AmbientSectorProfile.Altstadt));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("altstadt"), Is.EqualTo(AmbientSectorProfile.Altstadt));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("sector_02"), Is.EqualTo(AmbientSectorProfile.Altstadt));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map03_Klaerwerk"), Is.EqualTo(AmbientSectorProfile.Klaerwerk));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("map03"), Is.EqualTo(AmbientSectorProfile.Klaerwerk));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("KLAERWERK"), Is.EqualTo(AmbientSectorProfile.Klaerwerk));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Sector_03"), Is.EqualTo(AmbientSectorProfile.Klaerwerk));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map04_Klinik"), Is.EqualTo(AmbientSectorProfile.Klinik));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("map04"), Is.EqualTo(AmbientSectorProfile.Klinik));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("klinik"), Is.EqualTo(AmbientSectorProfile.Klinik));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("SECTOR_04"), Is.EqualTo(AmbientSectorProfile.Klinik));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map05_Bahnhof"), Is.EqualTo(AmbientSectorProfile.Bahnhof));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("MAP05"), Is.EqualTo(AmbientSectorProfile.Bahnhof));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("bahnhof"), Is.EqualTo(AmbientSectorProfile.Bahnhof));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("sector_05"), Is.EqualTo(AmbientSectorProfile.Bahnhof));

            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Map06_Chemiepark"), Is.EqualTo(AmbientSectorProfile.Chemiepark));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("map06"), Is.EqualTo(AmbientSectorProfile.Chemiepark));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("chemiepark"), Is.EqualTo(AmbientSectorProfile.Chemiepark));
            Assert.That(AmbientSoundscapeDirector.ResolveSectorProfile("Sector_06"), Is.EqualTo(AmbientSectorProfile.Chemiepark));
        }

        [Test]
        public void AmbientSoundscapeDirector_StepBedEnforcesGraceDelayRetriggerIndoorAttenuationAndReset()
        {
            var shortCfg = new AmbientSoundscapeConfig
            {
                InitialGraceDelaySeconds = 1.5f
            };
            var director = new AmbientSoundscapeDirector(5150u, shortCfg);

            Assert.That(director.Config.InitialGraceDelaySeconds, Is.EqualTo(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds).Within(0.0001f));
            Assert.That(director.Config.BedBaseVolume, Is.EqualTo(0.24f).Within(0.0001f));
            Assert.That(director.Config.BedRetriggerIntervalSeconds, Is.EqualTo(7.2f).Within(0.0001f));
            Assert.That(director.Config.SectorStingerProbability, Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(director.Config.SectorStingerCount, Is.EqualTo(3));

            // Outside raid: stays silent and resets timer.
            for (int i = 0; i < 15; i++)
            {
                AmbientBedDecision outside = director.StepBed(1.0f, inRaid: false, isIndoor: false);
                Assert.That(outside.ShouldTrigger, Is.False);
            }
            Assert.That(director.BedElapsedRaidSeconds, Is.EqualTo(0f).Within(0.0001f));

            // Inside raid: silent for first 5.9s (< 6.0s grace delay).
            for (int i = 0; i < 59; i++)
            {
                AmbientBedDecision early = director.StepBed(0.1f, inRaid: true, isIndoor: false);
                Assert.That(early.ShouldTrigger, Is.False, $"Bed triggered prematurely at {director.BedElapsedRaidSeconds:0.00}s.");
            }

            // At 6.0s: first outdoor bed triggers.
            AmbientBedDecision first = director.StepBed(0.1f, inRaid: true, isIndoor: false);
            Assert.That(first.ShouldTrigger, Is.True);
            Assert.That(first.BaseVolume, Is.EqualTo(0.24f).Within(0.0001f));
            Assert.That(first.LowPassCutoffHz, Is.EqualTo(22000f).Within(0.01f));

            // Retrigger strictly after 7.2s interval; indoor applies 0.45x / 1600 Hz.
            for (int i = 0; i < 71; i++)
            {
                AmbientBedDecision wait = director.StepBed(0.1f, inRaid: true, isIndoor: true);
                Assert.That(wait.ShouldTrigger, Is.False, $"Bed retriggered early on step {i}.");
            }

            AmbientBedDecision secondIndoor = director.StepBed(0.1f, inRaid: true, isIndoor: true);
            Assert.That(secondIndoor.ShouldTrigger, Is.True);
            Assert.That(secondIndoor.BaseVolume, Is.EqualTo(0.24f * 0.45f).Within(0.0001f));
            Assert.That(secondIndoor.LowPassCutoffHz, Is.EqualTo(1600f).Within(0.01f));

            // Leaving raid resets immediately and enforces full grace delay on re-entry.
            Assert.That(director.StepBed(0.5f, inRaid: false, isIndoor: false).ShouldTrigger, Is.False);
            Assert.That(director.BedElapsedRaidSeconds, Is.EqualTo(0f).Within(0.0001f));

            for (int i = 0; i < 59; i++)
            {
                Assert.That(director.StepBed(0.1f, inRaid: true, isIndoor: false).ShouldTrigger, Is.False);
            }
            Assert.That(director.StepBed(0.1f, inRaid: true, isIndoor: false).ShouldTrigger, Is.True);
        }

        [Test]
        public void AmbientSoundscapeDirector_SectorStingerSelectionIsDeterministicAndAvoidsImmediateRepeats()
        {
            var dirA = new AmbientSoundscapeDirector(8888u);
            var dirB = new AmbientSoundscapeDirector(8888u);

            Assert.That(dirA.RollUseSectorStinger(AmbientSectorProfile.Generic), Is.False);

            int sectorHits = 0;
            int prevVariant = -1;
            var seenVariants = new HashSet<int>();

            for (int i = 0; i < 400; i++)
            {
                bool useA = dirA.RollUseSectorStinger(AmbientSectorProfile.Klinik);
                bool useB = dirB.RollUseSectorStinger(AmbientSectorProfile.Klinik);
                Assert.That(useA, Is.EqualTo(useB));
                if (useA)
                {
                    sectorHits++;
                }

                int varA = dirA.PickSectorStingerVariant(AmbientSectorProfile.Klinik);
                int varB = dirB.PickSectorStingerVariant(AmbientSectorProfile.Klinik);
                Assert.That(varA, Is.EqualTo(varB));
                Assert.That(varA, Is.InRange(0, 2));
                if (prevVariant >= 0)
                {
                    Assert.That(varA, Is.Not.EqualTo(prevVariant), "Sector stinger variant repeated consecutively.");
                }

                prevVariant = varA;
                seenVariants.Add(varA);
            }

            Assert.That(seenVariants.Count, Is.EqualTo(3));
            Assert.That(sectorHits, Is.InRange(200, 320), $"Expected ~65% sector stinger rate over 400 draws, got {sectorHits}.");

            var alwaysGeneric = new AmbientSoundscapeDirector(1u, new AmbientSoundscapeConfig { SectorStingerProbability = 0f });
            Assert.That(alwaysGeneric.RollUseSectorStinger(AmbientSectorProfile.Bahnhof), Is.False);

            var alwaysSector = new AmbientSoundscapeDirector(1u, new AmbientSoundscapeConfig { SectorStingerProbability = 1f });
            Assert.That(alwaysSector.RollUseSectorStinger(AmbientSectorProfile.Bahnhof), Is.True);
        }

        [Test]
        public void CombatAudioMixingRules_GunshotsAlwaysOutweighFirearmImpactsAndKillConfirm()
        {
            string[] weaponIds =
            {
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_shotgun_12g",
                "gun_sniper_308"
            };

            float fleshVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Flesh, CombatHitZone.Body, isMelee: false, isKill: false);
            float headVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Flesh, CombatHitZone.Head, isMelee: false, isKill: false);
            float headKillVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Flesh, CombatHitZone.Head, isMelee: false, isKill: true);
            float metalVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Metal, CombatHitZone.Body, isMelee: false, isKill: false);
            float woodVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Wood, CombatHitZone.Body, isMelee: false, isKill: false);
            float concreteVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.ConcreteAsphalt, CombatHitZone.Body, isMelee: false, isKill: false);
            float dirtVol = CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.DirtFoliage, CombatHitZone.Body, isMelee: false, isKill: false);
            float maxImpactVol = System.Math.Max(
                CombatAudioMixingRules.KillConfirmVolume,
                System.Math.Max(
                    System.Math.Max(fleshVol, System.Math.Max(headVol, headKillVol)),
                    System.Math.Max(System.Math.Max(metalVol, woodVol), System.Math.Max(concreteVol, dirtVol))));

            for (int i = 0; i < weaponIds.Length; i++)
            {
                string id = weaponIds[i];
                float loud = CombatAudioMixingRules.ResolveFirearmShotVolume(id, isSuppressed: false);
                float suppressed = CombatAudioMixingRules.ResolveFirearmShotVolume(id, isSuppressed: true);

                Assert.That(suppressed, Is.LessThan(loud), $"{id} suppressed volume must remain below unsuppressed volume.");
                Assert.That(suppressed, Is.GreaterThan(maxImpactVol), $"{id} suppressed shot must sit cleanly above every firearm impact and kill-confirm cue.");
                Assert.That(loud, Is.InRange(0.70f, 1.00f), $"{id} unsuppressed shot volume out of expected range.");

                CombatAudioMixingRules.ResolveFirearmSuppressedPitchRange(id, out float minPitch, out float maxPitch);
                Assert.That(minPitch, Is.GreaterThan(0.5f));
                Assert.That(maxPitch, Is.GreaterThanOrEqualTo(minPitch));
            }

            // Melee impacts preserve full tactile punch.
            Assert.That(CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Flesh, CombatHitZone.Body, isMelee: true, isKill: false), Is.EqualTo(0.58f).Within(0.0001f));
            Assert.That(CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Flesh, CombatHitZone.Head, isMelee: true, isKill: true), Is.EqualTo(0.88f).Within(0.0001f));
            Assert.That(CombatAudioMixingRules.ResolveCombatImpactVolume(CombatSurfaceType.Metal, CombatHitZone.Body, isMelee: true, isKill: false), Is.EqualTo(0.62f).Within(0.0001f));
        }

        [Test]
        public void CombatAudioMixingRules_ComputeLeadingSilenceOffset_TrimsDelayedOnsetSafely()
        {
            const int sr = 44100;
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(null, 1, sr), Is.EqualTo(0f));
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(new float[0], 1, sr), Is.EqualTo(0f));
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(new float[sr], 0, sr), Is.EqualTo(0f));
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(new float[sr], 1, 0), Is.EqualTo(0f));

            // All-silent buffer -> 0
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(new float[sr / 2], 1, sr), Is.EqualTo(0f));

            // Mimics ZSE_GunshotSuppressed.wav: 117.5ms near-silence, then 0.5 peak transient.
            float[] delayed = new float[sr / 2];
            int onsetSample = (int)(sr * 0.1175f);
            for (int i = 0; i < onsetSample; i++)
            {
                delayed[i] = 0.003f;
            }
            delayed[onsetSample] = 0.50f;
            delayed[onsetSample + 1] = float.NaN; // non-finite sample ignored safely

            float offset = CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(delayed, 1, sr);
            Assert.That(offset, Is.EqualTo(0.1135f).Within(0.001f));

            // Stereo interleaved buffer with onset at 50ms on right channel only.
            float[] stereo = new float[sr]; // 0.5s stereo = sr/2 frames
            int stereoOnsetFrame = (int)(sr * 0.050f);
            stereo[(stereoOnsetFrame * 2) + 1] = 0.80f;
            float stereoOffset = CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(stereo, 2, sr);
            Assert.That(stereoOffset, Is.EqualTo(0.046f).Within(0.001f));

            // Very long silence is clamped to maxTrimSeconds (0.160s).
            float[] longDelay = new float[sr];
            longDelay[(int)(sr * 0.40f)] = 0.70f;
            Assert.That(
                CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(longDelay, 1, sr),
                Is.EqualTo(CombatAudioMixingRules.DefaultMaxOnsetTrimSeconds).Within(0.001f));

            // Already-tight buffer returns 0.
            float[] tight = new float[sr / 4];
            tight[10] = 0.8f;
            Assert.That(CombatAudioMixingRules.ComputeLeadingSilenceOffsetSeconds(tight, 1, sr), Is.EqualTo(0f));
        }
    }
}
