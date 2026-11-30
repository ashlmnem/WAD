---
name: weapon-clip-on-weaponcontroller-root
description: Weapon clip fix belongs on WeaponController root, not FirstPersonArmsRig
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

FirstPersonArmsRig only animates the hand slots / arm bones; the visible gun mesh is a child of the WeaponController root (parented under weaponSocket at the camera). Any wall-clip or offset fix must modify `WeaponController.transform.localPosition/localRotation` (in its per-frame `LateUpdate`, after the sway/ADS composition) — adding it to FirstPersonArmsRig's `finalPos/finalRot` moves only the hands and does NOT stop the gun clipping through walls.
