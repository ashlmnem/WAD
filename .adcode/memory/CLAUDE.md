<!--
  GENERATED FILE - do not edit.

  Rewritten from .adcode/memory/**/*.md on every memory write. Any edit here is lost
  on the next one. Edit the markdown files instead; they are the source of truth.
-->

# Project memory

Shared memory for every AI working in this project. Read this first; it is the
cheapest way to find out what has already been decided and why.

## Decisions

### ai-accuracy-degree-override

Enemy AI accuracy uses a degree-override spread parameter

To make enemies hit accurately from long range yet remain winnable, `EnemyWeaponLoadout.FireAt` rolls a per-shot hit chance (`baseHitChance`, falls off past `effectiveRange`) and passes a **degree override** (`spreadDegreesOverride=-1` new optional param on `WeaponController.TryFireAt`) that sets the real angular spread directly: a score = `hitSpreadDegrees` (0.6°, hits torso up to ~40m), a miss = `ComputeMissSpreadDegrees` (~1.5x angular width of the 0.8m torso, clamped 4..10°). Plus aim lead via `EnemyController.EstimatedPlayerVelocity`. Ranged enemies enter Attack out to `EffectiveEngageRange` (shootRange / longRangeDistance / 80m) rather than melee `attackRange`.

### heli-group-spawn-on-persistent-host

Spawn coroutines must run on the heli, not the destroyed flare gun

Coroutines started on a MonoBehaviour die when that GameObject is destroyed. In `Entity001srp.OnFire`, the flare gun calls `FireFlareAndSummonHelicopter` then `TransformIntoRandomWeapon` which `Destroy(gameObject)` — so any `WaitForSeconds` coroutine started on the flare gun was killed before the insurgent group spawned. Fix: host the group-spawn coroutine on the helicopter's `HelicopterExtractionController` (`StartInsurgentGroupSpawn`), which lives through the whole sequence, and set `landingGateEnabled = true` synchronously so the landing gate locks before the heli can reach the landing check.

### player-control-gate-single-freeze

Camera float fix now uses one global freeze flag

To stop the "floating camera" in any UI, all camera/lean/weapon/arm animators now freeze on a single static gate `WAD.Player.PlayerControlGate.IsBlocked` (pushed/pop'ed by `InventoryUIController.SetOpen` and `TaskmasterUI.SetOpen`, and also reading `InventoryUIController.IsOpen`/`TaskmasterUI.AnyOpen`). Scripts gated: TarkovMovementController (zero velocity + gravity), FirstPersonCameraLook (zero smoothed input), PlayerLean (skip lean pivot), CameraAnimationController (restore base pose), WeaponController (base pose + no sway/ADS/fire), FirstPersonArmsRig (no sway). Previously each script was gated separately and some (PlayerLean) were missed, which is why the float kept coming back.

### wad-10fixes-complete

All 10 WAD fixes implemented, both assemblies build 0/0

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

### wad-10fixes-review

Root causes of the 10-item WAD request, confirmed by code reading

Confirmed root causes for the WAD 10-point request (before fixes):
2. Tab hijack: TarkovMovementController.Update + PlayerInteraction.Update are NOT gated on InventoryUIController.IsOpen, so opening inventory (Tab) leaves the player moving with WASD (inertia glide) while the camera is frozen (locked) -> feels like a jet cockpit. Fix: gate both on InventoryUIController.IsOpen / Cursor.lockState.
3. Jet stuck: RunStateManager.jetFuel starts at 0; JetController.ConsumeFuel force-clamps throttle->0 when jetFuel==0, so currentSpeed stays ~0 (no forward motion) while verticalMode stays true (speed<20) -> space only lifts the player straight up. Fix: make jet flyable without a hard fuel block (start reserve / soft limiter).
4. Spawn clustering: MagazineWorldSpawner + JetSpawner scatter from a single center (player fallback) within a ball radius; world is a chunk grid around the player. Fix: distribute across chunk footprint.
6. G3 sights: modelRoot is null on the G3 prefab + IronSightAimPoint x-offset not centered -> wrong rotation frame, sights don't align to camera/bullet center. Fix: robust sight-frame resolution + auto-center iron sights when modelRoot is null.

### wall-lift-probe-and-rotation

Wall-lift must probe from camera + rotate barrel toward world up

For the weapon wall-clip lift in `WeaponController.ApplyWallLift`: (1) probe from the CAMERA position over a fixed wallProbeDistance (≈1.3m), not from a small forward offset with a tiny derived castDist — the latter triggered only when already inside the wall. (2) Rotate the barrel toward world-up with `Quaternion.FromToRotation(transform.forward, Vector3.Slerp(transform.forward, Vector3.up, t))` premultiplied, NOT `Quaternion.Euler(-pitch,0,0)` — the Euler sign is model/prefab dependent and produced a downward tilt on the gun in-game.

### weapon-clip-on-weaponcontroller-root

Weapon clip fix belongs on WeaponController root, not FirstPersonArmsRig

FirstPersonArmsRig only animates the hand slots / arm bones; the visible gun mesh is a child of the WeaponController root (parented under weaponSocket at the camera). Any wall-clip or offset fix must modify `WeaponController.transform.localPosition/localRotation` (in its per-frame `LateUpdate`, after the sway/ADS composition) — adding it to FirstPersonArmsRig's `finalPos/finalRot` moves only the hands and does NOT stop the gun clipping through walls.
