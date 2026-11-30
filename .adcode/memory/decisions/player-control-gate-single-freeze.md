---
name: player-control-gate-single-freeze
description: Camera float fix now uses one global freeze flag
type: decision
created: 2026-11-26
agents: [adcode-chat]
---

To stop the "floating camera" in any UI, all camera/lean/weapon/arm animators now freeze on a single static gate `WAD.Player.PlayerControlGate.IsBlocked` (pushed/pop'ed by `InventoryUIController.SetOpen` and `TaskmasterUI.SetOpen`, and also reading `InventoryUIController.IsOpen`/`TaskmasterUI.AnyOpen`). Scripts gated: TarkovMovementController (zero velocity + gravity), FirstPersonCameraLook (zero smoothed input), PlayerLean (skip lean pivot), CameraAnimationController (restore base pose), WeaponController (base pose + no sway/ADS/fire), FirstPersonArmsRig (no sway). Previously each script was gated separately and some (PlayerLean) were missed, which is why the float kept coming back.
