using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class WeaponOverhaulAndFireModeTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetRepoRoot()
        {
            return Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
        }

        private static string GetDataPath(string fileName)
        {
            return Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", fileName);
        }

        [Serializable]
        private sealed class VisualsWeaponDto
        {
            public string weaponId = "";
            public int assetVersion;
            public string slot = "";
            public string sourceFbxName = "";
            public string fpPrefabName = "";
            public string worldPrefabName = "";
            public string iconResourcePath = "";
            public string gripType = "";
            public int armoryRackPriority;
        }

        [Serializable]
        private sealed class VisualsRootDto
        {
            public string schemaVersion = "";
            public List<VisualsWeaponDto> weapons = new List<VisualsWeaponDto>();
        }

        [Test]
        public void DataFiles_All12WeaponsConsistentWithItemsTradersCraftingAndVisualsMirror()
        {
            WeaponCatalogConfig weaponsCfg = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            TraderCatalogConfig tradersCfg = TraderCatalogConfig.FromData(
                JsonSerializer.Deserialize<TraderCatalogConfigData>(File.ReadAllText(GetDataPath("traders.json")), JsonOptions));
            BunkerAndCraftingConfig craftingCfg = BunkerAndCraftingConfig.FromData(
                JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(File.ReadAllText(GetDataPath("bunker_and_crafting.json")), JsonOptions));

            Assert.That(weaponsCfg.Weapons.Count, Is.EqualTo(12));
            Assert.That(weaponsCfg.GetWeaponsBySlot(ActiveWeaponSlot.Melee).Count, Is.EqualTo(8));
            Assert.That(weaponsCfg.GetWeaponsBySlot(ActiveWeaponSlot.Firearm).Count, Is.EqualTo(4));
            Assert.That(itemsCfg.ItemsById.Count, Is.EqualTo(28));

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < weaponsCfg.Weapons.Count; i++)
            {
                WeaponDefinition w = weaponsCfg.Weapons[i];
                Assert.That(seenIds.Add(w.WeaponId), Is.True, $"Duplicate weapon ID '{w.WeaponId}'.");
                Assert.That(itemsCfg.TryGetItem(w.WeaponId, out ItemDefinition itemDef), Is.True, $"Missing item for '{w.WeaponId}'.");
                Assert.That(itemDef.DisplayName, Is.EqualTo(w.DisplayName), $"DisplayName mismatch for '{w.WeaponId}'.");
                Assert.That(itemDef.WeightKg, Is.EqualTo(w.WeightKg).Within(0.001f), $"Weight mismatch for '{w.WeaponId}'.");
                Assert.That(itemDef.MaxStack, Is.EqualTo(1));

                if (w.Slot == ActiveWeaponSlot.Melee)
                {
                    Assert.That(itemDef.Category, Is.EqualTo(ItemCategory.MeleeWeapon));
                    Assert.That(w.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.None));
                }
                else
                {
                    Assert.That(itemDef.Category, Is.EqualTo(ItemCategory.Firearm));
                    Assert.That(itemsCfg.TryGetItem(w.AmmoItemId, out ItemDefinition ammoDef), Is.True);
                    Assert.That(ammoDef.Category, Is.EqualTo(ItemCategory.Ammo));
                    Assert.That(w.SupportsFireMode(w.DefaultFireMode), Is.True);
                }
            }

            // Contradictory firearm descriptions fixed
            Assert.That(itemsCfg.ItemsById["gun_carbine_556"].Description, Does.Not.Contain("Halbautomatisch"));
            Assert.That(itemsCfg.ItemsById["gun_carbine_556"].Description, Does.Contain("Einzelschuss").And.Contain("Dauerfeuer"));
            Assert.That(itemsCfg.ItemsById["gun_smg_9mm"].Description, Does.Contain("3er-Salve").And.Contain("Vollauto"));
            Assert.That(itemsCfg.ItemsById["gun_pistol_9mm"].Description, Does.Contain("Einzelschuss"));
            Assert.That(itemsCfg.ItemsById["gun_shotgun_12g"].Description, Does.Contain("Einzelschuss"));
            Assert.That(craftingCfg.FindRecipe("craft_smg_9mm").Description, Does.Contain("3er-Salve").And.Contain("Vollauto"));

            // New trader offers exist and resolve to items
            TraderDefinition tech = tradersCfg.FindById("trader_tech");
            TraderDefinition qm = tradersCfg.FindById("trader_quartermaster");
            Assert.That(tech.FindOffer("tech_pipe_wrench")?.ItemId, Is.EqualTo("melee_pipe_wrench"));
            Assert.That(tech.FindOffer("tech_baseball_bat")?.ItemId, Is.EqualTo("melee_baseball_bat"));
            Assert.That(tech.FindOffer("tech_sledgehammer")?.ItemId, Is.EqualTo("melee_sledgehammer"));
            Assert.That(qm.FindOffer("qm_police_baton")?.ItemId, Is.EqualTo("melee_police_baton"));
            Assert.That(qm.FindOffer("qm_baseball_bat")?.ItemId, Is.EqualTo("melee_baseball_bat"));
            Assert.That(qm.FindOffer("qm_machete")?.ItemId, Is.EqualTo("melee_machete"));

            // New crafting recipes exist
            Assert.That(craftingCfg.FindRecipe("craft_machete")?.OutputItemId, Is.EqualTo("melee_machete"));
            Assert.That(craftingCfg.FindRecipe("craft_pipe_wrench")?.OutputItemId, Is.EqualTo("melee_pipe_wrench"));
            Assert.That(craftingCfg.FindRecipe("craft_sledgehammer")?.OutputItemId, Is.EqualTo("melee_sledgehammer"));

            // Byte-identical weapon_visuals.json mirror and all 12 weapons are assetVersion == 2
            string visualsDataPath = GetDataPath("weapon_visuals.json");
            string visualsResPath = Path.Combine(GetRepoRoot(), "Assets", "_Project", "Resources", "Weapons", "weapon_visuals.json");
            byte[] dataBytes = File.ReadAllBytes(visualsDataPath);
            byte[] resBytes = File.ReadAllBytes(visualsResPath);
            Assert.That(resBytes, Is.EqualTo(dataBytes), "Resources/Weapons/weapon_visuals.json must be byte-identical to Data/weapon_visuals.json.");

            VisualsRootDto visuals = JsonSerializer.Deserialize<VisualsRootDto>(File.ReadAllText(visualsDataPath), JsonOptions);
            Assert.That(visuals, Is.Not.Null);
            Assert.That(visuals.weapons.Count, Is.EqualTo(12));
            var visIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < visuals.weapons.Count; i++)
            {
                VisualsWeaponDto vw = visuals.weapons[i];
                Assert.That(visIds.Add(vw.weaponId), Is.True);
                Assert.That(vw.assetVersion, Is.EqualTo(2), $"Weapon '{vw.weaponId}' must stay assetVersion 2 so Viktor's FP arms remain visible.");
                Assert.That(weaponsCfg.TryGetWeapon(vw.weaponId, out WeaponDefinition wDef), Is.True);
                Assert.That(vw.slot, Is.EqualTo(wDef.Slot == ActiveWeaponSlot.Melee ? "Melee" : "Firearm"));
                if (vw.weaponId is "melee_police_baton" or "melee_machete" or "melee_pipe_wrench" or "melee_baseball_bat" or "melee_sledgehammer")
                {
                    Assert.That(vw.armoryRackPriority, Is.EqualTo(0));
                }
            }

            Assert.That(visIds, Is.EquivalentTo(seenIds));
        }

        [Test]
        public void DefaultConfigs_AreFullyConsistentWithJsonDataFiles()
        {
            WeaponCatalogConfig wJson = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));
            WeaponCatalogConfig wDef = WeaponCatalogConfig.Default();
            Assert.That(wDef.Weapons.Count, Is.EqualTo(wJson.Weapons.Count));
            Assert.That(wDef.Attachments.Count, Is.EqualTo(wJson.Attachments.Count));
            for (int i = 0; i < wJson.Weapons.Count; i++)
            {
                WeaponDefinition j = wJson.Weapons[i];
                Assert.That(wDef.TryGetWeapon(j.WeaponId, out WeaponDefinition d), Is.True, $"Missing default weapon '{j.WeaponId}'.");
                Assert.That(d.DisplayName, Is.EqualTo(j.DisplayName));
                Assert.That(d.Damage, Is.EqualTo(j.Damage));
                Assert.That(d.PelletCount, Is.EqualTo(j.PelletCount));
                Assert.That(d.RangeMeters, Is.EqualTo(j.RangeMeters).Within(0.0001f));
                Assert.That(d.CooldownSeconds, Is.EqualTo(j.CooldownSeconds).Within(0.0001f));
                Assert.That(d.MagazineCapacity, Is.EqualTo(j.MagazineCapacity));
                Assert.That(d.ReloadSeconds, Is.EqualTo(j.ReloadSeconds).Within(0.0001f));
                Assert.That(d.ArmStaminaCost, Is.EqualTo(j.ArmStaminaCost).Within(0.0001f));
                Assert.That(d.SpreadHipDegrees, Is.EqualTo(j.SpreadHipDegrees).Within(0.0001f));
                Assert.That(d.SpreadAdsDegrees, Is.EqualTo(j.SpreadAdsDegrees).Within(0.0001f));
                Assert.That(d.RecoilScale, Is.EqualTo(j.RecoilScale).Within(0.0001f));
                Assert.That(d.NoiseRadiusMeters, Is.EqualTo(j.NoiseRadiusMeters).Within(0.0001f));
                Assert.That(d.NoiseIntensity, Is.EqualTo(j.NoiseIntensity).Within(0.0001f));
                Assert.That(d.WeightKg, Is.EqualTo(j.WeightKg).Within(0.0001f));
                Assert.That(d.SupportedAttachments, Is.EqualTo(j.SupportedAttachments));
                Assert.That(d.MeleeArcMinDot, Is.EqualTo(j.MeleeArcMinDot).Within(0.0001f));
                Assert.That(d.MeleeMaxTargets, Is.EqualTo(j.MeleeMaxTargets));
                Assert.That(d.SupportedFireModeFlags, Is.EqualTo(j.SupportedFireModeFlags));
                Assert.That(d.DefaultFireMode, Is.EqualTo(j.DefaultFireMode));
                Assert.That(d.FullAutoCooldownSeconds, Is.EqualTo(j.FullAutoCooldownSeconds).Within(0.0001f));
                Assert.That(d.BurstCount, Is.EqualTo(j.BurstCount));
                Assert.That(d.BurstShotIntervalSeconds, Is.EqualTo(j.BurstShotIntervalSeconds).Within(0.0001f));
                Assert.That(d.BurstCooldownSeconds, Is.EqualTo(j.BurstCooldownSeconds).Within(0.0001f));
                Assert.That(d.FullAutoSpreadMultiplier, Is.EqualTo(j.FullAutoSpreadMultiplier).Within(0.0001f));
                Assert.That(d.FullAutoRecoilMultiplier, Is.EqualTo(j.FullAutoRecoilMultiplier).Within(0.0001f));
                Assert.That(d.SustainedBloomPerShotDegrees, Is.EqualTo(j.SustainedBloomPerShotDegrees).Within(0.0001f));
                Assert.That(d.MaxSustainedBloomDegrees, Is.EqualTo(j.MaxSustainedBloomDegrees).Within(0.0001f));
                Assert.That(d.BloomDecayPerSecondDegrees, Is.EqualTo(j.BloomDecayPerSecondDegrees).Within(0.0001f));
            }

            ItemsAndLoadoutsConfig iJson = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            ItemsAndLoadoutsConfig iDef = ItemsAndLoadoutsConfig.Default();
            Assert.That(iDef.ItemsById.Count, Is.EqualTo(iJson.ItemsById.Count));
            foreach (KeyValuePair<string, ItemDefinition> kv in iJson.ItemsById)
            {
                Assert.That(iDef.TryGetItem(kv.Key, out ItemDefinition d), Is.True, $"Missing default item '{kv.Key}'.");
                Assert.That(d.DisplayName, Is.EqualTo(kv.Value.DisplayName));
                Assert.That(d.Category, Is.EqualTo(kv.Value.Category));
                Assert.That(d.ValueCredits, Is.EqualTo(kv.Value.ValueCredits));
                Assert.That(d.MaxStack, Is.EqualTo(kv.Value.MaxStack));
                Assert.That(d.GridWidth, Is.EqualTo(kv.Value.GridWidth));
                Assert.That(d.GridHeight, Is.EqualTo(kv.Value.GridHeight));
                Assert.That(d.WeightKg, Is.EqualTo(kv.Value.WeightKg).Within(0.0001f));
                Assert.That(d.Description, Is.EqualTo(kv.Value.Description));
            }

            TraderCatalogConfig tJson = TraderCatalogConfig.FromData(
                JsonSerializer.Deserialize<TraderCatalogConfigData>(File.ReadAllText(GetDataPath("traders.json")), JsonOptions));
            TraderCatalogConfig tDef = TraderCatalogConfig.Default();
            Assert.That(tDef.Traders.Count, Is.EqualTo(tJson.Traders.Count));
            for (int t = 0; t < tJson.Traders.Count; t++)
            {
                TraderDefinition jt = tJson.Traders[t];
                TraderDefinition dt = tDef.FindById(jt.TraderId);
                Assert.That(dt, Is.Not.Null);
                Assert.That(dt.Specialty, Is.EqualTo(jt.Specialty));
                Assert.That(dt.Offers.Count, Is.EqualTo(jt.Offers.Count), $"Offer count mismatch for trader '{jt.TraderId}'.");
                for (int o = 0; o < jt.Offers.Count; o++)
                {
                    TraderOfferDefinition jo = jt.Offers[o];
                    TraderOfferDefinition doffer = dt.FindOffer(jo.OfferId);
                    Assert.That(doffer, Is.Not.Null, $"Missing default offer '{jo.OfferId}'.");
                    Assert.That(doffer.ItemId, Is.EqualTo(jo.ItemId));
                    Assert.That(doffer.BundleQuantity, Is.EqualTo(jo.BundleQuantity));
                    Assert.That(doffer.PriceCredits, Is.EqualTo(jo.PriceCredits));
                    Assert.That(doffer.RequiredRepLevel, Is.EqualTo(jo.RequiredRepLevel));
                }
                foreach (ItemDefinition item in iJson.ItemsById.Values)
                {
                    Assert.That(dt.PrefersItem(item), Is.EqualTo(jt.PrefersItem(item)),
                        $"PrefersItem mismatch for trader '{jt.TraderId}' item '{item.Id}'.");
                }
            }

            BunkerAndCraftingConfig bJson = BunkerAndCraftingConfig.FromData(
                JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(File.ReadAllText(GetDataPath("bunker_and_crafting.json")), JsonOptions));
            BunkerAndCraftingConfig bDef = BunkerAndCraftingConfig.Default();
            Assert.That(bDef.Recipes.Count, Is.EqualTo(bJson.Recipes.Count));
            for (int r = 0; r < bJson.Recipes.Count; r++)
            {
                CraftingRecipeDefinition jr = bJson.Recipes[r];
                CraftingRecipeDefinition dr = bDef.FindRecipe(jr.RecipeId);
                Assert.That(dr, Is.Not.Null, $"Missing default recipe '{jr.RecipeId}'.");
                Assert.That(dr.DisplayName, Is.EqualTo(jr.DisplayName));
                Assert.That(dr.Description, Is.EqualTo(jr.Description));
                Assert.That(dr.RequiredStation, Is.EqualTo(jr.RequiredStation));
                Assert.That(dr.RequiredStationLevel, Is.EqualTo(jr.RequiredStationLevel));
                Assert.That(dr.OutputItemId, Is.EqualTo(jr.OutputItemId));
                Assert.That(dr.OutputQuantity, Is.EqualTo(jr.OutputQuantity));
                Assert.That(dr.Ingredients, Is.EqualTo(jr.Ingredients));
            }
        }

        [Test]
        public void MeleeBalancing_MonotonicNoiseAndHtkAgainstEnemiesJson()
        {
            WeaponCatalogConfig weaponsCfg = WeaponCatalogConfig.Default();
            EnemiesConfig enemiesCfg = EnemiesConfig.FromData(
                JsonSerializer.Deserialize<EnemiesConfigData>(File.ReadAllText(GetDataPath("enemies.json")), JsonOptions));

            string[] orderedMeleeIds =
            {
                "melee_combat_knife",
                "melee_police_baton",
                "melee_machete",
                "melee_crowbar",
                "melee_pipe_wrench",
                "melee_baseball_bat",
                "melee_fire_axe",
                "melee_sledgehammer"
            };

            float prevNoiseRad = 0f;
            float prevNoiseInt = 0f;
            for (int i = 0; i < orderedMeleeIds.Length; i++)
            {
                Assert.That(weaponsCfg.TryGetWeapon(orderedMeleeIds[i], out WeaponDefinition w), Is.True);
                Assert.That(w.NoiseRadiusMeters, Is.GreaterThan(prevNoiseRad), $"NoiseRadius not strictly increasing at '{w.WeaponId}'.");
                Assert.That(w.NoiseIntensity, Is.GreaterThan(prevNoiseInt), $"NoiseIntensity not strictly increasing at '{w.WeaponId}'.");
                prevNoiseRad = w.NoiseRadiusMeters;
                prevNoiseInt = w.NoiseIntensity;
            }

            static int HitsToKill(int hp, int dmg) => (hp + dmg - 1) / dmg;

            int runnerHp = enemiesCfg.Runner.MaxHp;         // 55
            int raiderFHp = enemiesCfg.RaiderFirearm.MaxHp; // 85
            int walkerHp = enemiesCfg.Walker.MaxHp;         // 95
            int raiderMHp = enemiesCfg.RaiderMelee.MaxHp;   // 95

            Assert.That(weaponsCfg.TryGetWeapon("melee_combat_knife", out WeaponDefinition knife), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_police_baton", out WeaponDefinition baton), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_machete", out WeaponDefinition machete), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_crowbar", out WeaponDefinition crowbar), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_pipe_wrench", out WeaponDefinition wrench), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_baseball_bat", out WeaponDefinition bat), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_fire_axe", out WeaponDefinition axe), Is.True);
            Assert.That(weaponsCfg.TryGetWeapon("melee_sledgehammer", out WeaponDefinition sledge), Is.True);

            Assert.That(HitsToKill(runnerHp, knife.Damage), Is.EqualTo(3));
            Assert.That(HitsToKill(runnerHp, baton.Damage), Is.EqualTo(3));
            Assert.That(HitsToKill(runnerHp, machete.Damage), Is.EqualTo(2));
            Assert.That(HitsToKill(runnerHp, crowbar.Damage), Is.EqualTo(2));
            Assert.That(HitsToKill(runnerHp, axe.Damage), Is.EqualTo(1));
            Assert.That(HitsToKill(runnerHp, sledge.Damage), Is.EqualTo(1));

            Assert.That(HitsToKill(raiderFHp, wrench.Damage), Is.EqualTo(2));
            Assert.That(HitsToKill(raiderFHp, sledge.Damage), Is.EqualTo(1));

            Assert.That(HitsToKill(walkerHp, knife.Damage), Is.EqualTo(5));
            Assert.That(HitsToKill(walkerHp, baton.Damage), Is.EqualTo(4));
            Assert.That(HitsToKill(walkerHp, machete.Damage), Is.EqualTo(3));
            Assert.That(HitsToKill(walkerHp, crowbar.Damage), Is.EqualTo(3));
            Assert.That(HitsToKill(walkerHp, bat.Damage), Is.EqualTo(3));
            Assert.That(HitsToKill(walkerHp, axe.Damage), Is.EqualTo(2));
            Assert.That(HitsToKill(raiderMHp, sledge.Damage), Is.EqualTo(2));

            // Cleave vs single-target contract
            Assert.That(bat.MeleeMaxTargets, Is.EqualTo(2));
            Assert.That(axe.MeleeMaxTargets, Is.EqualTo(2));
            Assert.That(sledge.MeleeMaxTargets, Is.EqualTo(2));
            Assert.That(knife.MeleeMaxTargets, Is.EqualTo(1));
            Assert.That(crowbar.MeleeMaxTargets, Is.EqualTo(1));
        }

        [Test]
        public void FriendlyFireMeleeArc_RespectsWeaponSpecificMinFacingDotAndRange()
        {
            SimVector3 origin = SimVector3.Zero;
            var forward = new SimVector3(0f, 0f, 1f);

            // Target at ~72.5 deg off-center -> dot = cos(72.5°) ≈ 0.3007
            // Wait: 78° off-center -> dot ≈ 0.2079 (outside knife 0.45 and crowbar 0.25, inside bat 0.15 and sledge 0.10)
            float rad78 = 78f * (float)(Math.PI / 180.0);
            var target78 = new SimVector3((float)Math.Sin(rad78) * 1.6f, 0f, (float)Math.Cos(rad78) * 1.6f);

            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 1.85f, target78, out _, minFacingDot: 0.45f), Is.False);
            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 2.40f, target78, out _, minFacingDot: 0.25f), Is.False);
            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 2.60f, target78, out _, minFacingDot: 0.15f), Is.True);
            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 2.95f, target78, out _, minFacingDot: 0.10f), Is.True);

            // Out of range always misses even dead ahead
            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 2.0f, new SimVector3(0f, 0f, 2.1f), out _, minFacingDot: -0.1f), Is.False);

            // Inside close-range threshold (< 0.8m) always hits even behind attacker
            Assert.That(CoopFriendlyFireRules.IsInsideMeleeArc(origin, forward, 1.85f, new SimVector3(0f, 0f, -0.5f), out _, minFacingDot: 0.90f), Is.True);
        }

        [Test]
        public void FireModeStateMachine_SemiOnlyRejection_FullAuto_Burst_BloomAndInterruptions()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            CombatAndNoiseConfig combatCfg = CombatAndNoiseConfig.Default();
            var bus = new NoiseEventBus();

            // 1) Semi-only Pistol rejects cycling & only fires on press edge
            var pistolLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 2);
            pistolLoadout.CarriedItems.TryAdd("ammo_9mm", 24, 99);
            var combat = new PlayerCombatState(combatCfg);
            combat.ResetFromRaidLoadout(pistolLoadout, weaponCatalog: catalog);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(combat.CanToggleFireMode, Is.False);
            Assert.That(combat.TryCycleFireMode(), Is.False);
            Assert.That(combat.TrySetFireMode(WeaponFireMode.FullAuto), Is.False);
            Assert.That(combat.ShouldAttemptFire(triggerPressedThisFrame: false, triggerHeld: true), Is.False);
            Assert.That(combat.ShouldAttemptFire(triggerPressedThisFrame: true, triggerHeld: true), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            combat.Tick(1.0, false, false, SimVector3.Zero, bus);
            Assert.That(combat.ShouldAttemptFire(triggerPressedThisFrame: false, triggerHeld: true), Is.False);

            // 2) SMG defaults to FullAuto, cycles FullAuto -> Semi -> Burst -> FullAuto, builds and decays bloom
            var smgLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_smg_9mm", 2);
            smgLoadout.CarriedItems.TryAdd("ammo_9mm", 60, 99);
            combat.ResetFromRaidLoadout(smgLoadout, weaponCatalog: catalog);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.CanToggleFireMode, Is.True);

            float semiSpread = 0f;
            float burstSpread = 0f;
            float fullAutoSpread = combat.GetEffectiveSpreadDegrees(0f);
            float fullAutoRecoil = combat.GetEffectiveRecoilScale(0f);

            // Cycle FullAuto -> Semi
            Assert.That(combat.TryCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            semiSpread = combat.GetEffectiveSpreadDegrees(0f);
            Assert.That(fullAutoSpread, Is.GreaterThan(semiSpread));
            Assert.That(fullAutoRecoil, Is.GreaterThan(combat.GetEffectiveRecoilScale(0f)));

            // Switching melee <-> firearm preserves selected fire mode
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Melee), Is.True);
            Assert.That(combat.CanToggleFireMode, Is.False);
            Assert.That(combat.TryCycleFireMode(), Is.False);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));

            // Cycle Semi -> Burst
            Assert.That(combat.TryCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Burst));
            burstSpread = combat.GetEffectiveSpreadDegrees(0f);
            Assert.That(burstSpread, Is.GreaterThan(semiSpread).And.LessThan(fullAutoSpread));

            // Fire complete 3-round burst automatically after single press edge
            int ammoBeforeBurst = combat.AmmoInMagazine;
            Assert.That(combat.ShouldAttemptFire(triggerPressedThisFrame: true, triggerHeld: false), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            Assert.That(combat.IsBurstActive, Is.True);
            Assert.That(combat.BurstShotsRemaining, Is.EqualTo(2));
            Assert.That(combat.AttackCooldownRemaining, Is.EqualTo(0.095f).Within(0.001f));
            Assert.That(combat.CurrentSpreadBloomDegrees, Is.GreaterThan(0f));

            combat.Tick(0.10, false, false, SimVector3.Zero, bus);
            Assert.That(combat.ShouldAttemptFire(false, false), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            Assert.That(combat.BurstShotsRemaining, Is.EqualTo(1));

            combat.Tick(0.10, false, false, SimVector3.Zero, bus);
            Assert.That(combat.ShouldAttemptFire(false, false), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            Assert.That(combat.IsBurstActive, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(ammoBeforeBurst - 3));
            Assert.That(combat.AttackCooldownRemaining, Is.EqualTo(0.26f).Within(0.001f));

            // Bloom decays cleanly over time
            float bloomPeak = combat.CurrentSpreadBloomDegrees;
            combat.Tick(2.0, false, false, SimVector3.Zero, bus);
            Assert.That(combat.CurrentSpreadBloomDegrees, Is.EqualTo(0f));
            Assert.That(bloomPeak, Is.GreaterThan(0.5f));

            // Burst aborted by reload and by slot switch
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            Assert.That(combat.IsBurstActive, Is.True);
            Assert.That(combat.TryStartReload(), Is.True);
            Assert.That(combat.IsBurstActive, Is.False);

            // Switch to melee cancels reload & burst; switch back preserves Burst
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Melee), Is.True);
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Burst));

            // Cycle Burst -> FullAuto
            Assert.That(combat.TryCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));

            // Holding fires at fullAutoCooldownSeconds cadence, stops when released, and does NOT dry-fire spam when empty
            combat.Tick(0.5, false, false, SimVector3.Zero, bus);
            int shotsFired = 0;
            for (int tick = 0; tick < 50; tick++)
            {
                combat.Tick(0.02, false, false, SimVector3.Zero, bus);
                if (combat.ShouldAttemptFire(triggerPressedThisFrame: false, triggerHeld: true))
                {
                    if (combat.TryAttack(SimVector3.Zero, bus).Succeeded)
                    {
                        shotsFired++;
                    }
                }
            }
            Assert.That(shotsFired, Is.GreaterThanOrEqualTo(8));
            Assert.That(combat.CurrentSpreadBloomDegrees, Is.LessThanOrEqualTo(4.2f + 0.001f));

            // Empty magazine -> FullAuto hold returns false (no dry-fire spam), fresh press edge returns true
            while (combat.AmmoInMagazine > 0)
            {
                combat.Tick(0.2, false, false, SimVector3.Zero, bus);
                Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            }
            combat.Tick(0.5, false, false, SimVector3.Zero, bus);
            Assert.That(combat.ShouldAttemptFire(false, true), Is.False);
            Assert.That(combat.ShouldAttemptFire(true, true), Is.True);

            // Replicated fire mode sync mirrors Host choice cleanly
            combat.ApplyReplicatedParticipantSnapshot(90, 100, 100f, 100f, 12, 24, ActiveWeaponSlot.Firearm, WeaponFireMode.Semi);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(combat.IsBurstActive, Is.False);

            // Burst aborted by death
            Assert.That(combat.TrySetFireMode(WeaponFireMode.Burst), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, bus).Succeeded, Is.True);
            Assert.That(combat.IsBurstActive, Is.True);
            combat.ApplyDamage(200);
            Assert.That(combat.IsDead, Is.True);
            Assert.That(combat.IsBurstActive, Is.False);
            Assert.That(combat.TryCycleFireMode(), Is.False);
        }

        [Test]
        public void CoopParticipantSystem_HostAuthoritativeFireModesAndCooldownGate()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            var system = new CoopRaidParticipantSystem();

            var smgLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_smg_9mm", 2);
            CoopRaidParticipantState p = system.RegisterParticipant(
                clientId: 2,
                displayName: "Client2",
                loadout: smgLoadout,
                ammoInMag: 28,
                ammoReserve: 56,
                weaponCatalog: catalog);

            // Initialized to SMG default FullAuto
            Assert.That(p.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));

            // Melee equipped -> cycling rejected
            p.EquippedWeaponIndex = 0;
            Assert.That(system.TryCycleFireMode(2, catalog, out _), Is.False);

            // Switch to firearm -> cycling works host-authoritatively
            Assert.That(system.UpdateWeaponState(2, 1, "melee_crowbar", "gun_smg_9mm", WeaponAttachmentFlags.None, catalog), Is.True);
            Assert.That(system.TryCycleFireMode(2, catalog, out WeaponFireMode mode1), Is.True);
            Assert.That(mode1, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(system.TryCycleFireMode(2, catalog, out WeaponFireMode mode2), Is.True);
            Assert.That(mode2, Is.EqualTo(WeaponFireMode.Burst));

            WeaponStatsSnapshot smgSnap = catalog.BuildWeaponStatsSnapshot("gun_smg_9mm");

            // Burst cooldown gate: shot 1 -> shot 2 after 0.095*0.9, shot 3 after 0.095*0.9, next burst blocked until 0.26*0.9
            double t = 1.0;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t + 0.05, smgSnap, isFirearm: true), Is.False);
            t += 0.095 * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);
            t += 0.095 * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);
            Assert.That(p.BurstShotsRemaining, Is.EqualTo(0));
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t + 0.15, smgSnap, isFirearm: true), Is.False);
            t += 0.26 * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);

            // FullAuto cooldown gate
            Assert.That(system.TrySetFireMode(2, WeaponFireMode.FullAuto, catalog), Is.True);
            Assert.That(p.BurstShotsRemaining, Is.EqualTo(0));
            t += 1.0;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t + 0.05, smgSnap, isFirearm: true), Is.False);
            t += smgSnap.FullAutoCooldownSeconds * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);

            // Semi cooldown gate
            Assert.That(system.TrySetFireMode(2, WeaponFireMode.Semi, catalog), Is.True);
            t += 1.0;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t + 0.10, smgSnap, isFirearm: true), Is.False);
            t += smgSnap.CooldownSeconds * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, smgSnap, isFirearm: true), Is.True);

            // Melee cooldown gate
            WeaponStatsSnapshot sledgeSnap = catalog.BuildWeaponStatsSnapshot("melee_sledgehammer");
            t += 2.0;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, sledgeSnap, isFirearm: false), Is.True);
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t + 0.80, sledgeSnap, isFirearm: false), Is.False);
            t += sledgeSnap.CooldownSeconds * CoopRaidParticipantSystem.ServerAttackCooldownToleranceFactor;
            Assert.That(system.TryValidateAndConsumeAttackCooldown(2, t, sledgeSnap, isFirearm: false), Is.True);

            // Changing firearm resets ActiveFireMode to the new weapon's default (Semi for pistol) and rejects unsupported modes
            Assert.That(system.UpdateWeaponState(2, 1, "melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, catalog), Is.True);
            Assert.That(p.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(system.TryCycleFireMode(2, catalog, out _), Is.False);
            Assert.That(system.TrySetFireMode(2, WeaponFireMode.FullAuto, catalog), Is.False);
        }
    }
}
