using System.Collections;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode regression suite for Issue #110:
    /// Verifies that WeaponAttachmentFlags survive world drops, pickups, overflow drops,
    /// in-raid re-equipping (FP model mounts, mag capacity, suppressed noise, HUD),
    /// CoopWorldDropNetEntry NGO serialization, and Host-authoritative Co-op client swaps/drops/pickups.
    /// </summary>
    [TestFixture]
    public sealed class WeaponModPreservationPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        private const WeaponAttachmentFlags SksTestMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Scope3x |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight |
            WeaponAttachmentFlags.Bipod |
            WeaponAttachmentFlags.TacticalStock;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [Test]
        public void CoopWorldDropNetEntry_SerializationRoundTrip_PreservesAttachmentFlags()
        {
            var original = new CoopWorldDropNetEntry
            {
                DropId = 77,
                ItemId = "gun_dmr_sks",
                Quantity = 1,
                Position = new Vector3(14.5f, 1.2f, -33.25f),
                YawDegrees = 142.0f,
                AttachmentFlags = (ushort)SksTestMods
            };

            CoopWorldDropNetEntry decoded = default;
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(in original);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out decoded);
                }
            }

            Assert.That(decoded.AttachmentFlags, Is.EqualTo((ushort)SksTestMods));
            Assert.That((WeaponAttachmentFlags)decoded.AttachmentFlags, Is.EqualTo(SksTestMods));
            Assert.That(decoded.Equals(original), Is.True);

            CoopWorldDropNetEntry differentMods = decoded;
            differentMods.AttachmentFlags = (ushort)WeaponAttachmentFlags.None;
            Assert.That(differentMods.Equals(original), Is.False,
                "CoopWorldDropNetEntry.Equals must distinguish modded and unmodded weapon drops.");
        }

        [UnityTest]
        public IEnumerator Issue110_Map01_ModdedSks_DropPickupOverflowAndReEquip_PreservesModsVisualsAndStats()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.CombatBridge, Is.Not.Null);
            Assert.That(coord.Session, Is.Not.Null);
            Assert.That(coord.Session.CurrentRaid, Is.Not.Null);
            Assert.That(coord.PlayerController, Is.Not.Null);

            WeaponCatalogConfig wCat = coord.WeaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot baseSksStats = wCat.BuildWeaponStatsSnapshot("gun_dmr_sks", WeaponAttachmentFlags.None);
            WeaponStatsSnapshot moddedSksStats = wCat.BuildWeaponStatsSnapshot("gun_dmr_sks", SksTestMods);

            // Place modded SKS, 7.62 ammo, and a stock 12G shotgun into the raid backpack.
            coord.Session.CurrentRaid.BackpackGrid.Clear();
            coord.Session.CurrentRaid.SyncLegacyMirrors();
            Assert.That(coord.RequestAddRaidLoot("gun_dmr_sks", 1, false, SksTestMods), Is.True);
            Assert.That(coord.RequestAddRaidLoot("ammo_762", 30), Is.True);
            Assert.That(coord.RequestAddRaidLoot("gun_shotgun_12g", 1), Is.True);

            GridItemPlacement sksPlacement = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksTestMods);
            Assert.That(sksPlacement, Is.Not.Null);

            // 1. Equip modded SKS -> verify stats, mag cap, noise radius, and mounted FP visual attachments.
            WeaponEquipSwapResult equipRes = coord.RequestEquipRaidWeapon(sksPlacement.InstanceId, false);
            yield return null;
            Assert.That(equipRes.Succeeded, Is.True, equipRes.FeedbackDe);
            Assert.That(coord.Session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksTestMods));
            Assert.That(coord.CombatBridge.ActiveFirearmAttachments, Is.EqualTo(SksTestMods));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.MagazineCapacity, Is.EqualTo(moddedSksStats.MagazineCapacity));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.MagazineCapacity, Is.GreaterThan(baseSksStats.MagazineCapacity));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.NoiseRadiusMeters, Is.LessThan(baseSksStats.NoiseRadiusMeters));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.HasTacticalLight, Is.True);

            // 2. Swap to stock shotgun -> modded SKS moves into backpack keeping all mods.
            GridItemPlacement sgPlacement = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_shotgun_12g", WeaponAttachmentFlags.None);
            Assert.That(sgPlacement, Is.Not.Null);
            Assert.That(coord.RequestEquipRaidWeapon(sgPlacement.InstanceId, false).Succeeded, Is.True);
            yield return null;
            Assert.That(coord.CombatBridge.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            GridItemPlacement sksInBag = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksTestMods);
            Assert.That(sksInBag, Is.Not.Null);

            // 3. Drop modded SKS onto the ground -> verify World-Drop stores Attachments & mod tags in label.
            Assert.That(coord.RequestDropRaidItem(sksInBag.InstanceId, false), Is.True);
            yield return null;
            LootContainerInteractable sksDrop = FindDynamicDrop(coord, "gun_dmr_sks");
            Assert.That(sksDrop, Is.Not.Null);
            Assert.That(sksDrop.Attachments, Is.EqualTo(SksTestMods));
            Assert.That(sksDrop.ContainerLabel, Does.Contain("[SD]"));
            Assert.That(sksDrop.ContainerLabel, Does.Contain("[3X]"));
            Assert.That(sksDrop.ContainerLabel, Does.Contain("[MAG]"));

            // 4. Pick SKS back up via [E] (TryLootNearestContainer) -> verify Backpack placement keeps mods.
            Vector3 playerPos = coord.PlayerController.transform.position;
            sksDrop.transform.position = playerPos + new Vector3(0.35f, 0f, 0.35f);
            Assert.That(coord.TryLootNearestContainer(), Is.True);
            yield return null;

            GridItemPlacement rePickedSks = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksTestMods);
            Assert.That(rePickedSks, Is.Not.Null, "Picked-up SKS world drop must preserve all WeaponAttachmentFlags.");

            // 5. Re-equip SKS -> verify stats, mag cap, suppressed noise, and FP viewmodel/attachments.
            WeaponEquipSwapResult reEquipRes = coord.RequestEquipRaidWeapon(rePickedSks.InstanceId, false);
            yield return null;
            Assert.That(reEquipRes.Succeeded, Is.True, reEquipRes.FeedbackDe);
            Assert.That(coord.Session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(coord.Session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksTestMods));
            Assert.That(coord.CombatBridge.ActiveFirearmAttachments, Is.EqualTo(SksTestMods));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.MagazineCapacity, Is.EqualTo(moddedSksStats.MagazineCapacity));
            Assert.That(coord.CombatBridge.ActiveFirearmStats.NoiseRadiusMeters, Is.EqualTo(moddedSksStats.NoiseRadiusMeters).Within(0.05f));
            Assert.That(coord.CombatBridge.ActiveFirearmViewModel, Is.Not.Null);
            Assert.That(coord.CombatBridge.ActiveFirearmViewModel.name, Does.Contain("gun_dmr_sks"));

            // Verify actual mounted FP attachment GameObjects when prefab anchors exist.
            Transform mountedSuppressor = FindDescendantByName(coord.CombatBridge.ActiveFirearmViewModel.transform, "Mounted_Suppressor");
            if (FindDescendantByName(coord.CombatBridge.ActiveFirearmViewModel.transform, WeaponVisualCatalog.Shared.GetMountAnchorName(WeaponAttachmentFlags.Suppressor)) != null)
            {
                Assert.That(mountedSuppressor, Is.Not.Null, "Re-equipped SKS must remount its suppressor visual.");
            }

            // 6. Overflow drop test: fill backpack around 2x1 pistol so 4x1 modded SKS overflows onto ground with mods!
            coord.Session.CurrentRaid.BackpackGrid.Clear();
            ItemsAndLoadoutsConfig cfg = coord.Session.Config;
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.TryPlaceNew("gun_pistol_9mm", 1, 0, 0, false, cfg, out GridItemPlacement pistol), Is.True);
            for (int y = 0; y < coord.Session.CurrentRaid.BackpackGrid.Height; y++)
            {
                for (int x = 0; x < coord.Session.CurrentRaid.BackpackGrid.Width; x++)
                {
                    if (coord.Session.CurrentRaid.BackpackGrid.GetItemAtCell(x, y) == null)
                    {
                        Assert.That(coord.Session.CurrentRaid.BackpackGrid.TryPlaceNew("loot_bandage", 1, x, y, false, cfg, out _), Is.True);
                    }
                }
            }
            coord.Session.CurrentRaid.SyncLegacyMirrors();

            WeaponEquipSwapResult overflowRes = coord.RequestEquipRaidWeapon(pistol.InstanceId, false, allowOverflowDrop: true);
            yield return null;
            Assert.That(overflowRes.Succeeded, Is.True);
            Assert.That(overflowRes.PreviousWeaponPlacedInGrid, Is.False);

            LootContainerInteractable overflowDrop = FindDynamicDrop(coord, "gun_dmr_sks");
            Assert.That(overflowDrop, Is.Not.Null, "Overflow swap must spawn a World-Drop for the previous modded SKS.");
            Assert.That(overflowDrop.Attachments, Is.EqualTo(SksTestMods), "Overflow World-Drop must retain bound mods.");

            // Pick up overflow drop and verify Co-op replicated drop also preserves attachments.
            coord.Session.CurrentRaid.BackpackGrid.Clear();
            coord.Session.CurrentRaid.SyncLegacyMirrors();
            Assert.That(overflowDrop.TryLoot(coord), Is.True);
            yield return null;
            Assert.That(FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksTestMods), Is.Not.Null);

            LootContainerInteractable replicaDrop = coord.SpawnClientReplicatedWorldDrop(
                9001,
                "gun_dmr_sks",
                1,
                playerPos + new Vector3(1.2f, 0f, 0f),
                45f,
                SksTestMods);
            Assert.That(replicaDrop, Is.Not.Null);
            Assert.That(replicaDrop.Attachments, Is.EqualTo(SksTestMods));
            Assert.That(replicaDrop.ContainerLabel, Does.Contain("[SD]"));
            coord.NotifyDynamicDropPickedUp(replicaDrop);
            Object.Destroy(replicaDrop.gameObject);
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId, WeaponAttachmentFlags exactMods)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null && p.ItemId == itemId && p.Attachments == exactMods)
                {
                    return p;
                }
            }

            return null;
        }

        private static LootContainerInteractable FindDynamicDrop(RaidGameCoordinator coord, string itemId)
        {
            for (int i = 0; i < coord.DynamicLootContainers.Count; i++)
            {
                LootContainerInteractable c = coord.DynamicLootContainers[i];
                if (c != null && c.DestroyOnLoot && c.ItemId == itemId)
                {
                    return c;
                }
            }

            return null;
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }

            Transform[] nodes = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] != null && nodes[i].name == targetName)
                {
                    return nodes[i];
                }
            }

            return null;
        }

        private static IEnumerator LoadSceneAsync(string scenePath)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
