using UnityEngine;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class ScorecardDriver
{
    public static string PrepareHub()
    {
        Application.runInBackground = true;
        return "Hub ready";
    }

    public static string EnterRaidDayCrowbar()
    {
        Application.runInBackground = true;
        var coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
        var player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        if (coord.CurrentPhase != GameLoopPhase.InRaid)
        {
            coord.RequestStartRaid(coord.Session.Config.CreateDefaultLoadoutSelection());
        }
        if (coord.Atmosphere != null && coord.Atmosphere.IsNight)
        {
            coord.RequestToggleTimeOfDay();
        }
        TeleportAndAim(player, new Vector3(-0.8f, 1.0f, -21.0f), yaw: 14f, pitch: -4f);
        return "Raid Day Crowbar framed";
    }

    public static string MoveToPharmacyPistol()
    {
        var coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
        var player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        var combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
        combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
        TeleportAndAim(player, new Vector3(1.5f, 1.0f, -2.0f), yaw: 52f, pitch: -5f);
        return "Pharmacy + Pistol framed";
    }

    public static string SwitchToQuarantineNightFlashlight()
    {
        var coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
        var player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        var combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
        if (coord.Atmosphere != null && !coord.Atmosphere.IsNight)
        {
            coord.RequestToggleTimeOfDay();
        }
        if (coord.Atmosphere != null && !coord.Atmosphere.IsFlashlightOn)
        {
            coord.RequestToggleFlashlight();
        }
        combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
        TeleportAndAim(player, new Vector3(-1.2f, 1.0f, -15.5f), yaw: 20f, pitch: -2f);
        return "Quarantine Night + Flashlight framed";
    }

    public static string TriggerBusyInfectionAndLoudExfil()
    {
        var coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
        var player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        var combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
        if (coord.Atmosphere != null && coord.Atmosphere.IsNight)
        {
            coord.RequestToggleTimeOfDay();
        }
        combat.RequestSwitchWeapon(ActiveWeaponSlot.Melee);
        TeleportAndAim(player, new Vector3(10.0f, 1.0f, -2.5f), yaw: -22f, pitch: -4f);
        coord.Infection.ForceInfect();
        coord.TickExtractionAndRaidTimer(0.1);
        coord.TickExtractionAndRaidTimer(3.6);
        return "Busy Infection + Loud Exfil framed";
    }

    private static void TeleportAndAim(ThirdPersonCapsuleController player, Vector3 pos, float yaw, float pitch)
    {
        if (player == null) return;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (cc != null) cc.enabled = true;
        player.SyncLookFromTransform();
        // Apply small pitch delta directly via ApplyLookDelta (delta.y negative pitches up)
        player.ApplyLookDelta(new Vector2(0f, -pitch / 0.14f));
    }
}
