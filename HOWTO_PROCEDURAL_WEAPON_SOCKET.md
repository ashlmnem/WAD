# Procedural Weapon Animation and the Weapon Socket

Procedural weapon animation, scripted clips, and canted aiming are composed across the weapon hierarchy.

## Hierarchy

```text
Player/Camera (arms rig)
└─ WeaponSocket
   └─ WeaponRoot (WeaponController.transform)
      ├─ Model mesh
      ├─ MuzzlePoint
      ├─ Laser attachment
      └─ Hand slots/arm bones
```

`PlayerWeaponHolder.PickUpWeapon` attaches the weapon below `WeaponSocket`. `WeaponController` applies procedural motion to `WeaponRoot`, while the Animator applies reload, fire, and inspect clips to the same transform.

## Parallel animation

When no scripted clip is active, `WeaponController.LateUpdate` applies the absolute base/ADS pose plus sway.

When a scripted clip is active, it applies only the sway delta additively to the pose currently written by the Animator:

```csharp
transform.localPosition += swayPos - lastAppliedSwayPosition;
```

This preserves the scripted clip while keeping procedural sway active.

## Canted aiming

Canted aiming rotates only `WeaponSocket`, not `WeaponRoot`. The complete weapon model and Animator hierarchy remain a child of the socket.

The socket rotation uses the local forward axis (+Z), allowing pitch/FOV to remain unchanged. The laser can be enabled for canted aiming and firing.

## Future socket-wide refactor

A complete move of the procedural pose, idle sway, and wall reaction from `WeaponRoot` to `WeaponSocket` requires a dedicated pass:

1. Resolve `WeaponSocket` and capture `socketBaseLocalPosition`.
2. Route procedural targets to `WeaponSocket` when available, otherwise to `transform`.
3. Update wall reaction and ADS target calculation to use the procedural target.
4. Compose socket rotation as:
   `socketBaseRot * rootTargetRot * swayRot * cantRot`.
5. Verify ADS, reload, fire, wall reaction, and canted aiming in the Editor.
