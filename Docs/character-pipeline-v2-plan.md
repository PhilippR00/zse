# ZSE Character-Pipeline v2 — Architektur- & Umsetzungsplan

Stand: 2026-12-16 · Status: **Entschieden & bereit für Phase 0 (Pilot: Survivor Viktor)**  
Ziel-Repo: `C:\Atlas\code\zse` · Art-Bible: `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` (§7)

---

## 1. Hintergrund & Grundsatzentscheidung

Der kurz getestete Cloud-Weg über `microsoft/TRELLIS.2` (Hugging Face ZeroGPU) wurde am **2026-12-16** verworfen: ZeroGPU Free/Anonymous blockiert reguläre 3D-Generierungen (`360 s` / `240 s` angeforderte GPU-Dauer > kostenloses Kontingent) und erlaubt keine verlässliche, lokal reproduzierbare Pipeline.

Gleichzeitig hat die Diagnose der bestehenden Phase-2A/2B-Charaktere (`Char_Survivor_Hub.fbx`, `Char_Zombie_Walker.fbx`, `Char_Zombie_Runner.fbx`, `Char_Raider_Firearm.fbx`, `Char_Raider_Melee.fbx`) sechs klare Schwachstellen offengelegt:

1. Kleidung besteht aus separaten, ineinandergesteckten Python-Röhren (`make_lofted_tube`) statt zusammenhängender Topologie → kantige Schulter-Deckel, Kasten-Effekt beim Runner-Hoodie, sichtbare Hüft-Stufen.
2. Starr gebundenes Gear (`bind_rigid_to_bones`) trifft auf weich geskinnte Kleidung (`Data Transfer`) → Rucksack-Gurte, Cummerbund & Knieschoner-Riemen schneiden in Arme/Beine ein oder schweben.
3. Keine MPFB2-Asset-Packs installiert (nur `base.obj`) → prozedurale Kasten-Geometrie ohne echten Faltenwurf, Badekappen-Haare beim Walker, kahler Kopf beim Runner, fehlendes Kleidungs-AO.
4. Destruktives `decimate_mesh(ratio=0.30)` auf dem MPFB-Kopf zerstört Gesichts-Edge-Loops.
5. `Compressed_UnderVest`-ShapeKeys und echtes Body-Masking aus der Art-Bible (§7) fehlen noch.
6. Handgeschriebene Python-Sinus-Animationen wirken steif und führen u. a. zu Pistolen-Hand-Clipping beim Firearm-Raider.

**Entscheidung:** ZSE setzt ab sofort auf eine **100 % kostenlose, lokal reproduzierbare, EU- & kommerziell rechtssichere 3-Säulen-Pipeline** auf dem bewährten Fundament (`Blender 5.0` + `MPFB 2.0.18` + `mixamo_unity` 64-Bone-Humanoid-Rig + `Unity 6.7 LTS URP`).

### Verbindliche Qualitäts- & Technik-Guardrails
- **Lizenzsicherheit:** Ausschließlich **CC0** (MPFB2/MakeHuman & kuratiertes Gear) + **Adobe Mixamo** (Royalty-Free, kommerziell erlaubt, keine Credits-Pflicht).
- **Ausrichtung & Skelett:** Gemeinsames `mixamo_unity` 64-Bone-Rig, Blickrichtung `-Y` in Blender → nativ `+Z` in Unity (**0× 180°-Rotation-Hack**).
- **Polycount & 8-GB-VRAM-Budget:** Ziel **10.000–16.000 Tris** pro Hero-/Gegner-Charakter, **0× Putz-Normalmap** (`VerifyZeroPlasterNormalOnAssets`), komprimierte URP-Texturen (`2048` Albedo/Normal für Skin/Hero-Atlas, `1024` für lineare AO/MetallicSmoothness-Maps).
- **Single-Owner-Regel (`GEMINI.md §5`):** Jede aktive `.fbx` unter `Assets/_Project/Art/Models/CharactersAndWeapons/` hat jederzeit genau **einen** aktiven Blender-Owner. Alte prozedurale Kleidungs-/Animations-Funktionen werden im jeweiligen Phasen-Commit sauber abgelöst (`test_blender_builders_have_single_fbx_owner` bleibt durchgehend grün).

---

## 2. Das 3-Säulen-Konzept

### Säule 1 — Körper, Gesichter & Basis-Kleidung (100 % lokal, kostenlos, CC0)

- **Werkzeug:** **MPFB 2.0.18** in Blender 5.0 + **offizielle MakeHuman CC0-Asset-Packs** (`makehuman_system_assets` + Community-Packs für Kleidung, Schuhe, Haare, Augenbrauen & Bärte).
- **Baryzentrisches Fitting & automatisches Body-Masking:**
  - Einbindung programmatisch in Python über MPFB2s `AssetService` und `ClothesService` (`.mhclo`-Assets).
  - MPFB2 liest die `delete_group` jedes Kleidungsstücks ein und blendet verdeckte Körper-Triangles per konservativem `Mask`-Modifier aus; vor dem FBX-Export werden verdeckte Faces permanent entfernt → **0 % Haut-Clipping** bei deutlich weniger nutzlosen Triangles.
- **Gesichts- & Kopf-Qualität:**
  - **Kein destruktives `Decimate` mehr am Kopf/Gesicht!** Die sauberen anatomischen MPFB-Edge-Loops um Augen, Nase und Mund bleiben intakt; etwaige Reduktion erfolgt nur gezielt außerhalb des Gesichts (oder sauber über MPFB-Proxy-Topologie).
  - Echte Haare, Augenbrauen und Bärte über MPFB2-CC0-Assets (saubere Hair-Cards / Strähnen-Meshes statt prozeduraler Kappen).
  - Bestehender [char_skin_baker.py](file:///C:/Atlas/code/zse/Tools/Blender/char_skin_baker.py) bleibt für individuelle Haut-/Zombie-/Verwitterungs-Texturen erhalten und wird verfeinert.
- **Cycles PBR-Baking auf echte UVs (Schluss mit flachem Triplanar-Tiling):**
  - Kleidungsstücke behalten ihre echten UV-Maps (oder erhalten sauberes Smart/Seam-UV-Packing).
  - Ein automatischer Cycles-Bake-Pass pro Charakter erzeugt echte **Ambient Occlusion (`_AO`)**, **Curvature / Edge-Wear** und **Schmutz-/Blut-/Abnutzungs-Masken**, die direkt in das ZSE-URP-Materialsystem (`Mat_Char_*`, `ZseArtPalette`) fließen → plastische Falten, Kontaktschatten unter Kragen, Gürtel und Taschen.

### Säule 2 — Taktisches Hero-Gear (modular für Spieler-Survivor Viktor)

Viktor bekommt einen sauberen, zusammenhängenden Basis-Körper + Basis-Kleidung (Feldjacke, Cargohose, Handschuhe, Stiefel, kurzes Basis-Haar) plus **genau 4 gezielt austauschbare modulare Slots**:

| Slot | Layer / Anker | Geplante Varianten (erweiterbar) | Technische Anbindung |
|---|---|---|---|
| **1. Rucksack** | `L4_Pack_*` | Überlebens-Rucksack (Standard), später kompakter Daypack / großer Raid-Pack | Skinned Mesh auf `Spine2`/`Spine1` + weich übertragene Gurt-Weights (`Data Transfer`), kein starrer Gurt-Kasten |
| **2. Rüstung / Weste** | `L3_Armor_*` | Taktischer Plate Carrier (Standard), später Leichte Schutzweste / Schwere Weste | Multi-Bone-Weight-Transfer (`Spine1`/`Spine2`/`Shoulder`-Falloff) + **`Compressed_UnderVest`-ShapeKey** auf der Jacke |
| **3. Helm / Kopfbedeckung** | `L4_Head_*` | Strickmütze/Beanie (Standard), später Taktischer Helm / Gasmaske | Sitzt sauber auf kurzem Basis-Haar (`Head`-Bone, optionaler `Compressed_Hair`-ShapeKey) |
| **4. Waffen & Mods** | `Anchor_Back_Crowbar`, `Anchor_Hip_Pistol`, `Anchor_Back_Firearm`, `Anchor_Hand_R` | Alle 7 modernen Waffen + 4 Mods (`WP_*_World`, `WP_Mod_*`) | **Unverändert** über bestehende Prefabs & [SurvivorAppearanceRig.cs](file:///C:/Atlas/code/zse/Assets/_Project/Scripts/Game.Runtime/SurvivorAppearanceRig.cs) |

- **Herkunft & Ablage der Gear-Meshes:** Kuratierte **CC0-3D-Meshes** (z. B. MakeHuman Community, OpenGameArt CC0, Sketchfab CC0, Poly Haven CC0 oder sauber modellierte Blender-SubD-Meshes) abgelegt unter:
  - `Tools/Blender/Assets/CC0_Gear/` (inkl. `LICENSES.md` mit Quelle, Autor & CC0-Nachweis pro Datei).
- **Anti-Clipping-System (Umsetzung Art-Bible §7):**
  - **`Compressed_UnderVest`-ShapeKey** auf `L2_Outer_FieldJacket` (drückt Brust/Schulterbereich der Jacke per Blender Shrinkwrap/Lattice unter der Weste leicht nach innen). `SurvivorAppearanceRig.cs` steuert das Blendshape-Gewicht (`0` ohne Rüstung → `100` mit Rüstung) automatisch in Unity.
  - **Multi-Bone-Weight-Transfer** (`DATA_TRANSFER`, `POLYINTERP_NEAREST`, max. 4 Bones/Vertex, geglättet im Schulter-/Gurt-Übergang) für Westen-Träger, Cummerbund, Gürtel, Knieschoner und Rucksack-Harness statt starrer 1-Bone-Bindung (`bind_rigid_to_bones`).

### Säule 3 — Animationen (Adobe Mixamo für alle 5 Charaktere)

- **Lizenz & Kosten:** **100 % kostenlos & kommerziell frei** (Adobe Mixamo, kostenlose Adobe-ID, Royalty-Free für Spiele, kein Weiterverkauf der Rohdateien).
- **Warum das sofort passt:** Alle 5 ZSE-Charaktere nutzen bereits das **`mixamo_unity` 64-Bone-Rig** und sind in Unity als `ModelImporterAnimationType.Human` konfiguriert. Über **Unity Humanoid Retargeting** reicht ein zentraler Ordner mit geteilten Mixamo-Clips für alle Charaktere!
- **Ablage im Unity-Projekt:**
  - `Assets/_Project/Art/Animations/Mixamo/Survivor/`
  - `Assets/_Project/Art/Animations/Mixamo/Zombies/`
  - `Assets/_Project/Art/Animations/Mixamo/Raiders/`
- **Einheitliche Export-Einstellungen auf mixamo.com (wichtig!):**
  - **Format:** `FBX for Unity (.fbx)`
  - **Skin:** `Without Skin` *(Ausnahme: falls ein Referenz-Avatar getestet wird, sonst reichen reine Animations-FBXs komplett aus!)*
  - **Frames per Second:** `30`
  - **Keyframe Reduction:** `None`
  - **In Place:** **AN** bei allen Lauf-/Walk-/Chase-/Sprint-/Flank-Clips (Bewegung kommt bei ZSE vom `NavMeshAgent` bzw. `CharacterController`, `applyRootMotion = false`!). **AUS** bei stationären Clips (`Idle`, `Attack`, `Hit`, `Death`).

#### Konkrete Mixamo-Einkaufsliste (15 Clips)

| # | Ziel-Dateiname unter `Assets/_Project/Art/Animations/Mixamo/` | ZSE-Clip-Name (für Tests & AC) | Mixamo-Suchvorschlag | Loop | In Place | Genutzt von |
|---|---|---|---|---|---|---|
| 1 | `Survivor/MX_Survivor_Idle_Alert.fbx` | `Idle_Alert` | *Idle* / *Breathing Idle* / *Rifle Idle* (entspannt-wachsam) | Ja | – | `Char_Survivor_Hub` (Hub + Co-op) |
| 2 | `Survivor/MX_Survivor_Walk.fbx` | `Walk` | *Walking* (ruhig, aufrecht) | Ja | **Ja** | `Char_Survivor_Hub` (Co-op Remote) |
| 3 | `Survivor/MX_Survivor_Run.fbx` | `Run` | *Standard Run* / *Jogging* | Ja | **Ja** | `Char_Survivor_Hub` (Co-op Remote) |
| 4 | `Zombies/MX_Zombie_Walker_Idle.fbx` | `Idle` | *Zombie Idle* | Ja | – | `Char_Zombie_Walker` |
| 5 | `Zombies/MX_Zombie_Walker_Walk.fbx` | `Walk_Shamble` | *Zombie Walk* | Ja | **Ja** | `Char_Zombie_Walker` |
| 6 | `Zombies/MX_Zombie_Walker_Chase.fbx` | `Chase` | *Zombie Run* (schwerfälliges Nachsetzen) | Ja | **Ja** | `Char_Zombie_Walker` |
| 7 | `Zombies/MX_Zombie_Walker_Attack.fbx` | `Attack_Bite` | *Zombie Attack* / *Zombie Biting* | Nein | – | `Char_Zombie_Walker` |
| 8 | `Zombies/MX_Zombie_Runner_Idle.fbx` | `Idle_Twitch` | *Zombie Agonizing* / *Zombie Scream* (ruhige geduckte Variante) | Ja | – | `Char_Zombie_Runner` |
| 9 | `Zombies/MX_Zombie_Runner_Stalk.fbx` | `Walk_Stalk` | *Drunk Walk* / *Crouched Walking* / *Zombie Walk* (geduckt) | Ja | **Ja** | `Char_Zombie_Runner` |
| 10 | `Zombies/MX_Zombie_Runner_Sprint.fbx` | `Sprint_Aggressive` | *Zombie Running* (aggressiv, tief vorgebeugt) | Ja | **Ja** | `Char_Zombie_Runner` |
| 11 | `Zombies/MX_Zombie_Runner_Attack.fbx` | `Attack_Slash` | *Zombie Punching* / *Zombie Scratch Idle* / *Mutant Swiping* | Nein | – | `Char_Zombie_Runner` |
| 12 | `Zombies/MX_Shared_Hit_React.fbx` | `Hit_React` | *Zombie Reaction Hit* / *Reaction* | Nein | – | Walker, Runner, Raider |
| 13 | `Zombies/MX_Shared_Death.fbx` | `Death` | *Zombie Dying* / *Falling Back Death* | Nein | – | Walker, Runner, Raider |
| 14 | `Raiders/MX_Raider_Pistol_Idle.fbx` | `Idle_Combat` | *Pistol Idle* | Ja | – | `Char_Raider_Firearm` (und Melee-Fallback) |
| 15 | `Raiders/MX_Raider_Pistol_Walk.fbx` | `Walk_Patrol` | *Pistol Walk* | Ja | **Ja** | `Char_Raider_Firearm` / `Melee` |
| 16 | `Raiders/MX_Raider_Run_Flank.fbx` | `Run_Flank` | *Pistol Run* / *Run Forward* | Ja | **Ja** | `Char_Raider_Firearm` / `Melee` |
| 17 | `Raiders/MX_Raider_Pistol_Shoot.fbx` | `Aim_Fire_Pistol` | *Shooting* (Pistol) | Nein | – | `Char_Raider_Firearm` |
| 18 | `Raiders/MX_Raider_Melee_Slash.fbx` | `Attack_Melee` | *Standing Melee Attack Downward* / *Sword And Shield Slash* | Nein | – | `Char_Raider_Melee` |

*(Hinweis: Clips 12 & 13 werden geteilt genutzt – insgesamt reichen zum Start schon **15–18 Clips**, und für **Phase 1 Pilot Viktor** werden zunächst sogar nur **1–3 Survivor-Clips** benötigt!)*

#### Integration in `CharacterOverhaulBuilder.cs` & bestehende PlayMode-Tests
1. **Automatisches Mixamo-Clip-Import-Helfermodul** in [CharacterOverhaulBuilder.cs](file:///C:/Atlas/code/zse/Tools/UnityBuilders/CharacterOverhaulBuilder.cs):
   - Konfiguriert alle FBXs unter `Assets/_Project/Art/Animations/Mixamo/` automatisch auf `ModelImporterAnimationType.Human`, `avatarSetup = CreateFromThisModel`, setzt `loopTime`/`loopPose`, `lockRootRotation`, `lockRootHeightY`, `lockRootPositionXZ`, `keepOriginalOrientation`, `keepOriginalPositionY`, `keepOriginalPositionXZ` und benennt jeden Clip exakt auf den erwarteten ZSE-Clip-Namen (`Idle_Alert`, `Walk_Shamble`, `Sprint_Aggressive`, …) um.
2. **Bevorzugtes Clip-Resolution-Schema (`ResolveCharacterClips`):**
   - Wenn der entsprechende Mixamo-Clip unter `Assets/_Project/Art/Animations/Mixamo/` vorhanden ist, bindet `CharacterOverhaulBuilder.cs` diesen automatisch in den jeweiligen `AnimatorController` (`AC_Survivor_Hub`, `AC_Zombie_Walker`, `AC_Zombie_Runner`, `AC_Raider_Firearm`, `AC_Raider_Melee`).
   - Fehlt ein einzelner Clip während der schrittweisen Phasen-Umstellung, greift sauber der eingebettete Fallback-Clip aus der Charakter-FBX, sodass **zu keinem Zeitpunkt ein bestehender Test rot wird**.
3. **100 % Kompatibilität mit allen bestehenden PlayMode-Tests:**
   - [Milestone3HubAndTransitionPlayModeTests.cs](file:///C:/Atlas/code/zse/Assets/_Project/Tests/PlayMode/Milestone3HubAndTransitionPlayModeTests.cs): Prüft `HasValidHumanoidAvatar`, `HasActiveAnimator`, `SkinnedLayerCount >= 6` (bei Viktor weiter erfüllt durch `L0_Body`, `L1_PantsBoots`, `L2_Jacket`, `L3_Armor`, `L4_Pack`, `L4_Head` – oder explizite Modul-Slot-Prüfung) sowie Live-Waffen-Toggles (`TakeMelee`/`TakeFirearm`) & 0× `Default-Material` / 0× Putz-Normalmap.
   - [Milestone37CharacterRigAndAnimatorPlayModeTests.cs](file:///C:/Atlas/code/zse/Assets/_Project/Tests/PlayMode/Milestone37CharacterRigAndAnimatorPlayModeTests.cs): Prüft für Zombies alle exakten Clip-Namen (`Idle`, `Walk_Shamble`, `Chase`, `Attack_Bite`, `Hit_React`, `Death` bzw. `Idle_Twitch`, `Walk_Stalk`, `Sprint_Aggressive`, `Attack_Slash`, `Hit_React`, `Death`), 1D-BlendTree mit `Speed`/`MoveAnimSpeed`/`CycleOffset`/`MirrorGait`, `UpperBody_Combat`-Layer, Base-Layer `iKPass = true`, `ZombieAnimatorIkRelay`, native `+Z`-Ausrichtung (`eulerAngles.y ≈ 0°`) sowie Raider-Anchors (`MuzzleAnchor`, `WeaponTipAnchor`, `Anchor_Hand_R`).
   - [ZombieDeathGroundContactPlayModeTests.cs](file:///C:/Atlas/code/zse/Assets/_Project/Tests/PlayMode/ZombieDeathGroundContactPlayModeTests.cs): Prüft Bodenkontakt am Ende der `Death`-Animation (`EnemyCorpseGroundingHelper`) → nach Umstellung auf Mixamo-`Death` erneut verifizieren!
   - [Milestone37CoopHardeningPlayModeTests.cs](file:///C:/Atlas/code/zse/Assets/_Project/Tests/PlayMode/Milestone37CoopHardeningPlayModeTests.cs) & [Milestone42WeaponsAndModdingPlayModeTests.cs](file:///C:/Atlas/code/zse/Assets/_Project/Tests/PlayMode/Milestone42WeaponsAndModdingPlayModeTests.cs): Prüfen Remote-Co-op-Survivor-Avatar & 3rd-Person-Waffen/Mods an `Anchor_*`.

---

## 3. Phasen-Plan (Schrittweise & risikoarm)

### Phase 0 — Setup, MPFB2 CC0-Packs & Ordnerstruktur
**Ziel:** Alle lokalen Bausteine bereitstellen, bevor ein einziges Charakter-Asset verändert wird.

1. **MPFB2 CC0-Asset-Packs in Blender 5.0 installieren** *(Quelle: `http://static.makehumancommunity.org/assets/assetpacks.html`, 100 % CC0)*:
   - Pflicht-Basis: `makehuman_system_assets` (Augen, Augenbrauen, Wimpern, Basis-Haare, Zähne).
   - Kleidung & Schuhe: Community-Packs mit Jacken/Parkas/Hoodies, Hosen/Cargohosen/Jeans/Jogginghosen, Stiefeln/Sneakers und Kopfbedeckungen/Haaren (z. B. `clothes`, `shoes`, `hair`, `hats` bzw. kuratierte `.mhclo`-Einzelassets).
   - Kurzes Diagnose-Skript `Tools/Blender/inspect_mpfb_assets.py` (exportfrei) prüft, welche `.mhclo`-Assets lokal über `AssetService` gefunden werden.
2. **Ordnerstruktur im ZSE-Repo anlegen:**
   - `Tools/Blender/Assets/CC0_Gear/` (+ `LICENSES.md`) für kuratierte CC0-Gear-Meshes (Rucksack, Plate Carrier, Taktischer Helm/Beanie).
   - `Assets/_Project/Art/Animations/Mixamo/{Survivor,Zombies,Raiders}/` für die heruntergeladenen Mixamo-FBXs.
3. **Philipp lädt die ersten Mixamo-Clips herunter:**
   - Für **Phase 1 (Pilot Viktor)** reichen zum Start die **3 Survivor-Clips** (`MX_Survivor_Idle_Alert.fbx`, `MX_Survivor_Walk.fbx`, `MX_Survivor_Run.fbx`).
   - Die übrigen Zombie-/Raider-Clips (Nr. 4–18 aus der Einkaufsliste) können direkt mitgeladen oder vor Phase 2/3 nachgezogen werden.

### Phase 1 (Pilot) — Spieler-Survivor „Viktor“ (`Char_Survivor_Hub.fbx`)
**Ziel:** End-to-End-Beweis der neuen 3-Säulen-Pipeline an Viktor – sichtbar im Bunker-Hub (`Hub_Bunker.unity`) und als Co-op-Mitspieler.

1. **Säule 1 (Basis-Viktor):**
   - MPFB2-Viktor-Kopf **ohne** destruktives Gesichts-`Decimate`, echte MPFB-Augen/Augenbrauen/kurze Haare/Bartstoppeln.
   - Echte `.mhclo`-Kleidung (Feldjacke, Cargohose, Stiefel, Handschuhe) über `ClothesService` + automatisches `delete_group`-Body-Masking (0 Haut-Clipping).
   - Cycles-Bake-Pass für Kleidungs-AO, Curvature/Edge-Wear und dezente ZSE-Verwitterung auf echte UVs.
2. **Säule 2 (Modulare Gear-Slots):**
   - Kuratierte CC0-Meshes für `L3_Armor_PlateCarrierRig`, `L4_Pack_SurvivalBackpack`, `L4_Head_BeanieGaiter` (+ Vorbereitung für Helm-Variante).
   - `Compressed_UnderVest`-ShapeKey auf `L2_Outer_FieldJacket` einbauen und in [SurvivorAppearanceRig.cs](file:///C:/Atlas/code/zse/Assets/_Project/Scripts/Game.Runtime/SurvivorAppearanceRig.cs) an `showArmor` koppeln.
   - Multi-Bone-Weight-Transfer (`DATA_TRANSFER`, max. 4 Bones/Vert, geglättet) für alle Gurte, Westen und Knieschoner → 0 Arm-/Knie-Clipping in allen Posen!
   - Bestehende Waffen-Anker (`Anchor_Back_Crowbar`, `Anchor_Hip_Pistol`, `Anchor_Hand_R`, `Anchor_Hand_L`) exakt am Rig erhalten.
3. **Säule 3 (Mixamo-Animationen & Unity-Integration):**
   - `CharacterOverhaulBuilder.cs` um Mixamo-Import + `AC_Survivor_Hub.controller` (Mixamo `Idle_Alert` + Co-op-Locomotion-Vorbereitung) erweitern.
   - Studio-Previews in Blender (`Front`, `Side`, `ThreeQuarter`, `HeadCloseup`) + Ingame-Screenshots in `Hub_Bunker.unity` (`AUSRÜSTUNG`-Tab mit und ohne Rüstung/Rucksack/Waffen).
4. **Pilot-Gate (Abnahme durch Philipp vor Phase 2):**
   - Alle Tests grün (`dotnet test`, EditMode, PlayMode/UITK, `test_worldgen.py`), **0 Errors / 0 Warnings**, sichtbare Clipping-Prüfung bestanden.

### Phase 2 — Zombies (`Char_Zombie_Walker.fbx` & `Char_Zombie_Runner.fbx`)
**Ziel:** Beide Zombie-Archetypen auf dasselbe Niveau heben, ohne das bestehende Biomechanik-/Horden-/IK-System zu brechen.

1. MPFB2-Zombie-Körper (`get_zombie_walker_macro` / `get_zombie_runner_macro`) ohne destruktives Gesichts-Decimate + echte MPFB2-Haare (strähnig/licht statt Kappe) + echte `.mhclo`-Kleidung (offener Parka + Shirt + Jeans + Stiefel beim Walker; Hoodie + Trackpants + Sneakers beim Runner) mit automatischem Body-Masking.
2. ZSE-Zombie-Finishing in Blender: organisch zerfetzte Säume (statt grober Zacken), Blut-/Schmutz-/AO-Bake in Cycles direkt auf die echten Kleidungs-UVs.
3. Mixamo-Zombie-Clips (Nr. 4–13) über `CharacterOverhaulBuilder.cs` in `AC_Zombie_Walker` & `AC_Zombie_Runner` verdrahten – unter vollem Erhalt von 1D-BlendTree (`Speed`/`MoveAnimSpeed`/`CycleOffset`/`MirrorGait`), `UpperBody_Combat`-Hit-Layer, `ZombieAnimatorIkRelay` (LookAt + Foot-IK) und `EnemyCorpseGroundingHelper`.
4. Prefabs (`Zombie_Walker.prefab`, `Zombie_Runner.prefab`) + `Map01_Lindenstrasse` & `Map02_Altstadt` synchronisieren, Close-Up-Screenshots & alle PlayMode-Tests (inkl. `ZombieDeathGroundContactPlayModeTests`) prüfen.

### Phase 3 — Raider (`Char_Raider_Firearm.fbx` & `Char_Raider_Melee.fbx`) & Abschluss-Gate
**Ziel:** Beide Plünderer-Varianten umstellen, alte prozedurale Reste nach Single-Owner-Regel entfernen und Gesamt-Abnahme fahren.

1. MPFB2-Raider-Körper + echte `.mhclo`-Kleidung (Rost-Ocker-Parka + Cargohose + Stiefel vs. Schiefer-Hoodie + Cargohose + Stiefel) + kuratiertes CC0-Taktik-Gear (Chest Rig / leichte Schutzweste, Maske/Bandana, Kapuze/Beanie) mit `Compressed_UnderVest`-ShapeKey & Multi-Bone-Weights.
2. Mixamo-Raider-Clips (Nr. 12–18) in `AC_Raider_Firearm` & `AC_Raider_Melee` verdrahten + präzises Hand-Waffen-Alignment für Pistole (`MuzzleAnchor`) und Machete (`WeaponTipAnchor`) ohne Hand-/Arm-Clipping.
3. **Single-Owner-Cleanup (`GEMINI.md §5`):** Alle abgelösten prozeduralen Röhren-/Kasten-Kleidungs- und Python-Keyframe-Funktionen aus `Tools/Blender/build_characters_rigged.py` und `Tools/Blender/char_phase2b_builders.py` entfernen (ein sauberer Owner pro `.fbx`).
4. **Finales Abschluss-Gate:**
   - `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj` grün (0 Warnings)
   - `python Tools/WorldGen/tests/test_worldgen.py -v` grün (inkl. `test_blender_builders_have_single_fbx_owner`)
   - Unity EditMode & PlayMode/NGO/UITK komplett grün (`0 Errors / 0 Warnings`, `netcode list_worlds == []`)
   - VRAM-Check (≤ 8-GB-Guardrail) & Vorher/Nachher-Showcase-Screenshots für Hub, Zombies und Raider unter `Docs/Art/Characters/V2/`.
