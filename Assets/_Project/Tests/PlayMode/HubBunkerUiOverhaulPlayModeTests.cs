using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression suite for the Hub-Bunker UI overhaul covering GitHub Issues #251–#261,
    /// top-bar cleanup, and Modding orbit-control cleanup (RuntimeUITestFixture, no LoadSceneAsync).
    /// </summary>
    [TestFixture]
    public sealed class HubBunkerUiOverhaulPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void TearDown()
        {
            if (_uiGo != null)
            {
                UnityEngine.Object.Destroy(_uiGo);
                _uiGo = null;
            }

            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
            }
        }

        private HubBunkerUiController SetupHubUi(out PanelRenderer panelRenderer)
        {
            _camGo = new GameObject("HubOverhaulTestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("HubOverhaulTestUi");
            _uiGo.SetActive(false);

            panelRenderer = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = _uiGo.AddComponent<HubBunkerUiController>();
            _uiGo.SetActive(true);
            return ui;
        }

        private static TextAsset LoadDataTextAsset(string fileName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/" + fileName);
#else
            return null;
#endif
        }

        private static (
            ProfileCatalogState catalog,
            HubRaidSession session,
            SectorCatalogConfig sectorsCfg,
            TraderCatalogConfig tradersCfg,
            BunkerAndCraftingConfig bunkerCfg,
            CrewAndSkillsConfig csCfg,
            WeaponCatalogConfig weaponsCfg) CreateSeededSession()
        {
            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            TraderCatalogConfig tradersCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            BunkerAndCraftingConfig bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));
            SectorCatalogConfig sectorsCfg = JsonConfigLoader.LoadSectorCatalog(LoadDataTextAsset("sectors.json"));
            WeaponCatalogConfig weaponsCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));
            CrewAndSkillsConfig csCfg = JsonConfigLoader.LoadCrewAndSkills(LoadDataTextAsset("crew_and_skills.json"));

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("OverhaulTester", itemsCfg, new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);
            session.ConfigureWeaponCatalog(weaponsCfg);
            session.ConfigureCrewAndSkills(csCfg);

            PlayerProfileState p = session.Profile;
            p.AddCredits(2500);
            p.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(5));
            p.AddToStash("loot_canned_food", 6);
            p.AddToStash("loot_water_bottle", 6);
            p.AddCrewRole("crew_cook");
            p.SetCrewUndersupplied(false);
            p.AddToStash("gun_carbine_556", 1);

            for (int i = 0; i < csCfg.Skills.Count; i++)
            {
                SkillDefinition skill = csCfg.Skills[i];
                if (skill.Tier == 1 && SkillTreeSystem.CanAllocateSkill(p, skill.SkillId, csCfg, out _, out _))
                {
                    SkillTreeSystem.TryAllocateSkill(p, skill.SkillId, csCfg);
                    break;
                }
            }

            return (catalog, session, sectorsCfg, tradersCfg, bunkerCfg, csCfg, weaponsCfg);
        }

        [UnityTest]
        public IEnumerator Issues251To253_TopBarAndModding_RemoveLegacyClutter_AndKeepOrbitControls()
        {
            var data = CreateSeededSession();
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ui.SetMainMenuVisible(false);
            ui.ApplyState(data.catalog, data.session, data.sectorsCfg, data.bunkerCfg.GetHubTreatmentCostCredits(1), data.tradersCfg, data.bunkerCfg, data.csCfg);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // Top-Bar cleanup
            Assert.That(rootVisualElement.Q("hub-raids-value"), Is.Null, "Legacy #hub-raids-value must be removed from top bar.");
            Assert.That(rootVisualElement.Q<Label>("hub-credits-value"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("hub-xp-value"), Is.Not.Null);

            // Loadout tab (#251, #252, #253)
            simulate.Click(rootVisualElement.Q<Button>("tab-loadout"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("slot-clothing-status"), Is.Null, "#251: slot-clothing-status must be removed.");
            Assert.That(rootVisualElement.Q("slot-melee"), Is.Null, "#251: slot-melee must be removed.");
            Assert.That(rootVisualElement.Q("slot-armor-specialist"), Is.Null, "#251: slot-armor-specialist must be removed.");
            Assert.That(rootVisualElement.Q("slot-firearm"), Is.Null, "#251: slot-firearm must be removed.");
            Assert.That(rootVisualElement.Q("slot-melee-value"), Is.Null);
            Assert.That(rootVisualElement.Q("slot-firearm-value"), Is.Null);

            VisualElement stageWindow = rootVisualElement.Q("paperdoll-open-window");
            Assert.That(stageWindow, Is.Not.Null, "#251: #paperdoll-open-window must remain for right-click orbit.");
            Assert.That(stageWindow.pickingMode, Is.EqualTo(PickingMode.Position));

            Assert.That(rootVisualElement.Q("loadout-stash-summary"), Is.Null, "#252: #loadout-stash-summary must be removed.");

            Assert.That(rootVisualElement.Q("loadout-rotate-left-btn"), Is.Null, "#253: #loadout-rotate-left-btn must be removed.");
            Assert.That(rootVisualElement.Q("loadout-rotate-right-btn"), Is.Null, "#253: #loadout-rotate-right-btn must be removed.");
            Assert.That(rootVisualElement.Q("loadout-zoom-toggle-btn"), Is.Null, "#253: #loadout-zoom-toggle-btn must be removed.");

            // Modding tab cleanup & kept zoom/reset controls
            simulate.Click(rootVisualElement.Q<Button>("tab-modding"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("modding-weapon-count-pill"), Is.Null);
            Assert.That(rootVisualElement.Q("modding-rotate-left-btn"), Is.Null);
            Assert.That(rootVisualElement.Q("modding-rotate-right-btn"), Is.Null);
            Assert.That(rootVisualElement.Q<Button>("modding-zoom-btn"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("modding-reset-orbit-btn"), Is.Not.Null);
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
        }

        [UnityTest]
        public IEnumerator Issues254And255_TradersAndCrafting_HeadersPills_AndLiveSearchWithClear()
        {
            var data = CreateSeededSession();
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ui.SetMainMenuVisible(false);
            ui.ApplyState(data.catalog, data.session, data.sectorsCfg, data.bunkerCfg.GetHubTreatmentCostCredits(1), data.tradersCfg, data.bunkerCfg, data.csCfg);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // #254: Traders tab
            simulate.Click(rootVisualElement.Q<Button>("tab-traders"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Label traderHeading = rootVisualElement.Q("view-traders").Q<Label>(className: "panel-heading");
            Assert.That(traderHeading, Is.Not.Null);
            Assert.That(traderHeading.text, Does.Contain("HANDEL & AUFTRÄGE"));
            Assert.That(rootVisualElement.Q("trader-stash-cells-pill"), Is.Null, "#254: #trader-stash-cells-pill must be removed.");
            Assert.That(rootVisualElement.Q("trader-spec-trader_medic"), Is.Null, "#254: trader-spec-trader_medic must be removed.");
            Assert.That(rootVisualElement.Q("trader-spec-trader_tech"), Is.Null, "#254: trader-spec-trader_tech must be removed.");
            Assert.That(rootVisualElement.Q("trader-spec-trader_quartermaster"), Is.Null, "#254: trader-spec-trader_quartermaster must be removed.");

            // #255: Crafting tab
            simulate.Click(rootVisualElement.Q<Button>("tab-crafting"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            VisualElement craftingView = rootVisualElement.Q("view-crafting");
            Label craftingHeading = craftingView.Q<Label>(className: "panel-heading");
            Assert.That(craftingHeading, Is.Not.Null);
            Assert.That(craftingHeading.text, Is.EqualTo("CRAFTING"));
            Assert.That(rootVisualElement.Q("crafting-stash-cells-pill"), Is.Null, "#255: #crafting-stash-cells-pill must be removed.");

            List<Label> craftingLabels = craftingView.Query<Label>().ToList();
            for (int i = 0; i < craftingLabels.Count; i++)
            {
                string txt = craftingLabels[i].text ?? string.Empty;
                Assert.That(txt.IndexOf("LIVE STASH", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    $"#255: Found legacy 'LIVE STASH' label: '{txt}'.");
            }

            TextField searchInput = rootVisualElement.Q<TextField>("crafting-search-input");
            Button clearBtn = rootVisualElement.Q<Button>("crafting-search-clear-btn");
            VisualElement recipeList = rootVisualElement.Q("crafting-recipe-list");
            Assert.That(searchInput, Is.Not.Null, "#255: #crafting-search-input missing.");
            Assert.That(clearBtn, Is.Not.Null, "#255: #crafting-search-clear-btn missing.");
            Assert.That(recipeList, Is.Not.Null, "#255: #crafting-recipe-list missing.");

            Assert.That(searchInput.focusable, Is.True, "#255: crafting-search-input must be focusable.");
            Assert.That(searchInput.isReadOnly, Is.False, "#255: crafting-search-input must not be read-only.");
            Assert.That(searchInput.pickingMode, Is.EqualTo(PickingMode.Position), "#255: crafting-search-input pickingMode must be Position.");
            Assert.That(clearBtn.ClassListContains("hidden"), Is.True, "#255: clear button must start hidden.");

            int fullCount = recipeList.Query(className: "craft-card-live").ToList().Count;
            Assert.That(fullCount, Is.GreaterThan(1), "Expected multiple Workbench recipes before filtering.");

            // Live filter typing
            searchInput.value = "Schrot";
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            int filteredCount = recipeList.Query(className: "craft-card-live").ToList().Count;
            Assert.That(filteredCount, Is.GreaterThan(0), "#255: 'Schrot' search must match at least one recipe.");
            Assert.That(filteredCount, Is.LessThan(fullCount), "#255: 'Schrot' search must narrow the recipe list.");
            Assert.That(clearBtn.ClassListContains("hidden"), Is.False, "#255: clear button must appear when search text is non-empty.");

            // Clear button restores full recipe list
            simulate.Click(clearBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(searchInput.value, Is.EqualTo(string.Empty));
            Assert.That(clearBtn.ClassListContains("hidden"), Is.True, "#255: clear button must hide after clearing.");
            Assert.That(recipeList.Query(className: "craft-card-live").ToList().Count, Is.EqualTo(fullCount),
                "#255: clearing search must restore the full recipe list.");
        }

        [UnityTest]
        public IEnumerator Issues256To261_NoEyebrows_BonusCards_SkillWeaponLegend_BunkerSidebar_AndDeploySectors()
        {
            var data = CreateSeededSession();
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            // #257 & #261: Zero eyebrow elements in Main Menu AND entire HubBunkerScreen hierarchy
            Assert.That(rootVisualElement.Query(className: "panel-eyebrow").ToList().Count, Is.EqualTo(0), "#261: panel-eyebrow must be completely removed.");
            Assert.That(rootVisualElement.Query(className: "menu-eyebrow").ToList().Count, Is.EqualTo(0), "#257: menu-eyebrow must be completely removed.");

            ui.SetMainMenuVisible(false);
            ui.ApplyState(data.catalog, data.session, data.sectorsCfg, data.bunkerCfg.GetHubTreatmentCostCredits(1), data.tradersCfg, data.bunkerCfg, data.csCfg);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // #256: Character tab cleanup & structured bonus cards/chips
            simulate.Click(rootVisualElement.Q<Button>("tab-character"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("char-origin-strip"), Is.Null, "#256: #char-origin-strip must be removed.");
            Assert.That(rootVisualElement.Q("char-open-crew-btn"), Is.Null, "#256: #char-open-crew-btn must be removed.");
            Assert.That(rootVisualElement.Q("char-dossier-identity-line"), Is.Null, "#256: #char-dossier-identity-line must be removed.");

            VisualElement bonusesList = rootVisualElement.Q("char-active-bonuses-list");
            Assert.That(bonusesList, Is.Not.Null);
            List<VisualElement> bonusCards = bonusesList.Query(className: "bonus-entry-card").ToList();
            Assert.That(bonusCards.Count, Is.GreaterThan(0), "#256: Expected structured .bonus-entry-card entries.");
            Assert.That(bonusesList.Query<Label>(className: "bonus-stat-chip").ToList().Count, Is.GreaterThan(0),
                "#256: Expected .bonus-stat-chip badges inside bonus entry cards.");
            Assert.That(bonusesList.Query(className: "char-bonus-row").ToList().Count, Is.EqualTo(0),
                "#256: Legacy .char-bonus-row elements must be replaced by .bonus-entry-card.");

            // #258: Skill tree weapon legend bar (Melee / Firearms / Stealth / Logistics)
            VisualElement legendBar = rootVisualElement.Q("skill-weapon-legend-bar");
            Assert.That(legendBar, Is.Not.Null, "#258: Missing #skill-weapon-legend-bar.");

            simulate.Click(rootVisualElement.Q<Button>("skill-tab-melee"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(legendBar.ClassListContains("hidden"), Is.False, "#258: Legend bar must be visible on Melee tab.");
            string meleeLegendText = JoinLabelsText(legendBar);
            foreach (string wName in new[]
            {
                "Kampfmesser", "Taktischer Schlagstock", "Machete",
                "Brechstange", "Schwere Rohrzange", "Baseballschläger", "Feuerwehraxt", "Vorschlaghammer"
            })
            {
                Assert.That(meleeLegendText, Does.Contain(wName), $"#258: Melee legend missing '{wName}'.");
            }
            Assert.That(rootVisualElement.Q("skill-tree-content").Query<Label>(className: "skill-path-weapons").ToList().Count,
                Is.GreaterThan(0), "#258: Weapon-specific melee skill cards must display .skill-path-weapons labels.");

            simulate.Click(rootVisualElement.Q<Button>("skill-tab-firearms"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            AssertFirearmsLegendFilter("skill-filter-9mm", legendBar, data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Pistol), data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Smg));
            AssertFirearmsLegendFilter("skill-filter-12g", legendBar, data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Shotgun));
            AssertFirearmsLegendFilter("skill-filter-556", legendBar, data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Carbine));
            AssertFirearmsLegendFilter("skill-filter-precision", legendBar, data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Dmr), data.weaponsCfg.GetWeaponDisplayNamesForClass(WeaponClass.Sniper));

            simulate.Click(rootVisualElement.Q<Button>("skill-tab-stealth"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(legendBar.ClassListContains("hidden"), Is.True, "#258: Legend bar must be hidden on Stealth tab.");

            simulate.Click(rootVisualElement.Q<Button>("skill-tab-logistics"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(legendBar.ClassListContains("hidden"), Is.True, "#258: Legend bar must be hidden on Logistics tab.");

            // #259: Bunker left sidebar & Medbay rename + view switching
            simulate.Click(rootVisualElement.Q<Button>("tab-bunker"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("bunker-left-sidebar"), Is.Not.Null, "#259: #bunker-left-sidebar missing.");
            Assert.That(rootVisualElement.Q("bunker-bottom-dock"), Is.Null, "#259: Legacy #bunker-bottom-dock must be removed.");
            Assert.That(rootVisualElement.Q("bunker-player-level-pill"), Is.Null, "#259: Legacy #bunker-player-level-pill must be removed.");

            Button medbayFocusBtn = rootVisualElement.Q<Button>("bunker-focus-medbay-btn");
            Assert.That(medbayFocusBtn, Is.Not.Null);
            Assert.That(medbayFocusBtn.text, Is.EqualTo("MEDBAY"));

            VisualElement medbayCard = rootVisualElement.Q("bunker-card-medbay");
            Assert.That(medbayCard, Is.Not.Null);
            Label medbayCardTitle = medbayCard.Q<Label>(className: "module-title");
            Assert.That(medbayCardTitle, Is.Not.Null);
            Assert.That(medbayCardTitle.text, Is.EqualTo("MEDBAY"));

            // Overview -> Workbench -> Medbay -> Garage
            Assert.That(rootVisualElement.Q("bunker-overview-strip").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q("bunker-core-row").ClassListContains("hidden"), Is.True);

            simulate.Click(rootVisualElement.Q<Button>("bunker-focus-workbench-btn"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("bunker-overview-strip").ClassListContains("hidden"), Is.True);
            Assert.That(rootVisualElement.Q("bunker-core-row").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q("bunker-card-workbench").ClassListContains("hidden"), Is.False);
            Assert.That(medbayCard.ClassListContains("hidden"), Is.True);

            simulate.Click(medbayFocusBtn);
            simulate.FrameUpdate();
            Assert.That(medbayCard.ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q("bunker-card-workbench").ClassListContains("hidden"), Is.True);

            simulate.Click(rootVisualElement.Q<Button>("bunker-focus-garage-btn"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("bunker-card-garage").ClassListContains("hidden"), Is.False);
            Assert.That(medbayCard.ClassListContains("hidden"), Is.True);

            simulate.Click(rootVisualElement.Q<Button>("bunker-focus-overview-btn"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("bunker-overview-strip").ClassListContains("hidden"), Is.False);

            // #260: Deploy map pins & sector name format
            simulate.Click(rootVisualElement.Q<Button>("tab-deploy"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("deploy-sector-code"), Is.Null, "#260: Legacy #deploy-sector-code must be removed.");
            Label deploySectorName = rootVisualElement.Q<Label>("deploy-sector-name");
            Assert.That(deploySectorName, Is.Not.Null);
            Assert.That(deploySectorName.text, Does.StartWith("SEKTOR 01 · "));

            Assert.That(data.sectorsCfg.Sectors.Count, Is.EqualTo(6));
            for (int i = 0; i < data.sectorsCfg.Sectors.Count; i++)
            {
                string sectorId = data.sectorsCfg.Sectors[i].SectorId;
                Button pin = rootVisualElement.Q<Button>("sector-pin-" + sectorId);
                Assert.That(pin, Is.Not.Null, $"#260: Missing map pin for '{sectorId}'.");
                Label pinNum = pin.Q<Label>(className: "sector-pin-num");
                Assert.That(pinNum, Is.Not.Null);
                Assert.That(pinNum.text, Is.EqualTo($"SEKTOR {i + 1:00}"));
            }
        }

        [UnityTest]
        public IEnumerator Issue265_DeployDossier_RemovesLoadoutReadinessBox_AndKeepsMapInfo()
        {
            var data = CreateSeededSession();
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ui.SetMainMenuVisible(false);
            ui.ApplyState(data.catalog, data.session, data.sectorsCfg, data.bunkerCfg.GetHubTreatmentCostCredits(1), data.tradersCfg, data.bunkerCfg, data.csCfg);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            simulate.Click(rootVisualElement.Q<Button>("tab-deploy"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            VisualElement dossierColumn = rootVisualElement.Q(className: "deploy-dossier-column");
            Assert.That(dossierColumn, Is.Not.Null, "#265: deploy-dossier-column must remain.");
            Assert.That(dossierColumn.Q("deploy-edit-loadout-button"), Is.Null, "#265: deploy-edit-loadout-button must be removed.");
            Assert.That(dossierColumn.Q("deploy-loadout-summary"), Is.Null, "#265: deploy-loadout-summary must be removed.");
            Assert.That(dossierColumn.Q("deploy-loadout-badges"), Is.Null, "#265: deploy-loadout-badges must be removed.");
            Assert.That(dossierColumn.Q(className: "dossier-loadout-box"), Is.Null, "#265: dossier-loadout-box must be removed.");
            Assert.That(dossierColumn.Q(className: "dossier-loadout-header"), Is.Null, "#265: dossier-loadout-header must be removed.");

            List<Label> dossierLabels = dossierColumn.Query<Label>().ToList();
            for (int i = 0; i < dossierLabels.Count; i++)
            {
                string txt = dossierLabels[i].text ?? string.Empty;
                Assert.That(txt.IndexOf("LOADOUT-BEREITSCHAFT", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    $"#265: Legacy 'LOADOUT-BEREITSCHAFT' label found: '{txt}'.");
            }

            Assert.That(dossierColumn.Q<Label>("deploy-sector-name"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Label>("deploy-tempo-value"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Label>("deploy-access-value"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Label>("deploy-loot-value"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Label>("deploy-exfil-value"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Button>("deploy-timeofday-button"), Is.Not.Null);
            Assert.That(dossierColumn.Q<Button>("deploy-start-raid-button"), Is.Not.Null);
        }

        private void AssertFirearmsLegendFilter(string filterBtnName, VisualElement legendBar, params IReadOnlyList<string>[] weaponGroups)
        {
            Button btn = rootVisualElement.Q<Button>(filterBtnName);
            Assert.That(btn, Is.Not.Null, $"Missing firearms filter button '{filterBtnName}'.");
            simulate.Click(btn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(legendBar.ClassListContains("hidden"), Is.False, $"#258: Legend bar must stay visible for '{filterBtnName}'.");
            string legendText = JoinLabelsText(legendBar);
            for (int g = 0; g < weaponGroups.Length; g++)
            {
                for (int w = 0; w < weaponGroups[g].Count; w++)
                {
                    Assert.That(legendText, Does.Contain(weaponGroups[g][w]),
                        $"#258: Legend for '{filterBtnName}' missing weapon '{weaponGroups[g][w]}'.");
                }
            }
        }

        private static string JoinLabelsText(VisualElement root)
        {
            List<Label> labels = root.Query<Label>().ToList();
            var parts = new List<string>(labels.Count);
            for (int i = 0; i < labels.Count; i++)
            {
                if (!string.IsNullOrEmpty(labels[i].text))
                {
                    parts.Add(labels[i].text);
                }
            }
            return string.Join(" | ", parts);
        }
    }
}
