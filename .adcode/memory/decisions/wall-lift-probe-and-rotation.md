---
name: wall-lift-probe-and-rotation
description: Wall-lift must probe from camera + rotate barrel toward world up
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

For the weapon wall-clip lift in `WeaponController.ApplyWallLift`: (1) probe from the CAMERA position over a fixed wallProbeDistance (≈1.3m), not from a small forward offset with a tiny derived castDist — the latter triggered only when already inside the wall. (2) Rotate the barrel toward world-up with `Quaternion.FromToRotation(transform.forward, Vector3.Slerp(transform.forward, Vector3.up, t))` premultiplied, NOT `Quaternion.Euler(-pitch,0,0)` — the Euler sign is model/prefab dependent and produced a downward tilt on the gun in-game.
