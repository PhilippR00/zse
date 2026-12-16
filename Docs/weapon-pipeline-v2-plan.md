# ZSE Weapon-Pipeline v2 — Verbindlicher Architektur- & Umsetzungsplan

Stand: 2026-12-16 · Status: **Architektur verbindlich festgelegt · Bereit für Phase 0 + Phase 1 (Pilot-Gate)**  
Ziel-Repo: `C:\Atlas\code\zse` · Art-Bible: `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` (§7)  
Referenz-Pipelines: `Docs/character-pipeline-v2-plan.md` · `C:\Atlas\brain\projects\zombie-extraction-rpg\map-pipeline-v3-plan.md`

---

## 1. Zielbild & Verbindliche Design-Entscheidungen

**Ziel:** Das gesamte ZSE-Waffenarsenal (**7 Waffen**: `melee_crowbar`, `melee_combat_knife`, `melee_fire_axe`, `gun_pistol_9mm`, `gun_smg_9mm`, `gun_shotgun_12g`, `gun_carbine_556` + **4 modulare Attachments**: `mod_suppressor`, `mod_red_dot`, `mod_extended_mag`, `mod_tactical_light`) sowie die First-Person-Arme auf dasselbe visuelle, automatisierte Qualitäts-, Test- und VRAM-Niveau wie **Map-Generation Pipeline v3** und **Character-Pipeline v2 (Viktor v2)** heben — im verbindlichen ZSE-Stil **Clean-Gritty Stylized PBR** (glaubwürdige mitteleuropäische Proportionen, ruhige Oberflächen mit klarer Materialtrennung und gezieltem Edge-Wear/Abrieb, 100 % lokal, kostenlos, kommerziell lizenzsicher).

Alle **6 Kernentscheidungen** sind verbindlich festgelegt und bilden die feste Architektur-Grundlage:

1. **3D-Asset-Strategie — Hybrid (CC0 + Blender 5.0 Hard-Surface) & Beschaffung:**
   - **4 Feuerwaffen:** Kuratierte, kommerziell freie **CC0-Grundkörper** unter `Tools/Blender/Assets/CC0_Weapons/` (inkl. `LICENSES.md` mit Quelle, Autor, Lizenz-URL & SHA-256 pro Datei). In **Phase 0** prüft der Agent zuerst direkt skriptbar ladbare, verifizierte CC0-Quellen gegen das ZSE-Qualitätsniveau; falls keine stilistisch überzeugenden Feuerwaffen direkt ladbar sind, erzeugt Phase 0 eine kompakte 4-teilige **CC0-Einkaufsliste** (+ Tech-Spec) zum Drop-In durch Philipp (analog Mixamo in Character-Pipeline v2).
   - **3 Nahkampfwaffen & 4 Attachments:** Hochwertiges **Hard-Surface-Modeling in Blender 5.0** (saubere Profil-/Extrusions-Topologie, explizit `profile=0.5` bei allen Bevels, echte Klingenfasen, konturierte Griffe, echte Picatinny-Klemmen, echte Seam-UVs).
   - **Einheitliche ZSE-Veredelung:** Alle CC0- und Blender-Assets durchlaufen denselben Blender-5.0-Normierungs-, Achsen-, Anchor-, UV- & Cycles-Bake-Pass → 100 % kohärenter ZSE-Look. **Keine AI-3D-Generatoren (Meshy/Trellis etc.).**
2. **Entkopplung von FP-Armen & Waffen-Meshes:**
   - **1 zentrales, geriggtes Viktor-v2-FP-Arm-Rig (`FP_Viktor_Arms.fbx`)**, abgeleitet direkt aus `char_v2_pipeline.py` (MPFB2 `male_casualsuit05`-Feldjacken-Ärmel, `toigo_gloves_short`-Handschuhe, `mixamo_unity`-Arm-/Hand-/Fingerknochen, Viktor-v2-PBR-Materialien).
   - **1 geteilte, armlose Waffen-FBX-Quelle pro Waffe (`WP_<Name>.fbx`):** Keine doppelte `Hero`- vs. `World`-Mesh-Pflege mehr. `WeaponVisualAssetBuilder.cs` generiert daraus schlanke `Resources/Weapons/FP/WP_<Name>_Hero.prefab`- (`ShadowCastingMode.Off`) und `Resources/Weapons/World/WP_<Name>_World.prefab`-Wrapper.
   - Standardisierte Hand-Anker (`Anchor_Grip_R`, optional `Anchor_Grip_L`) auf jeder Waffe; das FP-Arm-Rig dockt per leichtgewichtigem 2-Bone-IK- + Finger-Pose-Adapter (`FpWeaponArmsController.cs`) sauber an. Bob, ADS, Rückstoß, Nahkampf-Schwung & Reload-Dip bleiben deterministisch/prozedural in `PlayerCombatBridge.cs`, während das Arm-Skelett von Tag 1 bereit für künftige Reload-/Inspect-Clips ist.
3. **Material-, Textur-, Shader- & Optik-Pipeline (Clean-Gritty PBR):**
   - Echte UVs + **Cycles-Bake-Pass** pro Waffe (`1K`, komprimiert) und Mod (`512px`, komprimiert) für Albedo, Normal & kanalgepackte MaskMap (`R=Metallic`, `G=AO`, `B=Curvature/Edge-Wear`, `A=Smoothness`) → Ziel-Zusatz-VRAM **~20–24 MB** (strikt innerhalb des 8-GB-VRAM-Guardrails ≤ 420 MB gesamt, `0×` Putz-Normalmap).
   - Dedizierter, SRP-Batcher-kompatibler **`Assets/_Project/Shaders/ZSE_WeaponPBR.shader`** mit `_WearAmount`- und `_DirtAmount`-Reglern über `MaterialPropertyBlock` (0 Material-Klone → direkt koppelbar an künftige Waffen-Haltbarkeit gemäß Art-Bible §7).
   - **Reflex-Optik (`WP_Mod_RedDot`) & Iron Sights:** Echtes transparentes URP-Reflex-Glas (`ZSE_ReflexGlass.shader`) + scharfes, leuchtendes SDF-Reticle (`ZSE_ReflexReticle.shader`, kein opakes Schwarz-Brett, kein 3mm-Würfel) + datengetriebene Sightline-Anchors (`Anchor_IronSight` auf jeder Feuerwaffe, `Anchor_Reticle` auf `WP_Mod_RedDot`), welche alle hartcodierten ADS-Offsets in `PlayerCombatBridge.cs` ablösen.
4. **Datengetriebene Erweiterbarkeit, Contracts & Studio-UI-Icons:**
   - Einheitliche Daten- & Export-Contracts: `Tools/Blender/weapon_pipeline_manifest.json` (Blender/Bake/Icon-Wahrheit) + `Assets/_Project/Data/weapon_visuals.json` (Unity-Runtime-/Builder-Wahrheit, synchronisiert nach `Assets/_Project/Resources/Weapons/weapon_visuals.json`).
   - Vollständige Ablösung aller hartcodierten `switch`-Tabellen in `WeaponVisualAssetBuilder.cs`, `PlayerCombatBridge.cs`, `SurvivorAppearanceRig.cs`, `HubBunkerLiveStageController.cs` und `RaidGameCoordinator.ActionsAndLoot.cs` → neue Waffen (#8+) & Mods rein über Daten + Asset-Drop ohne C#-Änderung.
   - Strikte **Single-Owner-Regel (`GEMINI.md §5`)**: `Tools/Blender/build_weapons_v2.py` wird alleiniger Owner; spätestens in Phase 2 wird `build_fp_weapons.py` vollständig gelöscht und in `test_worldgen.py` (`forbidden_builder_files`) gesperrt.
   - **Automatische Blender-Studio-Render-Icons (`Assets/_Project/Art/UI/T_UI_Icon_*.png`):** Deterministischer Studio-Icon-Renderer in Blender 5.0 im Stil von `T_UI_Icon_Carbine556.png` (3/4-Winkel, Rim-Light, dunkler ZSE-Slate-Radialverlauf) für alle 7 Waffen + 4 Mods.
5. **3rd-Person-Integration & Abgrenzung zu Character-Pipeline v2:**
   - Vollständig integriert & getestet: **Viktor v2** (`SurvivorAppearanceRig` mit `Anchor_Back_Crowbar`, `Anchor_Back_Firearm`, `Anchor_Hand_R` — `Char_Survivor_Hub.fbx` bleibt unberührt!), **Hub-Bunker-Werkbank & Armory-Rack** (`HubBunkerLiveStageController`), **World-Weapon-Drops** (`RaidGameCoordinator.ActionsAndLoot`) sowie **Co-op-Remote-Avatare** (`CoopRemotePlayerAvatar`).
   - **Raider** (`Char_Raider_Firearm.fbx` / `Char_Raider_Melee.fbx`) bleiben in Weapon-Pipeline v2 unberührt; der verbindliche `Anchor_Grip_R`-Basis-Vertrag macht sie 100 % anschlussfähig für Character-Pipeline v2 Phase 3.
6. **Phasen-Staffelung & Pilot-Gate:**
   - **Phase 0 (Fundament)** → **Phase 1 (Pilot: `gun_carbine_556` + 4 Mods + `melee_fire_axe` + verbindliches visuelles Abnahme-Gate durch Philipp)** → **Phase 2 (übrige 5 Waffen + Single-Owner-Cleanup)** → **Phase 3 (Studio-UI-Icons, Voll-Audits, VRAM-Benchmark, Visual Scorecard & Doku-Abschluss)**.

---

## 2. Verifizierte Ist-Diagnose (aus Codebase & Screenshots)

Die Prüfung der produktiven Dateien (`build_fp_weapons.py`, `WeaponVisualAssetBuilder.cs`, `PlayerCombatBridge.cs`, `SurvivorAppearanceRig.cs`, `HubBunkerLiveStageController.cs`, `RaidGameCoordinator.ActionsAndLoot.cs`, `build_characters_rigged.py`, `Milestone42WeaponsAndModdingPlayModeTests.cs`, `test_worldgen.py`) und der 6 Referenz-Screenshots zeigt **7 konkrete Schwachstellen & Technik-Gotchas**:

1. **Box-/Zylinder-Primitives & Blender-5.0-Bevel-Artefakte:** `build_fp_weapons.py` (`make_box`, Z. 159) ruft `bmesh.ops.bevel(..., segments=2)` ohne `profile=0.5` auf — in Blender 5.0 führt `profile=0.0` zu konkaven Stufenkerben statt sauberer Fasen (deutlich sichtbar an Receiver, Schaft und Optik in `m42_carbine_ads_reddot.png` und `m42_shotgun_12g_night_taclight.png`), kombiniert mit grober Planar-Box-UV-Projektion (`apply_box_uv`).
2. **Flat-Color-Materialien ohne PBR-Maps:** `WeaponVisualAssetBuilder.cs` (`EnsureSolidMatIfMissing`, Z. 127–141) erzeugt rein einfarbige `URP/Lit`-Materialien ohne Albedo-Textur, Normal-Map, AO oder Roughness-Variation — in `m42_carbine_suppressed_allmods.png` und `Hub_Viktor_V2_Back_AxeCarbine.png` wirken Karabiner, Schrotflinte und Feuerwehraxt dadurch wie untexturiertes Spielzeug-Plastik vor der detaillierten Map-v3-/Viktor-v2-Kulisse.
3. **Blinde Reflex-Optik & hartcodierte Sightline:** In `build_fp_weapons.py` (Z. 763–764) erzeugt `WP_Mod_RedDot` eine opake `Mat_WindowDark`-Platte (`ModOptic_LensRim`) plus einen roten `3,2 mm`-Würfel (`ModOptic_RedDot`). In `m42_carbine_ads_reddot.png` versperrt das schwarze Brett fast die gesamte Zielmitte (zusätzlich steht der klobige `CRB_RearSight`-Block direkt im Sichtfeld). `PlayerCombatBridge.cs` (Z. 1158–1160 & 1185–1187) hardcodiert dafür `new Vector3(0f, 0.029f, -0.020f)` bzw. `0.011f`.
4. **Stilbruch durch gebackene Röhren-Arme & doppelte Mesh-Pflege:** Jede der 7 `WP_*_Hero.fbx` enthält fest hineingebackene grüne Zylinder-Arme (`make_connected_arm_segment`, `Mat_SurvivorJacket`, massiv sichtbar in allen 3 FP-Screenshots) im harten Kontrast zu Viktor v2s echter MPFB2-Feldjacke (`Hub_Viktor_V2_Front_CrowbarPistol.png`), während 7 weitere `WP_*_World.fbx` dieselbe Geometrie ohne Arme doppelt pflegen.
5. **Verteilte `switch`-Tabellen & doppelte Achsen-Hacks:** Pfad-, Pose-, Skalen-, ADS-FOV- und Melee-Swing-Tabellen sind über **5 C#-Dateien** verstreut (`WeaponVisualAssetBuilder.cs`, `PlayerCombatBridge.cs`, `SurvivorAppearanceRig.cs`, `HubBunkerLiveStageController.cs` + `RaidGameCoordinator.ActionsAndLoot.cs` für World-Drops, geprüft durch `Pass4InventoryAndDropsPlayModeTests.cs`). Zusätzlich baut `build_fp_weapons.py` Feuerwaffen entlang Blender `+Y` → Unity **`-Z`**, was `180°`-Y-Hacks in `WP_*_Hero.prefab` und invertierte `-Z`-Konventionen an `Anchor_Back_Firearm` erzwungen hat.
6. **Kritisches Phase-1-Migrations-Gotcha (Hybrid-Achsen für Mods):** Da Viktor v2s `Char_Survivor_Hub.fbx` unberührt bleibt (`Anchor_Back_Firearm` erwartet `-Z` = Lauf nach oben) und in Phase 1 die 3 noch nicht migrierten Feuerwaffen (`pistol_9mm`, `smg_9mm`, `shotgun_12g`) kurzzeitig noch auf v1 (`-Z` Forward) laufen, während alle 4 Mods (`WP_Mod_*`) bereits auf v2 (`+Z` Forward) stehen, **muss** `WeaponVisualAssetBuilder.cs` die `Anchor_*`-Transforms von v1-Legacy-FBXs beim Wrapping um `180°` um Y drehen — so sitzen alle 4 v2-Mods ab Phase 1 auf *allen* 4 Feuerwaffen fehlerfrei vorwärts, ohne Laufzeit-Sonderfälle und ohne `Char_Survivor_Hub.fbx` anzufassen.
7. **Kritisches Test- & Roslyn-Gotcha:** `Milestone42WeaponsAndModdingPlayModeTests.cs` prüft strikt (a) `ShadowCastingMode.Off` + `0×` Plaster-Normal auf *allen* Renderern unter `PlayerRig` (gilt damit auch für alle `SkinnedMeshRenderer` von `FP_Viktor_Arms`), (b) exakt **1 `Light`** unter `PlayerRig`, (c) ADS-Sightline-Abweichung `< 0,012 m` über `GetActiveAdsSightWorldPosition()` und (d) bestehende `Resources/Weapons/{FP,World,Mods}/`-Pfadnamen. Zudem nutzt `JsonConfigLoader.cs` Unitys `JsonUtility` (nur `List<T>`, keine `Dictionary`-Felder) und Unity 6.7 LTS Roslyn (`UAL0010`/`UAL0013`) verbietet unannotierte `static readonly`-Referenzfelder.

---

## 3. Architektur-Überblick & Contracts

### 3.1 End-to-End-Pipeline

```mermaid
flowchart LR
    subgraph Sources["1. Asset-Quellen (100% lokal & lizenzsicher)"]
        CC0["Tools/Blender/Assets/CC0_Weapons/<br/>4 Feuerwaffen (CC0 + LICENSES.md)"]
        HS["Blender 5.0 Hard-Surface<br/>3 Nahkampfwaffen + 4 Mods<br/>(profile=0.5, Seam-UVs)"]
        MPFB["MPFB2 Viktor v2 Assets<br/>(male_casualsuit05 + toigo_gloves_short<br/>+ mixamo_unity Arm-Rig)"]
    end

    subgraph Blender["2. Blender 5.0 Weapon Pipeline v2"]
        MAN["weapon_pipeline_manifest.json<br/>(Single Source of Truth: Maße, Budgets, Anchors)"]
        CORE["weapon_v2_core.py (exportfrei)<br/>Normierung, Native +Z Achsen,<br/>Anchor-Empties, Seam-UVs"]
        BAKE["weapon_v2_baker.py (exportfrei)<br/>Cycles Bake: Albedo / Normal / MaskMap<br/>(1K Weapons, 512px Mods, Pure NumPy)"]
        OWNER["build_weapons_v2.py (SINGLE FBX OWNER)<br/>FP_Viktor_Arms.fbx<br/>7x WP_&lt;Name&gt;.fbx (armlos)<br/>4x WP_Mod_&lt;Name&gt;.fbx"]
        PREV["weapon_v2_preview.py (exportfrei)<br/>4-View Studio QA +<br/>Auto UI-Icons (T_UI_Icon_*.png)"]
    end

    subgraph Unity["3. Unity 6.7 LTS URP Integration"]
        VISJSON["Assets/_Project/Data/weapon_visuals.json<br/>(+ Sync -> Resources/Weapons/weapon_visuals.json)"]
        SHAD["Shaders:<br/>ZSE_WeaponPBR.shader (_Wear/_Dirt MPB)<br/>ZSE_ReflexGlass.shader + ZSE_ReflexReticle.shader"]
        BUILDER["WeaponVisualAssetBuilder.cs<br/>Datengetriebener Prefab-Wrapper:<br/>FP/ (ShadowOff), World/, Mods/, FP_Viktor_Arms"]
        RT["Datengetriebene Runtime:<br/>WeaponVisualCatalog + FpWeaponArmsController<br/>PlayerCombatBridge · SurvivorAppearanceRig<br/>HubBunkerLiveStageController · WorldDrops · Co-op"]
    end

    CC0 --> CORE
    HS --> CORE
    MAN --> CORE
    CORE --> BAKE
    BAKE --> OWNER
    MPFB --> OWNER
    OWNER --> PREV
    OWNER --> BUILDER
    VISJSON --> BUILDER
    VISJSON --> RT
    SHAD --> BUILDER
    BUILDER --> RT
```

### 3.2 Koordinaten-, Einheiten- & Export-Vertrag (0× 180°-Hack in FP)

Alle v2-FBXs werden mit einheitlichen Blender-5.0-Exportparametern exportiert (`global_scale=1.0`, `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_ALL'`, `axis_forward='-Z'`, `axis_up='Y'`, `mesh_smooth_type='FACE'`, `object_types={'MESH', 'EMPTY'}` bzw. `{'ARMATURE', 'MESH', 'EMPTY'}` für `FP_Viktor_Arms.fbx`, **`bake_space_transform=True`** für starre Waffen/Mods und **`bake_space_transform=False`** für das geskinnte Arm-Rig analog `build_characters_rigged.py`).

Für starre Waffen/Mods gilt die exakte Abbildung `Unity(ux, uy, uz) = (-bx, bz, -by)`:

| Asset-Typ | Blender-Konvention (`1 BU = 1 m`) | Resultat in Unity (nativ, ohne Rotation-Hack) | Pivot / Origin `(0, 0, 0)` |
|---|---|---|---|
| **Feuerwaffen** (`WP_Pistol9mm.fbx`, `WP_Smg9mm.fbx`, `WP_Shotgun12g.fbx`, `WP_Carbine556.fbx`) | **`-Y` = Lauf vorwärts (Mündung)** · **`+Z` = oben (Top-Rail)** · **`+X` = links** | **`+Z` = Lauf vorwärts** · **`+Y` = oben** · **`+X` = rechts** | Griff-/Receiver-Mitte (Abzugshand-Bereich auf Laufachse X=0) |
| **Mods** (`WP_Mod_*.fbx`) | **`-Y` = vorwärts** · **`+Z` = oben** · **`+X` = links** | **`+Z` = vorwärts** · **`+Y` = oben** · **`+X` = rechts** | Exakter Montagepunkt (Klemme/Gewinde/Magazinschacht-Oberkante) |
| **Nahkampfwaffen** (`WP_Crowbar.fbx`, `WP_CombatKnife.fbx`, `WP_FireAxe.fbx`) | **`+Z` = Schaft/Klinge nach oben** · **`-Y` = Schneide/Klaue vorwärts** · **`+X` = Seite** | **`+Y` = Schaft/Klinge nach oben** · **`+Z` = Schneide/Klaue vorwärts** · **`+X` = Seite** | Haupthand-Griffmitte (= `Anchor_Grip_R` bei `(0,0,0)`) |
| **FP-Arm-Rig** (`FP_Viktor_Arms.fbx`) | MPFB2-Standard: **`-Y` = Blickrichtung** · **`+Z` = oben** (`bake_space_transform=False`) | **`+Z` = Blickrichtung** · **`+Y` = oben** (identisch zu `Char_Survivor_Hub.fbx`) | Schulter-/Kamera-Ankerpunkt (`FP_Arms_Root`) |

**Kompatibilität ohne Umbau bestehender Assets:**
- **`Char_Survivor_Hub.fbx` bleibt 100 % unberührt:** `SurvivorAppearanceRig` liest pro Waffe `worldBackpackPose` (`localPosition`, `localEulerAngles`, `localScale`) aus `weapon_visuals.json`. Da Viktor v2s `Anchor_Back_Firearm` auf `-Z = Mündung oben` kalibriert ist, dreht `worldBackpackPose.localEulerAngles = [0, 180, 0]` Langwaffen (bzw. `[0, 0, 0]` für Mündung-unten bei der Pistole) exakt bündig an den Rucksack-Kompressionsriemen.
- **Phase-1-Hybrid-Brücke (nur bis Abschluss Phase 2):** Für Waffen mit `"assetVersion": 1` in `weapon_visuals.json` dreht `WeaponVisualAssetBuilder.cs` beim Prefab-Bau alle `Anchor_Muzzle`/`Anchor_Optic`/`Anchor_Mag`/`Anchor_Rail`-Child-Empties einmalig um `180° Y`. Dadurch sind sämtliche `Anchor_*` auf *allen* Waffen ab Phase 1 einheitlich `+Z`-vorwärts → v2-Mods funktionieren sofort ohne Sonderfall in Runtime-Skripten. In Phase 2 entfällt der `assetVersion == 1`-Pfad ersatzlos.

### 3.3 Verbindlicher Anchor-Vertrag

Jede exportierte FBX enthält echte Child-Empty-Objekte (niemals ins Mesh gejoint, Skalierung `(1,1,1)`):

| Anchor-Name | Pflicht auf | Lokale Bedeutung (Unity-Raum) | Konsument |
|---|---|---|---|
| `Anchor_Grip_R` | **Alle 7 Waffen** | Handflächen-Mitte der Haupthand (`+Z` = nach vorn/Klinge, `+Y` = Handrücken-oben/Daumen, `+X` = rechts) | `FpWeaponArmsController` (FP-IK), `SurvivorAppearanceRig` (Co-op `Anchor_Hand_R`), **Raider Phase 3 Handoff** |
| `Anchor_Grip_L` | **Zweihand-Waffen** (`gun_carbine_556`, `gun_shotgun_12g`, `gun_smg_9mm`, `melee_fire_axe`, optional Support-Hand `gun_pistol_9mm`) | Greifpunkt der Stützhand am Vorderschaft / Schaft / Griff | `FpWeaponArmsController` (Left-Arm 2-Bone-IK) |
| `Anchor_Muzzle` | **Alle 4 Feuerwaffen** + `WP_Mod_Suppressor` | Mündungszentrum, `+Z` = Schussrichtung | `PlayerCombatBridge` (MuzzleFlash, Tracer, `WP_Mod_Suppressor`-Mount & Überschreibung durch Suppressor-Spitze) |
| `Anchor_Optic` | **Alle 4 Feuerwaffen** | Oberkante Top-Picatinny-Rail (bzw. Schlitten-Mount bei Pistole), `+Z` = vorwärts, `+Y` = oben | `PlayerCombatBridge`, `SurvivorAppearanceRig`, `HubBunkerLiveStageController` (`WP_Mod_RedDot`-Mount) |
| `Anchor_IronSight` | **Alle 4 Feuerwaffen** | Exakte Kimme-Korn-Visierlinie (Mitte zwischen Kimme und Korn auf Zielhöhe) | `PlayerCombatBridge` (datengetriebenes Iron-Sight-ADS, ersetzt `0.011f`-Hardcode) |
| `Anchor_Reticle` | **`WP_Mod_RedDot`** | Exaktes Zentrum des leuchtenden Reflex-Leuchtpunkts innerhalb der Optik-Scheibe | `PlayerCombatBridge` (datengetriebenes Reflex-ADS, ersetzt `0.029f`-Hardcode) |
| `Anchor_Mag` | **Alle 4 Feuerwaffen** | Magazinschacht-Ansatzpunkt (bzw. Röhrenmagazin-Kappe bei `gun_shotgun_12g`) | `WP_Mod_ExtMag`-Mount |
| `Anchor_Rail` | **Alle 4 Feuerwaffen** | Unterlauf-/Seiten-Picatinny-Schiene | `WP_Mod_TacLight`-Mount |
| `Anchor_Eject` | **Alle 4 Feuerwaffen** *(optional, ab v2 standardmäßig exportiert)* | Auswurffenster (`+X` = Auswurfrichtung rechts) | Künftige Hülsen-/Rauch-VFX |

**Raider-Handoff-Vertrag (für Character-Pipeline v2 Phase 3):** `Char_Raider_Firearm.fbx` und `Char_Raider_Melee.fbx` bleiben in Weapon-Pipeline v2 vollständig unberührt. Sobald Character-Pipeline v2 Phase 3 die Raider auf dynamische `WP_*_World`-Waffen umstellt, dockt deren `mixamorig:RightHand`-Anker direkt über die Inverse der lokalen `Anchor_Grip_R`-Transform (`weaponLocalPos = -Anchor_Grip_R.localPosition`) an — ohne eigene Waffen-Duplikate.

### 3.4 Daten-Contracts (JSON-Schemas)

#### A) Blender- & Asset-Manifest (`Tools/Blender/weapon_pipeline_manifest.json`)
Steuert deterministisch Import, Normierung, Polycount-Checks, Cycles-Bake, FBX-Export und Studio-Icon-Rendering:

```json
{
  "schemaVersion": "2.0",
  "outputModelDir": "Assets/_Project/Art/Models/CharactersAndWeapons",
  "outputTextureDir": "Assets/_Project/Art/Textures/Weapons",
  "outputIconDir": "Assets/_Project/Art/UI",
  "previewDir": "Docs/Art/Weapons/V2/Previews",
  "fpArms": {
    "fbxName": "FP_Viktor_Arms",
    "maxTris": 5500,
    "sourcePipeline": "char_v2_pipeline"
  },
  "weapons": [
    {
      "weaponId": "gun_carbine_556",
      "fbxName": "WP_Carbine556",
      "category": "firearm",
      "sourceType": "cc0",
      "sourceFile": "Tools/Blender/Assets/CC0_Weapons/cc0_carbine_556.glb",
      "targetLengthMeters": 0.82,
      "polyBudget": { "minTris": 3500, "maxTris": 8000 },
      "textureSize": 1024,
      "bakeSamples": 24,
      "requiredAnchors": [
        "Anchor_Grip_R", "Anchor_Grip_L", "Anchor_Muzzle",
        "Anchor_Optic", "Anchor_IronSight", "Anchor_Mag", "Anchor_Rail", "Anchor_Eject"
      ],
      "iconOutput": "T_UI_Icon_Carbine556.png",
      "iconYawDeg": -32.0,
      "iconPitchDeg": 12.0
    }
  ],
  "attachments": [
    {
      "itemId": "mod_red_dot",
      "flag": "Optic",
      "fbxName": "WP_Mod_RedDot",
      "sourceType": "blender_hardsurface",
      "polyBudget": { "minTris": 500, "maxTris": 1800 },
      "textureSize": 512,
      "bakeSamples": 24,
      "requiredAnchors": ["Anchor_Reticle"],
      "iconOutput": "T_UI_Icon_ModRedDot.png"
    }
  ]
}
```

#### B) Unity-Runtime- & Builder-Visual-Config (`Assets/_Project/Data/weapon_visuals.json`)
Strikt kompatibel mit Unitys `JsonUtility` (flache `List<T>`-Einträge, keine `Dictionary`-Maps). `WeaponVisualAssetBuilder.BuildAll()` spiegelt diese Datei 1:1 nach `Assets/_Project/Resources/Weapons/weapon_visuals.json` (byte-identisch durch EditMode-Test geprüft), sodass `WeaponVisualCatalog` sie in Editor, PlayMode und Windows-Standalone ohne Inspector-Verkabelung lädt — und `ZSE.Core.Simulation` (`weapons.json`) bleibt zu 100 % `UnityEngine`-frei!

```json
{
  "schemaVersion": "2.0",
  "fpArmsPrefabResourcePath": "Weapons/FP/FP_Viktor_Arms",
  "weapons": [
    {
      "weaponId": "gun_carbine_556",
      "assetVersion": 2,
      "slot": "Firearm",
      "sourceFbxName": "WP_Carbine556",
      "fpPrefabName": "WP_Carbine556_Hero",
      "worldPrefabName": "WP_Carbine556_World",
      "iconResourcePath": "Art/UI/T_UI_Icon_Carbine556",
      "gripType": "TwoHandRifle",
      "fpChildPos": [-0.06, 0.03, 0.06],
      "fpChildEuler": [0.0, 0.0, 0.0],
      "fpChildScale": 1.0,
      "adsFovDropDelta": 2.0,
      "adsPivotZ": 0.34,
      "adsOpticPivotZ": 0.36,
      "meleeSwingDuration": 0.24,
      "meleeSwingEndEuler": [48.0, -68.0, 52.0],
      "meleeSwingLateralAmp": 0.34,
      "worldBackpackPos": [-0.006, 0.0, 0.045],
      "worldBackpackEuler": [0.0, 180.0, 0.0],
      "worldHandPos": [0.0, 0.0, 0.0],
      "worldHandEuler": [0.0, 0.0, 0.0],
      "workbenchScale": 1.0,
      "workbenchEuler": [0.0, 8.0, 90.0],
      "worldDropEuler": [0.0, 0.0, 90.0],
      "armoryRackPriority": 1,
      "defaultWearAmount": 0.28,
      "defaultDirtAmount": 0.22
    }
  ],
  "attachments": [
    {
      "itemId": "mod_red_dot",
      "flag": "Optic",
      "sourceFbxName": "WP_Mod_RedDot",
      "prefabName": "WP_Mod_RedDot",
      "mountAnchorName": "Anchor_Optic",
      "sightAnchorName": "Anchor_Reticle",
      "defaultWearAmount": 0.20,
      "defaultDirtAmount": 0.15
    }
  ]
}
```

**Erweiterbarkeit für Waffe #8+:** Eine neue Waffe (z. B. `gun_bolt_rifle_308`) erfordert künftig exakt **3 Daten-Schritte und 0 Zeilen C#**:
1. Gameplay-Stats in `Assets/_Project/Data/weapons.json` + Item-Eintrag in `items_and_loadouts.json`,
2. Asset-Quelle + Metadaten in `Tools/Blender/weapon_pipeline_manifest.json` + `build_weapons_v2.py` ausführen,
3. Visual-Eintrag in `Assets/_Project/Data/weapon_visuals.json` + `WeaponVisualAssetBuilder.BuildAll()` ausführen.

---

## 4. Detaillierte Technische Spezifikationen

### 4.1 3D-Asset-Strategie: Hybrid (CC0-Feuerwaffen + Blender-5.0-Hard-Surface)

#### A) 4 Feuerwaffen — CC0-Sourcing & Veredelung (`Tools/Blender/Assets/CC0_Weapons/`)
Alle 4 Feuerwaffen basieren auf geprüften, kommerziell freien **CC0-1.0-Grundkörpern** (mit `Tools/Blender/Assets/CC0_Weapons/LICENSES.md`: Dateiname, Titel, Autor, Quellen-URL, Lizenz `CC0 1.0`, Abrufdatum, SHA-256).

- **Phase-0-Autonom-Check:** Zuerst prüft der Agent direkt skriptbar ladbare, verifizierte CC0-Quellen (z. B. kuratierte CC0-Repos/Poly Pizza CC0/Quaternius/OpenGameArt CC0/Kenney-ähnliche realistische CC0-Waffen) gegen ZSE-Anforderungen (reale europäische Proportionen, keine Low-Poly-Spielzeug-Facetten, getrennte Baugruppen oder sauber selektierbare Teile, saubere Topologie).
- **Verbindlicher Fallback (Drop-In-Einkaufsliste für Philipp):** Erreichen direkt skriptbar ladbare CC0-Funde nicht das ZSE-Qualitätsniveau (`Clean-Gritty Stylized PBR`, Referenz: `T_UI_Icon_Carbine556.png`), erzeugt Phase 0 sofort diese 4-teilige Einkaufsliste zum Ablegen unter `Tools/Blender/Assets/CC0_Weapons/` (für Phase 1 Pilot genügt zunächst **#1 Karabiner**!):

| # | Ziel-Dateiname unter `Tools/Blender/Assets/CC0_Weapons/` | ZSE-Waffe | Stil-Referenz (mitteleuropäisch / modern) | Akzeptierte Formate | Ziel-Polycount (roh) | Pflicht-Check |
|---|---|---|---|---|---|---|
| **1 (Pilot)** | `cc0_carbine_556.glb` *(oder `.fbx`/`.obj`)* | `gun_carbine_556` | HK416 / M4A1 / AR-15 Karabiner mit Top-Picatinny & Handschutz | `.glb`, `.gltf`, `.fbx`, `.obj` | 3.500–25.000 Tris *(wird auf 3.500–8.000 optimiert)* | Lizenz = **CC0 1.0**, echte Proportionen (~0,82 m), kein eingebauter Schalldämpfer/Scope |
| **2** | `cc0_pistol_9mm.glb` | `gun_pistol_9mm` | Glock 17 / HK USP / Walther P99 Dienstpistole (9mm) | `.glb`, `.gltf`, `.fbx`, `.obj` | 2.000–15.000 Tris *(Ziel 3.000–5.000)* | **CC0 1.0**, ~0,21 m Gesamtlänge, glatter Schlitten + Unterlauf-Rail |
| **3** | `cc0_smg_9mm.glb` | `gun_smg_9mm` | HK MP5 / UMP9 / B&T APC9 kompakte MP | `.glb`, `.gltf`, `.fbx`, `.obj` | 3.000–20.000 Tris *(Ziel 4.000–6.500)* | **CC0 1.0**, ~0,62 m Länge, Klapp-/Schiebeschaft, Top-Rail |
| **4** | `cc0_shotgun_12g.glb` | `gun_shotgun_12g` | Remington 870 / Mossberg 590 Pump-Action 12G | `.glb`, `.gltf`, `.fbx`, `.obj` | 3.000–20.000 Tris *(Ziel 4.000–6.500)* | **CC0 1.0**, ~0,96 m Länge, Röhrenmagazin, gerippter Vorderschaft |

- **ZSE-Normierungs- & Veredelungspass (`weapon_v2_core.py`):** Jedes CC0-Mesh durchläuft vollautomatisch:
  1. Import & Bereinigung (entfernt eingebettete Lampen/Kameras/Bodenplatten/fremde Optiken),
  2. Real-World-Längenskalierung auf `targetLengthMeters` + Ausrichtung exakt auf Blender **`-Y` Forward / `+Z` Up** + Origin auf `Anchor_Grip_R`-Referenz,
  3. Topologie-Optimierung (Weighted Normals + Auto-Smooth `35°`, bei Bedarf schonendes Planar-/Collapse-Decimate nur falls > Budget, **nie** Zerstörung scharfer Kanten),
  4. ZSE-Standard-Picatinny-Detail-Aufwertung (falls Quelle keine saubere Rail hat) + Flip-Down-/Low-Profile-Iron-Sights, sodass `WP_Mod_RedDot` immer freien Blick (Lower-1/3-Co-Witness) behält,
  5. Material-Zonen-Zuordnung (Gunmetal-Stahl, matt eloxiertes Aluminium, strukturiertes Polymer, Gummi-Schaftkappe, Messing-/Stahl-Kleinteile, Tritium-Punkte) für konsistenten Cycles-Bake,
  6. Saubere, überlappungsfreie `UVMap` (Smart/Seam-Unwrap + `margin=0.012`),
  7. Exakte Platzierung aller Pflicht-`Anchor_*`-Empties.

#### B) 3 Nahkampfwaffen & 4 Attachments — Blender-5.0-Hard-Surface (`weapon_v2_core.py`)
Alle 7 prozeduralen/parametrisch modellierten Hard-Surface-Assets nutzen **keine** simplen Primitive-Boxen mehr, sondern echte Querschnitts-Profile, Spline-Lofts, Extrusionen, Fasen mit explizit **`profile=0.5`** (`bmesh.ops.bevel(..., profile=0.5, clamp_overlap=True)`), Weighted Normals und markierte UV-Seams:

- **`melee_fire_axe` (Pilot, 2.000–3.200 Tris, ~0,86 m):** Ergonomisch geschwungener Hickory-Holzstiel (ovaler Querschnitt mit Fuß-Verdickung & Gummi-Griffwicklung), geschmiedeter Feuerwehr-Axtkopf mit leicht geschwungener, zweifach gefaster Schneide (blank geschliffener Stahl vs. abgenutzter Feuerwehr-Rot-Lack `#8F1F18` mit abgeplatztem Edge-Wear), konisch zulaufender rückwärtiger Dorn (Breaching Pick) und Stiel-Keil/Kragen.
- **`melee_crowbar` (1.600–2.600 Tris, ~0,72 m):** Geschmiedeter 8-Kant-Stahl-Schaft mit kontinuierlich gebogenem Schwanenhals (Spline-Extrusion ohne Stöße!), gefaster gespaltener Nagel-Klaue mit V-Kerbe, angeschliffenem Flachmeißel-Ende, umwickeltem Griff-Tape und abgenutztem rotem Lack-Mittelstück.
- **`melee_combat_knife` (1.500–2.400 Tris, ~0,31 m):** Full-Tang-Clip-Point-Klinge mit echtem Hohl-/Flachschliff, Blutrinne (Fuller), Sägezahnung am Klingenrücken, konturiertem Doppel-Parierstück, ergonomisch gerippten G10-/Gummi-Griffschalen mit Verschraubung und Glasbrecher-Knauf.
- **`WP_Mod_RedDot` (Pilot, 900–1.600 Tris):** Kompakter offener/halbgeschlossener Reflex-Visier-Körper (Aimpoint Micro / Holosun-Anmutung) mit echter Picatinny-Klemme + Rändelschraube, seitlichen Höhen-/Seiten-Verstelltürmen, schlankem abgeschrägtem Schutzrahmen, **separatem Sub-Mesh `RedDot_Glass` (`ZSE_ReflexGlass`)** und **separatem Sub-Mesh `RedDot_ReticleQuad` (`ZSE_ReflexReticle`)** zentriert exakt auf `Anchor_Reticle`.
- **`WP_Mod_Suppressor` (Pilot, 700–1.200 Tris):** Gefräste Schnellverschluss-Mündungsmuffe (QD-Lock), zylindrischer Korpus mit feiner Hitzeschutz-Rändelung/Fluting, verschweißten Baffle-Sektionen, strukturierter Endkappe mit Mündungsbohrung und **`Anchor_Muzzle`** exakt an der Schalldämpfer-Mündung.
- **`WP_Mod_ExtMag` (Pilot, 700–1.300 Tris):** Leicht gekrümmtes Polymer-/Stahl-Magazin mit seitlichen Verstärkungsrippen, Zeugenfenster-Prägung, griffiger Gummi-Bodenplatte mit Demontage-Knopf und dezentem rotem Markierungsband.
- **`WP_Mod_TacLight` (Pilot, 700–1.300 Tris):** Kompakte SureFire-/Streamlight-artige Waffenlampe mit Picatinny-Klemme, geriffeltem Aluminium-Gehäuse, Kühlrippen, gezackter Bezel-Krone, Druckschalter-Endkappe und reflektierender Frontlinse (`Mat_WeaponLampLens`, **0 `Light`-Komponenten** — verstärkt weiterhin ausschließlich das einzige `[F]`-`PlayerFlashlight`).

---

### 4.2 First-Person Arm-Rig (`FP_Viktor_Arms.fbx` & `FpWeaponArmsController.cs`)

#### Blender-Export (`Tools/Blender/build_weapons_v2.py` + `weapon_v2_core.py`)
- **Direkte Wiederverwendung aus `char_v2_pipeline.py`:** Erzeugt exakt Viktors MPFB2-Body (`get_viktor_macro()`, `1,80 m`), fittet `male_casualsuit05` (nur Ärmel ab oberem Oberarm bis Bündchen) und `toigo_gloves_short` (artikulierte Finger-Handschuhe mit sauberem Manschetten-Trim ohne Überlappung), entfernt alle Torso-/Kopf-/Bein-Faces und -Bones und behält exakt den **`mixamo_unity`-Arm-/Hand-/Finger-Teilbaum**:
  - `FP_Arms_Root` → `mixamorig:LeftShoulder` → `LeftArm` → `LeftForeArm` → `LeftHand` → `LeftHandThumb1..3`, `Index1..3`, `Middle1..3`, `Ring1..3`, `Pinky1..3` (und gespiegelt für `Right*`).
- **Material- & VRAM-Synergie:** Die Ärmel nutzen direkt **`Mat_Char_Survivor_Jacket`** (`T_Char_Viktor_Jacket_Albedo/Normal/AO`) und die Handschuhe **`Mat_Char_Survivor_Rig`** (`T_Char_CorduraNylon_Slate_*`) — **100 % identischer Look zu Viktor v2 im Hub/Co-op bei `0,0 MB` Zusatz-VRAM** und **`0×` Putz-Normalmap**!
- **Polycount-Ziel:** `3.500–5.500 Tris` für beide Arme + artikulierte Handschuhe zusammen.
- **Unity-Importer & Prefab (`Resources/Weapons/FP/FP_Viktor_Arms.prefab`):**
  - `ModelImporterAnimationType.Generic`, `addCollider = false`, `importAnimation = false` (Skelett bereit für künftige Clips).
  - Auf allen `SkinnedMeshRenderer`s: **`shadowCastingMode = ShadowCastingMode.Off`** (`BUG-012`), **`updateWhenOffscreen = true`** (verhindert Frustum-Clipping bei nahen Kamera-Posen).

#### Runtime-Andockung (`Assets/_Project/Scripts/Game.Runtime/FpWeaponArmsController.cs`)
- Lebt als Kind unter `_weaponPivot` (neben den aktiven FP-Waffen-Instanzen) und wird durch `PlayerCombatBridge.SyncWeaponVisuals()` an die jeweils aktive Waffe gebunden.
- **Analytischer 2-Bone-Limb-IK-Solver (0 GC/Frame, in `LateUpdate`):**
  - Rechter Arm: Schulter-Basis in `_weaponPivot`-Raum → analytischer Ellbogen-Polvektor (unten-rechts) → Handgelenk ausgerichtet auf **`Anchor_Grip_R`** der aktiven Waffe.
  - Linker Arm: Wenn die aktive Waffe `Anchor_Grip_L` besitzt (Zweihand-Waffen: Karabiner, Schrotflinte, SMG, Feuerwehraxt, Pistolen-Stützgriff), löst derselbe 2-Bone-Solver auf **`Anchor_Grip_L`** (Ellbogen-Polvektor unten-links); bei reinen Einhand-Waffen (`melee_crowbar`, `melee_combat_knife`) ruht der linke Arm sauber außerhalb des Kamera-Sichtfelds.
- **Griff-Finger-Posen (`GripType` aus `weapon_visuals.json`):**
  - 5 kompakte, deterministische Euler-Finger-Presets (`OneHandMelee`, `TwoHandMelee`, `OneHandPistol`, `TwoHandRifle`, `TwoHandShotgun`) legen Daumen, Zeigefinger (Abzugsbügel bei Feuerwaffen!) und Griff-Finger sauber um Griff/Schaft — ohne Clipping durch Receiver oder Vorderschaft.
- **Zukunftssicherheit für Animationen:** Da alle `mixamorig:*`-Knochen als reguläre Unity-Transforms existieren, kann ein künftiger `Animator` (für Reload-/Inspect-Clips) jederzeit per Blend-Weight zwischen Clip und IK-Hand-Ankern überblenden.

---

### 4.3 Shader-, Material- & Optik-Pipeline

#### A) `Assets/_Project/Shaders/ZSE_WeaponPBR.shader` (`Shader "ZSE/WeaponPBR"`)
Aufgebaut nach den verifizierten Unity-6.7-LTS-URP-17-Standards aus `ZSE_EnvironmentPBR.shader`:
- **SRP-Batcher-kompatibel:** Alle skalaren/Farb-Properties strikt innerhalb `CBUFFER_START(UnityPerMaterial) ... CBUFFER_END` (kein per-Renderer Material-Clone!).
- **URP-17-Forward+-Keywords:** `#pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP`, `#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING`, `#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION`, `#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE`, `#pragma multi_compile _ _ADDITIONAL_LIGHTS`, `#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS`, `#pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION`.
- **Textur-Slots (3 Haupt-Maps + 1 optionales Detail-Micro-Normal):**
  - `_BaseMap` (sRGB Albedo)
  - `_BumpMap` (Tangent-Space Normal Map, `_BumpScale`)
  - `_MaskMap` (Linear RGBA, 1 Texture-Fetch statt 3!):
    - **`R`** = Metallic
    - **`G`** = Cycles-gebackene Ambient Occlusion (`_OcclusionStrength`)
    - **`B`** = Convex Curvature / Edge-Wear-Maske
    - **`A`** = Smoothness
  - `_DetailBumpMap` *(optional, 1 shared 256px-Micro-Metal/Polymer-Grain, **niemals** `T_Plaster_Normal`!)*
- **Dynamische Abnutzungs- & Schmutz-Regler (steuerbar per `MaterialPropertyBlock` für künftige Haltbarkeit):**
  - `_WearAmount` (`Range(0, 1)`, Default `0.25`): Blendet entlang `_MaskMap.b` (konvexe Kanten) zu `_WearEdgeColor` (blanker gebürsteter Stahl `(0.62, 0.64, 0.67)`), erhöht `metallic` auf bis zu `0.88` und `smoothness` leicht an blank geriebenen Kanten.
  - `_DirtAmount` (`Range(0, 1)`, Default `0.20`): Legt trockenen Spätherbst-Staub/Schmauch (`_DirtColor`, z. B. `(0.24, 0.21, 0.17)`) gezielt in Vertiefungen (`1.0 - _MaskMap.g`) ab und mattiert die `smoothness` dort trocken ab (0 Nässe-Glanz).
  - `_EmissionMap` / `_EmissionColor`: Optional für Tritium-Visierpunkte und Taktiklampen-Linse.
- **ShadowCaster- & DepthOnly-Passes:** Enthalten für 3rd-Person-`WP_*_World`-Waffen (während FP-Prefabs `ShadowCastingMode.Off` behalten).

#### B) Reflex-Optik-Shader (`WP_Mod_RedDot`)
1. **`Assets/_Project/Shaders/ZSE_ReflexGlass.shader` (`Shader "ZSE/ReflexGlass"`):**
   - `Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }`
   - `Blend SrcAlpha OneMinusSrcAlpha`, `ZWrite Off`, `Cull Back`
   - Minimal getöntes entspiegeltes Reflex-Glas (`_TintColor = (0.28, 0.62, 0.68, 0.12)`) + feiner Fresnel-Randglanz (`pow(1 - NdotV, 4.0) * 0.22`) → **> 85 % klare Durchsicht im ADS** bei glaubwürdiger Glas-Materialität aus schrägen Winkeln.
2. **`Assets/_Project/Shaders/ZSE_ReflexReticle.shader` (`Shader "ZSE/ReflexReticle"`):**
   - `Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }`
   - `Blend One One` (additiv), `ZWrite Off`, `Cull Off`
   - Analytisches SDF-Reticle auf einem kleinen Quad exakt bei `Anchor_Reticle` (scharfer 2-MOA-Punkt + optional subtiler 40-MOA-Ring, unendlich scharf ohne Pixel-Treppen, HDR-Rot `ZseArtPalette.MedicalInfectionRed * 3.5`), **mit leichter View-Ray-Parallaxe** (Versatz des UV-Mittelpunkts entlang der lokalen Kamera-Blickrichtung, geclampt auf das Glas-Fenster) → das Absehen „schwebt“ optisch im Visier wie bei einem echten Reflexvisier.

---

### 4.4 Cycles-Bake-Pass & 8-GB-VRAM-Budget

#### Cycles-Bake-Workflow (`Tools/Blender/weapon_v2_baker.py`, exportfrei, Pure Blender + NumPy)
- Strikt ohne `PIL` (Blender-5.0-Gotcha aus `char_v2_pipeline.py`: reine `bpy.data.images` + `numpy`-Verarbeitung).
- Pro Waffe (`1024×1024`) bzw. Mod (`512×512`) werden 3 URP-fertige PNGs unter `Assets/_Project/Art/Textures/Weapons/` gebacken:
  1. **`T_WP_<Name>_Albedo.png`** (sRGB): Cycles `DIFFUSE` (Color-Only) + Materialzonen-Variation (gealterter Waffenstahl, Polymer-Körnung, Holzmaserung bei Feuerwehraxt, abgenutzter roter Lack) + dezenter Cavity-Schatten.
  2. **`T_WP_<Name>_Normal.png`** (Non-Color, Tangent-Space): Cycles `NORMAL` (mit Bevel-Shader / High-to-Low oder Mikro-Struktur-Synthese pro Materialzone, **0× Putz-Normalmap**).
  3. **`T_WP_<Name>_MaskMap.png`** (Linear RGBA):
     - `R` = Metallic-Zone (Stahl `0.82–0.90`, eloxiertes Alu `0.68`, Lack `0.20`, Polymer/Holz/Gummi `0.00–0.05`)
     - `G` = Cycles-gebackene `AO` (`24` Samples, `margin=8`)
     - `B` = Curvature-/Edge-Wear-Maske (kombiniert aus `ShaderNodeNewGeometry.Pointiness` + NumPy-Differenz-von-AO-Blur für knackige Kanten)
     - `A` = Basis-Smoothness (Stahl `0.56`, Polymer `0.34`, Gummi `0.22`, Holz `0.32`, blanke Schneide `0.70`)

#### Verbindliches 8-GB-VRAM- & Polycount-Budget

| Asset-Gruppe | Anzahl | Poly-Budget / Asset (Tris) | Textur-Größe | Unity-Import-Kompression | Geschätzter GPU-VRAM |
|---|---|---|---|---|---|
| **Feuerwaffen** (`Pistol`, `SMG`, `Shotgun`, `Carbine`) | 4 | 3.500 – 8.000 | `1024×1024` (3 Maps) | Albedo `BC7/DXT1`, Normal `BC5`, MaskMap `BC7/DXT5` (sRGB=false) | ~10,5 – 12,0 MB |
| **Nahkampfwaffen** (`Crowbar`, `Knife`, `FireAxe`) | 3 | 1.500 – 3.500 | `1024×1024` (3 Maps) | wie oben | ~7,5 – 9,0 MB |
| **Mods** (`Suppressor`, `RedDot`, `ExtMag`, `TacLight`) | 4 | 600 – 1.800 | `512×512` (3 Maps) | wie oben | ~2,6 MB |
| **`FP_Viktor_Arms.fbx`** | 1 | 3.500 – 5.500 | Teilt Viktor v2 Maps | bereits geladen | **0,0 MB** |
| **Shared Detail-Normal** (Micro-Grain) | 1 | – | `256×256` | `BC5` | ~0,08 MB |
| **Gesamt Weapon-Pipeline v2 Delta** | **12 FBXs** | **~35–55k gesamt (≤ 15k gleichzeitig sichtbar)** | – | Mipmaps + Streaming aktiv | **~21 – 24 MB** |

> **8-GB-VRAM-Guardrail (RTX 3070):** Aktueller Stand nach Map-Pipeline v3 liegt bei **~153 MB GPU-VRAM** (`~306 MB` Editor-Texturspeicher). Mit Weapon-Pipeline v2 steigt der GPU-VRAM auf **~175–180 MB** — weit unter dem harten **≤ 420 MB** Gesamt-Limit.

---

### 4.5 Studio-Preview- & Automatischer UI-Icon-Renderer (`Tools/Blender/weapon_v2_preview.py`)

Exportfreies Blender-5.0-Modul mit zwei deterministischen Modi:

1. **`--mode turntable` (QA vor Unity-Import):**
   - Rendert pro Waffe/Mod ein 2×2-Kontaktblatt (`1600×1000`, `Docs/Art/Weapons/V2/Previews/preview_<weaponId>.png`): Rechte Seite, Linke Seite, Top/ADS-Sightline (inkl. markierter `Anchor_*`-Achsen) und 3/4-Hero-Shot mit gebackenen PBR-Maps.
2. **`--mode icons` (Produktion der Ingame-Inventar-/Händler-/HUD-Icons):**
   - Rendert alle 7 Waffen + 4 Mods (und künftig jede neue Waffe #8+ aus `weapon_pipeline_manifest.json`) deterministisch als **`512×512` PNG** nach **`Assets/_Project/Art/UI/T_UI_Icon_*.png`** unter Beibehaltung der exakten bestehenden Dateinamen:
     - `T_UI_Icon_Crowbar.png`, `T_UI_Icon_CombatKnife.png`, `T_UI_Icon_FireAxe.png`, `T_UI_Icon_Pistol.png`, `T_UI_Icon_Smg9mm.png`, `T_UI_Icon_Shotgun12g.png`, `T_UI_Icon_Carbine556.png`, `T_UI_Icon_ModSuppressor.png`, `T_UI_Icon_ModRedDot.png`, `T_UI_Icon_ModExtMag.png`, `T_UI_Icon_ModTacLight.png`.
   - **Visuelle Kalibrierung exakt auf `T_UI_Icon_Carbine556.png`:**
     - Hintergrund-Composite in NumPy: Dunkler ZSE-Slate-Radialverlauf (`#1D2835` Zentrum → `#0E141C` Ecken, subtile Vignette).
     - Licht-Setup: Warmweißes Softbox-Keylight (`#FFF2E0`, 45° vorn-oben), kühles Steel-Rimlight (`#A2C4E6`, hinten-oben für knackige Metall-Kanten), dezentes Fill-Light von unten.
     - Kamera: Orthografisch/Tele (`85 mm`) im 3/4-Winkel (`yaw -32°`, `pitch +12°`, Mündung/Klinge nach links-vorn geneigt), automatisches Bounding-Box-Framing mit **10 % Sicherheitsrand** rundherum.
     - 100 % Deckungsgleichheit zwischen 3D-Waffe und UI-Icon — für alle 7+4 Assets und jede künftige Erweiterung!

---

## 5. Exakte Dateiliste (Neu / Geändert / Entfernt nach `GEMINI.md §5`)

### Neue Dateien
| Datei | Phase | Zweck |
|---|---|---|
| `Tools/Blender/Assets/CC0_Weapons/LICENSES.md` (+ 4× CC0-Rohdateien) | Phase 0 | Lizenz-Register & abgelegte CC0-Feuerwaffen-Grundkörper |
| `Tools/Blender/weapon_pipeline_manifest.json` | Phase 0 | Blender-/Bake-/Polybudget-/Anchor-/Icon-Single-Source-of-Truth |
| `Tools/Blender/weapon_v2_core.py` | Phase 0 | Exportfreies Kernmodul: CC0-Import/Normierung, Hard-Surface-Modeling (`profile=0.5`), UV-Unwrap, Anchors, `FP_Viktor_Arms`-Extraktion |
| `Tools/Blender/weapon_v2_baker.py` | Phase 0 | Exportfreies Cycles-PBR-Bake- & NumPy-MaskMap-Modul (`1K`/`512px`) |
| `Tools/Blender/weapon_v2_preview.py` | Phase 0 | Exportfreier 4-View-Studio-QA- & automatischer `T_UI_Icon_*.png`-Renderer |
| `Tools/Blender/build_weapons_v2.py` | Phase 0 | **Einziger aktiver FBX-Owner** für `FP_Viktor_Arms.fbx`, 7× `WP_<Name>.fbx` & 4× `WP_Mod_<Name>.fbx` |
| `Assets/_Project/Data/weapon_visuals.json` | Phase 0 | Datengetriebene Unity-Visual-/Pose-/ADS-/Workbench-/Backpack-Config |
| `Assets/_Project/Resources/Weapons/weapon_visuals.json` | Phase 0 | Automatischer Build-Sync-Spiegel für Build-sicheres `Resources.Load` |
| `Assets/_Project/Shaders/ZSE_WeaponPBR.shader` | Phase 0 | SRP-Batcher-URP-17-Master-Shader mit `_MaskMap`, `_WearAmount` & `_DirtAmount` |
| `Assets/_Project/Shaders/ZSE_ReflexGlass.shader` | Phase 0 | Transparentes URP-Reflex-Visierglas mit Fresnel-Spiegelung |
| `Assets/_Project/Shaders/ZSE_ReflexReticle.shader` | Phase 0 | Scharfes additives SDF-Leuchtpunkt-Reticle mit Parallaxe |
| `Assets/_Project/Scripts/Game.Runtime/WeaponVisualCatalog.cs` | Phase 0 | `JsonUtility`-Loader & zentrale Abfrage-API (löst alle 5 C#-`switch`-Tabellen ab) |
| `Assets/_Project/Scripts/Game.Runtime/FpWeaponArmsController.cs` | Phase 0 | 0-GC-2-Bone-Limb-IK & Finger-Griff-Adapter für `FP_Viktor_Arms` an `Anchor_Grip_R`/`L` |
| `Assets/_Project/Tests/EditMode/WeaponPipelineAuditTests.cs` | Phase 0/3 | Automatisierte Audit-Suite: Manifest↔JSON↔Prefab-Parität, Polycounts, Anchors, `0×` Plaster-Normal, `0×` Extra-Lights, Shader/VRAM-Budget |
| `Assets/_Project/Art/Models/CharactersAndWeapons/FP_Viktor_Arms.fbx` | Phase 0 | Zentrales geriggtes Viktor-v2-FP-Arm-Rig |
| `Assets/_Project/Art/Models/CharactersAndWeapons/WP_<Name>.fbx` (7×) | Phase 1 (2×), Phase 2 (5×) | Geteilte armlose Waffen-FBXs (`WP_Carbine556`, `WP_FireAxe`, `WP_Pistol9mm`, `WP_Smg9mm`, `WP_Shotgun12g`, `WP_Crowbar`, `WP_CombatKnife`) |
| `Assets/_Project/Art/Textures/Weapons/T_WP_*_{Albedo,Normal,MaskMap}.png` | Phase 1–2 | Cycles-gebackene PBR-Maps (7× 1K + 4× 512px) + 1× `T_WP_DetailMicroGrain_Normal.png` (256px) |
| `Assets/_Project/Art/Materials/Weapons/Mat_WP_*.mat` | Phase 1–2 | Shared `ZSE_WeaponPBR`-, `ZSE_ReflexGlass`- & `ZSE_ReflexReticle`-Materialien |
| `Docs/Art/Weapons/V2/` (Showcase-PNGs + `SCORECARD_WEAPONS_V2.md`) | Phase 1–3 | Pilot-Gate-Shots, Vorher/Nachher-Vergleiche & finale 6-Achsen-Scorecard |

### Geänderte Dateien
| Datei | Phase | Änderung |
|---|---|---|
| `Tools/UnityBuilders/WeaponVisualAssetBuilder.cs` | Phase 0–2 | Vollständig datengetrieben über `weapon_visuals.json`; baut `FP_Viktor_Arms.prefab`, `FP/`, `World/`, `Mods/`; konfiguriert Textur-Kompression (`BC7`/`BC5`, Linear `MaskMap`) & `ZSE_WeaponPBR`-Materialien; Phase-1-`180°`-Anchor-Brücke für v1-Waffen (entfällt in Phase 2) |
| `Assets/_Project/Scripts/Game.Runtime/PlayerCombatBridge.cs` | Phase 0 | Delegiert Pfade, ADS-FOV, Melee-Swing-Profil & Anchors an `WeaponVisualCatalog`; nutzt `Anchor_Reticle` / `Anchor_IronSight` statt `0.029f`/`0.011f`; treibt `FpWeaponArmsController` + `MaterialPropertyBlock` (`_WearAmount`/`_DirtAmount`) |
| `Assets/_Project/Scripts/Game.Runtime/SurvivorAppearanceRig.cs` | Phase 0 | Ersetzt `GetWorldWeaponResourcePath` & `ApplyMeleeAnchorPose`/`ApplyFirearmAnchorPose`-Switches durch `WeaponVisualCatalog` |
| `Assets/_Project/Scripts/Game.Runtime/HubBunkerLiveStageController.cs` | Phase 0 | Entfernt `GetHeroWeaponResourcePath` & hartcodierte Scale/Rotation/Armory-Listen; nutzt `WeaponVisualCatalog` |
| `Assets/_Project/Scripts/Game.Runtime/RaidGameCoordinator.ActionsAndLoot.cs` | Phase 0 | Nutzt `WeaponVisualCatalog` für World-Drop-Rotation & Pfad |
| `Assets/_Project/Art/Models/CharactersAndWeapons/WP_Mod_*.fbx` (4×) | Phase 1 | Ablösung durch v2-Hard-Surface-Mods mit Cycles-Bake & `Anchor_Reticle` / `Anchor_Muzzle` |
| `Assets/_Project/Art/UI/T_UI_Icon_*.png` (11×) | Phase 3 | Ersetzt durch automatische 3D-deckungsgleiche Blender-Studio-Icons |
| `Assets/_Project/Tests/PlayMode/Milestone42WeaponsAndModdingPlayModeTests.cs` | Phase 1–3 | Erweitert um `FP_Viktor_Arms`-Ankerung, `Anchor_Reticle`/`Anchor_IronSight`-Präzision (`< 0,004 m`), Reflex-Transparenz & `MaterialPropertyBlock`-Wear-Check |
| `Tools/WorldGen/tests/test_worldgen.py` | Phase 0–2 | Registriert exportfreie `weapon_v2_*.py`-Helper; Phase 2: sperrt `build_fp_weapons.py` + alle 14 Legacy-`WP_*_{Hero,World}.fbx` und pinnt `build_weapons_v2.py` auf exakt 12 FBXs |

### Entfernte Dateien (Strikte Single-Owner-Regel `GEMINI.md §5`)
| Datei(en) | Phase | Grund |
|---|---|---|
| `WP_Carbine556_Hero.fbx`, `WP_Carbine556_World.fbx`, `WP_FireAxe_Hero.fbx`, `WP_FireAxe_World.fbx` (+ zugehörige Builder-Funktionen & 4 `build_mod_*`-Funktionen in `build_fp_weapons.py`) | **Phase 1** | Im selben Commit durch `WP_Carbine556.fbx`, `WP_FireAxe.fbx` und v2-`WP_Mod_*.fbx` aus `build_weapons_v2.py` abgelöst |
| `Tools/Blender/build_fp_weapons.py` | **Phase 2** | Vollständig durch `Tools/Blender/build_weapons_v2.py` abgelöst und in `test_worldgen.py` (`forbidden_builder_files`) gesperrt |
| Alle 10 verbleibenden Legacy-FBXs (`WP_{Crowbar,CombatKnife,Pistol9mm,Smg9mm,Shotgun12g}_{Hero,World}.fbx`) | **Phase 2** | Durch die 5 geteilten armlosen `WP_<Name>.fbx` ersetzt und alle 14 `WP_*_{Hero,World}.fbx` in `forbidden_legacy_fbx_exports` gesperrt |

---

## 6. Gestaffelter Umsetzungsplan (Phase 0 bis Phase 3 + Gates)

Jede Phase folgt strikt dem ZSE-Mini-Feature-Zyklus (`GEMINI.md §3`: Bauen → automatisierte Tests + `console status == 0/0` + Showcase-Screenshots → Qualitäts-Gegencheck → sauberer Git-Commit).

### Phase 0 — Pipeline-Fundament, CC0-Sourcing, FP-Arm-Rig, Shader & Daten-Refactor
**Ziel:** Komplettes v2-Fundament und datengetriebene Runtime-Architektur stehen, alle bestehenden 378+ Tests bleiben durchgehend grün — bevor das erste Waffen-Mesh ersetzt wird.

1. **CC0-Beschaffung & Lizenz-Verifikation:**
   - Ordner `Tools/Blender/Assets/CC0_Weapons/` + `LICENSES.md` anlegen.
   - Verifizierte, skriptbar ladbare CC0-Quellen für die 4 Feuerwaffen prüfen; **wenn** Qualität/Stil passt → laden, SHA-256 & Lizenz in `LICENSES.md` dokumentieren; **sonst** sofort die kompakte 4-teilige CC0-Einkaufsliste aus §4.1 (Start-Minimum für Pilot: `cc0_carbine_556.*`) an Philipp melden und auf Drop-In warten.
2. **Manifeste & Blender-v2-Module:**
   - `Tools/Blender/weapon_pipeline_manifest.json` + `Assets/_Project/Data/weapon_visuals.json` anlegen (initial für alle 7 Waffen auf `"assetVersion": 1` bzw. v2-ready, sodass 100 % Abwärtskompatibilität gilt).
   - Exportfreie Module `weapon_v2_core.py`, `weapon_v2_baker.py`, `weapon_v2_preview.py` sowie den Single-Owner-CLI-Builder `build_weapons_v2.py` implementieren.
   - `test_worldgen.py` um die exportfreien Module (`weapon_v2_core.py`, `weapon_v2_baker.py`, `weapon_v2_preview.py` == `set()`) + Manifest-Validierungstest erweitern.
3. **Zentrales FP-Arm-Rig (`FP_Viktor_Arms.fbx`):**
   - Aus `char_v2_pipeline.py` (MPFB2 `male_casualsuit05`-Ärmel + `toigo_gloves_short`-Handschuhe + `mixamo_unity`-Armknochen) über `build_weapons_v2.py --only fp_arms` exportieren und im Studio-Preview prüfen (3.500–5.500 Tris, Viktor-v2-Materialien).
4. **URP-17-Shader-Trio:**
   - `ZSE_WeaponPBR.shader` (`_WearAmount`/`_DirtAmount` MPB, `_MaskMap`, `_CLUSTER_LIGHT_LOOP`, SRP-Batcher-Check), `ZSE_ReflexGlass.shader` und `ZSE_ReflexReticle.shader` anlegen und warnungsfrei in Unity 6.7 LTS kompilieren.
5. **Datengetriebener Runtime- & Builder-Refactor:**
   - `WeaponVisualCatalog.cs` + `FpWeaponArmsController.cs` erstellen (`0` `static readonly`-Roslyn-Verstöße, `0`-GC-IK).
   - `WeaponVisualAssetBuilder.cs`, `PlayerCombatBridge.cs`, `SurvivorAppearanceRig.cs`, `HubBunkerLiveStageController.cs` und `RaidGameCoordinator.ActionsAndLoot.cs` auf `WeaponVisualCatalog` umstellen (alle 5 hartcodierten `switch`-Tabellen entfernen; `WeaponVisualAssetBuilder` baut `FP_Viktor_Arms.prefab` und synchronisiert `weapon_visuals.json` nach `Resources/Weapons/`).
   - `WeaponPipelineAuditTests.cs` (EditMode-Grundgerüst) anlegen.
6. **Phase-0-Gate:** `dotnet test`, `test_worldgen.py`, Unity EditMode & PlayMode komplett grün, `0 Errors / 0 Warnings`, `netcode list_worlds == []`. Sauberer Git-Commit.

---

### Phase 1 — Pilot (`gun_carbine_556` + 4 Mods + `melee_fire_axe`) & 🛑 Verbindliches Abnahme-Gate
**Ziel:** Vollständiger End-to-End-Beweis an den 2 repräsentativsten Waffen (komplexe modulare Zweihand-Feuerwaffe mit allen 4 Mods + Zweihand-Nahkampfwaffe mit Holz/Lack/Stahl-Mix) inkl. Viktor-v2-FP-Armen, Reflex-Optik und 3rd-Person-Integration.

1. **Blender-v2-Produktion & Cycles-Bake:**
   - `gun_carbine_556` (CC0-Normierung + ZSE-Veredelung → `WP_Carbine556.fbx`, 1K Cycles-Bake),
   - `melee_fire_axe` (Blender-5.0-Hard-Surface mit `profile=0.5`, Hickory-Stiel, roter Feuerwehr-Lack + blanke Schneide → `WP_FireAxe.fbx`, 1K Cycles-Bake),
   - Alle **4 Mods** (`WP_Mod_Suppressor.fbx`, `WP_Mod_RedDot.fbx` mit echtem Glas + `Anchor_Reticle`, `WP_Mod_ExtMag.fbx`, `WP_Mod_TacLight.fbx`, jeweils 512px Cycles-Bake).
   - 4-View-Studio-QA-Kontaktblätter über `weapon_v2_preview.py --mode turntable` erzeugen (`Docs/Art/Weapons/V2/Previews/`).
2. **Sofortige Single-Owner-Ablösung für Pilot-Assets (`GEMINI.md §5`):**
   - Pilot-Funktionen (`carbine_556`, `fire_axe` + alle 4 `mod_*`) aus `build_fp_weapons.py` entfernen und die 4 alten Pilot-FBXs (`WP_Carbine556_{Hero,World}.fbx`, `WP_FireAxe_{Hero,World}.fbx`) löschen.
   - `assetVersion: 2` für `gun_carbine_556` & `melee_fire_axe` in `weapon_visuals.json` setzen (Phase-1-`180°`-Anchor-Brücke in `WeaponVisualAssetBuilder` hält die 3 v1-Feuerwaffen 100 % kompatibel zu den 4 v2-Mods!).
   - `WeaponVisualAssetBuilder.BuildAll()` ausführen.
3. **Automatische Verifikation:**
   - `dotnet test`, `test_worldgen.py` (Single-Owner grün), Unity EditMode (`WeaponPipelineAuditTests`: Polycount, alle Pflicht-Anchors, `0×` Plaster-Normal, `0×` Extra-Lights, `ZSE_WeaponPBR`-SRP-Batcher), Unity PlayMode (`Milestone42WeaponsAndModdingPlayModeTests` inkl. `FP_Viktor_Arms`-`ShadowCastingMode.Off`, ADS-Sightline `< 0,004 m`, alle 4 Mods auf Carbine & Legacy-Waffen, Hub-Bunker Viktor v2 + Werkbank + World-Drop).
4. **🛑 Verbindliches Visuelles Abnahme-Gate (STOPP vor Phase 2!):**
   - Mindestens **7 Showcase-Screenshots** unter `Docs/Art/Weapons/V2/Gate_Phase1/` erfassen und Philipp zur Freigabe vorlegen:
     1. `p1_01_carbine_fp_hip_allmods_day.png` (FP Hüft-Haltung mit Viktor-v2-Armen & allen 4 Mods bei Spätherbst-Tag auf `Map01`),
     2. `p1_02_carbine_fp_ads_reddot_day.png` (FP ADS durch transparentes Reflex-Glas + scharfem Leuchtpunkt auf Ziel — direkter Vergleich zu `m42_carbine_ads_reddot.png`!),
     3. `p1_03_carbine_fp_ads_ironsight.png` (FP ADS über `Anchor_IronSight` ohne Optik),
     4. `p1_04_carbine_fp_night_taclight.png` (Nacht-Beleuchtung + `[F]`-Taschenlampe + Metall-Specular),
     5. `p1_05_fire_axe_fp_2h.png` (FP Zweihand-Feuerwehraxt mit Viktor-v2-Ärmeln/Handschuhen & Holz/Lack/Stahl-PBR),
     6. `p1_06_hub_viktor_back_axecarbine.png` (Viktor v2 Rücken-Ansicht im Hub mit beiden Pilot-Waffen + Mods — Vergleich zu `Hub_Viktor_V2_Back_AxeCarbine.png`),
     7. `p1_07_hub_workbench_carbine_allmods.png` (Werkbank-Close-Up im Hub-Bunker inkl. `_WearAmount`-Demonstration).
   - **Erst nach explizitem GO von Philipp startet Phase 2.**

---

### Phase 2 — Migration der übrigen 5 Waffen & Single-Owner-Cleanup
**Ziel:** Alle 7 Waffen laufen zu 100 % auf Weapon-Pipeline v2; der Legacy-Builder `build_fp_weapons.py` und alle doppelten `Hero`/`World`-FBXs sind vollständig entfernt und gesperrt.

1. **Migration der 3 verbleibenden Feuerwaffen (CC0 + ZSE-Veredelung + 1K Cycles-Bake):**
   - `gun_pistol_9mm` → `WP_Pistol9mm.fbx` (inkl. Tritium-Kimme/Korn, `Anchor_IronSight`, Unterlauf-Rail, 2H-Stützgriff-Anker).
   - `gun_smg_9mm` → `WP_Smg9mm.fbx` (inkl. Klappschaft, Ladehebel, Top-/Bottom-Rail, `Anchor_Grip_L`).
   - `gun_shotgun_12g` → `WP_Shotgun12g.fbx` (inkl. geripptem Vorderschaft, Röhrenmagazin, Top-Rail, `Anchor_Grip_L`).
2. **Migration der 2 verbleibenden Nahkampfwaffen (Blender-5.0-Hard-Surface + 1K Cycles-Bake):**
   - `melee_crowbar` → `WP_Crowbar.fbx` (geschmiedeter 8-Kant-Schaft, gekrümmter Schwanenhals, V-Klaue, Griff-Tape).
   - `melee_combat_knife` → `WP_CombatKnife.fbx` (Clip-Point-Klinge mit Fase & Fuller, Doppel-Parierstück, gerippter Griff).
3. **Vollständiger Single-Owner-Cleanup im selben Commit (`GEMINI.md §5`):**
   - `Tools/Blender/build_fp_weapons.py` **löschen**.
   - Alle 10 verbleibenden Legacy-FBXs (`WP_*_Hero.fbx`, `WP_*_World.fbx`) **löschen**.
   - Phase-1-`180°`-Legacy-Brücke (`assetVersion == 1`) aus `WeaponVisualAssetBuilder.cs` entfernen (alle 7 Waffen sind `assetVersion: 2`).
   - In `Tools/WorldGen/tests/test_worldgen.py`:
     - `"build_fp_weapons.py"` zu `forbidden_builder_files` hinzufügen,
     - alle 14 alten `WP_*_Hero.fbx` / `WP_*_World.fbx` zu `forbidden_legacy_fbx_exports` hinzufügen,
     - `build_weapons_v2.py` exakt auf die **12 verbindlichen FBXs** (`FP_Viktor_Arms.fbx` + 7× `WP_<Name>.fbx` + 4× `WP_Mod_<Name>.fbx`) pinnen.
4. **Phase-2-Gate:** Studio-QA-Previews für alle 5 neuen Waffen, `WeaponVisualAssetBuilder.BuildAll()`, alle Tests (`dotnet test`, `test_worldgen.py`, EditMode, PlayMode inkl. World-Drops & Hub-Armory-Rack) grün, `0 Errors / 0 Warnings`. Sauberer Git-Commit.

---

### Phase 3 — Studio-UI-Icons, Voll-Audits, VRAM-Benchmark & Abschluss-Gate
**Ziel:** 3D-deckungsgleiche UI-Icons, vollständige Audit- & Regressions-Absicherung, verifiziertes 8-GB-VRAM-Budget, finale Visual Scorecard (≥ 4/5 auf allen 6 Achsen) und aktualisierte Projekt-Doku.

1. **Automatisierter Studio-UI-Icon-Render-Pass:**
   - `blender --background --python Tools/Blender/weapon_v2_preview.py -- --mode icons` rendert alle **11 Icons** (`7 Waffen + 4 Mods`) im Stil von `T_UI_Icon_Carbine556.png` nach `Assets/_Project/Art/UI/T_UI_Icon_*.png`.
   - Unity-TextureImporter-Check (512×512, Sprite/UI, `sRGB`, saubere Schärfe, kein Mipmap-Blur im Inventar).
2. **Vollständige Weapon-Audit- & PlayMode-Suite:**
   - `WeaponPipelineAuditTests.cs` prüft automatisiert über das gesamte Arsenal:
     - **A. Daten-Parität:** `weapons.json` ↔ `weapon_visuals.json` ↔ `Resources/Weapons/weapon_visuals.json` (byte-identisch) ↔ `weapon_pipeline_manifest.json` (100 % 1:1).
     - **B. Geometrie & Polycount:** Alle 12 FBXs innerhalb ihrer definierten Tri-Budgets, `UVMap` vorhanden, keine negativen Skalen.
     - **C. Anchor- & Sightline-Vertrag:** Alle Pflicht-Anchors (`Anchor_Grip_R`, `Anchor_Muzzle`, `Anchor_Optic`, `Anchor_IronSight`, `Anchor_Mag`, `Anchor_Rail`, `Anchor_Reticle`) vorhanden, Einheits-Skala `(1,1,1)`, `+Z`-Vorwärtsausrichtung verifiziert.
     - **D. Material-, Shader- & Hygiene-Guardrail:** `0×` `Default-Material`, `0×` Error-Shader, `0×` `T_Plaster_Normal`, `0×` Extra-`Light`, `0×` `Collider` auf Waffen-/Mod-/Arm-Prefabs, alle FP-/Mod-/Arm-Renderer auf `ShadowCastingMode.Off`, alle Weapon-Materialien SRP-Batcher-kompatibel (`ZSE/WeaponPBR` / `ZSE/ReflexGlass` / `ZSE/ReflexReticle`).
     - **E. 8-GB-VRAM-Guardrail:** Messbare Gesamt-Textur-VRAM-Bilanz für Waffen (`≤ 30 MB` GPU-VRAM) und Gesamtszene `Map01_Lindenstrasse` (`≤ 420 MB` GPU-VRAM).
   - `Milestone42WeaponsAndModdingPlayModeTests.cs`: Voller Durchlauf über alle 7 Waffen + 4 Mods (FP Hip/ADS, Reflex-Sightline `< 0,004 m`, Viktor-v2-Arme, Hub-Bunker Viktor + Werkbank + Armory-Rack, Co-op-Avatar, World-Drops, Wear/Dirt-MPB).
3. **Finale Showcase-Screenshots & 6-Achsen-Visual-Scorecard (`Docs/Art/Weapons/V2/SCORECARD_WEAPONS_V2.md`):**
   - Vollständige Arsenal-Showcase-Galerie (FP Tag/Nacht, ADS Reflex & Iron Sights, Hub Viktor v2, Hub Werkbank & Rack, Inventar-UI mit den 11 neuen Studio-Icons).
   - Verbindliche Bewertung auf **6 Achsen — Ziel: ≥ 4,0/5 auf jeder einzelnen Achse**:

| # | Bewertungsachse | Abnahme-Kriterium (≥ 4/5) |
|---|---|---|
| **1** | **Silhouette & Proportionen** | Realistische mitteleuropäische Waffenformen; 0 Box-/Zylinder-Primitives, 0 `profile=0.0`-Bevel-Kerben |
| **2** | **Clean-Gritty PBR & Materialtrennung** | Klare Trennung Stahl / Polymer / Holz / Lack / Gummi mit Cycles-AO, Normal-Details & dezentem Edge-Wear; `0×` Putz-Normalmap |
| **3** | **FP-Arm-Integration (Viktor v2)** | 100 % stilistische Kohärenz zu Viktor v2 (Feldjacke + Handschuhe), sauberes Greifen an `Anchor_Grip_R`/`L`, 0 Clipping, `ShadowCastingMode.Off` |
| **4** | **ADS-Optik & Zielbild** | Klares transparentes Reflex-Glas (`> 85 %` Durchsicht), knackiges leuchtendes Reticle zentriert `< 4 mm`, saubere Iron Sights |
| **5** | **3rd-Person-, Bunker- & Drop-Integration** | Bündiger Sitz an Viktors Rucksack (`Anchor_Back_*`), sauber auf Werkbank-Matte, im Armory-Rack, im Co-op & als World-Drop |
| **6** | **UI-Icons & Gesamtharmonie (Map v3)** | Alle 11 Studio-Icons 3D-deckungsgleich im Stil von `T_UI_Icon_Carbine556.png`; Waffen fügen sich bei Tag & Nacht nahtlos in `Map01`/`Map02` ein |

4. **Abschluss-Gate & Dokumentation:**
   - Alle Suiten grün (`dotnet test`, `python Tools/WorldGen/tests/test_worldgen.py -v`, Unity EditMode, Unity PlayMode/NGO/UITK), `consoleErrors == 0`, `consoleWarnings == 0`, `netcode list_worlds == []`.
   - Status in `Docs/weapon-pipeline-v2-plan.md` und `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` aktualisieren. Sauberer Abschluss-Commit.

---

## 7. Direkt nutzbarer Start-Prompt für den Umsetzungs-Chat (Phase 0 + Phase 1 Pilot)

> Wir arbeiten im **ZSE-Projekt** (`C:\Atlas\code\zse`). Bitte lies zuerst verbindlich:
> - `C:\Atlas\code\zse\Docs\weapon-pipeline-v2-plan.md`
> - `C:\Atlas\code\zse\GEMINI.md`
> - `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` (§7 & Technik-Gotchas)
>
> Alle 6 Kernentscheidungen für **Weapon-Pipeline v2** sind bereits verbindlich festgelegt — bitte keine Grundsatzfragen erneut öffnen. Setze jetzt **Phase 0 (Pipeline-Fundament)** und anschließend **Phase 1 (Pilot: `gun_carbine_556` mit allen 4 Mods + `melee_fire_axe`)** strikt nach dem ZSE-Mini-Feature-Zyklus (`GEMINI.md §3`) und der Single-Owner-Regel (`GEMINI.md §5`) um:
> 1. Prüfe in Phase 0 zuerst, ob sich für die 4 Feuerwaffen (primär für den Piloten `gun_carbine_556`) stilistisch überzeugende, verifizierte **CC0-1.0-Grundkörper** direkt skriptbar laden lassen; falls nicht, gib mir sofort die kompakte CC0-Einkaufsliste aus §4.1 für `Tools/Blender/Assets/CC0_Weapons/` und baue parallel das gesamte restliche Phase-0-Fundament (`weapon_pipeline_manifest.json`, `weapon_visuals.json`, `FP_Viktor_Arms.fbx`, `ZSE_WeaponPBR.shader`, `ZSE_ReflexGlass.shader`, `ZSE_ReflexReticle.shader`, `WeaponVisualCatalog.cs`, `FpWeaponArmsController.cs`, datengetriebener Refactor & `WeaponPipelineAuditTests.cs`) komplett fertig.
> 2. Ziehe danach **Phase 1 (Pilot: `gun_carbine_556` + alle 4 Mods + `melee_fire_axe`)** End-to-End durch (inkl. Cycles-Bake, Ablösung der Pilot-/Mod-Funktionen aus `build_fp_weapons.py`, Phase-1-`180°`-Anchor-Brücke für die 3 verbleibenden v1-Feuerwaffen und vollständig grüner Test-Suite bei `0 Errors / 0 Warnings`).
> 3. **Stoppe am verbindlichen Pilot-Gate am Ende von Phase 1** und zeige mir alle 7 Showcase-Screenshots unter `Docs/Art/Weapons/V2/Gate_Phase1/` (inkl. FP Hip/ADS Reflex/IronSights/Nacht, 2H-Feuerwehraxt, Viktor-v2-Rucksack & Hub-Werkbank) zur visuellen Freigabe vor Phase 2.
