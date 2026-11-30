---
name: heli-group-spawn-on-persistent-host
description: Spawn coroutines must run on the heli, not the destroyed flare gun
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

Coroutines started on a MonoBehaviour die when that GameObject is destroyed. In `Entity001srp.OnFire`, the flare gun calls `FireFlareAndSummonHelicopter` then `TransformIntoRandomWeapon` which `Destroy(gameObject)` — so any `WaitForSeconds` coroutine started on the flare gun was killed before the insurgent group spawned. Fix: host the group-spawn coroutine on the helicopter's `HelicopterExtractionController` (`StartInsurgentGroupSpawn`), which lives through the whole sequence, and set `landingGateEnabled = true` synchronously so the landing gate locks before the heli can reach the landing check.
