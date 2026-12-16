# ZSE Mixamo Animations (Säule 3 — Character-Pipeline v2)

Ablageort für heruntergeladene Mixamo-Animationen (`FBX for Unity (.fbx)`, `Without Skin`, `30 FPS`, `Keyframe Reduction: None`):

- `Survivor/`
  - `MX_Survivor_Idle_Alert.fbx` -> Clip `Idle_Alert` (Loop=Ja, In Place=AUS)
  - `MX_Survivor_Walk.fbx` -> Clip `Walk` (Loop=Ja, In Place=AN)
  - `MX_Survivor_Run.fbx` -> Clip `Run` (Loop=Ja, In Place=AN)
- `Zombies/`
  - `MX_Zombie_Walker_Idle.fbx` (`Idle`), `MX_Zombie_Walker_Walk.fbx` (`Walk_Shamble`), `MX_Zombie_Walker_Chase.fbx` (`Chase`), `MX_Zombie_Walker_Attack.fbx` (`Attack_Bite`)
  - `MX_Zombie_Runner_Idle.fbx` (`Idle_Twitch`), `MX_Zombie_Runner_Stalk.fbx` (`Walk_Stalk`), `MX_Zombie_Runner_Sprint.fbx` (`Sprint_Aggressive`), `MX_Zombie_Runner_Attack.fbx` (`Attack_Slash`)
  - `MX_Shared_Hit_React.fbx` (`Hit_React`), `MX_Shared_Death.fbx` (`Death`)
- `Raiders/`
  - `MX_Raider_Pistol_Idle.fbx` (`Idle_Combat`), `MX_Raider_Pistol_Walk.fbx` (`Walk_Patrol`), `MX_Raider_Run_Flank.fbx` (`Run_Flank`), `MX_Raider_Pistol_Shoot.fbx` (`Aim_Fire_Pistol`), `MX_Raider_Melee_Slash.fbx` (`Attack_Melee`)

`CharacterOverhaulBuilder.cs` erkennt abgelegte Mixamo-FBXs automatisch (konfiguriert Humanoid + Loop/Root-Lock) und fällt sauber auf den eingebetteten FBX-Clip zurück, solange einzelne Mixamo-Dateien noch fehlen.
