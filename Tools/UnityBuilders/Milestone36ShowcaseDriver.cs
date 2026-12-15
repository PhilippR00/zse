using System;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// PlayMode Showcase Driver for Milestone 3.6 visual verification screenshot under Docs/Art/Milestone36/:
///   - m36_03_raider_vs_zombies_map.png (Firearm & Melee Raider silhouettes engaged with Zombies on Map01_Lindenstrasse)
/// </summary>
public static class Milestone36ShowcaseDriver
{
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

        if (hud != null)
        {
            hud.SetHudVisible(false);
        }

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

        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);

        Vector3 rFirePos = SampleOnNavMesh(streetCenter + new Vector3(-3.2f, 0f, -1.5f), terrain);
        Vector3 rMeleePos = SampleOnNavMesh(streetCenter + new Vector3(-1.4f, 0f, -3.4f), terrain);
        Vector3 z1Pos = SampleOnNavMesh(streetCenter + new Vector3(3.0f, 0f, 1.2f), terrain);
        Vector3 z2Pos = SampleOnNavMesh(streetCenter + new Vector3(4.5f, 0f, -1.6f), terrain);

        if (raiders.Length >= 2)
        {
            SetupStagedRaider(raiders[0], RaiderCombatStyle.FirearmLoud, rFirePos, z1Pos);
            SetupStagedRaider(raiders[1], RaiderCombatStyle.MeleeStealth, rMeleePos, z2Pos);
        }

        if (zombies.Length >= 2)
        {
            SetupStagedZombie(zombies[0], z1Pos, rFirePos);
            SetupStagedZombie(zombies[1], z2Pos, rMeleePos);
        }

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

        Vector3 camPos = streetCenter + new Vector3(-2.6f, 2.15f, 7.6f);
        Vector3 camLook = streetCenter + new Vector3(-0.2f, 1.12f, -0.8f);
        camGo.transform.position = camPos;
        camGo.transform.LookAt(camLook);

        return "Map01 Raider-vs-Zombies 3-faction showcase ready";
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
