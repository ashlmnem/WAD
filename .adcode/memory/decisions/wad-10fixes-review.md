---
name: wad-10fixes-review
description: Root causes of the 10-item WAD request, confirmed by code reading
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

Confirmed root causes for the WAD 10-point request (before fixes):
2. Tab hijack: TarkovMovementController.Update + PlayerInteraction.Update are NOT gated on InventoryUIController.IsOpen, so opening inventory (Tab) leaves the player moving with WASD (inertia glide) while the camera is frozen (locked) -> feels like a jet cockpit. Fix: gate both on InventoryUIController.IsOpen / Cursor.lockState.
3. Jet stuck: RunStateManager.jetFuel starts at 0; JetController.ConsumeFuel force-clamps throttle->0 when jetFuel==0, so currentSpeed stays ~0 (no forward motion) while verticalMode stays true (speed<20) -> space only lifts the player straight up. Fix: make jet flyable without a hard fuel block (start reserve / soft limiter).
4. Spawn clustering: MagazineWorldSpawner + JetSpawner scatter from a single center (player fallback) within a ball radius; world is a chunk grid around the player. Fix: distribute across chunk footprint.
6. G3 sights: modelRoot is null on the G3 prefab + IronSightAimPoint x-offset not centered -> wrong rotation frame, sights don't align to camera/bullet center. Fix: robust sight-frame resolution + auto-center iron sights when modelRoot is null.
