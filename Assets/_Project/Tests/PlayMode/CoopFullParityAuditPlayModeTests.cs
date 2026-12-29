using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// ZSE Co-op Full Audit (v0.8.6) PlayMode regression suite covering all 10 mandatory
    /// end-to-end 2-Peer NGO, avatar, inventory, AI despawn protection, outpost, reload,
    /// item-use, exfil-ordering, progression, contract, HUD, sector-parity, and lifecycle checks.
    /// </summary>
    [TestFixture]
    public sealed class CoopFullParityAuditPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";
        private const string SectorsJsonPath = "Assets/_Project/Data/sectors.json";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();
        private string _tempSaveRoot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            ZseGameApp.DestroySingletonForTests();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch
                {
                    // Ignore transient OS file locks in Temp test folders.
                }
            }

            _tempSaveRoot = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Scenario01_DualFirearmCoop_SlotSwitch_InRaidModding_AvatarBackWeaponsAndFlashlight()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7840, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();

            // Register dual-firearm loadout: Slot 1 = 7.62 SKS (Optic), Slot 2 = 9mm SMG (Suppressor)
            ItemsAndLoadoutsConfig s1ICfg = ctx.HostCoordinator.Session.Config;
            ActiveRaidLoadout dualFirearmLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_dmr_sks", WeaponAttachmentFlags.Optic,
                "gun_smg_9mm", WeaponAttachmentFlags.Suppressor,
                s1ICfg.SecureContainerCapacity, s1ICfg,
                slot1AmmoItemId: "ammo_762",
                slot2AmmoItemId: "ammo_9mm");
            Assert.That(dualFirearmLoadout.TryAddInitialBackpackItem("ammo_762", 40), Is.True);
            Assert.That(dualFirearmLoadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);
            Assert.That(dualFirearmLoadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);

            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId,
                "Bravo",
                dualFirearmLoadout,
                activeSlotIndex: 0,
                baseMaxHealth: 100f,
                weaponCatalog: wCat,
                isInitialRegistration: false);
            ctx.HostNetAuth.PushAuthoritativeState();
            yield return null;

            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);
            Assert.That(p.Slot1WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(p.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // Add vertical grip on Host authoritative loadout so Client can attach it in-raid to Slot 1
            Assert.That(p.Loadout.TryAddFoundLoot("mod_vertical_grip", 1, false), Is.True);

            // Switch [1] -> [2] -> [3] (Unarmed) -> [1] and verify 3P avatar mirrors held/back weapons & empty hands on [3]
            ctx.HostCoordinator.ApplyClientWeaponSwitchOnHost(clientId, 1);
            ctx.HostNetAuth.PushAuthoritativeState();
            yield return null;
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)1));

            CoopRemotePlayerAvatar avatar = FindRemoteAvatar(ctx.HostNetAuth, clientId);
            Assert.That(avatar, Is.Not.Null);
            Assert.That(avatar.ActiveSlotIndex, Is.EqualTo((byte)1));

            // In-raid modding on Slot 1 MUST NOT overwrite Slot 2
            ctx.ClientNetAuth.RequestClientModifyWeaponAttachmentServerRpc(
                targetKind: (byte)RaidModWeaponTarget.EquippedSlot1,
                weaponPlacementId: string.Empty,
                modItemId: "mod_vertical_grip",
                attach: true,
                modInSecure: false);

            yield return PumpUntil(ctx, () => (p.Slot1Attachments & WeaponAttachmentFlags.VerticalGrip) != 0, 3.0f);
            Assert.That((p.Slot1Attachments & WeaponAttachmentFlags.Optic) != 0, Is.True);
            Assert.That((p.Slot1Attachments & WeaponAttachmentFlags.VerticalGrip) != 0, Is.True);
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"), "Modding Slot 1 must never overwrite Slot 2.");
            Assert.That(p.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor), "Slot 2 attachments must stay intact.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("mod_vertical_grip"), Is.EqualTo(0));

            // Switch to [3] (Unarmed) and toggle flashlight on via ServerRpc
            ctx.HostCoordinator.ApplyClientWeaponSwitchOnHost(clientId, 2);
            ctx.ClientNetAuth.RequestClientSetFlashlightServerRpc(true);

            yield return PumpUntil(ctx, () => p.IsFlashlightOn && p.ActiveSlotIndex == 2 && avatar.ActiveSlotIndex == 2 && avatar.IsFlashlightActive, 3.0f);

            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)2));
            Assert.That(p.IsActiveSlotFirearm(wCat), Is.False);
            Assert.That(avatar.ActiveSlotIndex, Is.EqualTo((byte)2));
            Assert.That(avatar.IsFlashlightActive, Is.True, "3P avatar must enable flashlight SpotLight when IsFlashlightOn is true.");

            // Switch back to Slot 1 and confirm flashlight turns off cleanly
            ctx.HostCoordinator.ApplyClientWeaponSwitchOnHost(clientId, 0);
            ctx.ClientNetAuth.RequestClientSetFlashlightServerRpc(false);
            yield return PumpUntil(ctx, () => !p.IsFlashlightOn && p.ActiveSlotIndex == 0 && avatar.ActiveSlotIndex == 0 && !avatar.IsFlashlightActive, 3.0f);
            Assert.That(avatar.ActiveSlotIndex, Is.EqualTo((byte)0));
            Assert.That(avatar.IsFlashlightActive, Is.False);

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario02_ModdedWeaponDrop_CrossPlayerPickup_AntiDoubleDelete_AndUnownedDropReject()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7841, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            WeaponAttachmentFlags smgMods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic;
            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;

            // Give Client Slot 1 = SKS, Slot 2 = empty
            ActiveRaidLoadout dual = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_dmr_sks", WeaponAttachmentFlags.None,
                string.Empty, WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            dual.TryAddInitialBackpackItem("ammo_762", 30);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", dual, 0, 100f, wCat, isInitialRegistration: false);

            // 1. Exploit reject: attempting to drop an unowned weapon must NOT spawn a world drop
            int dropsBeforeReject = ctx.HostCoordinator.DynamicLootContainers.Count;
            ctx.ClientNetAuth.RequestClientDropWorldItemServerRpc(
                "gun_sniper_308",
                1,
                ctx.ClientController.transform.position,
                Vector3.forward,
                (ushort)WeaponAttachmentFlags.Scope6x);
            for (int i = 0; i < 6; i++)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                yield return null;
            }
            Assert.That(ctx.HostCoordinator.DynamicLootContainers.Count, Is.EqualTo(dropsBeforeReject),
                "Unowned weapon drop RPC must be rejected on Host.");

            // 2. Host drops a modded SMG beside Client; Client picks it up -> keeps mods & fills free Slot 2
            Vector3 clientPos = ctx.ClientController.transform.position;
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, clientPos.x, clientPos.y, clientPos.z);
            LootContainerInteractable moddedDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "gun_smg_9mm", 1, clientPos, Vector3.forward, smgMods);
            Assert.That(moddedDrop, Is.Not.Null);
            moddedDrop.transform.position = clientPos + new Vector3(0.35f, 0f, 0.35f);
            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return null;

            bool pickedUp = ctx.HostCoordinator.TryLootNearestContainerForClientOnHost(
                clientId, clientPos, out string lootedItemId, out _, out _, out WeaponAttachmentFlags lootedAtt);
            Assert.That(pickedUp, Is.True);
            Assert.That(lootedItemId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(lootedAtt, Is.EqualTo(smgMods), "Cross-player pickup must preserve exact WeaponAttachmentFlags.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("gun_smg_9mm"), Is.GreaterThanOrEqualTo(1));

            // Equip picked-up modded SMG -> auto-fills free Slot 2 without overwriting Slot 1
            ctx.HostCoordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                slot1WeaponId: "gun_dmr_sks",
                slot1Attachments: WeaponAttachmentFlags.None,
                slot2WeaponId: "gun_smg_9mm",
                slot2Attachments: smgMods,
                activeAmmoItemId: "ammo_762",
                totalAmmo: 30,
                activeSlotIndex: 0,
                actionKind: 0,
                targetSlotIndex: 1,
                toOrFromSecure: false);
            Assert.That(p.Slot1WeaponId, Is.EqualTo("gun_dmr_sks"), "Equip into free Slot 2 must preserve Slot 1.");
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Slot2Attachments, Is.EqualTo(smgMods), "Equipped cross-player weapon must preserve exact WeaponAttachmentFlags.");

            // 3. Atomic drop from Slot 2 via actionKind=3 removes weapon once and spawns exactly 1 world drop
            int activeDropsBefore = CountActiveDynamicDrops(ctx.HostCoordinator);
            ctx.HostCoordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                slot1WeaponId: "gun_dmr_sks",
                slot1Attachments: WeaponAttachmentFlags.None,
                slot2WeaponId: string.Empty,
                slot2Attachments: WeaponAttachmentFlags.None,
                activeAmmoItemId: "ammo_762",
                totalAmmo: 30,
                activeSlotIndex: 0,
                actionKind: 3,
                targetSlotIndex: 1,
                toOrFromSecure: false);

            Assert.That(p.Slot2WeaponId, Is.Empty, "Atomic drop must clear Slot 2.");
            Assert.That(CountActiveDynamicDrops(ctx.HostCoordinator), Is.EqualTo(activeDropsBefore + 1),
                "Atomic drop must spawn exactly 1 world drop (no double-delete or double-spawn).");

            // Repeating the same drop RPC for already-empty Slot 2 must spawn 0 extra drops
            ctx.HostCoordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                slot1WeaponId: "gun_dmr_sks",
                slot1Attachments: WeaponAttachmentFlags.None,
                slot2WeaponId: string.Empty,
                slot2Attachments: WeaponAttachmentFlags.None,
                activeAmmoItemId: "ammo_762",
                totalAmmo: 30,
                activeSlotIndex: 0,
                actionKind: 3,
                targetSlotIndex: 1,
                toOrFromSecure: false);
            Assert.That(CountActiveDynamicDrops(ctx.HostCoordinator), Is.EqualTo(activeDropsBefore + 1));

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario03_BidirectionalInventory_TransferSplit_AndIssue52BackpackOnlyAmmo()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7842, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;

            // Put 9mm ammo ONLY inside Secure Container (Issue #52: must NOT be reloadable!)
            ActiveRaidLoadout loadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_pistol_9mm", WeaponAttachmentFlags.None,
                string.Empty, WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(loadout.TryAddInitialSecureItem("ammo_9mm", 24), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", loadout, 0, 100f, wCat, isInitialRegistration: false);
            ctx.HostCoordinator.ParticipantSystem.UpdateAmmoAndSurvival(clientId, 4, p.AmmoReserve, p.LegStamina, p.ArmStamina);
            p.SyncLegacySlotViews(wCat);

            Assert.That(ctx.HostCoordinator.ParticipantSystem.TryStartParticipantReload(clientId, wCat), Is.False,
                "Issue #52: Ammo in Secure Container must NOT be reloadable.");

            // Transfer ammo from Secure -> Backpack via ServerRpc
            ctx.ClientNetAuth.RequestClientInventoryTransferServerRpc("ammo_9mm", 24, 0, fromSecure: true);
            yield return PumpUntil(ctx, () => p.Loadout.BackpackGrid.GetCount("ammo_9mm") == 24, 3.0f);

            Assert.That(p.Loadout.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(0));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(24));

            // Now reload succeeds because ammo is in Backpack!
            Assert.That(ctx.HostCoordinator.ParticipantSystem.TryStartParticipantReload(clientId, wCat), Is.True,
                "After transferring ammo to Backpack, reload must succeed immediately.");
            ctx.HostCoordinator.ParticipantSystem.CancelParticipantReload(clientId);

            // Split stack inside Backpack via ServerRpc
            int placementsBefore = p.Loadout.BackpackGrid.Placements.Count;
            ctx.ClientNetAuth.RequestClientInventorySplitServerRpc("ammo_9mm", 10, inSecure: false);
            yield return PumpUntil(ctx, () => p.Loadout.BackpackGrid.Placements.Count > placementsBefore, 3.0f);

            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(24), "Stack split must conserve total quantity.");
            Assert.That(p.Loadout.BackpackGrid.Placements.Count, Is.EqualTo(placementsBefore + 1));

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario04_AntiDuplication_DownedLootBlock_RaiderLootBag_And32DropCapKeyPriority()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7843, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            // 1. Same container looted by Host and Client grants item exactly 1x
            Vector3 hostPos = ctx.HostCoordinator.PlayerController.transform.position;
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, hostPos.x, hostPos.y, hostPos.z);
            LootContainerInteractable sharedDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "med_medkit", 1, hostPos, Vector3.forward);
            Assert.That(sharedDrop, Is.Not.Null);
            sharedDrop.transform.position = hostPos + new Vector3(0.3f, 0f, 0.3f);

            int hostMedsBefore = ctx.HostCoordinator.Session.CurrentRaid.GetTotalCount("med_medkit");
            int clientMedsBefore = p.Loadout.BackpackGrid.GetCount("med_medkit");
            bool hostWon = ctx.HostCoordinator.TryLootNearestContainerAtPosition(hostPos);
            bool clientWon = ctx.HostCoordinator.TryLootNearestContainerForClientOnHost(
                clientId, hostPos, out _, out _, out _, out _);
            Assert.That(hostWon ^ clientWon, Is.True, "Exactly one peer may claim a shared loot drop (anti-duplication).");
            Assert.That(
                (ctx.HostCoordinator.Session.CurrentRaid.GetTotalCount("med_medkit") - hostMedsBefore) +
                (p.Loadout.BackpackGrid.GetCount("med_medkit") - clientMedsBefore),
                Is.EqualTo(1));

            // 2. Downed client cannot loot
            LootContainerInteractable downedTestDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "med_bandage", 1, hostPos, Vector3.forward);
            downedTestDrop.transform.position = hostPos + new Vector3(0.25f, 0f, 0.25f);
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, p.MaxHealth + 20f);
            Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(ctx.HostCoordinator.TryLootNearestContainerForClientOnHost(
                clientId, hostPos, out _, out _, out _, out _), Is.False,
                "Downed client must be blocked from looting.");
            Assert.That(downedTestDrop.IsLooted, Is.False);

            // 3. > 32 drops: key_raider_outpost stays in snapshot and IsRaiderLootBag replicates!
            for (int i = 0; i < 34; i++)
            {
                LootContainerInteractable filler = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                    "ammo_9mm", 6, hostPos, Vector3.forward);
                filler.transform.position = hostPos + new Vector3(i * 0.4f, 0f, 1.5f);
            }

            LootContainerInteractable raiderBag = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "med_bandage", 2, hostPos, Vector3.forward);
            raiderBag.SetIsRaiderLootBag(true);
            raiderBag.transform.position = hostPos + new Vector3(120f, 0f, 120f);

            LootContainerInteractable outpostKey = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "key_raider_outpost", 1, hostPos, Vector3.forward);
            outpostKey.transform.position = hostPos + new Vector3(220f, 0f, 220f);

            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return PumpUntil(ctx, () =>
            {
                CoopWorldDropNetEntry[] drops = ctx.ClientNetAuth.WorldEntitiesSnapshot.Value.DynamicDrops;
                if (drops == null || drops.Length == 0) return false;
                for (int i = 0; i < drops.Length; i++)
                {
                    if (drops[i].ItemId == "key_raider_outpost") return true;
                }
                return false;
            }, 3.0f);

            CoopWorldDropNetEntry[] syncedDrops = ctx.ClientNetAuth.WorldEntitiesSnapshot.Value.DynamicDrops;
            Assert.That(syncedDrops, Is.Not.Null);
            Assert.That(syncedDrops.Length, Is.LessThanOrEqualTo(32), "DynamicDrops cap must stay at 32.");

            bool sawKey = false;
            bool sawRaiderBag = false;
            for (int i = 0; i < syncedDrops.Length; i++)
            {
                if (syncedDrops[i].ItemId == "key_raider_outpost") sawKey = true;
                if (syncedDrops[i].DropId == raiderBag.DynamicDropId && syncedDrops[i].IsRaiderLootBag) sawRaiderBag = true;
            }
            Assert.That(sawKey, Is.True, "key_raider_outpost must survive the 32-drop snapshot cap.");
            Assert.That(sawRaiderBag, Is.True, "IsRaiderLootBag must replicate in CoopWorldDropNetEntry.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario05_MultiPlayerZombieDespawnProtection_ClientFarFromHost()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7844, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            Vector3 hostPos = ctx.HostCoordinator.PlayerController.transform.position;
            Vector3 farClientPos = hostPos + new Vector3(190f, 0f, 0f);
            float farClientYaw = 90f; // Looking along +X
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, farClientPos.x, farClientPos.y, farClientPos.z);
            ctx.HostNetAuth.ApplyValidatedClientPoseOnServer(clientId, farClientPos, farClientYaw, hasMelee: false, hasFirearm: true, displayName: "Bravo");
            ctx.HostNetAuth.PushAuthoritativeState();
            yield return null;

            var positions = new List<Vector3>(4);
            var forwards = new List<Vector3>(4);
            ctx.HostNetAuth.GatherActiveSquadPositionsAndForwards(
                hostPos, Vector3.back, hostIsActive: true, positions, forwards);

            Assert.That(positions.Count, Is.EqualTo(2));
            Assert.That(forwards.Count, Is.EqualTo(2));

            // Remote client forward must be real XZ vector (+X), NOT Zero
            Vector3 remoteFwd = forwards[1];
            Assert.That(remoteFwd.sqrMagnitude, Is.GreaterThan(0.9f), "Remote client forward must be a unit XZ vector, never Zero.");
            Assert.That(remoteFwd.x, Is.GreaterThan(0.9f));

            var simPositions = new List<SimVector3>(2);
            var simForwards = new List<SimVector3>(2);
            for (int i = 0; i < positions.Count; i++)
            {
                simPositions.Add(new SimVector3(positions[i].x, positions[i].y, positions[i].z));
                simForwards.Add(new SimVector3(forwards[i].x, 0f, forwards[i].z));
            }

            Vector3 zombieInFarClientView = farClientPos + new Vector3(25f, 0f, 0f);
            var simZombie = new SimVector3(zombieInFarClientView.x, zombieInFarClientView.y, zombieInFarClientView.z);
            Assert.That(
                OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(simZombie, simPositions, simForwards, 160f),
                Is.True,
                "Issue #211: Zombie in remote client's 145-deg cone > 160m from Host must be marked visible.");
            Assert.That(
                OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(simZombie, isAlerted: false, simPositions, simForwards, 158f),
                Is.True,
                "Issue #211: Visible calm zombie in front of far remote client must be protected from despawn.");

            // Dead/extracted client must be excluded from squad positions & forwards
            ctx.HostCoordinator.ParticipantSystem.MarkExtracted(clientId, isInfected: false);
            positions.Clear();
            forwards.Clear();
            ctx.HostNetAuth.GatherActiveSquadPositionsAndForwards(
                hostPos, Vector3.back, hostIsActive: true, positions, forwards);
            Assert.That(positions.Count, Is.EqualTo(1), "Extracted client must be excluded from zombie visibility/despawn lists.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario06_RaiderOutpostChest_TripwireDownedBlock_AndPerTargetFlashlightSight()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7845, ctx, withHud: false);

            ulong hostId = ctx.HostCoordinator.LocalClientId;
            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            // 1. Per-target flashlight AI sight multiplier (Host OFF vs Client ON vs Night stealth modifier)
            ctx.HostCoordinator.ApplyClientSetFlashlightOnHost(hostId, false);
            ctx.HostCoordinator.ApplyClientSetFlashlightOnHost(clientId, true);
            float hostNightMul = ctx.HostCoordinator.ResolveParticipantEnemySightMultiplier(hostId, isNight: true);
            float clientNightMul = ctx.HostCoordinator.ResolveParticipantEnemySightMultiplier(clientId, isNight: true);
            Assert.That(clientNightMul, Is.GreaterThan(hostNightMul),
                "Client with flashlight ON must have larger enemy sight multiplier than Host with flashlight OFF.");

            // Apply Night stealth modifier to Client -> sight multiplier scales independently from Host
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(ctx.HostCoordinator.Session.Config);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(50));
            SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_stamina_economy", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_stamina_economy", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_shadow_walker", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_shadow_walker", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_infection_resistance", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_infection_resistance", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_blood_clotting", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_blood_clotting", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_night_adaptation", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_night_adaptation", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_capstone_zone_ghost", csCfg);
            PlayerProgressionModifiers stealthMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            p.ApplyProgressionModifiers(stealthMods);
            float clientStealthMul = ctx.HostCoordinator.ResolveParticipantEnemySightMultiplier(clientId, isNight: true);
            Assert.That(clientStealthMul, Is.LessThan(clientNightMul), "Night stealth modifier must scale per-participant.");

            // 2. Outpost chest & tripwire downed block + SetIsNightRaid
            RaiderOutpostRuntime outpost = ctx.HostCoordinator.LargeMapRuntime != null
                ? ctx.HostCoordinator.LargeMapRuntime.OutpostRuntime
                : null;
            if (outpost != null && outpost.OutpostChest != null)
            {
                outpost.OutpostChest.SetIsNightRaid(true);
                Assert.That(outpost.OutpostChest.IsNightRaid, Is.True);

                Vector3 chestPos = outpost.OutpostChest.transform.position;
                ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, chestPos.x, chestPos.y, chestPos.z);
                p.Loadout.TryAddFoundLoot("key_raider_outpost", 1, false);
                ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, p.MaxHealth + 10f);
                Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Downed));

                ctx.ClientNetAuth.RequestClientOpenOutpostChestServerRpc(chestPos);
                if (outpost.Tripwires != null && outpost.Tripwires.Count > 0 && outpost.Tripwires[0] != null)
                {
                    ctx.ClientNetAuth.RequestClientDisarmTripwireServerRpc(0, outpost.Tripwires[0].transform.position);
                }

                for (int i = 0; i < 6; i++)
                {
                    ctx.HostNetAuth.PushAuthoritativeState();
                    yield return null;
                }

                Assert.That(outpost.OutpostChest.IsOpened, Is.False, "Downed client must be blocked from opening outpost chest.");
                if (outpost.Tripwires != null && outpost.Tripwires.Count > 0 && outpost.Tripwires[0] != null)
                {
                    Assert.That(outpost.Tripwires[0].IsDisarmed, Is.False, "Downed client must be blocked from disarming tripwire.");
                }
            }

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario07_TimedReload_ShotgunSwitchAbort_TimedItemUse_DirectionalDamage_AndLean()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7846, ctx, withHud: true);

            ulong hostId = ctx.HostCoordinator.LocalClientId;
            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;

            // 1. Timed magazine reload (must NOT be 0.0 s instant!)
            ActiveRaidLoadout loadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_pistol_9mm", WeaponAttachmentFlags.None,
                "gun_shotgun_12g", WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 40), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_12g", 16), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 2), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", loadout, 0, 100f, wCat, isInitialRegistration: false);

            ctx.HostCoordinator.ParticipantSystem.UpdateAmmoAndSurvival(clientId, 4, p.AmmoReserve, p.LegStamina, p.ArmStamina);
            p.SyncLegacySlotViews(wCat);
            ctx.HostCoordinator.ApplyClientReloadOnHost(clientId);
            Assert.That(p.IsReloading, Is.True, "Reload must start timed reload state (not 0.0 s instant).");
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(4), "Magazine must not be instantly refilled on reload start.");

            // Wait for timed reload completion
            yield return PumpUntil(ctx, () => !p.IsReloading && p.Slot1AmmoInMag > 4, 4.0f);
            Assert.That(p.IsReloading, Is.False);
            Assert.That(p.Slot1AmmoInMag, Is.GreaterThan(4));

            // 2. 12G Shotgun reload aborts cleanly on [1] <-> [2] switch preserving loaded shells
            ctx.HostCoordinator.ApplyClientWeaponSwitchOnHost(clientId, 1);
            int sgCap = wCat.BuildWeaponStatsSnapshot("gun_shotgun_12g", WeaponAttachmentFlags.None).MagazineCapacity;
            ctx.HostCoordinator.ParticipantSystem.UpdateAmmoAndSurvival(clientId, Math.Max(0, sgCap - 3), p.AmmoReserve, p.LegStamina, p.ArmStamina);
            p.SyncLegacySlotViews(wCat);
            ctx.HostCoordinator.ApplyClientReloadOnHost(clientId);
            Assert.That(p.IsReloading, Is.True);
            int shellsBeforeSwitch = p.Slot2AmmoInMag;
            ctx.HostCoordinator.ApplyClientWeaponSwitchOnHost(clientId, 0);
            Assert.That(p.IsReloading, Is.False, "Switching slots must abort 12G shotgun reload.");
            Assert.That(p.Slot2AmmoInMag, Is.GreaterThanOrEqualTo(shellsBeforeSwitch));

            // 3. Timed consumable item-use on Client (IsUsingItem == true, cancel works, completion heals)
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, 30f, causesBleed: true, bleedRoll01: 0.0);
            ctx.HostCoordinator.ApplyClientUseItemOnHost(clientId, "med_bandage", null, fromSecure: false);
            Assert.That(p.IsUsingItem, Is.True, "Client consumable must start timed item-use.");
            ctx.HostNetAuth.PushAuthoritativeState();
            yield return PumpUntil(ctx, () =>
                ctx.ClientCoord.TryGetActiveClientItemUseState(out string usingId, out _, out _, out _) &&
                !string.IsNullOrEmpty(usingId), 2.0f);
            Assert.That(ctx.ClientController.MoveSpeedMultiplier, Is.LessThanOrEqualTo(0.60f),
                "Client timed item use must apply 0.55x move-speed slow.");
            Assert.That(ctx.HostCoordinator.ParticipantSystem.CancelActiveItemUse(clientId), Is.True);
            Assert.That(p.IsUsingItem, Is.False);
            Assert.That(p.Survival.IsBleeding, Is.True);

            // 4. Directional damage triggered on Host via friendly fire
            CoopRaidParticipantState hostState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(hostId);
            if (hostState != null)
            {
                ctx.HostCoordinator.DirectionalDamageTracker.Clear();
                CoopDamageResult ff = ctx.HostCoordinator.ApplyFriendlyFireOnHost(clientId, hostId, 10, isFirearm: true);
                if (ff.Applied)
                {
                    Assert.That(ctx.HostCoordinator.DirectionalDamageTracker.ActiveCount, Is.GreaterThan(0),
                        "Friendly fire must trigger directional damage indicator on Host target.");
                }
            }

            // 5. Lean sync through real NGO SubmitClientCombatPoseServerRpc -> SquadPose -> CoopRemotePlayerAvatar
            CoopRemotePlayerAvatar avatar = FindRemoteAvatar(ctx.HostNetAuth, clientId);
            Assert.That(avatar, Is.Not.Null);
            Vector3 leanPos = ctx.ClientController.transform.position;
            yield return PumpUntil(ctx, () =>
            {
                ctx.ClientNetAuth.SubmitClientCombatPoseServerRpc(
                    leanPos, 0f, false, true, 0, 0, string.Empty, "gun_pistol_9mm",
                    isAiming: false, actionEventSeq: 0, actionEventKind: 0, sprintRequested: false,
                    displayName: "Bravo", isGrounded: true, leanNormalized: 100);
                return Mathf.Abs(avatar.CurrentLeanNormalized) > 0.05f;
            }, 3.0f);
            Assert.That(Mathf.Abs(avatar.CurrentLeanNormalized), Is.GreaterThan(0.05f),
                "CoopRemotePlayerAvatar must smoothly apply replicated LeanNormalized.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario08_DownedReviveRateLimit_ExfilOrders_HostBleedoutSpectator_AndHubPersistence()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7847, ctx, withHud: false);

            ulong hostId = ctx.HostCoordinator.LocalClientId;
            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            // 1. Server revive rate-limit: spamming remote revive RPC in same frame must NOT insta-revive
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, p.MaxHealth + 25f);
            Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            for (int i = 0; i < 10; i++)
            {
                ctx.HostCoordinator.ApplyReviveHoldOnHost(hostId, clientId, 5.0f, useServerClockRateLimit: true);
            }
            Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Downed),
                "Same-frame revive RPC spam must be rate-limited by server clock.");
            Assert.That(p.ReviveProgress01, Is.LessThan(0.5f));

            // 2. Host-Extracts-First: revive Client so Client is Alive, mark Host Extracted, verify Timer advances & MIA preserves Host Exfil!
            ctx.HostCoordinator.ParticipantSystem.TryStartOrHoldRevive(hostId, clientId, 10.0, distanceMeters: 1.0f);
            Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Alive));
            ctx.HostCoordinator.ParticipantSystem.MarkExtracted(hostId, isInfected: false);

            MethodInfo enterHostSpec = typeof(RaidGameCoordinator).GetMethod(
                "EnterHostSpectatorPendingFinish",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(enterHostSpec, Is.Not.Null);
            enterHostSpec.Invoke(ctx.HostCoordinator, new object[] { true, false, RaidOutcome.Extracted });
            Assert.That(ctx.HostCoordinator.IsSpectating, Is.True);
            Assert.That(ctx.HostCoordinator.IsHostActiveInWorld, Is.False);

            double elapsedBefore = ctx.HostCoordinator.Extraction.RaidElapsedSeconds;
            Assert.That(ctx.HostCoordinator.TickExtractionAndRaidTimer(5.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(ctx.HostCoordinator.Extraction.RaidElapsedSeconds, Is.EqualTo(elapsedBefore + 5.0).Within(0.05),
                "Raid timer must NOT freeze after Host extracts before Client.");

            // Expire remaining raid timer -> Client goes MIA, Host finishes as Extracted (NOT Died/DiedMia!)
            double remaining = ctx.HostCoordinator.Extraction.RaidRemainingSeconds + 5.0;
            Assert.That(ctx.HostCoordinator.TickExtractionAndRaidTimer(remaining), Is.EqualTo(RaidTimerUpdateResult.ExpiredMia));
            Assert.That(ctx.HostCoordinator.Session.Phase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(ctx.HostCoordinator.Session.LastSummary, Is.Not.Null);
            Assert.That(ctx.HostCoordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Extracted),
                "Extracted Host must NEVER be overwritten as Died/MIA when remaining squad expires.");

            // 3. Client-Extracts-First detailed outcome + kill breakdown + Night bonus + HasRecordedClientOutcome
            ctx.ClientCoord.ApplyAuthoritativeClientRaidOutcomeDetailed(
                extracted: true,
                isInfected: false,
                kills: 7,
                zombieKills: 5,
                raiderKills: 2,
                headshotKills: 3,
                raidDurationSeconds: 180f,
                isNightRaid: true);
            Assert.That(ctx.ClientCoord.HasRecordedClientOutcome, Is.True);
            Assert.That(ctx.ClientCoord.Session.LastSummary, Is.Not.Null);
            Assert.That(ctx.ClientCoord.Session.LastSummary.Kills, Is.EqualTo(7));
            Assert.That(ctx.ClientCoord.Session.LastSummary.ZombieKills, Is.EqualTo(5));
            Assert.That(ctx.ClientCoord.Session.LastSummary.RaiderKills, Is.EqualTo(2));
            Assert.That(ctx.ClientCoord.Session.LastSummary.HeadshotKills, Is.EqualTo(3));
            Assert.That(ctx.ClientCoord.Session.LastSummary.IsNightRaid, Is.True);

            // 4. Hub persistence parity: Exfil preserves Dual-Slot + Mods + Secure & strips key_raider_outpost; Death drops Slots + Backpack, keeps Secure
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            WeaponAttachmentFlags smgMods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic;

            var exfilSession = new HubRaidSession(iCfg, weaponCatalog: wCat);
            int exfilAntidotesBefore = exfilSession.Profile.Stash.GetCount("med_antidote");
            exfilSession.Profile.AddToStash("gun_dmr_sks", 1);
            exfilSession.Profile.AddToStash("gun_smg_9mm", 1, smgMods);
            var sel = new LoadoutSelection(true, "gun_dmr_sks", WeaponAttachmentFlags.None, true, "gun_smg_9mm", smgMods, 0, false, 0, 0, 0, 0);
            Assert.That(exfilSession.TryStartRaid(sel), Is.True);
            Assert.That(exfilSession.TryAddRaidLoot("key_raider_outpost", 1, preferSecureContainer: false), Is.True);
            Assert.That(exfilSession.TryAddRaidLoot("med_antidote", 1, preferSecureContainer: true), Is.True);
            Assert.That(exfilSession.CompleteExtraction(false, 120.0, 4, 3, 1, 2), Is.True);
            Assert.That(exfilSession.Profile.Stash.GetCount("gun_dmr_sks"), Is.EqualTo(1));
            Assert.That(exfilSession.Profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(1));
            Assert.That(exfilSession.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(exfilAntidotesBefore + 1));
            Assert.That(exfilSession.Profile.Stash.GetCount("key_raider_outpost"), Is.EqualTo(0), "Raid-only key_raider_outpost must clear on Exfil.");

            var deathSession = new HubRaidSession(iCfg, weaponCatalog: wCat);
            int deathBandagesBefore = deathSession.Profile.Stash.GetCount("med_bandage");
            int deathAntidotesBefore = deathSession.Profile.Stash.GetCount("med_antidote");
            deathSession.Profile.AddToStash("gun_dmr_sks", 1);
            deathSession.Profile.AddToStash("gun_smg_9mm", 1, smgMods);
            Assert.That(deathSession.TryStartRaid(sel), Is.True);
            Assert.That(deathSession.TryAddRaidLoot("med_bandage", 2, preferSecureContainer: false), Is.True);
            Assert.That(deathSession.TryAddRaidLoot("med_antidote", 1, preferSecureContainer: true), Is.True);
            Assert.That(deathSession.CompleteDeath(RaidOutcome.Died, 60.0, 1), Is.True);
            Assert.That(deathSession.Profile.Stash.GetCount("gun_dmr_sks"), Is.EqualTo(0));
            Assert.That(deathSession.Profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(0));
            Assert.That(deathSession.Profile.Stash.GetCount("med_bandage"), Is.EqualTo(deathBandagesBefore));
            Assert.That(deathSession.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(deathAntidotesBefore + 1), "Secure container must survive Death.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            // 5. Host-Bleedout-Spectator: while Client is alive, Host enters bleedout spectator and finishes cleanly when Client extracts
            var ctxBleed = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7852, ctxBleed, withHud: false);
            ulong bleedHostId = ctxBleed.HostCoordinator.LocalClientId;
            ulong bleedClientId = ctxBleed.ClientNm.LocalClientId;
            ctxBleed.HostCoordinator.ParticipantSystem.MarkDead(bleedHostId);
            MethodInfo enterHostSpec2 = typeof(RaidGameCoordinator).GetMethod(
                "EnterHostSpectatorPendingFinish",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(enterHostSpec2, Is.Not.Null);
            enterHostSpec2.Invoke(ctxBleed.HostCoordinator, new object[] { false, false, RaidOutcome.Died });
            Assert.That(ctxBleed.HostCoordinator.IsSpectating, Is.True);
            Assert.That(ctxBleed.HostCoordinator.IsHostActiveInWorld, Is.False);
            ctxBleed.HostCoordinator.ApplyClientExtractOnHost(bleedClientId);
            Assert.That(ctxBleed.HostCoordinator.Session.Phase, Is.EqualTo(GameLoopPhase.RaidSummary),
                "Host in bleedout spectator must finish cleanly without softlock once last Client extracts.");
            Assert.That(ctxBleed.HostCoordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Died));

            ctxBleed.ClientNm.Shutdown();
            ctxBleed.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario09_ClientMaxHpBonus_BufferedContractEvents_SceneSector_AndSquadHud()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7848, ctx, withHud: true);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            // 1. Client MaxHpBonus survives progression apply + dual-slot resync
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(ctx.HostCoordinator.Session.Config);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(50));
            SkillTreeSystem.TryAllocateSkill(profile, "skill_melee_basics", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_melee_basics", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_melee_basics", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_strength_carry", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_strength_carry", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_strength_carry", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_strength_carry", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_physique_vitality", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_physique_vitality", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_physique_vitality", csCfg);
            SkillTreeSystem.TryAllocateSkill(profile, "skill_physique_vitality", csCfg);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(mods.MaxHpBonus, Is.GreaterThan(0));

            p.ApplyProgressionModifiers(mods);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", p.Loadout, p.ActiveSlotIndex, baseMaxHealth: 100f,
                ctx.HostCoordinator.WeaponCatalog, isInitialRegistration: false);
            Assert.That(p.MaxHealth, Is.EqualTo(100f + mods.MaxHpBonus).Within(0.01f),
                "Client MaxHpBonus must survive dual-slot join/resync.");

            // 2. Early squad contract events buffer when _contractTracker is null
            FieldInfo trackerField = typeof(RaidGameCoordinator).GetField("_contractTracker", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo pendingField = typeof(RaidGameCoordinator).GetField("_pendingRemoteContractEvents", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(trackerField, Is.Not.Null);
            Assert.That(pendingField, Is.Not.Null);

            object savedTracker = trackerField.GetValue(ctx.ClientCoord);
            trackerField.SetValue(ctx.ClientCoord, null);
            var pendingList = pendingField.GetValue(ctx.ClientCoord) as List<CoopSquadContractEventNetData>;
            Assert.That(pendingList, Is.Not.Null);
            int beforeBuffered = pendingList.Count;

            ctx.ClientCoord.ApplyRemoteSquadContractEvent(new CoopSquadContractEventNetData
            {
                EventKind = CoopSquadContractEventNetData.KindVisitPoi,
                SectorId = "sector_01_lindenstrasse",
                SectorRiskLevel = 1,
                PoiId = "poi_supermarket",
                IsNight = false
            });
            Assert.That(pendingList.Count, Is.EqualTo(beforeBuffered + 1),
                "Early remote squad contract events must buffer while _contractTracker is null.");
            trackerField.SetValue(ctx.ClientCoord, savedTracker);

            // 3. ActiveSector on Client matches loaded Map01 scene
            Assert.That(ctx.ClientCoord.ActiveSector, Is.Not.Null);
            Assert.That(ctx.ClientCoord.ActiveSector.SceneName, Is.EqualTo("Map01_Lindenstrasse"));

            // 4. Pooled Squad HUD rows + compass teammate markers
            Vector3 hostPos = ctx.HostCoordinator.PlayerController.transform.position;
            Vector3 clientPos = hostPos + new Vector3(0f, 0f, 42f);
            var poses = new List<CoopPlayerPoseNetData>(2)
            {
                new CoopPlayerPoseNetData
                {
                    Occupied = true,
                    ClientId = ctx.HostCoordinator.LocalClientId,
                    DisplayName = "Alpha",
                    Position = hostPos,
                    Hp = 85,
                    MaxHp = 100,
                    LifeState = (byte)PlayerLifeState.Alive,
                    IsInfected = true,
                    IsExtracting = true
                },
                new CoopPlayerPoseNetData
                {
                    Occupied = true,
                    ClientId = clientId,
                    DisplayName = "Bravo",
                    Position = clientPos,
                    Hp = 100,
                    MaxHp = 100,
                    LifeState = (byte)PlayerLifeState.Alive
                }
            };

            ctx.ClientHud.SetHudVisible(true);
            ctx.ClientHud.SetSquadStatusList(poses, clientId, clientPos);
            ctx.ClientHud.SetCompassTeammateMarkers(poses, clientId, clientPos, 180f);
            yield return null;

            Assert.That(ctx.ClientHud.RenderedCompassTeammateMarkerCount, Is.GreaterThanOrEqualTo(1),
                "Compass must render pooled marker for living remote teammate.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Scenario10_SixMapSectorParity_TwoCoopLifecycleCycles_AndOutOfZoneExtractReject()
        {
#if UNITY_EDITOR
            // 1. Verify all 6 sectors (Map01..Map06) in Data/sectors.json
            Assert.That(File.Exists(SectorsJsonPath), Is.True, "sectors.json must exist.");
            string json = File.ReadAllText(SectorsJsonPath);
            Assert.That(SectorCatalogConfig.TryFromJson(json, out SectorCatalogConfig catalog, out string err), Is.True, err);
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6), "Expected exactly 6 playable/configured sectors.");

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var seenScenes = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sec = catalog.Sectors[i];
                Assert.That(string.IsNullOrWhiteSpace(sec.SectorId), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(sec.SceneName), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(sec.LoadingKeyArtResource), Is.False,
                    $"Sector {sec.SectorId} must declare loadingKeyArtResource.");
                Assert.That(sec.AllowedZombieArchetypesMask, Is.Not.EqualTo(EnemyArchetypeMask.None),
                    $"Sector {sec.SectorId} must allow at least one zombie archetype.");
                Assert.That(seenIds.Add(sec.SectorId), Is.True, $"Duplicate sectorId: {sec.SectorId}");
                Assert.That(seenScenes.Add(sec.SceneName), Is.True, $"Duplicate sceneName: {sec.SceneName}");
            }

            // 2. Two consecutive Hub -> Co-op Host -> Stop cycles with zero NetworkManager leak
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_coop_audit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            AsyncOperation hubLoad = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                HubScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(hubLoad, Is.Not.Null);
            while (!hubLoad.isDone) yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("AUDIT_HOST");
            CoopSessionController coop = app.EnsureCoopSession();

            for (int cycle = 0; cycle < 2; cycle++)
            {
                ushort cyclePort = (ushort)(7849 + cycle);
                CoopActionResult start = coop.StartDirectIpHostLobby(cyclePort);
                Assert.That(start.Succeeded, Is.True, $"Cycle {cycle} start failed: {start.MessageDe}");
                yield return null;
                CoopActionResult stop = coop.StopCoopSession();
                Assert.That(stop.Succeeded, Is.True, $"Cycle {cycle} stop failed: {stop.MessageDe}");
                yield return null;
                Assert.That(NetworkManager.Singleton, Is.Null, $"Cycle {cycle} must leave NetworkManager.Singleton == null.");
            }

            // 3. Out-of-zone extract exploit RPC must be rejected on Host
            ZseGameApp.DestroySingletonForTests();
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7851, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            Vector3 farOutOfZone = new Vector3(999f, 0f, 999f);
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, farOutOfZone.x, farOutOfZone.y, farOutOfZone.z);
            ctx.ClientNetAuth.RequestClientExtractServerRpc(farOutOfZone);
            for (int f = 0; f < 6; f++)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                yield return null;
            }
            Assert.That(p.IsFinished, Is.False, "Out-of-zone instant extract RPC must be rejected.");
            Assert.That(p.LifeState, Is.EqualTo(PlayerLifeState.Alive));

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator VerifierFix01_ClientInventoryConsumable_ForeignClientInstanceId_ConsumesFromRequestedContainer()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7853, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;
            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ActiveRaidLoadout loadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_pistol_9mm", WeaponAttachmentFlags.None,
                "melee_crowbar", WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("med_bandage", 1), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", loadout, 0, 100f, wCat, isInitialRegistration: true);

            // 1. Secure container consumable requested with a foreign Client-local GUID -> consumes ONLY from SecureGrid
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, 35f, causesBleed: true, bleedRoll01: 0.0);
            ctx.ClientNetAuth.RequestClientUseItemServerRpc("med_bandage", "client-guid-secure-foreign", fromSecure: true);

            yield return PumpUntil(ctx, () =>
                !p.IsUsingItem &&
                !p.Survival.IsBleeding &&
                p.Loadout.SecureGrid.GetCount("med_bandage") == 0, 8.0f);

            Assert.That(p.Loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(0),
                "Verifier #1: Foreign Client GUID must still consume requested med_bandage from SecureGrid.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1),
                "Verifier #1: SecureGrid request must NOT touch BackpackGrid.");
            Assert.That(p.Survival.IsBleeding, Is.False);

            // 2. Backpack consumable requested with a foreign Client-local GUID -> consumes ONLY from BackpackGrid
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, 25f, causesBleed: true, bleedRoll01: 0.0);
            ctx.ClientNetAuth.RequestClientUseItemServerRpc("med_bandage", "client-guid-backpack-foreign", fromSecure: false);

            yield return PumpUntil(ctx, () =>
                !p.IsUsingItem &&
                !p.Survival.IsBleeding &&
                p.Loadout.BackpackGrid.GetCount("med_bandage") == 0, 8.0f);

            Assert.That(p.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(0),
                "Verifier #1: Foreign Client GUID must still consume requested med_bandage from BackpackGrid.");
            Assert.That(p.Survival.IsBleeding, Is.False);

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator VerifierFix02_AmmoTransferSecureClamp_ExactSplitStackTransfer_AndCrossCaliberDropPreservesOtherMag()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7854, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;
            ActiveRaidLoadout loadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_dmr_sks", WeaponAttachmentFlags.None,
                "gun_smg_9mm", WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_762", 30), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 30), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", loadout, 1, 100f, wCat, isInitialRegistration: true);

            Assert.That(p.Slot1AmmoInMag, Is.GreaterThan(0));
            Assert.That(p.Slot2AmmoInMag, Is.GreaterThan(0));
            int initialSksMag = p.Slot1AmmoInMag;

            // (a) #52 Infinite-Ammo fix: Transferring ammo_9mm Backpack -> Secure MUST immediately clamp Slot2AmmoInMag to 0
            ctx.ClientNetAuth.RequestClientInventoryTransferServerRpc("ammo_9mm", 30, 0, fromSecure: false);
            yield return PumpUntil(ctx, () => p.Loadout.SecureGrid.GetCount("ammo_9mm") == 30, 3.0f);

            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(0));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(0),
                "Verifier #2a: Moving 9mm ammo to Secure must clamp Slot2AmmoInMag to 0 (no infinite ammo!).");
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(initialSksMag),
                "Verifier #2a: Clamping 9mm ammo must NOT touch 7.62 SKS magazine in Slot 1.");

            // (b) Exact split-stack transfer: move 30 back, split [30] -> [20, 10], transfer quantity=10 -> Secure gets EXACTLY 10
            ctx.ClientNetAuth.RequestClientInventoryTransferServerRpc("ammo_9mm", 30, 0, fromSecure: true);
            yield return PumpUntil(ctx, () => p.Loadout.BackpackGrid.GetCount("ammo_9mm") == 30, 3.0f);

            int placementsBeforeSplit = p.Loadout.BackpackGrid.Placements.Count;
            ctx.ClientNetAuth.RequestClientInventorySplitServerRpc("ammo_9mm", 10, inSecure: false);
            yield return PumpUntil(ctx, () => p.Loadout.BackpackGrid.Placements.Count == placementsBeforeSplit + 1, 3.0f);

            ctx.ClientNetAuth.RequestClientInventoryTransferServerRpc("ammo_9mm", 10, 0, fromSecure: false);
            yield return PumpUntil(ctx, () => p.Loadout.SecureGrid.GetCount("ammo_9mm") == 10, 3.0f);

            Assert.That(p.Loadout.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(10),
                "Verifier #2b: Split-stack transfer with quantity=10 must move the 10-round stack, not the 20-round stack.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(20));

            // (c) Cross-caliber drop: while Slot 2 (9mm) is active with 20 rounds loaded, dropping all ammo_762 keeps Slot 2 mag intact
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)1));
            ctx.HostCoordinator.ParticipantSystem.UpdateAmmoAndSurvival(clientId, 20, p.AmmoReserve, p.LegStamina, p.ArmStamina);
            p.SyncLegacySlotViews(wCat);

            Vector3 clientPos = ctx.ClientController.transform.position;
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, clientPos.x, clientPos.y, clientPos.z);
            ctx.ClientNetAuth.RequestClientDropWorldItemServerRpc("ammo_762", 30, clientPos, Vector3.forward, 0);
            yield return PumpUntil(ctx, () => p.Loadout.BackpackGrid.GetCount("ammo_762") == 0, 3.0f);

            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(0),
                "Verifier #2c: Dropping all 7.62 ammo must clamp Slot 1 (7.62 SKS) magazine to 0.");
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(20),
                "Verifier #2c: Dropping 7.62 ammo must NEVER wipe active Slot 2 (9mm SMG) magazine.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator VerifierFix03_ApplyClientDualSlotLoadoutUpdateOnHost_PreservesUsesLoadoutBackedAmmoAndBothSlots()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7855, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);

            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;

            // 1. Two firearms swapped via ApplyClientDualSlotLoadoutUpdateOnHost keep UsesLoadoutBackedAmmo == true & both slots intact
            ActiveRaidLoadout dualGuns = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_dmr_sks", WeaponAttachmentFlags.Optic,
                "gun_smg_9mm", WeaponAttachmentFlags.Suppressor,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(dualGuns.TryAddInitialBackpackItem("ammo_762", 30), Is.True);
            Assert.That(dualGuns.TryAddInitialBackpackItem("ammo_9mm", 45), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", dualGuns, 0, 100f, wCat, isInitialRegistration: true);

            ctx.HostCoordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                slot1WeaponId: "gun_smg_9mm",
                slot1Attachments: WeaponAttachmentFlags.Suppressor,
                slot2WeaponId: "gun_dmr_sks",
                slot2Attachments: WeaponAttachmentFlags.Optic,
                activeAmmoItemId: "ammo_9mm",
                totalAmmo: 45,
                activeSlotIndex: 0,
                actionKind: 2,
                targetSlotIndex: -1,
                toOrFromSecure: false);

            Assert.That(p.UsesLoadoutBackedAmmo, Is.True,
                "Verifier #3: ApplyClientDualSlotLoadoutUpdateOnHost must keep UsesLoadoutBackedAmmo == true.");
            Assert.That(p.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(p.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(p.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(p.Slot1AmmoInMag, Is.GreaterThan(0));
            Assert.That(p.Slot2AmmoInMag, Is.GreaterThan(0));
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)0));

            // 2. Two melee weapons swapped with activeSlotIndex=1 must stay on Slot 2 (NOT collapsed to Unarmed!)
            ActiveRaidLoadout dualMelee = ActiveRaidLoadout.CreateWithDualSlots(
                "melee_crowbar", WeaponAttachmentFlags.None,
                "melee_combat_knife", WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", dualMelee, 0, 100f, wCat, isInitialRegistration: false);

            ctx.HostCoordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                slot1WeaponId: "melee_combat_knife",
                slot1Attachments: WeaponAttachmentFlags.None,
                slot2WeaponId: "melee_crowbar",
                slot2Attachments: WeaponAttachmentFlags.None,
                activeAmmoItemId: string.Empty,
                totalAmmo: 0,
                activeSlotIndex: 1,
                actionKind: 2,
                targetSlotIndex: -1,
                toOrFromSecure: false);

            Assert.That(p.UsesLoadoutBackedAmmo, Is.True);
            Assert.That(p.Slot1WeaponId, Is.EqualTo("melee_combat_knife"));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)1),
                "Verifier #3: Dual melee with activeSlotIndex=1 must stay on Slot 2 instead of collapsing to Unarmed.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator VerifierFix04_HostSlot1ModdingNotOverwritten_AndClientBackpackWeaponModWithForeignGuid()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7856, ctx, withHud: false);

            ulong hostId = ctx.HostCoordinator.LocalClientId;
            ulong clientId = ctx.ClientNm.LocalClientId;
            WeaponCatalogConfig wCat = ctx.HostCoordinator.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ctx.HostCoordinator.Session.Config;

            // (a) Host with 2 firearms: Slot 1 = SKS (None), Slot 2 = SMG (Suppressor) -> modding Slot 1 keeps Slot 1 Optic & Slot 2 Suppressor
            Assert.That(ctx.HostCoordinator.RequestUnequipRaidWeaponSlot(0).Succeeded, Is.True);
            Assert.That(ctx.HostCoordinator.RequestUnequipRaidWeaponSlot(1).Succeeded, Is.True);
            Assert.That(ctx.HostCoordinator.RequestAddRaidLoot("gun_dmr_sks", 1, false, WeaponAttachmentFlags.None), Is.True);
            Assert.That(ctx.HostCoordinator.RequestAddRaidLoot("gun_smg_9mm", 1, false, WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(ctx.HostCoordinator.RequestAddRaidLoot("ammo_762", 20, false), Is.True);
            Assert.That(ctx.HostCoordinator.RequestAddRaidLoot("ammo_9mm", 30, false), Is.True);
            Assert.That(ctx.HostCoordinator.RequestAddRaidLoot("mod_red_dot", 1, false), Is.True);

            GridItemPlacement hostSks = FindPlacementByItemAndFlags(ctx.HostCoordinator.Session.CurrentRaid.BackpackGrid, "gun_dmr_sks", WeaponAttachmentFlags.None);
            GridItemPlacement hostSmg = FindPlacementByItemAndFlags(ctx.HostCoordinator.Session.CurrentRaid.BackpackGrid, "gun_smg_9mm", WeaponAttachmentFlags.Suppressor);
            Assert.That(hostSks, Is.Not.Null);
            Assert.That(hostSmg, Is.Not.Null);
            Assert.That(ctx.HostCoordinator.RequestEquipRaidWeapon(hostSks.InstanceId, false).SwappedSlotIndex, Is.EqualTo(0));
            Assert.That(ctx.HostCoordinator.RequestEquipRaidWeapon(hostSmg.InstanceId, false).SwappedSlotIndex, Is.EqualTo(1));

            RaidWeaponModdingActionResult hostModRes = ctx.HostCoordinator.RequestAttachRaidMod(
                RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_red_dot");
            Assert.That(hostModRes.Succeeded, Is.True, hostModRes.MessageDe);

            CoopRaidParticipantState hostParticipant = ctx.HostCoordinator.ParticipantSystem.GetParticipant(hostId);
            Assert.That(hostParticipant, Is.Not.Null);
            Assert.That(ctx.HostCoordinator.Session.CurrentRaid.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(ctx.HostCoordinator.Session.CurrentRaid.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(hostParticipant.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic),
                "Verifier #4a: Host Slot 1 mod must NOT be overwritten by Slot 2 Suppressor.");
            Assert.That(hostParticipant.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // (b) Client modding a weapon inside Backpack using a foreign Client-local GUID finds Host weapon via targetWeaponId + prior flags
            CoopRaidParticipantState clientP = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(clientP, Is.Not.Null);
            ActiveRaidLoadout clientLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                "melee_crowbar", WeaponAttachmentFlags.None,
                string.Empty, WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity, iCfg);
            Assert.That(clientLoadout.TryAddFoundLoot("gun_dmr_sks", 1, false, WeaponAttachmentFlags.None), Is.True);
            Assert.That(clientLoadout.TryAddInitialBackpackItem("mod_red_dot", 1), Is.True);
            ctx.HostCoordinator.ParticipantSystem.RegisterOrUpdateParticipantDualSlots(
                clientId, "Bravo", clientLoadout, 0, 100f, wCat, isInitialRegistration: true);

            ctx.ClientNetAuth.RequestClientModifyWeaponAttachmentServerRpc(
                targetKind: (byte)RaidModWeaponTarget.BackpackItem,
                weaponPlacementId: "client-local-backpack-guid-999",
                modItemId: "mod_red_dot",
                attach: true,
                modInSecure: false,
                targetWeaponId: "gun_dmr_sks",
                targetPriorAttachmentFlags: (ushort)WeaponAttachmentFlags.None);

            yield return PumpUntil(ctx, () => clientP.Loadout.BackpackGrid.GetCount("mod_red_dot") == 0, 3.0f);

            GridItemPlacement moddedBpWeapon = FindPlacementByItemAndFlags(
                clientP.Loadout.BackpackGrid, "gun_dmr_sks", WeaponAttachmentFlags.Optic);
            Assert.That(moddedBpWeapon, Is.Not.Null,
                "Verifier #4b: Client Backpack weapon modding with foreign GUID must succeed via targetWeaponId + prior attachment flags.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator VerifierFix05_AntiResupply_AfterDropBlocksReplay_AndMaxOnePreCombatResync()
        {
#if UNITY_EDITOR
            // Part A: Max 1 pre-combat resync allowed (HasCompletedActiveRaidResync blocks 2nd replay even with isInitialSync=false)
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7857, ctx, withHud: false);

            ulong clientId = ctx.ClientNm.LocalClientId;
            yield return PumpUntil(ctx, () =>
            {
                CoopRaidParticipantState ps = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
                return ps != null && ps.HasCompletedInitialRegistration;
            }, 3.0f);

            CoopRaidParticipantState p = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p, Is.Not.Null);
            Assert.That(p.HasCompletedInitialRegistration, Is.True);
            Assert.That(p.HasEnteredCombatOrLoot, Is.False);
            // SetupTwoPeerCoopSession already ran initial sync (OnNetworkSpawn) + 1 active-raid resync (OnClientSquadSpawnApplied).
            Assert.That(p.HasCompletedActiveRaidResync, Is.True,
                "Startup active-raid resync must latch HasCompletedActiveRaidResync.");

            int bandagesAfterStartup = p.Loadout.BackpackGrid.GetCount("med_bandage");

            // Any subsequent resync replay MUST be rejected regardless of isInitialSync=false
            ctx.ClientNetAuth.RequestClientJoinRaidParticipantDualSlotServerRpc(
                displayName: "Bravo",
                slot1WeaponId: "melee_crowbar",
                slot1AttachmentFlags: 0,
                slot2WeaponId: string.Empty,
                slot2AttachmentFlags: 0,
                activeSlotIndex: 0,
                slot1AmmoItemId: string.Empty,
                slot1AmmoCount: 0,
                slot2AmmoItemId: string.Empty,
                slot2AmmoCount: 0,
                bandageCount: bandagesAfterStartup + 4,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                antidoteCountInSecure: 0,
                isInitialSync: false);

            for (int f = 0; f < 6; f++)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                yield return null;
            }
            Assert.That(p.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(bandagesAfterStartup),
                "Verifier #5: More than 1 pre-combat resync must be rejected via HasCompletedActiveRaidResync.");

            // Fresh participant lifecycle check: initial registration leaves resync slot open -> 1st resync succeeds -> 2nd resync blocked
            const ulong freshId = 9991UL;
            ctx.HostCoordinator.RegisterOrUpdateClientParticipantDualSlotOnHost(
                freshId, "Delta", "melee_crowbar", 0, string.Empty, 0, 0,
                string.Empty, 0, string.Empty, 0, bandageCount: 1, 0, 0, 0, 0, isInitialSync: true);
            CoopRaidParticipantState pf = ctx.HostCoordinator.ParticipantSystem.GetParticipant(freshId);
            Assert.That(pf, Is.Not.Null);
            Assert.That(pf.HasCompletedInitialRegistration, Is.True);
            Assert.That(pf.HasCompletedActiveRaidResync, Is.False);
            Assert.That(pf.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1));

            ctx.HostCoordinator.RegisterOrUpdateClientParticipantDualSlotOnHost(
                freshId, "Delta", "melee_crowbar", 0, string.Empty, 0, 0,
                string.Empty, 0, string.Empty, 0, bandageCount: 2, 0, 0, 0, 0, isInitialSync: false);
            Assert.That(pf.HasCompletedActiveRaidResync, Is.True);
            Assert.That(pf.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(2));

            ctx.HostCoordinator.RegisterOrUpdateClientParticipantDualSlotOnHost(
                freshId, "Delta", "melee_crowbar", 0, string.Empty, 0, 0,
                string.Empty, 0, string.Empty, 0, bandageCount: 5, 0, 0, 0, 0, isInitialSync: false);
            Assert.That(pf.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(2),
                "Verifier #5: 2nd pre-combat resync must be blocked server-side.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            // Part B: Dropping a starting item latches HasEnteredCombatOrLoot and blocks even the 1st resync replay (no item dupe!)
            var ctx2 = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7858, ctx2, withHud: false);

            ulong clientId2 = ctx2.ClientNm.LocalClientId;
            yield return PumpUntil(ctx2, () =>
            {
                CoopRaidParticipantState ps = ctx2.HostCoordinator.ParticipantSystem.GetParticipant(clientId2);
                return ps != null && ps.HasCompletedInitialRegistration;
            }, 3.0f);

            CoopRaidParticipantState p2 = ctx2.HostCoordinator.ParticipantSystem.GetParticipant(clientId2);
            Assert.That(p2, Is.Not.Null);
            Assert.That(p2.HasEnteredCombatOrLoot, Is.False);
            Assert.That(p2.Loadout.TryAddInitialBackpackItem("med_bandage", 2), Is.True);
            int bandagesBeforeDrop = p2.Loadout.BackpackGrid.GetCount("med_bandage");

            Vector3 dropPos = ctx2.ClientController.transform.position;
            ctx2.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId2, dropPos.x, dropPos.y, dropPos.z);
            ctx2.ClientNetAuth.RequestClientDropWorldItemServerRpc("med_bandage", 1, dropPos, Vector3.forward, 0);

            yield return PumpUntil(ctx2, () => p2.Loadout.BackpackGrid.GetCount("med_bandage") == bandagesBeforeDrop - 1 && p2.HasEnteredCombatOrLoot, 3.0f);
            Assert.That(p2.HasEnteredCombatOrLoot, Is.True,
                "Verifier #5: Dropping a starting item must set HasEnteredCombatOrLoot == true.");

            // Resupply replay attempt MUST be rejected
            ctx2.ClientNetAuth.RequestClientJoinRaidParticipantDualSlotServerRpc(
                displayName: "Bravo",
                slot1WeaponId: "melee_crowbar",
                slot1AttachmentFlags: 0,
                slot2WeaponId: string.Empty,
                slot2AttachmentFlags: 0,
                activeSlotIndex: 0,
                slot1AmmoItemId: string.Empty,
                slot1AmmoCount: 0,
                slot2AmmoItemId: string.Empty,
                slot2AmmoCount: 0,
                bandageCount: bandagesBeforeDrop + 2,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                antidoteCountInSecure: 0,
                isInitialSync: false);

            for (int f = 0; f < 6; f++)
            {
                ctx2.HostNetAuth.PushAuthoritativeState();
                yield return null;
            }
            Assert.That(p2.Loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(bandagesBeforeDrop - 1),
                "Verifier #5: Post-drop join resync replay must be rejected (no resupply/duplication).");

            ctx2.ClientNm.Shutdown();
            ctx2.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        private sealed class TwoPeerContext
        {
            public RaidGameCoordinator HostCoordinator;
            public RaidAuthorityNetworkState HostNetAuth;
            public NetworkManager HostNm;
            public RaidGameCoordinator ClientCoord;
            public RaidAuthorityNetworkState ClientNetAuth;
            public NetworkManager ClientNm;
            public ThirdPersonCapsuleController ClientController;
            public PlayerCombatBridge ClientCombat;
            public RaidHudController ClientHud;
        }

        private IEnumerator SetupTwoPeerCoopSession(ushort testPort, TwoPeerContext context, bool withHud)
        {
#if UNITY_EDITOR
            ZseGameApp.DestroySingletonForTests();
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            NetworkManager[] existingNms = UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) UnityEngine.Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) UnityEngine.Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);

            var hostNmGo = new GameObject($"Audit_HostNm_{testPort}");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = hostUtp,
                EnableSceneManagement = false
            };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = UnityEngine.Object.Instantiate(raidCorePrefab);
            hostNetGo.name = $"Audit_HostAuth_{testPort}";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            GameObject clientPlayerGo = UnityEngine.Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = $"Audit_ClientRig_{testPort}";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            RaidHudController clientHud = null;
            if (withHud)
            {
                PanelSettings panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
                VisualTreeAsset hudUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
                var clientHudGo = new GameObject($"Audit_ClientHud_{testPort}");
                clientHudGo.SetActive(false);
                _cleanupObjects.Add(clientHudGo);
                PanelRenderer clientHudPanel = clientHudGo.AddComponent<PanelRenderer>();
                clientHudPanel.panelSettings = panelSettings;
                clientHudPanel.visualTreeAsset = hudUxml;
                clientHud = clientHudGo.AddComponent<RaidHudController>();
                clientHudGo.SetActive(true);
                yield return null;
            }

            var clientNmGo = new GameObject($"Audit_ClientNm_{testPort}");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = clientUtp,
                EnableSceneManagement = false
            };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float deadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }
                    if (clientNetAuth != null) break;
                }
                yield return null;
            }

            Assert.That(clientNetAuth, Is.Not.Null, "Client RaidAuthorityNetworkState must spawn.");
            _cleanupObjects.Add(clientNetAuth.gameObject);

            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, clientHud, null);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            context.HostCoordinator = hostCoordinator;
            context.HostNetAuth = hostNetAuth;
            context.HostNm = hostNm;
            context.ClientCoord = clientCoord;
            context.ClientNetAuth = clientNetAuth;
            context.ClientNm = clientNm;
            context.ClientController = clientController;
            context.ClientCombat = clientCombat;
            context.ClientHud = clientHud;

            yield return PumpUntil(context, () =>
                clientNetAuth.ClientHasAppliedSquadSpawn &&
                clientCoord.HasAppliedClientRaidInit &&
                hostNetAuth.ActiveRemoteAvatars.Count >= 1 &&
                hostCoordinator.ParticipantSystem.GetParticipant(clientNm.LocalClientId) != null, 4.0f);
#else
            yield break;
#endif
        }

        private static IEnumerator PumpUntil(TwoPeerContext ctx, Func<bool> predicate, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                ctx.ClientCoord.ForceClientHudSyncTick();
                if (predicate())
                {
                    yield break;
                }
                yield return null;
            }
        }

        private static CoopRemotePlayerAvatar FindRemoteAvatar(RaidAuthorityNetworkState hostNetAuth, ulong clientId)
        {
            if (hostNetAuth == null || hostNetAuth.ActiveRemoteAvatars == null)
            {
                return null;
            }

            return hostNetAuth.ActiveRemoteAvatars.TryGetValue(clientId, out CoopRemotePlayerAvatar avatar)
                ? avatar
                : null;
        }

        private static int CountActiveDynamicDrops(RaidGameCoordinator coord)
        {
            int count = 0;
            IReadOnlyList<LootContainerInteractable> drops = coord.DynamicLootContainers;
            for (int i = 0; i < drops.Count; i++)
            {
                if (drops[i] != null && !drops[i].IsLooted && drops[i].DestroyOnLoot)
                {
                    count++;
                }
            }
            return count;
        }

        private static GridItemPlacement FindPlacementByItemAndFlags(InventoryGrid grid, string itemId, WeaponAttachmentFlags attachments)
        {
            if (grid == null || string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null &&
                    string.Equals(p.ItemId, itemId, StringComparison.Ordinal) &&
                    p.Attachments == attachments)
                {
                    return p;
                }
            }

            return null;
        }
    }

    [TestFixture]
    public sealed class CoopFullParityAuditNetcodeReflectionTests
    {
        [Test]
        public void CoopLobbyNetworkState_AllNetworkVariables_UseServerWritePermission()
        {
            AssertAllNetworkVariablesServerOwned<CoopLobbyNetworkState>(minExpectedCount: 5);
        }

        [Test]
        public void RaidAuthorityNetworkState_AllNetworkVariables_UseServerWritePermission()
        {
            AssertAllNetworkVariablesServerOwned<RaidAuthorityNetworkState>(minExpectedCount: 20);
        }

        [Test]
        public void CoopPlayerPoseNetData_Equals_DetectsEveryNewFieldMutation()
        {
            var baseline = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = 2UL,
                DisplayName = "Bravo",
                Position = new Vector3(1f, 0f, 2f),
                YawDegrees = 359.9f,
                Hp = 100,
                MaxHp = 100,
                WeaponIndex = 1,
                Slot1WeaponId = "gun_dmr_sks",
                Slot2WeaponId = "gun_smg_9mm",
                Slot1AttachmentFlags = (ushort)WeaponAttachmentFlags.Optic,
                Slot2AttachmentFlags = (ushort)WeaponAttachmentFlags.Suppressor,
                ActiveSlotIndex = 0,
                IsFlashlightOn = false,
                IsExtracting = false
            };

            CoopPlayerPoseNetData wrapped = baseline;
            wrapped.YawDegrees = 0.05f;
            Assert.That(baseline.Equals(wrapped), Is.True, "Yaw wrap-around within 0.25 deg must remain equal.");

            CoopPlayerPoseNetData mutated = baseline;
            mutated.Slot1WeaponId = "gun_carbine_556";
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1WeaponId");

            mutated = baseline;
            mutated.Slot2WeaponId = "gun_pistol_9mm";
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2WeaponId");

            mutated = baseline;
            mutated.Slot1AttachmentFlags = (ushort)WeaponAttachmentFlags.Suppressor;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1AttachmentFlags");

            mutated = baseline;
            mutated.Slot2AttachmentFlags = (ushort)WeaponAttachmentFlags.ExtendedMagazine;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2AttachmentFlags");

            mutated = baseline;
            mutated.ActiveSlotIndex = 2;
            Assert.That(baseline.Equals(mutated), Is.False, "ActiveSlotIndex");

            mutated = baseline;
            mutated.IsFlashlightOn = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsFlashlightOn");

            mutated = baseline;
            mutated.IsExtracting = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsExtracting");
        }

        [Test]
        public void CoopParticipantSnapshotNetData_Equals_DetectsEveryNewFieldMutation()
        {
            var baseline = new CoopParticipantSnapshotNetData
            {
                Occupied = true,
                ClientId = 2UL,
                Health = 85f,
                MaxHealth = 100f,
                ActiveSlotIndex = 0,
                Slot1AmmoInMag = 10,
                Slot2AmmoInMag = 24,
                Slot1FireMode = 0,
                Slot2FireMode = 2,
                IsReloading = false,
                ReloadProgress01 = 0f,
                ShotgunReloadPhase = 0,
                IsUsingItem = false,
                ItemUseProgress01 = 0f,
                ItemUseRemainingSeconds = 0f,
                UsingItemId = string.Empty
            };

            Assert.That(baseline.Equals(baseline), Is.True);

            CoopParticipantSnapshotNetData mutated = baseline;
            mutated.ActiveSlotIndex = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "ActiveSlotIndex");

            mutated = baseline;
            mutated.Slot1AmmoInMag = 9;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1AmmoInMag");

            mutated = baseline;
            mutated.Slot2AmmoInMag = 23;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2AmmoInMag");

            mutated = baseline;
            mutated.Slot1FireMode = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1FireMode");

            mutated = baseline;
            mutated.Slot2FireMode = 0;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2FireMode");

            mutated = baseline;
            mutated.IsReloading = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsReloading");

            mutated = baseline;
            mutated.ReloadProgress01 = 0.5f;
            Assert.That(baseline.Equals(mutated), Is.False, "ReloadProgress01");

            mutated = baseline;
            mutated.ShotgunReloadPhase = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "ShotgunReloadPhase");

            mutated = baseline;
            mutated.IsUsingItem = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsUsingItem");

            mutated = baseline;
            mutated.ItemUseProgress01 = 0.4f;
            Assert.That(baseline.Equals(mutated), Is.False, "ItemUseProgress01");

            mutated = baseline;
            mutated.ItemUseRemainingSeconds = 1.5f;
            Assert.That(baseline.Equals(mutated), Is.False, "ItemUseRemainingSeconds");

            mutated = baseline;
            mutated.UsingItemId = "med_bandage";
            Assert.That(baseline.Equals(mutated), Is.False, "UsingItemId");
        }

        [Test]
        public void CoopWorldDropNetEntry_Equals_DetectsIsRaiderLootBagMutation()
        {
            var baseline = new CoopWorldDropNetEntry
            {
                DropId = 7,
                ItemId = "ammo_9mm",
                Quantity = 24,
                Position = new Vector3(3f, 0f, 4f),
                YawDegrees = 45f,
                AttachmentFlags = 0,
                IsRaiderLootBag = false
            };

            Assert.That(baseline.Equals(baseline), Is.True);

            CoopWorldDropNetEntry mutated = baseline;
            mutated.IsRaiderLootBag = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsRaiderLootBag");
        }

        private static void AssertAllNetworkVariablesServerOwned<TBehaviour>(int minExpectedCount)
            where TBehaviour : NetworkBehaviour
        {
            var go = new GameObject($"Audit_{typeof(TBehaviour).Name}");
            try
            {
                TBehaviour behaviour = go.AddComponent<TBehaviour>();
                FieldInfo[] fields = typeof(TBehaviour).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                int checkedCount = 0;

                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo fi = fields[i];
                    if (!fi.FieldType.IsGenericType || fi.FieldType.GetGenericTypeDefinition() != typeof(NetworkVariable<>))
                    {
                        continue;
                    }

                    object netVar = fi.GetValue(behaviour);
                    Assert.That(netVar, Is.Not.Null, $"{typeof(TBehaviour).Name}.{fi.Name} must be initialized.");

                    PropertyInfo writePermProp = fi.FieldType.BaseType?.GetProperty(
                        "WritePerm",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? fi.FieldType.GetProperty(
                            "WritePerm",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Assert.That(writePermProp, Is.Not.Null, $"Could not find WritePerm property on {fi.FieldType.Name}.");

                    var writePerm = (NetworkVariableWritePermission)writePermProp.GetValue(netVar);
                    Assert.That(
                        writePerm,
                        Is.EqualTo(NetworkVariableWritePermission.Server),
                        $"{typeof(TBehaviour).Name}.{fi.Name} must use Server write permission (One-Writer-Per-Value).");
                    checkedCount++;
                }

                Assert.That(checkedCount, Is.GreaterThanOrEqualTo(minExpectedCount),
                    $"Expected at least {minExpectedCount} NetworkVariable<> fields on {typeof(TBehaviour).Name}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
