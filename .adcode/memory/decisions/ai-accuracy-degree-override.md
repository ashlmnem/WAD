---
name: ai-accuracy-degree-override
description: Enemy AI accuracy uses a degree-override spread parameter
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

To make enemies hit accurately from long range yet remain winnable, `EnemyWeaponLoadout.FireAt` rolls a per-shot hit chance (`baseHitChance`, falls off past `effectiveRange`) and passes a **degree override** (`spreadDegreesOverride=-1` new optional param on `WeaponController.TryFireAt`) that sets the real angular spread directly: a score = `hitSpreadDegrees` (0.6°, hits torso up to ~40m), a miss = `ComputeMissSpreadDegrees` (~1.5x angular width of the 0.8m torso, clamped 4..10°). Plus aim lead via `EnemyController.EstimatedPlayerVelocity`. Ranged enemies enter Attack out to `EffectiveEngageRange` (shootRange / longRangeDistance / 80m) rather than melee `attackRange`.
