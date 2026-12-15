using System;
using System.IO;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// PlayMode Showcase Driver for Milestone 3.6 visual verification screenshots under Docs/Art/Milestone36/:
///   1. m36_01_hub_loadout_bow.png       (Hub AUSRÜSTUNG with Hunting Bow + Arrows + Icons + Paper-Doll + Grid)
///   2. m36_02_fp_bow_drawn_raid.png     (First-Person Hunting Bow drawn on Map01_Lindenstrasse with RaidHud)
///   3. m36_03_raider_vs_zombies_map.png (Firearm & Melee Raider silhouettes engaged with Zombies on Map01_Lindenstrasse)
/// </summary>
public static class Milestone36ShowcaseDriver
{
    private static string _tempDir;

    public static string SetupHubBowLoadoutShowcase()
    {
        Application.runInBackground = true;
        if (string.IsNullOrEmpty(_tempDir))
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ZSE_M36_Showcase_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
        HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
        HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();

        if (app == null || sceneCtrl == null || ui == null)
        {
            throw new Exception("Hub_Bunker controllers not active in PlayMode.");
        }

        app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);

        ProfileSaveRecord p1 = app.CreateProfile("Viktor K.");
        p1.Credits = 1280;
        p1.Xp = 1450;
        p1.RaidsCompleted = 6;
        p1.RaidsExtracted = 5;
        p1.RaidsDied = 1;
        p1.Stash.Add(new ItemStack("weapon_bow", 1));
        p1.Stash.Add(new ItemStack("ammo_arrows", 24));
        p1.Stash.Add(new ItemStack("loot_med_kit", 2));
        p1.Stash.Add(new ItemStack("loot_electronics", 2));
        p1.Stash.Add(new ItemStack("loot_canned_food", 3));
        p1.Stash.Add(new ItemStack("loot_water_bottle", 3));

        app.SaveStore.SaveCatalog(app.Catalog);
        app.SelectProfile(p1.ProfileId);

        // Allocate skill_bow_precision & hire crew_weapons for authentic M3.6 progression
        SkillTreeSystem.TryAllocateSkill(app.Session.Profile, "skill_bow_precision", app.CrewAndSkillsConfig);
        SkillTreeSystem.TryAllocateSkill(app.Session.Profile, "skill_bow_precision", app.CrewAndSkillsConfig);
        CrewSystem.TryHireRole(app.Session.Profile, "crew_weapons", app.CrewAndSkillsConfig);

        var loadout = new LoadoutSelection(
            takeMelee: true,
            takeFirearm: true,
            ammoCount: 24,
            putAntidoteInSecureContainer: true,
            bandageCount: 1,
            medkitCount: 0,
            foodCount: 1,
            waterCount: 1,
            takeBow: true,
            arrowCount: 18);

        ui.SetMainMenuVisible(false);
        ui.SelectTab(HubBunkerTab.Loadout, notify: true);
        ui.SetSelectedLoadout(loadout, notify: true);
        sceneCtrl.PushStateToUi();
        sceneCtrl.SnapCameraToTargetPose();

        return "Hub AUSRÜSTUNG Bow & Arrows showcase ready";
    }

    public static string SetupRaidBowDrawnShowcase()
    {
        Application.runInBackground = true;

        RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
        PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
        ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();

        if (coord == null || combat == null || player == null)
        {
            throw new Exception($"Map01_Lindenstrasse controllers missing (scene={SceneManager.GetActiveScene().name}).");
        }

        // Ensure bow + arrows + skill_bow_precision in session profile
        coord.Session.Profile.AddToStash("weapon_bow", 1);
        coord.Session.Profile.AddToStash("ammo_arrows", 18);
        coord.Session.Profile.AddXp(1200);
        SkillTreeSystem.TryAllocateSkill(coord.Session.Profile, "skill_bow_precision", coord.Session.CrewAndSkillsConfig);
        SkillTreeSystem.TryAllocateSkill(coord.Session.Profile, "skill_bow_precision", coord.Session.CrewAndSkillsConfig);

        var loadout = new LoadoutSelection(
            takeMelee: true,
            takeFirearm: true,
            ammoCount: 24,
            putAntidoteInSecureContainer: true,
            bandageCount: 1,
            medkitCount: 0,
            foodCount: 1,
            waterCount: 1,
            takeBow: true,
            arrowCount: 18);

        if (coord.CurrentPhase != GameLoopPhase.InRaid)
        {
            coord.RequestStartRaid(loadout);
        }

        // Position player on sunlit street looking toward Linden-Apotheke crossroads + a Raider ahead
        Vector3 standPos = new Vector3(306.5f, 0f, 344.0f);
        standPos.y = (terrain != null ? terrain.SampleHeight(standPos) : 10f) + 0.12f;
        if (NavMesh.SamplePosition(standPos, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            standPos = hit.position + Vector3.up * 0.12f;
        }

        Vector3 targetPos = new Vector3(296.0f, 0f, 326.0f);
        targetPos.y = (terrain != null ? terrain.SampleHeight(targetPos) : 10f) + 1.15f;

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        Vector3 lookDir = targetPos - (standPos + Vector3.up * 1.55f);
        Vector3 flatDir = new Vector3(lookDir.x, 0f, lookDir.z).normalized;
        player.transform.SetPositionAndRotation(standPos, Quaternion.LookRotation(flatDir, Vector3.up));
        if (cc != null) cc.enabled = true;
        player.SyncLookFromTransform();

        // Place a visible Raider ~15m down the street in front of our sight pin (frozen so player stays at full HP for showcase!)
        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        for (int i = 0; i < raiders.Length; i++)
        {
            if (i == 0)
            {
                RaiderEnemyController r = raiders[0];
                r.gameObject.SetActive(true);
                r.ConfigureRaider(2910, useRandomStyle: false, explicitStyle: RaiderCombatStyle.FirearmLoud);
                r.ResetForNewRaid(910);
                Vector3 rPos = standPos + flatDir * 14.5f;
                if (NavMesh.SamplePosition(rPos, out NavMeshHit rh, 6f, NavMesh.AllAreas)) rPos = rh.position;
                if (r.NavAgent != null)
                {
                    r.NavAgent.Warp(rPos);
                    r.NavAgent.isStopped = true;
                }
                r.transform.rotation = Quaternion.LookRotation(-flatDir, Vector3.up);
                r.enabled = false;
            }
            else
            {
                raiders[i].enabled = false;
            }
        }

        // Switch to Hunting Bow and pull to full draw (with fresh full HP / no bleed banner!)
        combat.RequestSwitchWeapon(ActiveWeaponSlot.Bow);
        combat.RequestBeginBowDraw();
        combat.TickLocomotionAndTimers(1.08, isMoving: false, wantsSprint: false);

        if (hud != null)
        {
            hud.SetHudVisible(true);
            hud.ApplyCombatState(combat.CombatState, antidoteCount: 1, raidTimeSeconds: 42.0);
        }

        return $"Map01 FP Bow Drawn ready (slot={combat.CombatState.ActiveSlot}, draw={combat.CombatState.BowDrawProgress01:0.00}, arrows={combat.CombatState.ArrowCount})";
    }

    public static string SetupRaiderVsZombiesShowcase()
    {
        Application.runInBackground = true;

        RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
        ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();

        if (coord == null || player == null)
        {
            throw new Exception("Map01_Lindenstrasse not active in PlayMode.");
        }

        // Hide HUD for a clean, cinematic 3-faction tactical world view
        if (hud != null)
        {
            hud.SetHudVisible(false);
        }

        // Disable player camera & create a clean showcase camera framing the street firefight
        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (c != null) c.enabled = false;
        }

        Vector3 streetCenter = new Vector3(304.0f, 0f, 336.0f);
        streetCenter.y = terrain != null ? terrain.SampleHeight(streetCenter) : 10f;
        if (NavMesh.SamplePosition(streetCenter, out NavMeshHit centerHit, 10f, NavMesh.AllAreas))
        {
            streetCenter = centerHit.position;
        }

        // Stage FirearmLoud Raider + MeleeStealth Raider facing 2 approaching Zombies on the open Lindenstraße asphalt!
        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);

        Vector3 rFirePos = SampleOnNavMesh(streetCenter + new Vector3(-3.2f, 0f, -1.5f), terrain);
        Vector3 rMeleePos = SampleOnNavMesh(streetCenter + new Vector3(-1.4f, 0f, -3.4f), terrain);
        Vector3 z1Pos = SampleOnNavMesh(streetCenter + new Vector3(3.0f, 0f, 1.2f), terrain);
        Vector3 z2Pos = SampleOnNavMesh(streetCenter + new Vector3(4.5f, 0f, -1.6f), terrain);

        if (raiders.Length >= 2)
        {
            // Raider 1: FirearmLoud aiming at Zombie 1
            SetupStagedRaider(raiders[0], RaiderCombatStyle.FirearmLoud, rFirePos, z1Pos);
            // Raider 2: MeleeStealth flanking toward Zombie 2
            SetupStagedRaider(raiders[1], RaiderCombatStyle.MeleeStealth, rMeleePos, z2Pos);
        }

        if (zombies.Length >= 2)
        {
            SetupStagedZombie(zombies[0], z1Pos, rFirePos);
            SetupStagedZombie(zombies[1], z2Pos, rMeleePos);
        }

        // Add a bright golden gunshot tracer line between Firearm Raider's pistol and Zombie 1 so the firefight reads immediately!
        GameObject oldTracer = GameObject.Find("__M36ShowcaseTracer");
        if (oldTracer != null) UnityEngine.Object.DestroyImmediate(oldTracer);
        var tracerGo = new GameObject("__M36ShowcaseTracer");
        var lr = tracerGo.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.startWidth = 0.045f;
        lr.endWidth = 0.020f;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var tracerMat = new Material(unlit);
        tracerMat.SetColor("_BaseColor", new Color(1.0f, 0.78f, 0.25f, 1.0f));
        lr.material = tracerMat;
        lr.startColor = new Color(1.0f, 0.85f, 0.35f, 1.0f);
        lr.endColor = new Color(1.0f, 0.50f, 0.12f, 0.85f);
        Vector3 muzzle = rFirePos + Vector3.up * 1.40f + (z1Pos - rFirePos).normalized * 0.78f;
        Vector3 hitPt = z1Pos + Vector3.up * 1.22f;
        lr.SetPosition(0, muzzle);
        lr.SetPosition(1, hitPt);

        // Showcase camera positioned at low 3/4 street angle showing Raider silhouettes, weapons, Zombies & Linden-Apotheke
        GameObject oldCam = GameObject.Find("__M36ShowcaseCam");
        if (oldCam != null) UnityEngine.Object.DestroyImmediate(oldCam);
        var camGo = new GameObject("__M36ShowcaseCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.fieldOfView = 46f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 650f;
        var urp = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        // Position showcase camera WITH the late-autumn sun at our back so Raiders' rust parka, amber armband,
        // crimson bandana, aimed 9mm pistol, machete & Zombies are crisply front-lit against Linden-Apotheke!
        Vector3 camPos = streetCenter + new Vector3(-2.6f, 2.15f, 7.6f);
        Vector3 camLook = streetCenter + new Vector3(-0.2f, 1.12f, -0.8f);
        camGo.transform.position = camPos;
        camGo.transform.LookAt(camLook);

        return "Map01 Raider-vs-Zombies 3-faction showcase ready";
    }

    public static string CleanupTempSaveDir()
    {
        if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, true); } catch { }
            _tempDir = null;
        }
        return "Temp showcase save cleaned";
    }

    private static Vector3 SampleOnNavMesh(Vector3 p, Terrain terrain)
    {
        p.y = terrain != null ? terrain.SampleHeight(p) : p.y;
        if (NavMesh.SamplePosition(p, out NavMeshHit h, 6f, NavMesh.AllAreas))
        {
            return h.position;
        }
        return p;
    }

    private static void SetupStagedRaider(RaiderEnemyController r, RaiderCombatStyle style, Vector3 pos, Vector3 lookAt)
    {
        r.gameObject.SetActive(true);
        r.ConfigureRaider(style == RaiderCombatStyle.FirearmLoud ? 2951 : 2952, useRandomStyle: false, explicitStyle: style);
        r.ResetForNewRaid(style == RaiderCombatStyle.FirearmLoud ? 951 : 952);
        if (r.NavAgent != null)
        {
            r.NavAgent.Warp(pos);
            r.NavAgent.isStopped = true;
        }
        else
        {
            r.transform.position = pos;
        }

        Vector3 dir = lookAt - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            r.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
        // Freeze AI during screenshot frame so silhouette stays perfectly framed
        r.enabled = false;
    }

    private static void SetupStagedZombie(ZombieEnemyController z, Vector3 pos, Vector3 lookAt)
    {
        z.gameObject.SetActive(true);
        z.ResetForNewRaid();
        if (z.NavAgent != null)
        {
            z.NavAgent.Warp(pos);
            z.NavAgent.isStopped = true;
        }
        else
        {
            z.transform.position = pos;
        }

        Vector3 dir = lookAt - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            z.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
        z.enabled = false;
    }
}
