# ZSE Adobe Mixamo Animation Library (Säule 3 — Character-Pipeline v2 + v3)

Stand: 2026-12-25 · Quelle: **Adobe Mixamo** (`https://www.mixamo.com`, Royalty-Free, kommerziell nutzbar, keine Credits-Pflicht)
Charakter-Rig beim Export: **X Bot** (Standard-Humanoid, 1:1 Retargeting auf ZSE `mixamo_unity` 64-Bone-Rig)
Verbindliche Export-Einstellungen (alle 27 v2-Dateien + alle 12 optionalen v3-Dateien):
- **Charakter:** `X Bot`
- **Format:** `FBX for Unity (.fbx)`
- **Skin:** `Without Skin`
- **Frames per Second:** `30`
- **Keyframe Reduction:** `None`

## Survivor (`Assets/_Project/Art/Animations/Mixamo/Survivor/` — 12 Clips)

| # | Zieldatei | ZSE-Clip-Name | Mixamo-Originaltitel | Suchbegriff | Loop | In Place |
|---:|---|---|---|---|---:|---:|
| 1 | `MX_Survivor_Idle_Alert.fbx` | `Idle_Alert` | Breathing Idle | `Breathing Idle` | Ja | AUS |
| 2 | `MX_Survivor_Walk.fbx` | `Walk` | Walking (Male Standard Walk) | `Walking` | Ja | AN |
| 3 | `MX_Survivor_Run.fbx` | `Run` | Standard Run | `Standard Run` | Ja | AN |
| 4 | `MX_Survivor_Rifle_Idle.fbx` | `Rifle_Idle` | Rifle Idle | `Rifle Idle` | Ja | AUS |
| 5 | `MX_Survivor_Rifle_Walk.fbx` | `Rifle_Walk` | Walk Forward (Rifle Walk Forward) | `Rifle Walk` | Ja | AN |
| 6 | `MX_Survivor_Rifle_Run.fbx` | `Rifle_Run` | Rifle Run (Running With Rifle Aimed) | `Rifle Run` | Ja | AN |
| 7 | `MX_Survivor_Rifle_Aim.fbx` | `Rifle_Aim_Fire` | Firing Rifle (Firing A Rifle While Standing) | `Firing Rifle` | Nein | AUS |
| 8 | `MX_Survivor_Pistol_Aim.fbx` | `Pistol_Aim` | Pistol Idle (Idle With Aimed Pistol) | `Pistol Idle` | Ja | AUS |
| 9 | `MX_Survivor_Pistol_Shoot.fbx` | `Pistol_Shoot` | Shooting (Firing A Gun, 2H Pistol Stance) | `Shooting` | Nein | AUS |
| 10 | `MX_Survivor_Melee_Swing.fbx` | `Melee_Swing` | Standing Melee Attack Horizontal | `Standing Melee Attack Horizontal` | Nein | AUS |
| 11 | `MX_Survivor_Downed_Idle.fbx` | `Downed_Idle` | Kneeling Idle (Both Knees On Ground Loop) | `Kneeling` | Ja | AUS |
| 12 | `MX_Survivor_Death.fbx` | `Survivor_Death` | Standing React Death Backward | `Standing React Death Backward` | Nein | AUS |

## Zombies & Shared (`Assets/_Project/Art/Animations/Mixamo/Zombies/` — 10 Clips)

| # | Zieldatei | ZSE-Clip-Name | Mixamo-Originaltitel | Suchbegriff | Loop | In Place |
|---:|---|---|---|---|---:|---:|
| 13 | `MX_Zombie_Walker_Idle.fbx` | `Idle` | Zombie Idle (Zombie Standing Idle) | `Zombie Idle` | Ja | AUS |
| 14 | `MX_Zombie_Walker_Walk.fbx` | `Walk_Shamble` | Zombie Walk | `Zombie Walk` | Ja | AN |
| 15 | `MX_Zombie_Walker_Chase.fbx` | `Chase` | Zombie Run (Zombie Running) | `Zombie Run` | Ja | AN |
| 16 | `MX_Zombie_Walker_Attack.fbx` | `Attack_Bite` | Zombie Attack (Zombie Swipe Attack) | `Zombie Attack` | Nein | AUS |
| 17 | `MX_Zombie_Runner_Idle.fbx` | `Idle_Twitch` | Zombie Agonizing (Zombie In Agony) | `Zombie Agonizing` | Ja | AUS |
| 18 | `MX_Zombie_Runner_Stalk.fbx` | `Walk_Stalk` | Crouched Walking (Crouched Walk) | `Crouched Walking` | Ja | AN |
| 19 | `MX_Zombie_Runner_Sprint.fbx` | `Sprint_Aggressive` | Zombie Running (Zombie Run) | `Zombie Running` | Ja | AN |
| 20 | `MX_Zombie_Runner_Attack.fbx` | `Attack_Slash` | Zombie Punching (Zombie Attack With Right Hand) | `Zombie Punching` | Nein | AUS |
| 21 | `MX_Shared_Hit_React.fbx` | `Hit_React` | Zombie Reaction Hit (Zombie Reaction Hit Flinches) | `Zombie Reaction Hit` | Nein | AUS |
| 22 | `MX_Shared_Death.fbx` | `Death` | Zombie Dying (Zombie Getting Hit And Falling Forward) | `Zombie Dying` | Nein | AUS |

## Raiders (`Assets/_Project/Art/Animations/Mixamo/Raiders/` — 5 Clips)

| # | Zieldatei | ZSE-Clip-Name | Mixamo-Originaltitel | Suchbegriff | Loop | In Place |
|---:|---|---|---|---|---:|---:|
| 23 | `MX_Raider_Pistol_Idle.fbx` | `Idle_Combat` | Pistol Idle (Ready Alert Two Hand Pistol Grip) | `Pistol Idle` | Ja | AUS |
| 24 | `MX_Raider_Pistol_Walk.fbx` | `Walk_Patrol` | Pistol Walk (Walking With An Aimed Pistol) | `Pistol Walk` | Ja | AN |
| 25 | `MX_Raider_Run_Flank.fbx` | `Run_Flank` | Pistol Run (Running With Aimed Pistol) | `Pistol Run` | Ja | AN |
| 26 | `MX_Raider_Pistol_Shoot.fbx` | `Aim_Fire_Pistol` | Shooting (Firing A Gun) | `Shooting` | Nein | AUS |
| 27 | `MX_Raider_Melee_Slash.fbx` | `Attack_Melee` | Standing Melee Attack Downward (Downward Attack With Axe) | `Standing Melee Attack Downward` | Nein | AUS |

## Mixamo-Pack v3 — Optionale Rollen- & Spezial-Clips (12 Clips, Paket 4)

Verbindliche Mixamo-Exporteinstellungen (identisch zu v2): **Charakter:** `X Bot` · **Format:** `FBX for Unity (.fbx)` · **Skin:** `Without Skin` · **FPS:** `30` · **Keyframe Reduction:** `None`.

*(Fallback-Regel: Solange einzelne `.fbx`-Dateien des v3-Packs noch nicht unter `Assets/_Project/Art/Animations/Mixamo/` liegen, verdrahtet `CharacterOverhaulBuilder.cs` deterministisch den angegebenen bestehenden Mixamo-v2-Clip als Fallback — 100 % unter `Mixamo/`, 0 eingebettete Charakter-FBX-Clips, 0 Warnings/Errors — und protokolliert fehlende optionale v3-Clips in genau einer `Debug.Log("[ZSE Mixamo v3] ...")`-Meldung. Für `MX_Raider_Rifle_Shoot.fbx` wird bewusst der eigene Key `Raider_Rifle_Aim_Fire` genutzt, damit `AC_Survivor_Coop`'s bestehender `Rifle_Aim_Fire`-Key nicht überschrieben wird.)*

| # | Zieldatei (`Assets/_Project/Art/Animations/Mixamo/...`) | ZSE-Clip-Name | Mixamo-Suchbegriff | Loop | In Place | Fallback-Clip (v2) | Ziel-Controller / Verwendung |
|---:|---|---|---|---:|---:|---|---|
| 1 | `Zombies/MX_Zombie_Crawler_Idle.fbx` | `Crawler_Idle` | `Zombie Crawl` / `Crouched Idle` | Ja | AUS | `Idle_Twitch` | `AC_Zombie_Crawler` (Idle / Ambush) |
| 2 | `Zombies/MX_Zombie_Crawler_Crawl.fbx` | `Crawler_Crawl` | `Zombie Crawl` (Running Crawl / Crawling) | Ja | AN | `Walk_Stalk` | `AC_Zombie_Crawler` (Locomotion; schaltet Steh-Hack & Collider-Clamp frei) |
| 3 | `Zombies/MX_Zombie_Crawler_Attack.fbx` | `Crawler_Attack` | `Zombie Biting` / `Low Swipe` | Nein | AUS | `Attack_Bite` | `AC_Zombie_Crawler` (Attack) |
| 4 | `Zombies/MX_Zombie_Howler_Scream.fbx` | `Howler_Scream` | `Zombie Scream` | Nein | AUS | `Attack_Slash` | `AC_Zombie_Howler` (`Scream` / Windup-Call) |
| 5 | `Zombies/MX_Zombie_Bruiser_Walk.fbx` | `Bruiser_Walk` | `Mutant Walking` / `Heavy Zombie Walk` | Ja | AN | `Walk_Shamble` | `AC_Zombie_Bruiser` (Locomotion Walk) |
| 6 | `Zombies/MX_Zombie_Bruiser_Charge.fbx` | `Bruiser_Charge` | `Mutant Run` / `Brute Charge` | Ja | AN | `Chase` | `AC_Zombie_Bruiser` (`Bruiser_Charge` / Locomotion Charge) |
| 7 | `Zombies/MX_Zombie_Bruiser_Attack.fbx` | `Bruiser_Smash` | `Mutant Swiping` / `Heavy Punch` | Nein | AUS | `Attack_Bite` | `AC_Zombie_Bruiser` (`Bruiser_Smash` Melee) |
| 8 | `Raiders/MX_Raider_Rifle_Idle.fbx` | `Rifle_Idle_Combat` | `Rifle Aiming Idle` | Ja | AUS | `Rifle_Idle` | `AC_Raider_Rifle` (Locomotion Idle) |
| 9 | `Raiders/MX_Raider_Rifle_Walk.fbx` | `Rifle_Walk_Patrol` | `Walk With Rifle` | Ja | AN | `Rifle_Walk` | `AC_Raider_Rifle` (Locomotion Patrol) |
| 10 | `Raiders/MX_Raider_Rifle_Run.fbx` | `Rifle_Run_Flank` | `Rifle Run` | Ja | AN | `Rifle_Run` | `AC_Raider_Rifle` (Locomotion Flank) |
| 11 | `Raiders/MX_Raider_Rifle_Shoot.fbx` | `Raider_Rifle_Aim_Fire` | `Firing Rifle` | Nein | AUS | `Rifle_Aim_Fire` | `AC_Raider_Rifle` (`Aim_Fire_Rifle`; eigener Key schützt `AC_Survivor_Coop`) |
| 12 | `Raiders/MX_Raider_Reload.fbx` | `Raider_Reload` | `Reloading` | Nein | AUS | `Idle_Combat` (Firearm) / `Rifle_Idle` (Rifle) | `AC_Raider_Firearm` & `AC_Raider_Rifle` (`Reload` Konterfenster) |

## Unity-Import & Kalibrierung

`CharacterOverhaulBuilder.cs` konfiguriert alle 27 verbindlichen Mixamo-v2-FBXs sowie alle vorhandenen optionalen Mixamo-v3-FBXs identisch auf:
- `ModelImporterAnimationType.Human`, `avatarSetup = CreateFromThisModel`
- `lockRootRotation = true`, `lockRootHeightY = true`, `lockRootPositionXZ = true`
- `keepOriginalOrientation = true`, `keepOriginalPositionY = true`, `keepOriginalPositionXZ = true`
- `loopTime` + `loopPose` exakt gemäß obigen Tabellen
- Base Layer `iKPass = true` und `state.iKOnFeet = true` auf allen Locomotion- & Combat-States
- Layer 1 `UpperBody_Combat` (Override, Weight `1.0`) mit rollenspezifischer `AvatarMask` (wo benötigt)

## Übersicht aller 10 Animator-Controller (`Assets/_Project/Art/Animations/`)

| # | Controller | Ziel-Prefabs / Szenen | Layer 1 (`UpperBody_Combat`) & AvatarMask | Besondere Parameter / States |
|---:|---|---|---|---|
| 1 | `AC_Survivor_Hub` | `HubSurvivorHero` (`Hub_Bunker.unity`) | — | `Speed`; `Idle_Alert`, `Walk`, `Run` |
| 2 | `AC_Survivor_Coop` | Remote Co-op Survivor (`RaidAuthorityNetworkState`) | `Mask_Survivor_UpperBody.mask` | `WeaponStance`, `IsAiming`, `Fire`, `AttackMelee`, `Hit`, `IsDowned`, `IsDead`; `Locomotion`, `Locomotion_Rifle`, `Aim_Pistol`, `Aim_Rifle`, `Fire_Pistol`, `Fire_Rifle`, `Melee_Swing`, `Hit_React`, `Downed_Idle`, `Death` |
| 3 | `AC_Zombie_Walker` | `Zombie_Walker*`, `Zombie_Riot` | `Mask_Zombie_UpperBody.mask` | `Speed`, `MoveAnimSpeed`, `CycleOffset`, `MirrorGait`, `IsChasing`, `Attack`, `Hit`, `IsDead`; `Attack_Bite`, `Hit_React`, `Death` |
| 4 | `AC_Zombie_Runner` | `Zombie_Runner*` | `Mask_Zombie_UpperBody.mask` | wie Walker; `Idle_Twitch`, `Walk_Stalk`, `Sprint_Aggressive`, `Attack_Slash`, `Hit_React`, `Death` |
| 5 | `AC_Zombie_Crawler` | `Zombie_Crawler` | `Mask_Zombie_UpperBody.mask` | wie Walker; 1D `Locomotion` (`Crawler_Idle` 0.0 / `Crawler_Crawl` 1.25), `Crawler_Attack`, `Hit_React`, `Death` |
| 6 | `AC_Zombie_Howler` | `Zombie_Howler` | `Mask_Zombie_UpperBody.mask` | + `IsScreaming` (Bool), `Scream` (Trigger); `Scream` (`Howler_Scream`), `Attack_Slash`, `Hit_React`, `Death` |
| 7 | `AC_Zombie_Bruiser` | `Zombie_Bruiser` | `Mask_Zombie_UpperBody.mask` | + `IsCharging` (Bool); 1D `Locomotion` (`Idle` 0.0 / `Bruiser_Walk` 1.05 / `Bruiser_Charge` 3.8), `Bruiser_Charge`, `Bruiser_Smash`, `Hit_React`, `Death` |
| 8 | `AC_Raider_Firearm` | `Raider_Scout`, `Raider_Hostile` (Firearm) | `Mask_Raider_UpperBody.mask` | bestehende Params/States + `IsReloading` (Bool), `Reload` (Trigger), `ReloadSpeed` (Float 1.0); `Aim_Fire_Pistol`, `Attack_Melee`, `Hit_React`, **`Reload`** |
| 9 | `AC_Raider_Melee` | `Raider_Hostile` (Melee), `Raider_Breacher` (Fallback) | `Mask_Raider_UpperBody.mask` | `Speed`, `MoveAnimSpeed`, `IsAiming`, `Fire`, `AttackMelee`, `Hit`, `IsDead`; `Aim_Fire_Pistol`, `Attack_Melee`, `Hit_React`, `Death` |
| 10 | `AC_Raider_Rifle` | `Raider_Breacher`, `Raider_Marksman`, `Raider_Leader` | `Mask_Raider_UpperBody.mask` | identisch zu `AC_Raider_Firearm` inkl. `IsReloading`/`Reload`/`ReloadSpeed`; 1D `Locomotion` (`Rifle_Idle_Combat` 0.0 / `Rifle_Walk_Patrol` 1.9 / `Rifle_Run_Flank` 4.0), `Aim_Fire_Rifle`, `Attack_Melee`, `Hit_React`, **`Reload`**, `Death` |
