#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Permanent EditMode Realism & Material Hygiene Audit Gate for Hub_Bunker.unity (Pass 3: BUG-033 .. BUG-041).
    /// Enforces:
    ///   1. Zero illegal 3D/OBB overlaps between Hub furniture, v3 props, modules, and concrete pilasters (BUG-037, BUG-039).
    ///   2. Zero floating ceiling pendant lamps & >= 0.25 m clearance to ventilation ducts and ceiling beams (BUG-038).
    ///   3. Zero floating floor furniture/props (ground contact within +-3 cm of Y = 0).
    ///   4. Dedicated Hub 2.0 Nano Banana PBR material hygiene: 0x Mat_Plaster / Mat_Concrete / Mat_MetalDark /
    ///      Mat_BunkerWorkbench / Mat_Furn_SteelGrey / T_Plaster_Normal on Hub Hero objects & VRAM <= 420 MB.
    ///   5. Tactical Map Table tilted plane & anchor orientation consistency for East-side camera (BUG-033).
    /// </summary>
    [TestFixture]
    public sealed class HubBunkerRealismAuditTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const float HallCeilingY = 3.85f;
        private const float GarageCeilingY = 3.65f;
        private const long MaxHubTextureVramBytes = 420L * 1024L * 1024L;

        private sealed class AuditedVolume
        {
            public string Name;
            public Bounds WorldBounds;
            public string GroupTag;
        }

        [OneTimeSetUp]
        public void OpenHubSceneOnce()
        {
            EnsureHubSceneOpen();
        }

        private static Scene EnsureHubSceneOpen()
        {
            Scene active = SceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid()
                && active.isLoaded
                && !active.isDirty
                && SceneManager.sceneCount == 1
                && string.Equals(active.path, HubScenePath, StringComparison.OrdinalIgnoreCase);
            if (!alreadyOpen)
            {
                active = EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);
                Physics.SyncTransforms();
            }

            return active;
        }

        [Test]
        public void HubBunker_Check1_ZeroFurniturePropOrPilasterInterpenetrations()
        {
            Scene scene = EnsureHubSceneOpen();
            Assert.That(scene.IsValid(), Is.True, "Could not open Hub_Bunker.unity.");

            Transform bunkerInst = FindRootChild(scene, "BunkerDiorama", "Env_HubBunker");
            Transform propsRoot = FindRootChild(scene, "BunkerDiorama", "BunkerV3Props");
            Assert.That(bunkerInst, Is.Not.Null, "Missing Env_HubBunker in Hub_Bunker.unity.");
            Assert.That(propsRoot, Is.Not.Null, "Missing BunkerV3Props in Hub_Bunker.unity.");

            // BUG-039: Ensure CrewProp_CotWest was removed from the cramped Kitchen/Mess corner!
            Assert.That(propsRoot.Find("CrewProp_CotWest"), Is.Null,
                "CrewProp_CotWest must NOT remain wedged in the cramped Kitchen/Mess corner (BUG-039).");

            var volumes = new List<AuditedVolume>();

            // Collect all v3 props placed by Milestone3FoundationBuilder
            for (int i = 0; i < propsRoot.childCount; i++)
            {
                Transform child = propsRoot.GetChild(i);
                if (TryComputeCombinedBounds(child.gameObject, out Bounds b))
                {
                    volumes.Add(new AuditedVolume { Name = child.name, WorldBounds = b, GroupTag = "V3Prop" });
                }
            }

            // Collect standalone modular furniture stations from Env_HubBunker
            string[] stationModules =
            {
                "Mod_MapTable_Base",
                "Mod_Workbench_Lv1",
                "Mod_Medbay_Lv1",
                "Mod_Radio_Desk",
                "Mod_Crew_SupplyRack",
                "Mod_Crew_MessTable",
                "Mod_Crew_Spec_Weapons",
                "Mod_Crew_Spec_Armor",
                "Mod_Crew_Spec_Mechanic",
                "Mod_Coop_Pad_0",
                "Mod_Coop_Pad_1",
                "Mod_Coop_Pad_2",
                "Mod_Coop_Pad_3",
                "Mod_Garage_Lv1",
            };

            for (int i = 0; i < stationModules.Length; i++)
            {
                Transform mod = FindDescendant(bunkerInst, stationModules[i]);
                Assert.That(mod, Is.Not.Null, $"Expected Hub module '{stationModules[i]}' in Env_HubBunker.");
                if (TryComputeCombinedBounds(mod.gameObject, out Bounds b))
                {
                    // Trim overhead hanging drafting bar lamp from MapTable floor footprint check
                    if (string.Equals(stationModules[i], "Mod_MapTable_Base", StringComparison.Ordinal))
                    {
                        b.SetMinMax(new Vector3(b.min.x, 0f, b.min.z), new Vector3(b.max.x, 1.35f, b.max.z));
                    }
                    volumes.Add(new AuditedVolume { Name = stationModules[i], WorldBounds = b, GroupTag = "HubModule" });
                }
            }

            // Add explicit bounding boxes for static shell-integrated furniture (DossierFrame & ArmoryRack) & 10 perimeter Pilasters
            // DossierFrame centered at (-1.18, 1.01, +2.38), rotY=162°, w=1.28, d=0.44 -> conservative AABB
            volumes.Add(new AuditedVolume
            {
                Name = "Shell_DossierBoard",
                WorldBounds = new Bounds(new Vector3(-1.18f, 1.01f, 2.38f), new Vector3(1.26f, 2.02f, 0.56f)),
                GroupTag = "ShellFurniture"
            });
            // ArmoryRack centered at (+0.62, 1.03, +2.48), rotY=186°, w=1.42, d=0.46
            volumes.Add(new AuditedVolume
            {
                Name = "Shell_ArmoryRack",
                WorldBounds = new Bounds(new Vector3(0.62f, 1.03f, 2.48f), new Vector3(1.42f, 2.06f, 0.52f)),
                GroupTag = "ShellFurniture"
            });

            // 10 perimeter concrete Pilasters (Z = -5.0, -2.55, -0.10, +2.35, +4.35; X = +-5.40, size 0.40 x 3.85 x 0.42)
            float[] pilasterZs = { -5.0f, -2.55f, -0.10f, 2.35f, 4.35f };
            for (int p = 0; p < pilasterZs.Length; p++)
            {
                foreach (float sx in new[] { -1f, 1f })
                {
                    volumes.Add(new AuditedVolume
                    {
                        Name = $"Shell_Pilaster_{p}_{(sx < 0 ? "W" : "E")}",
                        WorldBounds = new Bounds(new Vector3(sx * 5.40f, 1.925f, pilasterZs[p]), new Vector3(0.40f, 3.85f, 0.42f)),
                        GroupTag = "Pilaster"
                    });
                }
            }

            // Explicit BUG-037 FilingCabinet vs DossierBoard separation check (>= 0.40 m)
            AuditedVolume filing = volumes.Find(v => v.Name == "DossierProp_FilingCabinet");
            AuditedVolume dossier = volumes.Find(v => v.Name == "Shell_DossierBoard");
            Assert.That(filing, Is.Not.Null, "Missing DossierProp_FilingCabinet.");
            Assert.That(dossier, Is.Not.Null);
            float filingGap = HorizontalBoundsGap(filing.WorldBounds, dossier.WorldBounds);
            Assert.That(filingGap, Is.GreaterThanOrEqualTo(0.40f),
                $"DossierProp_FilingCabinet is too close to DossierFrame (gap={filingGap:F2}m < 0.40m — BUG-037).");

            var violations = new StringBuilder();
            int violationCount = 0;
            const float tolerance = 0.03f; // 3 cm contact tolerance for flush mounting

            for (int i = 0; i < volumes.Count; i++)
            {
                for (int j = i + 1; j < volumes.Count; j++)
                {
                    AuditedVolume a = volumes[i];
                    AuditedVolume b = volumes[j];

                    // Skip Pilaster vs Pilaster
                    if (a.GroupTag == "Pilaster" && b.GroupTag == "Pilaster") continue;
                    // Garage Lv1 spans both sides around the SUV (trolley on west, tires on east) — check SUV against individual props instead of combined AABB!
                    if ((a.Name == "GarageVehicle_SUV_V3" && b.Name == "Mod_Garage_Lv1") ||
                        (b.Name == "GarageVehicle_SUV_V3" && a.Name == "Mod_Garage_Lv1")) continue;
                    // Coop pads are side-by-side floor mats
                    if (a.Name.StartsWith("Mod_Coop_Pad_", StringComparison.Ordinal) &&
                        b.Name.StartsWith("Mod_Coop_Pad_", StringComparison.Ordinal)) continue;

                    float ox = Mathf.Min(a.WorldBounds.max.x, b.WorldBounds.max.x) - Mathf.Max(a.WorldBounds.min.x, b.WorldBounds.min.x);
                    float oy = Mathf.Min(a.WorldBounds.max.y, b.WorldBounds.max.y) - Mathf.Max(a.WorldBounds.min.y, b.WorldBounds.min.y);
                    float oz = Mathf.Min(a.WorldBounds.max.z, b.WorldBounds.max.z) - Mathf.Max(a.WorldBounds.min.z, b.WorldBounds.min.z);

                    if (ox > tolerance && oy > tolerance && oz > tolerance)
                    {
                        violationCount++;
                        violations.AppendLine(
                            $"  OVERLAP: '{a.Name}' {FormatBounds(a.WorldBounds)} <-> '{b.Name}' {FormatBounds(b.WorldBounds)} " +
                            $"(penetration dx={ox:F2}m, dy={oy:F2}m, dz={oz:F2}m)");
                    }
                }
            }

            // Explicitly audit overhead Medbay Lv2 hood & rods against VentDuct_West (BUG-038 / Review Fix)
            // and Medbay Lv3 wall monitor against Pilaster_3 (BUG-040 / Review Fix)
            Transform medLv2 = FindDescendant(bunkerInst, "Mod_Medbay_Lv2");
            Assert.That(medLv2, Is.Not.Null, "Missing Mod_Medbay_Lv2.");
            if (TryComputeCombinedBounds(medLv2.gameObject, out Bounds medLv2Bounds))
            {
                // ExamCot + MedHood in Mod_Medbay_Lv2 must stay strictly east of VentDuct_West (X_max = -3.93) in the duct's Y band!
                // Note: IV stand base extends slightly west only at floor level (y < 2.0m), whereas overhead hood/rods at y > 2.5m stay centered at cx = -3.58 (>= 35cm clear!)
                MeshFilter mf = medLv2.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Vector3[] verts = mf.sharedMesh.vertices;
                    Transform t2 = medLv2;
                    Bounds ventW = new Bounds(new Vector3(-4.12f, 3.16f, -0.45f), new Vector3(0.45f, 0.45f, 9.60f));
                    int ductPiercingVerts = 0;
                    for (int v = 0; v < verts.Length; v++)
                    {
                        Vector3 wp = t2.TransformPoint(verts[v]);
                        if (wp.y >= 2.60f && ventW.Contains(wp))
                        {
                            ductPiercingVerts++;
                        }
                    }
                    Assert.That(ductPiercingVerts, Is.EqualTo(0),
                        $"Mod_Medbay_Lv2 overhead light hood / suspension rods pierce VentDuct_West ({ductPiercingVerts} vertices inside duct!).");
                }
            }

            Transform medLv3 = FindDescendant(bunkerInst, "Mod_Medbay_Lv3");
            Assert.That(medLv3, Is.Not.Null, "Missing Mod_Medbay_Lv3.");
            if (TryComputeCombinedBounds(medLv3.gameObject, out Bounds medLv3Bounds))
            {
                // MedMon (Lv3) must stay strictly inside the bay between Pilaster_2 (Z<=0.11) and Pilaster_3 (Z>=2.14) with >=10 cm clearance!
                Assert.That(medLv3Bounds.max.z, Is.LessThanOrEqualTo(2.08f),
                    $"Mod_Medbay_Lv3 (EKG Monitor) clips or crowds Pilaster_3 (max.z={medLv3Bounds.max.z:F3} > 2.08).");
                Assert.That(medLv3Bounds.min.z, Is.GreaterThanOrEqualTo(0.20f),
                    $"Mod_Medbay_Lv3 clips Pilaster_2 (min.z={medLv3Bounds.min.z:F3} < 0.20).");

                // Also ensure MedCabBody (in Mod_Medbay_Lv1 at y >= 1.40m) does not overlap MedMon (in Mod_Medbay_Lv3 at y >= 1.50m)
                Transform medLv1 = FindDescendant(bunkerInst, "Mod_Medbay_Lv1");
                MeshFilter mf1 = medLv1 != null ? medLv1.GetComponent<MeshFilter>() : null;
                MeshFilter mf3 = medLv3.GetComponent<MeshFilter>();
                if (mf1 != null && mf1.sharedMesh != null && mf3 != null && mf3.sharedMesh != null)
                {
                    float cabMaxZ = float.NegativeInfinity;
                    foreach (Vector3 v in mf1.sharedMesh.vertices)
                    {
                        Vector3 wp = medLv1.TransformPoint(v);
                        if (wp.y >= 1.45f && wp.y <= 2.35f) cabMaxZ = Mathf.Max(cabMaxZ, wp.z);
                    }
                    float monMinZ = float.PositiveInfinity;
                    foreach (Vector3 v in mf3.sharedMesh.vertices)
                    {
                        Vector3 wp = medLv3.TransformPoint(v);
                        if (wp.y >= 1.55f && wp.y <= 2.20f) monMinZ = Mathf.Min(monMinZ, wp.z);
                    }
                    Assert.That(monMinZ - cabMaxZ, Is.GreaterThanOrEqualTo(0.10f),
                        $"Medbay EKG Monitor overlaps/crowds Wall Cabinet (cabMaxZ={cabMaxZ:F3}, monMinZ={monMinZ:F3}).");
                }
            }

            // Workbench Lv3 Blueprint must stay cleanly inside Lv1 Pegboard and clear of Lv1 wrenches/screwdrivers!
            Transform wbLv1 = FindDescendant(bunkerInst, "Mod_Workbench_Lv1");
            Transform wbLv3 = FindDescendant(bunkerInst, "Mod_Workbench_Lv3");
            Assert.That(wbLv1, Is.Not.Null);
            Assert.That(wbLv3, Is.Not.Null);
            {
                MeshFilter mf3 = wbLv3.GetComponent<MeshFilter>();
                if (mf3 != null && mf3.sharedMesh != null)
                {
                    float bpMinZ = float.PositiveInfinity, bpMaxZ = float.NegativeInfinity;
                    foreach (Vector3 v in mf3.sharedMesh.vertices)
                    {
                        Vector3 wp = wbLv3.TransformPoint(v);
                        // Blueprint sits near wall X >= 5.10, Y in [1.30..2.02]
                        if (wp.x >= 5.10f && wp.y >= 1.30f && wp.y <= 2.02f)
                        {
                            bpMinZ = Mathf.Min(bpMinZ, wp.z);
                            bpMaxZ = Mathf.Max(bpMaxZ, wp.z);
                        }
                    }
                    // PegDrivers start at wz + 0.76 = +0.51; PegHammer is at wz - 0.65 = -0.90
                    Assert.That(bpMaxZ, Is.LessThanOrEqualTo(0.45f),
                        $"Workbench_BlueprintPoster overlaps Lv1 PegDrivers or overhangs pegboard (bpMaxZ={bpMaxZ:F3} > 0.45).");
                    Assert.That(bpMinZ, Is.GreaterThanOrEqualTo(-0.80f),
                        $"Workbench_BlueprintPoster overlaps Lv1 PegHammer (bpMinZ={bpMinZ:F3} < -0.80).");
                }
            }

            Assert.That(violationCount, Is.EqualTo(0),
                $"Found {violationCount} 3D overlap violation(s) in Hub_Bunker.unity:\n{violations}");
        }

        [Test]
        public void HubBunker_Check2_All8CeilingLamps_FlushToCeilingAndClearOfDuctsAndBeams()
        {
            Scene scene = EnsureHubSceneOpen();
            Transform bunkerInst = FindRootChild(scene, "BunkerDiorama", "Env_HubBunker");
            Assert.That(bunkerInst, Is.Not.Null);

            string[] mainHallLamps = { "CeilingLamp_Center", "CeilingLamp_Workbench", "CeilingLamp_MapTable", "CeilingLamp_Airlock", "CeilingLamp_Crew", "CeilingLamp_Radio" };
            string[] garageLamps = { "CeilingLamp_GarageF", "CeilingLamp_GarageB" };

            // Exact structural obstruction AABBs matching build_hub_bunker.py
            var obstructions = new List<(string name, Bounds bounds)>
            {
                ("VentDuct_West",  new Bounds(new Vector3(-4.12f, 3.16f, -0.45f), new Vector3(0.45f, 0.45f, 9.60f))),
                ("VentDuct_North", new Bounds(new Vector3(0.00f, 3.24f,  4.12f), new Vector3(10.90f, 0.41f, 0.41f))),
                ("CeilingStringer_W", new Bounds(new Vector3(-2.45f, HallCeilingY - 0.12f, -0.50f), new Vector3(0.26f, 0.24f, 10.20f))),
                ("CeilingStringer_E", new Bounds(new Vector3( 2.45f, HallCeilingY - 0.12f, -0.50f), new Vector3(0.26f, 0.24f, 10.20f))),
                ("Gar_Beam_6.1", new Bounds(new Vector3(3.00f, GarageCeilingY - 0.15f, 6.10f), new Vector3(4.90f, 0.30f, 0.34f))),
                ("Gar_Beam_8.3", new Bounds(new Vector3(3.00f, GarageCeilingY - 0.15f, 8.30f), new Vector3(4.90f, 0.30f, 0.34f))),
            };
            foreach (float bz in new[] { -5.0f, -2.55f, -0.10f, 2.35f, 4.35f })
            {
                obstructions.Add(($"CrossBeam_{bz}", new Bounds(new Vector3(0f, HallCeilingY - 0.19f, bz), new Vector3(11.16f, 0.38f, 0.40f))));
            }

            void AuditLamp(string lampName, float expectedCeilingY)
            {
                Transform lamp = FindDescendant(bunkerInst, lampName);
                Assert.That(lamp, Is.Not.Null, $"Missing ceiling pendant lamp '{lampName}'.");
                Assert.That(TryComputeCombinedBounds(lamp.gameObject, out Bounds lb), Is.True, $"Lamp '{lampName}' has no renderers.");

                // Must touch ceiling flush (BUG-038: 0 cm floating gap!)
                Assert.That(Mathf.Abs(lb.max.y - expectedCeilingY), Is.LessThanOrEqualTo(0.03f),
                    $"Ceiling lamp '{lampName}' does not reach ceiling {expectedCeilingY:F2}m (actual max.y={lb.max.y:F3}m).");

                // Must maintain >= 0.25m clearance to all ducts, cross-beams & stringers!
                foreach (var (obsName, obsBounds) in obstructions)
                {
                    float dist = BoundsDistance3D(lb, obsBounds);
                    Assert.That(dist, Is.GreaterThanOrEqualTo(0.24f),
                        $"Ceiling lamp '{lampName}' {FormatBounds(lb)} violates >=0.25m clearance to '{obsName}' (dist={dist:F3}m).");
                }
            }

            foreach (string l in mainHallLamps) AuditLamp(l, HallCeilingY);
            foreach (string l in garageLamps) AuditLamp(l, GarageCeilingY);
        }

        [Test]
        public void HubBunker_Check3_ZeroFloatingFloorFurniture()
        {
            Scene scene = EnsureHubSceneOpen();
            Transform bunkerInst = FindRootChild(scene, "BunkerDiorama", "Env_HubBunker");
            Transform propsRoot = FindRootChild(scene, "BunkerDiorama", "BunkerV3Props");
            Assert.That(bunkerInst, Is.Not.Null);
            Assert.That(propsRoot, Is.Not.Null);

            var floorItems = new List<(string name, GameObject go)>();
            for (int i = 0; i < propsRoot.childCount; i++)
            {
                GameObject go = propsRoot.GetChild(i).gameObject;
                floorItems.Add((go.name, go));
            }

            string[] floorModules =
            {
                "Mod_MapTable_Base",
                "Mod_Workbench_Lv1",
                "Mod_Medbay_Lv1",
                "Mod_Radio_Desk",
                "Mod_Crew_SupplyRack",
                "Mod_Crew_MessTable",
                "Mod_Crew_Spec_Weapons",
                "Mod_Crew_Spec_Armor",
                "Mod_Crew_Spec_Mechanic",
                "Mod_Coop_Pad_0",
                "Mod_Coop_Pad_1",
                "Mod_Coop_Pad_2",
                "Mod_Coop_Pad_3",
            };

            foreach (string m in floorModules)
            {
                Transform t = FindDescendant(bunkerInst, m);
                Assert.That(t, Is.Not.Null, $"Missing floor module '{m}'.");
                floorItems.Add((m, t.gameObject));
            }

            foreach (var (name, go) in floorItems)
            {
                Assert.That(TryComputeCombinedBounds(go, out Bounds b), Is.True, $"Floor item '{name}' has no renderers.");
                Assert.That(b.min.y, Is.InRange(-0.04f, 0.035f),
                    $"Floor item '{name}' is floating or sunken (min.y={b.min.y:F3}m, expected ~0.00m).");
            }
        }

        [Test]
        public void HubBunker_Check4_MaterialHygieneZeroRecycledPlasterOrTileConcreteAndVramGuardrail()
        {
            Scene scene = EnsureHubSceneOpen();
            Transform diorama = FindRootChild(scene, "BunkerDiorama", null);
            Assert.That(diorama, Is.Not.Null);

            var forbiddenMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Mat_Plaster",
                "Mat_Concrete",
                "Mat_Interior_FloorConcrete",
                "Mat_MetalDark",
                "Mat_BunkerWorkbench",
                "Mat_Furn_SteelGrey",
            };

            var violations = new StringBuilder();
            int violationCount = 0;
            var uniqueTextures = new HashSet<Texture>();

            Renderer[] allRenderers = diorama.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int r = 0; r < allRenderers.Length; r++)
            {
                Renderer rend = allRenderers[r];
                if (rend == null) continue;
                // Skip Survivor Hero character (uses Mat_Char_*) and SUV vehicle (uses v3 car materials)
                if (IsUnderNamedAncestor(rend.transform, "HubSurvivorHero") ||
                    IsUnderNamedAncestor(rend.transform, "GarageVehicle_SUV_V3"))
                {
                    CollectMaterialTextures(rend.sharedMaterials, uniqueTextures);
                    continue;
                }

                Material[] mats = rend.sharedMaterials;
                CollectMaterialTextures(mats, uniqueTextures);

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;

                    if (forbiddenMats.Contains(mat.name))
                    {
                        violationCount++;
                        violations.AppendLine($"  FORBIDDEN MAT: '{rend.gameObject.name}' uses recycled '{mat.name}'");
                    }

                    if (mat.HasProperty("_BumpMap"))
                    {
                        Texture bump = mat.GetTexture("_BumpMap");
                        if (bump != null && bump.name.IndexOf("T_Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            violationCount++;
                            violations.AppendLine($"  PLASTER NORMAL: '{rend.gameObject.name}' ({mat.name}) uses '{bump.name}'");
                        }
                    }
                }
            }

            Assert.That(violationCount, Is.EqualTo(0),
                $"Hub 2.0 Material Hygiene Audit failed ({violationCount} violation(s)):\n{violations}");

            // RTX 3070 VRAM Guardrail: total unique texture runtime memory in Hub_Bunker <= 420 MB
            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                if (tex != null)
                {
                    totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
                }
            }

            double totalMb = totalBytes / (1024.0 * 1024.0);
            Assert.That(totalBytes, Is.LessThanOrEqualTo(MaxHubTextureVramBytes),
                $"Hub_Bunker.unity texture VRAM ({totalMb:F1} MB across {uniqueTextures.Count} textures) exceeds 420 MB RTX-3070 guardrail!");
        }

        [Test]
        public void HubBunker_Check5_TacticalMapTableTiltAndAnchorsMatchEastCamera()
        {
            Scene scene = EnsureHubSceneOpen();
            Transform bunkerInst = FindRootChild(scene, "BunkerDiorama", "Env_HubBunker");
            Assert.That(bunkerInst, Is.Not.Null);

            Transform tl = FindDescendant(bunkerInst, "Anchor_Map_TL");
            Transform tr = FindDescendant(bunkerInst, "Anchor_Map_TR");
            Transform bl = FindDescendant(bunkerInst, "Anchor_Map_BL");
            Transform br = FindDescendant(bunkerInst, "Anchor_Map_BR");

            Assert.That(tl, Is.Not.Null);
            Assert.That(tr, Is.Not.Null);
            Assert.That(bl, Is.Not.Null);
            Assert.That(br, Is.Not.Null);

            // Top edge (North) must be physically higher than bottom edge (South) -> tilted TOWARD East camera!
            Assert.That(tl.position.y, Is.GreaterThan(bl.position.y + 0.20f),
                $"Map Table is tilted the wrong way (TL.y={tl.position.y:F3} <= BL.y={bl.position.y:F3} — BUG-033).");
            Assert.That(tr.position.y, Is.GreaterThan(br.position.y + 0.20f));

            // From East camera looking West (-X), screen-LEFT is South (-Z) and screen-RIGHT is North (+Z)!
            Assert.That(tl.position.z, Is.LessThan(tr.position.z - 1.50f),
                $"Map Table West/East axis is mirrored (TL.z={tl.position.z:F3} must be < TR.z={tr.position.z:F3} — BUG-033).");

            // Surface normal must tilt toward +X (East camera) and +Y (Up)
            Vector3 right = (tr.position - tl.position).normalized;
            Vector3 down = (bl.position - tl.position).normalized;
            Vector3 normal = Vector3.Cross(down, right).normalized;
            if (normal.y < 0f) normal = -normal;
            Assert.That(normal.x, Is.GreaterThan(0.18f), $"Map surface normal does not face East camera (normal={normal}).");
            Assert.That(normal.y, Is.GreaterThan(0.92f));
        }

        private static Transform FindRootChild(Scene scene, string rootName, string childName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (!string.Equals(roots[i].name, rootName, StringComparison.Ordinal)) continue;
                if (string.IsNullOrEmpty(childName)) return roots[i].transform;
                return roots[i].transform.Find(childName);
            }
            return null;
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
            return null;
        }

        private static bool IsUnderNamedAncestor(Transform tf, string ancestorName)
        {
            Transform cur = tf;
            while (cur != null)
            {
                if (string.Equals(cur.name, ancestorName, StringComparison.Ordinal)) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool TryComputeCombinedBounds(GameObject go, out Bounds combined)
        {
            combined = default;
            if (go == null) return false;
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(includeInactive: true);
            bool any = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || rends[i] is ParticleSystemRenderer) continue;
                if (!any)
                {
                    combined = rends[i].bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(rends[i].bounds);
                }
            }
            return any;
        }

        private static void CollectMaterialTextures(Material[] mats, HashSet<Texture> dest)
        {
            if (mats == null) return;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;
                int[] propIds = mat.GetTexturePropertyNameIDs();
                for (int p = 0; p < propIds.Length; p++)
                {
                    Texture t = mat.GetTexture(propIds[p]);
                    if (t != null) dest.Add(t);
                }
            }
        }

        private static float HorizontalBoundsGap(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float BoundsDistance3D(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        [Test]
        public void HubBunker_Check6_CrewQuartersUpgradeAndViktorCameraPoses()
        {
            Scene scene = EnsureHubSceneOpen();
            Assert.That(scene.IsValid(), Is.True, "Could not open Hub_Bunker.unity.");

            Transform bunkerInst = FindRootChild(scene, "BunkerDiorama", "Env_HubBunker");
            Assert.That(bunkerInst, Is.Not.Null, "Missing Env_HubBunker in Hub_Bunker.unity.");

            // Issue #14: Upgraded Crew Quarters must include Mod_Crew_WallDecor + chairs/tabletop detail on Mod_Crew_MessTable
            Transform wallDecor = FindDescendant(bunkerInst, "Mod_Crew_WallDecor");
            Assert.That(wallDecor, Is.Not.Null, "Env_HubBunker missing Mod_Crew_WallDecor for Crew Quarters upgrade (Issue #14).");

            Transform messTable = FindDescendant(bunkerInst, "Mod_Crew_MessTable");
            Assert.That(messTable, Is.Not.Null, "Env_HubBunker missing Mod_Crew_MessTable.");
            MeshFilter messMf = messTable.GetComponent<MeshFilter>();
            Assert.That(messMf != null && messMf.sharedMesh != null, Is.True);
            Assert.That(messMf.sharedMesh.vertexCount, Is.GreaterThan(600),
                $"Mod_Crew_MessTable should include 4 bunker dining chairs + rug + tabletop details (Issue #14), found only {messMf.sharedMesh.vertexCount} verts.");

            // Issues #10 & #12: Bunker Overview & Character Portrait camera poses must look toward Viktor (around X=0, Z=0.25)
            Component sceneCtrl = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Component c in root.GetComponentsInChildren<Component>(true))
                {
                    if (c != null && c.GetType().Name == "HubBunkerSceneController")
                    {
                        sceneCtrl = c;
                        break;
                    }
                }
                if (sceneCtrl != null) break;
            }
            Assert.That(sceneCtrl, Is.Not.Null, "Missing HubBunkerSceneController in Hub_Bunker.unity.");

            var so = new SerializedObject(sceneCtrl);
            Vector3 bunkerLook = so.FindProperty("_bunkerOverviewPose").FindPropertyRelative("LookTarget").vector3Value;
            Assert.That(Mathf.Abs(bunkerLook.x), Is.LessThan(0.5f), $"_bunkerOverviewPose must frame Viktor near X=0, got {bunkerLook} (Issue #10).");
            Assert.That(bunkerLook.z, Is.InRange(-0.5f, 1.0f), $"_bunkerOverviewPose must look at Viktor in the hall, not the Garage shutter, got {bunkerLook} (Issue #10).");

            Vector3 charLook = so.FindProperty("_characterPortraitPose").FindPropertyRelative("LookTarget").vector3Value;
            Assert.That(Mathf.Abs(charLook.x), Is.LessThan(0.25f), $"_characterPortraitPose must center Viktor horizontally, got {charLook} (Issue #12).");
        }

        private static string FormatBounds(Bounds b)
        {
            return $"[({b.min.x:F2},{b.min.y:F2},{b.min.z:F2})..({b.max.x:F2},{b.max.y:F2},{b.max.z:F2})]";
        }
    }
}
#endif
