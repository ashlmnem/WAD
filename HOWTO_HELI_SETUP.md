# Helicopter Extraction Setup

The extraction helicopter, fire support, insurgent wave, and rope descent are configured primarily through the Inspector and ScriptableObjects.

## Helicopter prefab

Add `HelicopterExtractionController` to the helicopter root.

Configure:

- `player`: resolved automatically when empty
- `spawnPoint` and `northExitPoint`: south-side spawn and transfer destination
- `flightDirection`: default `(0, 0, 1)`
- `flightDistance`: south offset from the player
- `fireSupportAltitude`: hover height for fire support
- `approachHeight`: height used while descending to the landing point
- `landingOffset`: fixed landing-point offset in front of the player
- `descendSpeed`, `cruiseSpeed`, and `slideDuration`
- `heliAnimator`, `landingTrigger`, and `takeoffTrigger`
- `engineAudioSource`, `landingAudioClip`, and `takeoffAudioClip`

For player seating, set an optional `seatPoint`. Otherwise, `seatOffset` is used. The player follows the seat position each frame while movement is disabled.

The helicopter remains at the landing point until the player presses **F**. It does not transfer the player without an active seat and never becomes the player's parent.

## Fire support

Add `HelicopterFireSupport` to the helicopter or to a child GameObject. It should reference the insurgent turrets/MGs.

Key fields:

- `targetOverride`: root of the spawned insurgent group
- `overrideEngagementRadius`: weapon engagement range
- `turretConfig`: turret/firing configuration
- `fireDuration` and `fireInterval`

Fire support continues while the landing gate is blocked.

## Entity-001 flare trigger

Configure the Entity-001/GameObject with:

- `insurgentPrefab`: required Death Insurgency enemy prefab
- `insurgentCount`
- `insurgentSpawnDistance`
- `insurgentSpawnDelay`
- `insurgentSpawnSpread`
- `helicopterPrefab`
- `arrivalDelay`
- `landingGate`

`FireExtractionFlare()` starts the wave. The wave enables `landingGateEnabled`, the helicopter spawns after `arrivalDelay`, and fire support receives `targetOverride`.

## Enemy behavior

In `EnemyController`:

- `useCoverAI = true` enables cover, suppression, and corner behavior.
- `useCoverAI = false` enables strafing during fire.

In `EnemyWeaponLoadout`:

- `baseHitChance`: hit probability within the core range
- `hitSpreadDegrees`: hit/scatter spread
- `missSpreadDegrees`: miss/scatter spread
- `effectiveRange`
- `hitChanceFalloff`
- `longRangeDistance`
- `spreadMultiplier`

Long-range shots use estimated player velocity to lead the target.

## Loot

When a player searches the corpse:

- `droppedWeaponChance` controls weapon drops.
- `AddMagazineAmmoLoot` collects ammunition from loaded and reserve magazines.
- Ammunition is returned as loot that can enter the inventory.

Assign `deathLootTable` for a custom loot table.

## Rope descent

At the north exit point, the helicopter hovers at `ropeHoverHeight`, shows `ropeVisual`, and automatically lowers the player to the real ground.

Relevant fields:

- `ropeVisual`: visible rope or cylinder mesh
- `ropeHoverHeight`
- `slideDuration`
- `arrivalSettleSpeed`
- `exitPoint` / `northExitPoint`

Flow:

1. The helicopter cruises to `exitPoint`.
2. Its height follows `RealGroundY(exitPoint) + ropeHoverHeight`.
3. `ropeVisual` becomes active.
4. The player is interpolated from the seat position to the measured ground height.
5. At completion, the player leaves the seat and the rope is hidden.

The system uses raycasts with `QueryTriggerInteraction.Ignore`, so helicopter trigger colliders do not invalidate the ground check.

## Verification checklist

1. Fire the flare.
2. Defeat the insurgent group.
3. Enter the helicopter with **F**.
4. Reach the north exit.
5. Confirm the rope appears and the player is lowered to real ground.
6. Confirm the player becomes movable and the exit opens.
