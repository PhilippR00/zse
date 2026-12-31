using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class OvernightQaFuzzAndStressTests
    {
        [Test]
        public void Fuzz_InventoryGrid2D_And_ListMode_ConserveItemsAndNeverThrow()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            string[] itemPool =
            {
                "ammo_9mm", "ammo_556", "ammo_308", "med_bandage", "med_medkit",
                "med_antidote", "food_ration", "water_bottle", "loot_scrap_metal",
                "loot_electronics", "gun_pistol_9mm", "mod_suppressor"
            };

            for (int seed = 1001; seed <= 1040; seed++)
            {
                var rng = new Random(seed);
                InventoryGrid gridA = (seed % 2 == 0) ? new InventoryGrid(6, 5) : InventoryGrid.CreateUnlimitedList();
                InventoryGrid gridB = (seed % 3 == 0) ? new InventoryGrid(4, 4) : InventoryGrid.CreateFixedEntryList(3);

                var expectedCounts = new Dictionary<string, int>(StringComparer.Ordinal);

                void TrackDelta(string id, int delta)
                {
                    expectedCounts.TryGetValue(id, out int cur);
                    expectedCounts[id] = cur + delta;
                }

                for (int step = 0; step < 150; step++)
                {
                    int op = rng.Next(6);
                    if (op == 0)
                    {
                        string id = itemPool[rng.Next(itemPool.Length)];
                        int qty = rng.Next(1, 15);
                        InventoryGrid target = rng.Next(2) == 0 ? gridA : gridB;
                        if (target.TryAutoAdd(id, qty, iCfg))
                        {
                            TrackDelta(id, qty);
                        }
                    }
                    else if (op == 1 && gridA.Placements.Count > 0)
                    {
                        GridItemPlacement p = gridA.Placements[rng.Next(gridA.Placements.Count)];
                        int tx = rng.Next(gridA.Width);
                        int ty = rng.Next(gridA.Height);
                        gridA.TryMove(p.InstanceId, tx, ty, rng.Next(2) == 0, iCfg);
                    }
                    else if (op == 2 && gridA.Placements.Count > 0)
                    {
                        GridItemPlacement p = gridA.Placements[rng.Next(gridA.Placements.Count)];
                        if (p.Quantity > 1)
                        {
                            int splitQty = rng.Next(1, p.Quantity);
                            gridA.TrySplitStack(p.InstanceId, iCfg, out _, explicitSplitQuantity: splitQty);
                        }
                    }
                    else if (op == 3 && gridA.Placements.Count > 0)
                    {
                        GridItemPlacement p = gridA.Placements[rng.Next(gridA.Placements.Count)];
                        bool useExplicitCell = !gridB.IsListMode && rng.Next(2) == 0;
                        InventoryGrid.TryTransfer(
                            gridA,
                            p.InstanceId,
                            gridB,
                            iCfg,
                            useExplicitCell ? rng.Next(gridB.Width) : (int?)null,
                            useExplicitCell ? rng.Next(gridB.Height) : (int?)null,
                            rng.Next(2) == 0);
                    }
                    else if (op == 4 && gridB.Placements.Count > 0)
                    {
                        GridItemPlacement p = gridB.Placements[rng.Next(gridB.Placements.Count)];
                        InventoryGrid.TryTransfer(gridB, p.InstanceId, gridA, iCfg, null, null);
                    }
                    else if (op == 5 && gridA.Placements.Count > 0)
                    {
                        GridItemPlacement p = gridA.Placements[rng.Next(gridA.Placements.Count)];
                        int removeQty = rng.Next(1, p.Quantity + 1);
                        if (gridA.TryRemoveInstance(p.InstanceId, removeQty, out _))
                        {
                            TrackDelta(p.ItemId, -removeQty);
                        }
                    }

                    foreach (KeyValuePair<string, int> kv in expectedCounts)
                    {
                        int actual = gridA.GetCount(kv.Key) + gridB.GetCount(kv.Key);
                        Assert.That(actual, Is.EqualTo(kv.Value),
                            $"Seed {seed} step {step}: Item '{kv.Key}' count drift (expected {kv.Value}, actual {actual}).");
                    }

                    float wA = gridA.ComputeTotalWeightKg(iCfg);
                    float wB = gridB.ComputeTotalWeightKg(iCfg);
                    Assert.That(float.IsNaN(wA) || float.IsInfinity(wA) || wA < -1e-4f, Is.False);
                    Assert.That(float.IsNaN(wB) || float.IsInfinity(wB) || wB < -1e-4f, Is.False);
                }
            }
        }

        [Test]
        public void Fuzz_CoopParticipantLifecycle_DamageReviveExtractDisconnect_InvariantsHold()
        {
            CoopRaidConfig cfg = CoopRaidConfig.Default();
            var noise = new NoiseEventBus();

            for (int seed = 2001; seed <= 2030; seed++)
            {
                var rng = new Random(seed);
                var sys = new CoopRaidParticipantSystem(cfg);
                ulong[] ids = { 0UL, 1UL, 2UL, 3UL };
                for (int i = 0; i < ids.Length; i++)
                {
                    CoopRaidParticipantState reg = sys.RegisterOrUpdateParticipant(ids[i], $"P{i}");
                    reg?.ConfigureExtraction(ExtractionConfig.Default());
                }

                double simTime = 0.0;
                for (int step = 0; step < 80; step++)
                {
                    simTime += 0.5;
                    ulong target = ids[rng.Next(ids.Length)];
                    int action = rng.Next(6);
                    if (action == 0)
                    {
                        sys.ApplyDamage(target, (float)(rng.NextDouble() * 60.0), causesInfection: rng.Next(3) == 0, infectionRoll01: rng.NextDouble());
                    }
                    else if (action == 1)
                    {
                        ulong rescuer = ids[rng.Next(ids.Length)];
                        sys.TryStartOrHoldRevive(rescuer, target, 0.5, distanceMeters: (float)(rng.NextDouble() * 3.5));
                    }
                    else if (action == 2)
                    {
                        if (sys.TryGetParticipant(target, out CoopRaidParticipantState p) && p.LifeState == PlayerLifeState.Alive)
                        {
                            p.ExtractionState.Tick(0.8, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, simTime);
                        }
                    }
                    else if (action == 3)
                    {
                        sys.Tick(0.5);
                    }
                    else if (action == 4 && step > 25)
                    {
                        sys.MarkExtracted(target, isInfected: false);
                    }
                    else if (action == 5 && step > 40 && target != 0UL)
                    {
                        sys.RemoveOrDisconnectParticipant(target);
                    }

                    int aliveCount = 0;
                    int downedCount = 0;
                    for (int i = 0; i < sys.Participants.Count; i++)
                    {
                        CoopRaidParticipantState p = sys.Participants[i];
                        Assert.That(float.IsNaN(p.Health) || float.IsInfinity(p.Health) || p.Health < 0f, Is.False);
                        Assert.That(float.IsNaN(p.BleedoutRemainingSeconds) || p.BleedoutRemainingSeconds < 0f, Is.False);
                        if (p.LifeState == PlayerLifeState.Downed)
                        {
                            Assert.That(p.IsExtracting, Is.False, $"Seed {seed} step {step}: Downed participant {p.ClientId} still extracting!");
                            downedCount++;
                        }
                        else if (p.LifeState == PlayerLifeState.Alive)
                        {
                            aliveCount++;
                        }
                    }

                    if (aliveCount == 0)
                    {
                        Assert.That(downedCount, Is.EqualTo(0), $"Seed {seed} step {step}: Alive==0 but Downed=={downedCount} (missed squad wipe).");
                    }
                }
            }
        }

        [Test]
        public void Stress_SaveSerializer_MalformedAndEdgeCaseJson_NeverThrowsUnhandled()
        {
            string[] malformedPayloads =
            {
                "",
                "   ",
                "{",
                "{}",
                "null",
                "[]",
                "{\"profileId\":\"\"}",
                "{\"profileId\":\"p1\",\"credits\":-999999,\"xp\":-50,\"stash\":\"not_an_array\"}",
                "{\"profileId\":\"p1\",\"credits\":99999999999999999999999,\"schemaVersion\":-5}",
                "{\"profileId\":\"p1\",\"stash\":[{\"itemId\":null,\"quantity\":-10},{\"itemId\":\"med_bandage\",\"quantity\":0}]}",
                "{\"profileId\":\"p1\",\"loadoutBackpackPlacements\":[{\"itemId\":\"ammo_9mm\",\"quantity\":99999,\"x\":-5,\"y\":-5,\"attachments\":-1}]}"
            };

            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();

            for (int i = 0; i < malformedPayloads.Length; i++)
            {
                bool ok = ProfileSaveSerializer.TryDeserializeProfile(malformedPayloads[i], out ProfileSaveRecord rec, out _);
                if (ok && rec != null)
                {
                    var profile = new PlayerProfileState(iCfg);
                    Assert.DoesNotThrow(() => profile.RestoreFromSave(rec));
                    Assert.That(profile.Credits, Is.GreaterThanOrEqualTo(0));
                    Assert.That(profile.Xp, Is.GreaterThanOrEqualTo(0));
                    Assert.That(profile.RaidsCompleted, Is.GreaterThanOrEqualTo(0));
                }
            }
        }

        [Test]
        public void Fuzz_HubRaidLifecycle_AmmoAndModsNeverDuplicateAcrossSaveReload()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var noise = new NoiseEventBus();

            for (int seed = 3001; seed <= 3020; seed++)
            {
                var rng = new Random(seed);
                var session = new HubRaidSession(iCfg, weaponCatalog: wCat);
                session.Profile.AddToStash("gun_pistol_9mm", 1, WeaponAttachmentFlags.Suppressor);
                session.Profile.AddToStash("gun_carbine_556", 1, WeaponAttachmentFlags.Optic);
                session.Profile.AddToStash("ammo_9mm", 24);
                session.Profile.AddToStash("ammo_556", 30);
                session.Profile.AddToStash("med_antidote", 1);

                Assert.That(session.TrySelectWeaponInSlot(0, "gun_pistol_9mm").Succeeded, Is.True);
                Assert.That(session.TrySelectWeaponInSlot(1, "gun_carbine_556").Succeeded, Is.True);

                int initialSuppressors = CountItemAndBoundMod(session.Profile, "mod_suppressor", WeaponAttachmentFlags.Suppressor);
                int initialOptics = CountItemAndBoundMod(session.Profile, "mod_red_dot", WeaponAttachmentFlags.Optic);

                var sel = new LoadoutSelection(
                    takeSlot1: true, slot1WeaponId: "gun_pistol_9mm", slot1Attachments: WeaponAttachmentFlags.Suppressor,
                    takeSlot2: true, slot2WeaponId: "gun_carbine_556", slot2Attachments: WeaponAttachmentFlags.Optic,
                    ammoCount: 12, putAntidoteInSecureContainer: true, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);

                Assert.That(session.TryStartRaid(sel), Is.True);
                session.TryAddRaidLoot("ammo_556", 15);

                var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
                combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: wCat);

                for (int step = 0; step < 25; step++)
                {
                    int act = rng.Next(4);
                    if (act == 0)
                    {
                        combat.SwitchToLoadoutSlot(rng.Next(3));
                    }
                    else if (act == 1)
                    {
                        combat.TryAttack(SimVector3.Zero, noise);
                        if (!string.IsNullOrEmpty(combat.ActiveAmmoItemId))
                        {
                            session.CurrentRaid.SyncAmmoCount(combat.ActiveAmmoItemId, combat.GetTotalAmmoForCaliber(combat.ActiveAmmoItemId));
                        }
                    }
                    else if (act == 2)
                    {
                        if (session.CurrentRaid.TrySwapWeaponSlots(out _, wCat))
                        {
                            combat.SwapWeaponSlots(session.CurrentRaid, wCat, followActiveWeapon: rng.Next(2) == 0);
                        }
                    }
                    else
                    {
                        combat.Tick(0.25, isMoving: false, wantsSprint: false, SimVector3.Zero, noise);
                    }
                }

                session.CurrentRaid.SyncAmmoCount("ammo_9mm", combat.GetTotalAmmoForCaliber("ammo_9mm"));
                session.CurrentRaid.SyncAmmoCount("ammo_556", combat.GetTotalAmmoForCaliber("ammo_556"));

                bool survive = (seed % 2 == 0);
                if (survive)
                {
                    session.CompleteExtraction(isInfected: false, raidDurationSeconds: 120.0, kills: 0);
                }
                else
                {
                    session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 120.0, kills: 0);
                }

                var catalog = new ProfileCatalogState();
                ProfileSaveRecord created = catalog.CreateProfile("Fuzz_" + seed, iCfg, new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
                catalog.UpdateProfileFromSession(created.ProfileId, session, sel, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc));
                string json = ProfileSaveSerializer.SerializeProfile(catalog.FindById(created.ProfileId));
                Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord reloaded, out string err), Is.True, err);

                var restored = new PlayerProfileState(iCfg);
                restored.RestoreFromSave(reloaded);

                int finalSuppressors = CountItemAndBoundMod(restored, "mod_suppressor", WeaponAttachmentFlags.Suppressor);
                int finalOptics = CountItemAndBoundMod(restored, "mod_red_dot", WeaponAttachmentFlags.Optic);

                if (survive)
                {
                    Assert.That(finalSuppressors, Is.EqualTo(initialSuppressors), $"Seed {seed}: suppressor count drifted after extract + reload.");
                    Assert.That(finalOptics, Is.EqualTo(initialOptics), $"Seed {seed}: optic count drifted after extract + reload.");
                }
                else
                {
                    Assert.That(finalSuppressors, Is.LessThanOrEqualTo(initialSuppressors));
                    Assert.That(finalOptics, Is.LessThanOrEqualTo(initialOptics));
                    Assert.That(restored.Stash.GetCount("med_antidote"), Is.GreaterThanOrEqualTo(1), $"Seed {seed}: secure container antidote must survive death!");
                }
            }
        }

        private static int CountItemAndBoundMod(PlayerProfileState profile, string modItemId, WeaponAttachmentFlags flag)
        {
            int count = profile.Stash.GetCount(modItemId)
                + profile.LoadoutBackpackGrid.GetCount(modItemId)
                + profile.LoadoutSecureGrid.GetCount(modItemId);

            void CountGridMods(InventoryGrid grid)
            {
                for (int i = 0; i < grid.Placements.Count; i++)
                {
                    if ((grid.Placements[i].Attachments & flag) != 0)
                    {
                        count += Math.Max(1, grid.Placements[i].Quantity);
                    }
                }
            }

            CountGridMods(profile.StashGrid);
            CountGridMods(profile.LoadoutBackpackGrid);
            CountGridMods(profile.LoadoutSecureGrid);
            return count;
        }
    }
}
