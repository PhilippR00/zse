# ZSE Adobe Mixamo Animation Library (Säule 3 — Character-Pipeline v2)

Stand: 2026-12-17 · Quelle: **Adobe Mixamo** (`https://www.mixamo.com`, Royalty-Free, kommerziell nutzbar, keine Credits-Pflicht)
Charakter-Rig beim Export: **X Bot** (Standard-Humanoid, 1:1 Retargeting auf ZSE `mixamo_unity` 64-Bone-Rig)
Verbindliche Export-Einstellungen (alle 27 Dateien):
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

## Unity-Import & Kalibrierung

`CharacterOverhaulBuilder.cs` konfiguriert alle 27 Mixamo-FBXs verbindlich auf:
- `ModelImporterAnimationType.Human`, `avatarSetup = CreateFromThisModel`
- `lockRootRotation = true`, `lockRootHeightY = true`, `lockRootPositionXZ = true`
- `keepOriginalOrientation = true`, `keepOriginalPositionY = true`, `keepOriginalPositionXZ = true`
- `loopTime` + `loopPose` exakt gemäß obiger Tabelle
- `state.iKOnFeet = true` auf allen Locomotion- & Combat-States aller 6 Animator-Controller (`AC_Survivor_Hub`, `AC_Survivor_Coop`, `AC_Zombie_Walker`, `AC_Zombie_Runner`, `AC_Raider_Firearm`, `AC_Raider_Melee`).
