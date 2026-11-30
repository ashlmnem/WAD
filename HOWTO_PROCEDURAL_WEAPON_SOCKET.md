# Prozedurale Waffen-Animation & der WeaponSocket

Diese Datei erklärt, wie die prozeduralen Animationen (Idle-Sway, ADS-Pose,
Wand-/Ecken-Reaktion, Canted Aiming) und die scripted Animationen (Reload /
Inspect / Fire-Clips im Animator) auf der Waffe verteilt sind — und wie man
sie vollständig auf den **WeaponSocket** verlagert, damit beide Ebenen sauber
parallel laufen können, ohne sich zu überschreiben.

---

## Die Hierarchie

```
Player/Camera (Arms-Rig)
└─ WeaponSocket          <- KEIN Skript beschreibt diese Ebene (ausser Canted Aiming)
   └─ WeaponRoot (WeaponController.transform)   <- hier laufen Waffe+Animator
      ├─ Modell-Mesh (modelRoot / visualRoot)
      ├─ Mündung / MuzzlePoint
      ├─ Laser (LaserAttachmentController)
      └─ Hand-Slots / Arm-Bones (FirstPersonArmsRig)
```

- `PlayerWeaponHolder.PickUpWeapon` hängt die Waffe unter den **WeaponSocket**.
- `WeaponController` (Gateway) schreibt aktuell die **prozedurale** Ebene auf den
  `WeaponRoot`.
- Der **Animator** (Reload/Fire/Inspect-Clips) schreibt ebenfalls den WeaponRoot.
- `FirstPersonArmsRig` bewegt nur Hand-Slots/Arm-Bones (Kinder des WeaponRoot),
  NICHT das Waffen-Mesh selbst.

## Wie sie heute schon parallel laufen (Ziel von "Both run in parallel")

In `WeaponController.LateUpdate` gibt es zwei Fälle:

1. **Kein Scripted-Clip aktiv** → Root wird absolut auf `Basis-/ADS-Pose + Sway`
   gesetzt.
2. **Scripted-Clip aktiv** (`AnimatorScriptedActive`, z.B. Reload) → die Root wird
   NICHT mit einem Absolutwert überschrieben. Stattdessen wird nur die
   **Sway-Differenz** zum letzten Frame additiv auf den vom Animator geschriebenen
   Wert gelegt (`transform.localPosition += swayPos - lastAppliedSwayPosition;`).
   Dadurch bleibt der Clip vollständig erhalten und der Sway liegt parallel darüber.

Das erreicht bereits den Kern-Wunsch: Scripted- und prozedurale Animation können
gleichzeitig laufen, ohne zu kämpfen.

## Was das Canted Aiming (Taste B) beiträgt

Beim canted Aiming wird **nur der WeaponSocket** rotiert
(`ApplyCantedAimToSocket` → `weaponSocket.localRotation`), nicht die Waffe selbst.
Weil die gesamte Waffe (Modell + Animator) ein Kind des Sockets ist, dreht sich
das Gehäuse 45° seitlich, während sich der Reload-/Fire-Clip relativ zum
rotierenden Socket weiter unversehrt abspielt. Die Rotation läuft um die lokale
Vorwärtsachse (+Z), lässt also Pitch/FOV unangetastet, und der Laser wird für das
seitliche Zielen/Feuern automatisch eingeschaltet.

## Warum die volle "Alles auf den WeaponSocket"-Refactor ein eigener Pass ist

Eine vollständige Verlagerung der prozeduralen Ebene (Basis-/ADS-Rest,
Idle-Sway, Wand-/Ecken-Reaktion) vom WeaponRoot auf den WeaponSocket berührt
mehrere eng gekoppelte Methoden: `CaptureBasePose`, alle drei `LateUpdate`-Pfade,
`ApplyWallReaction`, `ApplyMuzzleAlignment` und jetzt auch die Canted-Komposition.
Die kritische Annahme dabei ist die **positionsübersetzende** Verschiebung: der
`baseLocalPosition` des WeaponRoot ist relativ zum Socket, müsste aber relativ
zur Kamera auf den Socket gelegt werden. Das gilt korrekt nur, wenn der Socket im
Prefab auf dem Ursprung liegt (üblich, aber Szenen-abhängig und mit dem Auge
schwer zu verifizieren).

Da die Ziel-Wirkung (paralleles Scripted+Prozedural) mit Punkt 2 bereits erreicht
ist und die schwer zu testende Umstellung grosse Rückfall-Risiken birgt
(insbesondere nach der Stabilisierung von Mündungs-Korrektur, Eck-Reaktion und
Canted Aiming), wird sie als eigener, fokussierter Pass mit In-Editor-Sichtprüfung
empfohlen statt als Risiko in dieser Welle. Das Fundament dafür ist gelegt:
`weaponSocket` wird aufgelöst und `socketBaseLocalRotation` gefangen — derselbe
Socket, den das Canted Aiming bereits bewegt.

## Empfohlener Umsetzungsplan (Folge-Pass)

1. `ResolveWeaponSocket()` weiternutzen; zusätzlich `socketBaseLocalPosition`
   einfangen.
2. In `LateUpdate` die prozedurale Ebene auf eine `Transform proceduralTarget`
   lenken, die = `weaponSocket` (wenn gesetzt) sonst `transform` (Fallback).
3. `ApplyWallReaction` und `ComputeADSTarget` auf `proceduralTarget` umstellen.
4. Canted-Rotation in die Socket-Pose einschreiben:
   `socket.localRotation = socketBaseRot * rootTargetRot * swayRot * cantRot`.
5. Pro Waffe in der Szene prüfen, dass `weaponSocket` am Ursprung liegt, und nach
   dem Umstellen mit ADS + Reload + Fire + Canted visuell verifizieren.