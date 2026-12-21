# ZSE — Combat VFX, Impact Feel, Headshots & Co-op/Raider-Parität

Stand: 2026-12-21 · Branch: `feat/combat-vfx-feel` · Ziel-Budget: URP 17 Forward+ (`PC_Renderer`, `DecalRendererFeature` aktiv) · Guardrail: RTX 3070 · 8 GB VRAM · Zero-GC-Pooling.

## 1. Visuelle Tonalität & Art-Bible-Bindung
- **Tonalität:** Taktisch-Gritty (*Tarkov* / *L4D2-Lite*) — glaubwürdig, erdig, klar lesbar, kein übertriebener Arcade-Splatter und kein vollflächiger Hit-Flash.
- **Farbpalette (strikt `ZseArtPalette`):**
  - Blut / Headshot-Spray / Blut-Decals: `BloodStainDark (#5E1C18)` & `MedicalInfectionRed (#C7382B)`
  - Mündungsfeuer / Funken / Tracer-Kern: `QuarantineAmber (#D9A426)`, `AutumnSunWarm (#FFE9CA)`, `FlashlightBeamWarm (#FFF4E0)`
  - Staub / Beton / Rauch: `WeatheredPlaster (#8D8E88)`, `AsphaltSlate (#2D3238)`, `AutumnGroundAmbient (#645C52)`
  - Holz / Erde: `ClinkerRust (#734232)`, `AutumnFoliageOchre (#B8823B)`
- **Prozedural gebackene Atlanten (`Tools/ArtPipeline/build_combat_vfx_atlases.py` → `Assets/_Project/Art/Textures/VFX/`):**
  - `T_VFX_MuzzleFlash_Atlas.png` (512×512, 2×2 RGBA): Front-Star, Side-Cone, MuzzleBrake-V-Jet, Suppressor-Micro-Spark
  - `T_VFX_SmokeDust_Atlas.png` (512×512, 2×2 RGBA): Gunpowder Puff, Barrel Heat Wisp, Concrete/Plaster Dust, Dirt/Earth Cloud
  - `T_VFX_BloodSpray_Atlas.png` (512×512, 2×2 RGBA): Directional Droplets, Blood Mist, Blade Slash Spray, Headshot Arterial Burst
  - `T_VFX_SparksDebris_Atlas.png` (512×512, 2×2 RGBA): Metal Spark Streak, Wood Splinter, Concrete Chunk, Ember Dot
  - `T_VFX_Decal_Blood_Atlas_Albedo.png` + `_Normal.png` (1024×1024, 2×2): 4 dunkle Blutspritzer-/Richtungs-Splatter
  - `T_VFX_Decal_BulletHole_Atlas_Albedo.png` + `_Normal.png` (1024×1024, 2×2): `(0,0)` Concrete/Asphalt, `(1,0)` Metal, `(0,1)` Wood, `(1,1)` Dirt/Plaster
- **URP-Materialien (`Assets/_Project/Scripts/Editor/CombatVfxAssetBuilder.cs` → `Assets/_Project/Resources/VFX/`):**
  - `Mat_VFX_MuzzleFlash_Additive.mat` (`Universal Render Pipeline/Particles/Unlit`, Additive)
  - `Mat_VFX_SmokeDust_Alpha.mat` (`Universal Render Pipeline/Particles/Unlit`, Alpha)
  - `Mat_VFX_BloodSpray_Alpha.mat` (`Universal Render Pipeline/Particles/Unlit`, Alpha)
  - `Mat_VFX_Sparks_Additive.mat` (`Universal Render Pipeline/Particles/Unlit`, Additive)
  - `Mat_VFX_Debris_Alpha.mat` (`Universal Render Pipeline/Particles/Unlit`, Alpha)
  - `Mat_VFX_Decal_Blood.mat` (`Shader Graphs/Decal`, `Base_Map`, `Normal_Map`, `Normal_Blend = 0.45`)
  - `Mat_VFX_Decal_BulletHole.mat` (`Shader Graphs/Decal`, `Base_Map`, `Normal_Map`, `Normal_Blend = 0.72`)
- **Bewusste Ausschlüsse:** Kein 3D-Hülsenauswurf, kein `LaserSight`-Strahl, kein Nahkampf-Slash-Trail / Luftzug-Arc, kein `EnemyHitFlashHelper`-Mesh-Flash.

## 2. Schichten-Architektur & Verträge

### 2.1 `ZSE.Core.Simulation` (reines C#, kein `UnityEngine`, `noEngineReferences: true`)
- `Assets/_Project/Data/combat_and_noise.json`: neues Feld `"headshotDamageMultiplier": 1.75`.
- `CombatAndNoiseConfigData.headshotDamageMultiplier` (Default `1.75f`) & `CombatAndNoiseConfig.HeadshotDamageMultiplier` (Clamped `>= 1.0f`).
- Neue Datei `Assets/_Project/Scripts/Core.Simulation/CombatImpactRules.cs`:
  - `public enum CombatHitZone : byte { Body = 0, Head = 1 }`
  - `public enum CombatSurfaceType : byte { None = 0, Flesh = 1, ConcreteAsphalt = 2, Metal = 3, Wood = 4, DirtFoliage = 5 }`
  - `public enum MeleeWeaponCategory : byte { Blunt = 0, Blade = 1 }`
  - `public readonly struct CombatWeaponFeelProfile`:
    - `WeaponId`, `MeleeCategory`, `MuzzleFlashScale`, `MuzzleLightIntensity`, `MuzzleLightRange`, `MuzzleLightDurationSeconds`, `HeatPerShot`, `KnockbackImpulseMeters`, `CameraKickPitchDegrees`, `CameraKickYawDegrees`, `CameraKickRollDegrees`, `MeleeHitStopSeconds`, `TracerSpeedMps`, `TracerLengthMeters`, `TracerWidthMeters`, `BloodScale`, `HasMuzzleBrakeJets`, `IsSuppressed`
  - `public static class CombatImpactRules`:
    - `public const float DefaultHeadshotDamageMultiplier = 1.75f;`
    - `public static int ApplyHitZoneDamage(int baseDamage, CombatHitZone hitZone, float headshotMultiplier = DefaultHeadshotDamageMultiplier)`
    - `public static MeleeWeaponCategory ClassifyMeleeCategory(string weaponId)` (`Blade`: `melee_combat_knife`, `melee_machete`, `melee_fire_axe`; sonst `Blunt`)
    - `public static CombatSurfaceType ClassifySurfaceFromNames(string materialName, string objectName, string tagName, bool isTerrain)`
    - `public static CombatWeaponFeelProfile GetWeaponFeelProfile(string weaponId, WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)`
    - `public static float StepBarrelHeat(float currentHeat01, float deltaSeconds, int shotsFired, float heatPerShot, out bool shouldEmitAfterSmoke)`
    - `public static void EvaluateMeleeSwingPhase(float progress01, out float swingArc01, out float windup01, out bool inSnapThrough)`
    - `public static CombatHitZone ClassifyHitZoneByHeight(float hitY, float rootY, float headCenterY, float headRadiusMeters = 0.24f)`

### 2.2 `ZSE.Game.Runtime` — Gemeinsame Datenstrukturen & Pipeline
- **`CombatImpactData.cs`:**
  - `public struct CombatImpactEvent` (Zero-GC Value Struct): `HitPoint`, `HitNormal`, `AttackDirection`, `SurfaceType`, `HitZone`, `WeaponId`, `Attachments`, `PelletCount`, `IsMelee`, `IsBlade`, `IsKill`, `IsLocalPlayerAttacker`, `IsEnvironmentHit`.
  - `public struct CombatMuzzleFireEvent` (Zero-GC Value Struct): `MuzzlePosition`, `MuzzleForward`, `MuzzleRight`, `MuzzleUp`, `WeaponId`, `Attachments`, `PelletCount`, `IsFirstPerson`, `BarrelHeat01`.
  - `public static class CombatSurfaceClassifier`: `Classify(Collider col, Vector3 hitPoint)` → liest `TerrainCollider` / `Renderer.sharedMaterial.name` / GameObject-Name / Tag und delegiert an `CombatImpactRules.ClassifySurfaceFromNames`.
  - `public static class CombatHitZoneResolver`: `ClassifyTargetHit(IDamageableTarget target, Vector3 hitPoint, Vector3 attackOrigin, Vector3 attackDirection, Collider hitCollider)` → nutzt Humanoid-`Head`-Bone (falls vorhanden) mit sauberem Fallback auf `WorldPosition.y + 1.56f` und Radius `0.24f` (inkl. Nahkampf-Blickwinkel-/Kopfzonen-Prüfung).
- **`ZseCombatAndWorldVfx.cs` (Zentrale Zero-GC-VFX- & Decal-Pipeline):**
  - Einmalig vorallokierte `ParticleSystem`-Pools:
    - Mündungsfeuer (Core-Star, Side-Flame, MuzzleBrake V-Side-Jets, Suppressor-Micro-Spark)
    - Pulverrauch-Burst + kontinuierlicher Lauf-Nachrauch-Faden (`EmitBarrelAfterSmoke`)
    - Gerichteter Blutspray (Einschlag + Ausschuss + feiner Klingen-Slash + Headshot-Eskalation)
    - Oberflächen-Partikel (Concrete/Asphalt Staub+Brösel, Metal orange Funken, Wood Splitter, Dirt/Foliage Erdspritzer)
  - Gepoolte **URP Forward+ PointLights** (4 Slots, 35–60 ms Decay, `ZseRenderingLayers.WorldLightMask`, bei `Suppressor` unterdrückt).
  - Gepoolter **URP-Decal-Ringbuffer** (`MaxBloodDecals = 32`, `MaxBulletHoleDecals = 32` → max. 64 aktiv):
    - `DecalProjector` mit `renderingLayerMask = ZseRenderingLayers.DecalMask` (Bit 0 = Environment only, niemals Charaktere/Viewmodels).
    - Sauberes Normalen-Alignment (`LookRotation(-hitNormal, tangentUp) * Euler(0, 0, roll)`).
    - Bei Gegner-Treffern/Kills: kurzer Projektions-Raycast entlang `AttackDirection` (Wand hinter Ziel) & `Vector3.down` (Boden unter Ziel) für glaubwürdige Blut-Decals.
  - Öffentliche API:
    - `PlayMuzzleFire(in CombatMuzzleFireEvent evt)`
    - `EmitBarrelAfterSmoke(Vector3 muzzlePos, Vector3 muzzleUp, float heat01)`
    - `PlayImpact(in CombatImpactEvent evt)`
    - `EmitImpactAt(Vector3 position, bool isFlesh)` *(kompatible Kurzform)*
    - Inspektions-Properties für Tests: `LastMuzzleSmokeEmitCount`, `LastMuzzleSmokeSuppressed`, `ActiveBloodDecalCount`, `ActiveBulletHoleDecalCount`, `TotalActiveDecalCount`, `MaxDecalPoolCapacity`, `LastImpactPoint`, `LastImpactSurface`, `LastImpactHitZone`, `ActiveMuzzleLightCount`, `LastMuzzleLightTriggered`, `TotalImpactEmitCount`.
- **`CombatTracerPresenter.cs`:**
  - Moderner animierter Geschoss-Streak entlang des gespeicherten parabolischen Pfads (`ShowAnimatedPath` + kompatible `Show` / `ShowPath` Signaturen).
  - Fliegt mit geschwindigkeitsabhängigem Kopf/Schweif (`TracerSpeedMps`, `TracerLengthMeters`) statt statischer Voll-Linie; Alpha-Fade am Ende; Zero-GC-Buffer.
- **`PlayerCombatBridge.cs`:**
  - Kein Nahkampf-`LineRenderer`-Tracer mehr (weder Host noch Client-Feedback).
  - 2-Phasen-Nahkampf-Schwung (`CombatImpactRules.EvaluateMeleeSwingPhase`) + lokaler Viewmodel-Hit-Stop (`_meleeHitStopRemaining` 30–65 ms für stumpfe Waffen, niemals `Time.timeScale`) + Abprall-Feedback bei Umgebungs-Treffer.
  - Kurze Nahkampf-Umgebungs-Prüfung bei Fehlschlag gegen Wände/Metall/Holz/Beton.
  - Echte 3D-Trefferdaten (`CombatImpactEvent`) + Kopftreffer-Erkennung + Schaden über `CombatImpactRules.ApplyHitZoneDamage`.
  - Lauf-Hitze-Akkumulation (`_barrelHeat01`) pro Waffe → feiner aufsteigender Nachrauch-Faden.
  - Ruft `ThirdPersonCapsuleController.AddCameraKick(...)` bei Schüssen & (schweren) Nahkampftreffern.
  - Events/Properties: `event Action<CombatImpactEvent> ImpactResolved;`, `LastHitZone`, `LastImpactPoint`, `LastMeleeHitStopSeconds`, `LastMuzzleFlashScale`, `BarrelHeat01`.
- **`ThirdPersonCapsuleController.cs`:**
  - `public void AddCameraKick(float pitchDegrees, float yawDegrees, float rollDegrees)` — feder-gedämpfter Cinemachine-Micro-Shake direkt auf `_cameraTarget.localRotation`, skaliert mit `GameplaySettingsState.CameraBobIntensity` (`0f` = deaktiviert, Standard `1.0f`).
  - Test-Inspektion: `CurrentCameraKickEuler`.
- **`RaidHudController.cs` + `RaidHud.uxml` + `RaidHud.uss`:**
  - `TriggerHitmarker(bool isKill, float durationSeconds = 0.22f)` (bestehende Signatur) + Overload `TriggerHitmarker(bool isKill, bool isHeadshot, float durationSeconds = 0.22f)`.
  - Akzentuierter Headshot-Hitmarker über USS-Klassen `.hitmarker-headshot` & `.hitmarker-headshot-kill` (zusätzlicher innerer Fokus-Akzent / doppelte Kontur in `--zse-amber` / `--zse-red-bright`, 100 % UXML/USS-Tokens).
  - Test-Property: `IsHeadshotHitmarkerActive`.
- **`ZseProceduralAudio.cs`:**
  - Neue synthetisierte Clips: `ZSE_ImpactFlesh`, `ZSE_ImpactHeadshotCrunch`, `ZSE_ImpactConcrete`, `ZSE_ImpactMetal`, `ZSE_ImpactWood`, `ZSE_ImpactDirt`, `ZSE_MeleeImpactHard`, `ZSE_MeleeImpactMetal`.
  - Methoden: `PlayCombatImpact(CombatSurfaceType surface, CombatHitZone hitZone, bool isMelee, bool isKill)` & `PlayWorldCombatImpact(CombatSurfaceType surface, CombatHitZone hitZone, bool isMelee, Vector3 worldPos)` mit Distanz-Dämpfung.
- **`IDamageableTarget.cs`, `ZombieEnemyController.cs`, `RaiderEnemyController.cs`:**
  - `EnemyHitFlashHelper.cs` vollständig entfernt.
  - `IDamageableTarget`: behält `ApplyHostDamage(int damage, Vector3 hitPoint)` und ergänzt `ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)` sowie `Vector3 HeadWorldPosition { get; }` und `float HeadHitRadiusMeters { get; }`.
  - Richtungsabhängiger NavMesh-sicherer Flinch-/Knockback-Impuls (kaliber- & gewichtabhängig, gekoppelt mit Animator-`Hit`-Trigger & kurzem Oberkörper-Flinch, ohne Mesh-Farbflash).
  - `RaiderEnemyController`: nutzt `ZseCombatAndWorldVfx` (3P-Mündungsfeuer, Forward+-Licht, Rauch, animierte Tracer, Blut-/Oberflächen-Einschläge & Decals) + `ZseProceduralAudio.PlayWorldCombatImpact`, kein Nahkampf-Tracer mehr.
- **`SurvivorAppearanceRig.cs`, `CoopRemotePlayerAvatar.cs`, `RaidAuthorityNetworkState.cs`, `RaidGameCoordinator.*.cs`:**
  - `SurvivorAppearanceRig.TryGetHeldFirearmMuzzleAnchor(out Transform muzzleAnchor)` für exakte 3P-Mündungsposition inkl. Suppressor/MuzzleBrake.
  - `CoopRemotePlayerAvatar`: nutzt zentrale `ZseCombatAndWorldVfx` für 3P-Mündungsfeuer, Forward+-Licht, Rauch & Nachrauch.
  - `RaidAuthorityNetworkState`: erweitert `NotifyClientCombatFeedbackClientRpc` um `byte hitZone, byte surfaceType, Vector3 impactNormal, bool hitEnvironment` und ergänzt `BroadcastWorldCombatVfxClientRpc(CoopCombatVfxNetEvent evt)` (Value-Struct `INetworkSerializable`, Zero-GC) für volle Co-op- & Raider-Parität auf allen Clients.

## 3. Qualitäts- & Verifikations-Gates
- **Headless .NET:** `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj` (inkl. `CombatVfxAndHeadshotRulesTests`).
- **Unity EditMode & PlayMode:** alle bestehenden + neuen Tests grün (`CombatVfxAndHeadshotEditModeTests`, `CombatVfxAndImpactFeelPlayModeTests`, `Milestone42WeaponsAndModdingPlayModeTests`, `RaidHudUiTests`, `Pass6CoopCombatAndItemsPlayModeTests`, `Pass7CoopWeaponSwitchAndAudioPlayModeTests`, `WeaponOverhaulCombatAndCoopPlayModeTests`).
- **Engine-Hygiene:** `unity command console status` → `0 Errors / 0 Warnings`, `netcode list_worlds == []`, keine `private static readonly`-Objektfelder (`UAL0010`/`UAL0013`).
- **Visuelle Verifikation:** 4 gezielte PlayMode-Screenshots in `Temp/` per `read_file` geprüft (Mündungsfeuer + Forward+-Licht, Gegner-Blut-Spray + Blut-Decal, Oberflächen-Einschusslöcher/Funken an Wand/Metall, Nahkampf-Treffer ohne alten Strich).
