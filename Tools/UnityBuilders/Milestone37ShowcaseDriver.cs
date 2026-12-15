using System;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// PlayMode Showcase Driver for Milestone 3.7 visual verification screenshots under Docs/Art/Milestone37/:
///   1. m37_01_zombies_walker_runner_closeup.png   (Rigged Walker & Runner posed on Map01_Lindenstrasse)
///   2. m37_02_raider_firearm_melee_closeup.png    (Upgraded MPFB Firearm & Melee Raiders closeup)
///   3. m37_03_three_faction_animated_combat.png   (Animated 3-faction combat Raiders vs Zombies + Muzzle tracer)
///   4. m37_04_coop_hub_lobby_active.png           (Interactive Hub Tab 8 CO-OP with active Host lobby & 2-player squad)
///   5. m37_05_coop_remote_survivor_in_raid.png    (First-Person local view seeing remote Co-op teammate 3D Char_Survivor_Hub!)
/// </summary>
public static class Milestone37ShowcaseDriver
{
    public static string SetupZombiesCloseup()
    {
        PrepareMap01CameraAndHideHud(out Vector3 streetCenter, out Terrain terrain);
        foreach (RaiderEnemyController r in UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include)) r.gameObject.SetActive(false);
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
        foreach (ZombieEnemyController z in zombies) z.gameObject.SetActive(false);
        ZombieEnemyController walker = null;
        ZombieEnemyController runner = null;
        for (int i = 0; i < zombies.Length; i++)
        {
            if (zombies[i].Archetype == EnemyArchetype.Walker && walker == null) walker = zombies[i];
            if (zombies[i].Archetype == EnemyArchetype.Runner && runner == null) runner = zombies[i];
        }

        Vector3 wPos = SampleOnNavMesh(streetCenter + new Vector3(-1.05f, 0f, 0f), terrain);
        Vector3 rPos = SampleOnNavMesh(streetCenter + new Vector3(1.05f, 0f, -0.35f), terrain);
        Vector3 camPos = streetCenter + new Vector3(0.0f, 1.48f, 3.85f);

        if (walker != null) PoseZombie(walker, wPos, camPos + new Vector3(-0.3f, 0f, 0f), speed: 1.0f, chasing: false);
        if (runner != null) PoseZombie(runner, rPos, camPos + new Vector3(0.2f, 0f, 0f), speed: 3.4f, chasing: true);

        PlaceShowcaseCamera(camPos, streetCenter + new Vector3(0f, 0.96f, -0.15f), fov: 40f);
        return "M37 Shot 01 Zombies Closeup ready";
    }

    public static string SetupRaidersCloseup()
    {
        PrepareMap01CameraAndHideHud(out Vector3 streetCenter, out Terrain terrain);
        foreach (ZombieEnemyController z in UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include)) z.gameObject.SetActive(false);
        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        foreach (RaiderEnemyController r in raiders) r.gameObject.SetActive(false);

        Vector3 fPos = SampleOnNavMesh(streetCenter + new Vector3(-1.05f, 0f, 0f), terrain);
        Vector3 mPos = SampleOnNavMesh(streetCenter + new Vector3(1.05f, 0f, -0.25f), terrain);
        Vector3 camPos = streetCenter + new Vector3(0.0f, 1.50f, 3.90f);

        if (raiders.Length >= 2)
        {
            PoseRaider(raiders[0], RaiderCombatStyle.FirearmLoud, fPos, camPos + new Vector3(-0.4f, 0f, 0f), aiming: true, speed: 0f);
            PoseRaider(raiders[1], RaiderCombatStyle.MeleeStealth, mPos, camPos + new Vector3(0.3f, 0f, 0f), aiming: false, speed: 0f);
        }

        PlaceShowcaseCamera(camPos, streetCenter + new Vector3(0f, 1.02f, -0.10f), fov: 40f);
        return "M37 Shot 02 Raiders Closeup ready";
    }

    public static string SetupThreeFactionCombat()
    {
        PrepareMap01CameraAndHideHud(out Vector3 streetCenter, out Terrain terrain);
        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);

        ZombieEnemyController walker = null;
        ZombieEnemyController runner = null;
        for (int i = 0; i < zombies.Length; i++)
        {
            if (zombies[i].Archetype == EnemyArchetype.Walker && walker == null) walker = zombies[i];
            if (zombies[i].Archetype == EnemyArchetype.Runner && runner == null) runner = zombies[i];
        }

        Vector3 rFirePos = SampleOnNavMesh(streetCenter + new Vector3(-3.0f, 0f, -1.0f), terrain);
        Vector3 rMeleePos = SampleOnNavMesh(streetCenter + new Vector3(-1.0f, 0f, -2.5f), terrain);
        Vector3 zRunPos = SampleOnNavMesh(streetCenter + new Vector3(2.4f, 0f, 0.8f), terrain);
        Vector3 zWalkPos = SampleOnNavMesh(streetCenter + new Vector3(3.4f, 0f, -1.8f), terrain);

        if (raiders.Length >= 2)
        {
            PoseRaider(raiders[0], RaiderCombatStyle.FirearmLoud, rFirePos, zRunPos, aiming: true, speed: 0f);
            PoseRaider(raiders[1], RaiderCombatStyle.MeleeStealth, rMeleePos, zWalkPos, aiming: false, speed: 3.2f);
        }

        if (runner != null) PoseZombie(runner, zRunPos, rFirePos, speed: 3.6f, chasing: true);
        if (walker != null) PoseZombie(walker, zWalkPos, rMeleePos, speed: 1.8f, chasing: true);

        // Crisp tracer from Firearm Raider's actual MuzzleAnchor!
        GameObject oldTracer = GameObject.Find("__M37ShowcaseTracer");
        if (oldTracer != null) UnityEngine.Object.DestroyImmediate(oldTracer);
        var tracerGo = new GameObject("__M37ShowcaseTracer");
        var lr = tracerGo.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.startWidth = 0.042f;
        lr.endWidth = 0.018f;
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var mat = new Material(unlit);
        mat.SetColor("_BaseColor", new Color(1.0f, 0.80f, 0.24f, 1f));
        lr.material = mat;
        lr.startColor = new Color(1.0f, 0.88f, 0.36f, 1f);
        lr.endColor = new Color(1.0f, 0.52f, 0.14f, 0.85f);
        Vector3 muzzlePos = (raiders.Length > 0 && raiders[0].ActiveWeaponOriginAnchor != null)
            ? raiders[0].ActiveWeaponOriginAnchor.position
            : (rFirePos + Vector3.up * 1.42f + (zRunPos - rFirePos).normalized * 0.65f);
        lr.SetPosition(0, muzzlePos);
        lr.SetPosition(1, zRunPos + Vector3.up * 1.15f);

        PlaceShowcaseCamera(streetCenter + new Vector3(-1.8f, 2.05f, 6.8f), streetCenter + new Vector3(0.2f, 1.05f, -0.6f), fov: 44f);
        return "M37 Shot 03 Three-Faction Animated Combat ready";
    }

    public static string SetupCoopHubLobbyShowcase()
    {
        Application.runInBackground = true;
        HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
        HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
        ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
        if (sceneCtrl == null || ui == null || app == null)
        {
            throw new Exception("Hub_Bunker scene not active in PlayMode.");
        }

        app.InitializeIfNeeded();
        if (app.ActiveProfile == null)
        {
            app.CreateProfile("Philipp");
        }

        CoopSessionController coop = app.EnsureCoopSession();
        if (!coop.IsHostListening)
        {
            coop.StartHostLobby(7777);
        }

        // Populate realistic 2-friend squad preview on Host lobby for visual verification
        coop.LobbyState.TryAddClient(101UL, new CoopJoinRequest("Lukas", 3, 1250, 5, "Brechstange · 9mm Pistole · 36 Schuss · Secure: Gegenmittel", false, true));
        coop.LobbyState.TrySetReady(101UL, true);
        coop.LobbyState.TryAddClient(102UL, new CoopJoinRequest("Mara", 2, 740, 2, "Brechstange · 9mm Pistole · 24 Schuss", false, false));

        ui.SetMainMenuVisible(false);
        ui.SelectTab(HubBunkerTab.Coop, notify: true);
        sceneCtrl.PushStateToUi();
        ui.SetCoopFeedback("Co-op-Lobby aktiv (Port 7777) — Lukas ist bereit, Mara wählt Loadout.", isWarning: false);
        sceneCtrl.SnapCameraToTargetPose();
        return "M37 Shot 04 Co-op Hub Lobby ready";
    }

    public static string CleanupCoopHubShowcase()
    {
        if (ZseGameApp.Instance != null && ZseGameApp.Instance.CoopSession != null)
        {
            ZseGameApp.Instance.CoopSession.StopCoopSession();
        }
        return "Co-op Hub Showcase cleaned up";
    }

    public static string SetupCoopRemoteSurvivorInRaid()
    {
        Application.runInBackground = true;
        RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
        ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        RaidAuthorityNetworkState netState = UnityEngine.Object.FindAnyObjectByType<RaidAuthorityNetworkState>();
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        if (coord == null || player == null || netState == null)
        {
            throw new Exception("Map01_Lindenstrasse not active in PlayMode.");
        }

        if (coord.CurrentPhase != GameLoopPhase.InRaid)
        {
            coord.RequestStartRaid(coord.Session.Config.CreateDefaultLoadoutSelection());
        }

        HubOverlayController hubOverlay = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
        if (hubOverlay != null && hubOverlay.Root != null)
        {
            hubOverlay.Root.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        // Re-enable scene's real First-Person Main Camera (Cinemachine + FP weapon rig) and destroy showcase camera
        GameObject oldShowcaseCam = GameObject.Find("__M37ShowcaseCam");
        if (oldShowcaseCam != null) UnityEngine.Object.DestroyImmediate(oldShowcaseCam);
        GameObject oldTracer = GameObject.Find("__M37ShowcaseTracer");
        if (oldTracer != null) UnityEngine.Object.DestroyImmediate(oldTracer);

        RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
        if (hud != null) hud.SetHudVisible(true);

        BootstrapHudController bootHud = UnityEngine.Object.FindAnyObjectByType<BootstrapHudController>();
        if (bootHud != null && bootHud.Root != null)
        {
            bootHud.Root.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (c != null && c.gameObject.name != "__M37ShowcaseCam")
            {
                c.enabled = true;
            }
        }

        // Place First-Person player cleanly on asphalt street facing south so warm sunlight front-lights remote Co-op teammate
        Vector3 streetCenter = SampleOnNavMesh(new Vector3(304.0f, 0f, 336.0f), terrain);
        Vector3 playerPos = SampleOnNavMesh(streetCenter + new Vector3(0.35f, 0f, 2.75f), terrain);
        Vector3 teammatePos = SampleOnNavMesh(streetCenter + new Vector3(0.15f, 0f, -0.35f), terrain);

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = playerPos + Vector3.up * 0.05f;
        Vector3 lookDir = teammatePos - playerPos;
        lookDir.y = 0f;
        player.transform.rotation = lookDir.sqrMagnitude > 0.01f
            ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
            : Quaternion.LookRotation(Vector3.back, Vector3.up);
        if (cc != null) cc.enabled = true;
        player.SyncLookFromTransform();

        // Snap Main Camera directly to CameraTarget if Cinemachine has damping
        Transform camTarget = player.transform.Find("CameraTarget");
        Camera mainCam = Camera.main;
        if (mainCam != null && camTarget != null)
        {
            mainCam.transform.position = camTarget.position;
            mainCam.transform.rotation = camTarget.rotation;
        }

        // Hide nearby enemies so Shot 05 focuses cleanly on First-Person weapon + remote 3D Survivor teammate
        foreach (ZombieEnemyController z in UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include)) z.gameObject.SetActive(false);
        foreach (RaiderEnemyController r in UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include)) r.gameObject.SetActive(false);

        // Spawn visible 3D remote Co-op teammate right ahead on the Lindenstrasse street (facing player, front-lit!)
        GameObject oldAv = GameObject.Find("__M37ShowcaseRemoteAvatar");
        if (oldAv != null) UnityEngine.Object.DestroyImmediate(oldAv);
        var avGo = new GameObject("__M37ShowcaseRemoteAvatar");
        CoopRemotePlayerAvatar avatar = avGo.AddComponent<CoopRemotePlayerAvatar>();
        avatar.Initialize(42UL, "Lukas", netState.RemoteSurvivorAvatarTemplate, netState.RemoteSurvivorAnimatorController);
        avatar.ApplyReplicatedState(teammatePos, 15f, hasMelee: true, hasFirearm: true, isDead: false, "Lukas");
        avatar.transform.position = teammatePos;
        avatar.transform.rotation = Quaternion.Euler(0f, 15f, 0f);

        return $"M37 Shot 05 Co-op Remote 3D Survivor in First-Person Raid ready (mainCam={(mainCam != null ? mainCam.name : "null")})";
    }

    private static void PrepareMap01CameraAndHideHud(out Vector3 streetCenter, out Terrain terrain)
    {
        Application.runInBackground = true;
        terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
        if (hud != null) hud.SetHudVisible(false);

        HubOverlayController hubOverlay = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
        if (hubOverlay != null && hubOverlay.Root != null)
        {
            hubOverlay.Root.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        BootstrapHudController bootHud = UnityEngine.Object.FindAnyObjectByType<BootstrapHudController>();
        if (bootHud != null && bootHud.Root != null)
        {
            bootHud.Root.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (c != null) c.enabled = false;
        }

        GameObject oldTracer = GameObject.Find("__M37ShowcaseTracer");
        if (oldTracer != null) UnityEngine.Object.DestroyImmediate(oldTracer);

        streetCenter = SampleOnNavMesh(new Vector3(304.0f, 0f, 336.0f), terrain);
    }

    private static void PlaceShowcaseCamera(Vector3 pos, Vector3 lookAt, float fov)
    {
        GameObject oldCam = GameObject.Find("__M37ShowcaseCam");
        if (oldCam != null) UnityEngine.Object.DestroyImmediate(oldCam);
        var camGo = new GameObject("__M37ShowcaseCam");
        Camera cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 650f;
        var urp = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camGo.transform.position = pos;
        camGo.transform.LookAt(lookAt);
    }

    private static Vector3 SampleOnNavMesh(Vector3 p, Terrain terrain)
    {
        p.y = terrain != null ? terrain.SampleHeight(p) : p.y;
        if (NavMesh.SamplePosition(p, out NavMeshHit h, 8f, NavMesh.AllAreas))
        {
            return h.position;
        }
        return p;
    }

    private static void PoseZombie(ZombieEnemyController z, Vector3 pos, Vector3 lookTarget, float speed, bool chasing)
    {
        z.gameObject.SetActive(true);
        z.ResetForNewRaid();
        if (z.NavAgent != null)
        {
            if (z.NavAgent.isOnNavMesh) z.NavAgent.Warp(pos);
            z.NavAgent.enabled = false;
        }
        z.transform.position = pos;
        Vector3 dir = lookTarget - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f) z.transform.rotation = Quaternion.LookRotation(dir.normalized);
        z.enabled = false;
        if (z.CharacterAnimator != null)
        {
            z.CharacterAnimator.SetFloat("Speed", speed);
            z.CharacterAnimator.SetBool("IsChasing", chasing);
            z.CharacterAnimator.Update(0.35f);
        }
    }

    private static void PoseRaider(RaiderEnemyController r, RaiderCombatStyle style, Vector3 pos, Vector3 lookTarget, bool aiming, float speed)
    {
        r.gameObject.SetActive(true);
        r.ConfigureRaider(style == RaiderCombatStyle.FirearmLoud ? 2971 : 2972, useRandomStyle: false, explicitStyle: style);
        r.ResetForNewRaid(style == RaiderCombatStyle.FirearmLoud ? 971 : 972);
        if (r.NavAgent != null)
        {
            if (r.NavAgent.isOnNavMesh) r.NavAgent.Warp(pos);
            r.NavAgent.enabled = false;
        }
        r.transform.position = pos;
        Vector3 dir = lookTarget - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f) r.transform.rotation = Quaternion.LookRotation(dir.normalized);
        r.enabled = false;
        if (r.ActiveAnimator != null)
        {
            r.ActiveAnimator.SetFloat("Speed", speed);
            r.ActiveAnimator.SetBool("IsAiming", aiming);
            r.ActiveAnimator.Update(0.35f);
        }
    }
}
