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
    [TestFixture]
    public sealed class SceneLoadingOverlayKeyArtPlayModeTests : RuntimeUITestFixture
    {
        [TearDown]
        public void CleanupOverlaySingleton()
        {
            SceneLoadingOverlayController.DestroySingletonForTests();
        }

        [UnityTest]
        public IEnumerator LoadingOverlay_SwitchesKeyArtAcrossAllSixSectors_ReturnToHub_AndMissingFallback()
        {
            SceneLoadingOverlayController.DestroySingletonForTests();

            SceneLoadingOverlayController overlay = SceneLoadingOverlayController.EnsureInstance();
            Assert.That(overlay, Is.Not.Null, "SceneLoadingOverlayController.EnsureInstance() returned null.");
            yield return null;

            PanelRenderer panelRenderer = overlay.GetComponent<PanelRenderer>();
            Assert.That(panelRenderer, Is.Not.Null, "SceneLoadingOverlayController requires a PanelRenderer.");
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            VisualElement backdropArt = rootVisualElement.Q("loading-backdrop-art");
            Assert.That(backdropArt, Is.Not.Null, "Missing 'loading-backdrop-art' element in LoadingOverlay visual tree.");

            SectorCatalogConfig catalog = SectorCatalogConfig.Default();
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6));

            var seenPaths = new HashSet<string>();
            var seenTextures = new HashSet<Texture2D>();
            Texture2D sector01Texture = null;

            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sector = catalog.Sectors[i];
                SceneLoadingContext ctx = SceneLoadingContext.CreateForSectorDeploy(
                    sector,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    isCoop: false);

                overlay.Show(ctx);
                simulate.FrameUpdate();

                Assert.That(overlay.ActiveKeyArtResourcePath, Is.EqualTo(sector.LoadingKeyArtResource),
                    $"Unexpected ActiveKeyArtResourcePath for sector '{sector.SectorId}'.");
                Assert.That(overlay.ActiveKeyArtTexture, Is.Not.Null,
                    $"ActiveKeyArtTexture was null for sector '{sector.SectorId}' ({sector.LoadingKeyArtResource}).");

                Texture2D appliedTexture = backdropArt.style.backgroundImage.value.texture;
                Assert.That(appliedTexture, Is.SameAs(overlay.ActiveKeyArtTexture),
                    $"Backdrop backgroundImage texture mismatch for sector '{sector.SectorId}'.");

                Assert.That(seenPaths.Add(overlay.ActiveKeyArtResourcePath), Is.True,
                    $"Duplicate ActiveKeyArtResourcePath '{overlay.ActiveKeyArtResourcePath}'.");
                Assert.That(seenTextures.Add(overlay.ActiveKeyArtTexture), Is.True,
                    $"Duplicate ActiveKeyArtTexture instance '{overlay.ActiveKeyArtTexture.name}' for sector '{sector.SectorId}'.");

                if (sector.SectorId == "sector_01_lindenstrasse")
                {
                    sector01Texture = overlay.ActiveKeyArtTexture;
                }
            }

            Assert.That(seenPaths.Count, Is.EqualTo(6));
            Assert.That(seenTextures.Count, Is.EqualTo(6));
            Assert.That(sector01Texture, Is.Not.Null);

            // Return to hub switches back to default key art (same texture as Sector 01)
            overlay.Show(SceneLoadingContext.CreateForReturnToHub(isCoop: false));
            simulate.FrameUpdate();

            Assert.That(overlay.ActiveKeyArtResourcePath, Is.EqualTo(SceneLoadingOverlayController.KeyArtResourcePath));
            Assert.That(overlay.ActiveKeyArtTexture, Is.Not.Null);
            Assert.That(overlay.ActiveKeyArtTexture, Is.SameAs(sector01Texture));
            Assert.That(backdropArt.style.backgroundImage.value.texture, Is.SameAs(sector01Texture));

            // Non-existent key art falls back gracefully to default key art
            var missingCtx = new SceneLoadingContext(
                eyebrow: "TEST",
                sectorCode: "SEKTOR 99",
                sectorName: "Fallback Test",
                timeOfDayLabel: "TAG",
                isNight: false,
                isReturnToHub: false,
                statusText: "LADEN...",
                isIndeterminate: false,
                keyArtResourcePath: "UI/T_UI_LoadingKeyArt_DoesNotExist");

            overlay.Show(missingCtx);
            simulate.FrameUpdate();

            Assert.That(overlay.ActiveKeyArtResourcePath, Is.EqualTo(SceneLoadingOverlayController.KeyArtResourcePath));
            Assert.That(overlay.ActiveKeyArtTexture, Is.Not.Null);
            Assert.That(overlay.ActiveKeyArtTexture, Is.SameAs(sector01Texture));
            Assert.That(backdropArt.style.backgroundImage.value.texture, Is.SameAs(sector01Texture));
        }
    }
}
