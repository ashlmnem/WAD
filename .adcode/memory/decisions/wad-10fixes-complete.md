---
name: wad-10fixes-complete
description: All 10 WAD fixes implemented, both assemblies build 0/0
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

Completed all 10 WAD fixes. Both `dotnet build Assembly-CSharp.csproj` and `Assembly-CSharp-Editor.csproj` pass with 0 errors / 0 warnings.

- 1 (hands per-bone): new `WeaponHandPose` (Assets/Scripts/WAD/Weapons/WeaponHandPose.cs) with per-bone HandBonePose. `WeaponSO.weaponBasePose` (base) and `AttachmentSO.attachmentPoseOverride` (per-attachment override). `FirstPersonArmsRig.ComputeAndApplyHandPose/ResolveActiveHandPose/ApplyBonePose/ResolvePoseBone` applies the active pose each LateUpdate (attachment override wins). `WeaponAttachmentManager.GetHandPoseOverride()` returns the first mounted attachment with a pose.
- 2 (Tab hijack): `TarkovMovementController.Update` + `PlayerInteraction.Update` gated on `InventoryUIController.IsOpen`.
- 3 (jet lift-only): `JetController.ConsumeFuel` soft-limits fuel (never hard-blocks throttle), `startingFuelReserve` granted on `EnterJet`.
- 4 (spawn clustering): `ProceduralGridGenerator.GetRandomWorldPositionInView` (+`SpawnHalfExtent`); used by `MagazineWorldSpawner` + `JetSpawner.TryFindPlacement`.
- 5 (Taskmaster): `TaskmasterSpawner` caps maxDistance to SpawnHalfExtent, fallback to player NavMesh position.
- 6 (G3 sights): `WeaponController.ResolveModelRootFromGeometry()` derives the sight frame from `aimPoint.parent` when modelRoot is null; used by `ComputeSightAlignedLocalRotation`.
- 7 (Entity-001SRP): prefab already wired (m27 75%/stacatto 25%/heli/north exit). Added `HelicopterFireSupport` (hover+damage nearby limbs) and Entity001srp auto-adds it; spawn confirm needs no Heli or Gun ge prefix (verified prefab references).
- 8 (lore): `LoreEntrySO` (id/title/body/audio/audioUnskippable), `LoreManager` (run-persistent collection + plays narrator audio), `LoreEntryPickup` (IInteractable, world 'F' pickup), `LoreEntryDisplay` (procedural scroll panel, blocks dismissal while unskippable audio plays).
- 9 (ammo): `AmmoReloadService.FillReserveMagazines` (fills least-full compatible reserve mags across all equipped weapons, returns rounds used) + `AmmoPickup` (IInteractable, tops up reserves then banks leftover into InventoryManager via AddItem).
- 10 (inventory+limb): `EquippedWeaponsUI` already shows weapons; added `LimbHealthUI` (procedural per-limb bars from LimbHealthSystem, reads events OnLimbDamaged/OnLimbDestroyed/OnHealed).

New files were explicitly added to `Assembly-CSharp.csproj` `<Compile>` entries so `dotnet build` picks them up (Unity regenerates the csproj on import anyway).

Remaining runtime verification (cannot be done via dotnet build): G3 iron-sight alignment and helicopter/heli behavior must be confirmed in-editor by playing the scene; no automated scene/play-mode test framework exists in this project.
