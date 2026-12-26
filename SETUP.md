# War after Death — Setup Guide

This project uses Inspector configuration and ScriptableObject assets rather than code changes for most setup work.

## Jet

Place `JetController`, `JetRepairSystem`, `JetWeaponSystem`, and optional `JetCutsceneTrigger` on the jet prefab. Place `ActionFeedbackPlayer` on the same object for engine, weapon, repair, and landing effects.

Configure:

- `JetFlightProfile`: thrust, maximum speed, yaw/pitch/roll rates, inertia, lift, VTOL, startup duration, camera offsets, and fuel use
- `JetRepairSystem`: possible repair parts, required part variety, quantity ranges, and random seed
- `JetSpawner`: prefabs, spawn count, area center/radius, player clearance, inter-jet distance, ground slope, and ground layers
- `JetWeaponSystem`: weapon slots, ammunition, muzzle points, fire/reload/empty actions, and rocket prefabs

The jet provides audio/action slots for engine start, engine loop, shutdown, afterburner, takeoff, landing, crash, rocket fire, repair progress, repair complete, and repair denied.

## Taskmaster

Place `TaskmasterController` on the NPC and `TaskmasterUI` with `QuestListEntryUI` in the canvas.

Configure available quests, the first-meeting cutscene, dialogue delay, locked-quest visibility, panel/close controls, quest list content, entry prefab, turn-in controls, and dialogue text.

Every `TaskmasterQuestSO` should have a unique `questId`. Dialog lines use `offerLine`, `inProgressLine`, and `completionLine`. Optional requirements include kills, flags, prerequisite quests, level index, and repeatability.

## Camera and player arms

Create a `CameraAnimationProfile` and assign it to `CameraAnimationController`. Configure idle breathing, turn drag, walk bob, sprint shake, crouch sway, reload cradle, landing impact, ADS breath hold, low-health stagger, noise, and global intensity.

Camera motion is additive and is automatically disabled in jets and cutscenes.

For arms:

- **Model-integrated:** place right/left hand slots on the weapon model and parent arms/hands beneath them.
- **Separate rig:** add `FirstPersonArmsRig`, assign `Arms Prefab`, and configure hand slots and local offsets.

## Magazines

A magazine is a `MagazineTypeSO` defining caliber, capacity, weight, class, reload multiplier, and spread multiplier.

Add new types through:

`Create > WAD > Magazine Type`

Register them in `MagazineCatalog.asset`. Attachments can use category `Magazine` plus `Magazine Type Override`.

Magazine loot can be placed with `MagazineWorldSpawner` or by adding `MagazineSpawnPoint` markers and configuring `MagazineSpawner` with a `MagazineTableSO`.

`WeaponInspectUI` can display loaded/reserve magazines and a filtered magazine catalog.

## Found footage

Add `FoundFootageController` to a global volume and assign a `FoundFootageProfile`.

Configure grain, vignette, contrast/saturation/color, chromatic aberration, lens distortion, bloom, motion blur, handheld intensity, and blend duration.

The controller accesses URP overrides through reflection so profile application remains compatible with URP changes.

## Cutscenes

Create cutscene sequences through:

`Assets > Create > WAD > Cutscene Sequence`

Each step defines duration, blend/hard cut, camera mode, points, subtitle text, sound, field of view, handheld shake, footage override, time scale, and an end event.

Place `CutscenePlayer` in a level and assign the intro sequence. Assign outro sequences to level exits. Configure `CutsceneSubtitleUI` with a panel and TMP or legacy text.

## Action feedback

Add `ActionFeedbackPlayer` to weapons, players, enemies, and vehicles. Use the Inspector context menu to create entries for all `ActionId` values.

Each entry can define random sounds, volume, pitch range, Animator trigger/bool, effect prefab/lifetime, and delay. Loop entries can use a dedicated AudioSource and fade duration.

## Red dot reticles

For weapon optic prefabs, create a child named exactly `ADS_AimPoint` at the position players view through. `WeaponAttachmentManager.GetOpticAimPoint()` resolves it recursively.

Configure `RedDotReticle` for visibility, fade duration, fixed/collimated behavior, wander radius, follow strength, breath amplitude/speed, emission property, aim color, and intensity.

## Required assets

The systems are ready, but the project still needs or should verify:

- Jet model and jet audio assets
- `ADS_AimPoint` objects in optic prefabs
- Unique `questId` values
- Outro cutscenes and target-level indexes on exit assets
- Ground models and attachment visuals for magazine prefabs
