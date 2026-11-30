# Helikopter-Extraktion (Entity-001srp → Heli) — Setup-Anleitung

Diese Anleitung beschreibt, wie der Evakuierungs-Helikopter samt Feuer-
unterstuetzung und Death-Insurgency-Vorfeld komplett eingerichtet wird.
Alle Skripte liegen in `Assets/Scripts/WAD/Entities/`.

Der Ablauf im Spiel:
1. Der Spieler feuert Leuchtraketen/Flare von **Entity001srp** ab.
2. `Entity001srp` spannt **200 m entfernt** eine Gruppe **Death Insurgency**
   und sperrt die Landung: der Heli fliegt erst nach `arrivalDelay` vom
   Süden an, schwebt aber **nicht** ein, solange die Gruppe lebt.
3. Trotzdem gibt der Heli schon **Feuerunterstuetzung** (MG/Turrets) auf die
   Gruppe ab.
4. Sind ALLE Mitglieder der Gruppe tot, setzt der Heli **neben** dem Spieler
   auf einem festen Landepunkt auf, bleibt dort stehen und folgt ihm NICHT.
5. Der Spieler läuft zur Tür/Platz und drückt **F** → der Heli fliegt zum
   Zielnordpunkt, dort rutscht der Spieler am **Seil** zu Boden.
6. Der Heli startet und der Exit wird freigegeben.

---

## 1) Helikopter-Prefab (GameObject mit `HelicopterExtractionController`)

Am **roten** GameObject (das den `HelicopterExtractionController` trägt)
hängt der Zustands-Maschinen-Controller. Wichtige Felder im Inspector:

### Positions-/Flugfelder
- `player` — der Spielername-Transform (wird automatisch gefunden, wenn leer).
- `spawnPoint`, `northExitPoint` — Abflug-/Zielpunkt des Transfers.
- `flightDirection` — Richtung, aus der der Heli von Süden anfliegt
  (Standard `(0,0,1)`, also +Z/Süden).
- `flightDistance` — wie weit südlich (0,0,~40) der Start-/Hoverpunkt liegt.
- `fireSupportAltitude` — Höhe, in der die Feuerunterstuetzung schwebt.
- `approachHeight` — Höhe über den Boden, auf die zum Einsteigen herabgeglitten wird.
- `landingOffset` — Abstand des **festen** Landepunkts **vor** dem Spieler
  (in Anflugrichtung). Der Heli setzt dort auf und folgt dem Spieler nicht mehr.
- `descendSpeed` / `cruiseSpeed` / `slideDuration` — Geschwindigkeiten.

### Animation & Sound
- `heliAnimator` — der Animator des Heli-Modells.
- `landingTrigger` / `takeoffTrigger` (Standard `"Landing"` / `"Takeoff"`).
- `engineAudioSource` — AudioSource für den Motor.
- `landingAudioClip` / `takeoffAudioClip` — optional, werden beim Setzen/Abheben abgespielt.

### Rein-/Aussteigen
- Ein optionales Kind `seatPoint` (z.B. an der Tür). Ohne dieses wird der
  `seatOffset` (eX `(0, -1.5, -2)` relativ zum Heli) verwendet.
  Der Player wird NICHT gechert (Parenting), sondern folgt dem Sitzpunkt
  jeden Frame mit deaktivierter Bewegung — sein Modell bleibt intakt.
- `seatRadius` — horizontale Entfernung, innerhalb der die **F**-Aufforderung erscheint.

### Wichtig (fixiert)
- Der Heli **fliegt NIE leer davon**: Er wartet solange an seinem Landepunkt,
  bis der Spieler **F** gedrückt hat. Er startet den Transfer nur bei sitzendem
  Spieler; ohne Einsteigen bleibt er einfach schweben.
- Landepunkt ist **fest** (einmalig beim Start berechnet) und auf Boden
  projiziert — der Heli landet also neben dem Spieler, nicht auf seinem Kopf.

---

## 2) Feuerunterstuetzung (`HelicopterFireSupport`)

Ein Kind-/Gegenstück-Skript (oder auf demselben GameObject) für die
**Turrets/MGs**, die auf die Insurgenten zielen, solange die Lande-Sperre aktiv ist.

- `targetOverride` — die Gruppe (der Root der gespawnten Insurgenten). Wird von
  `Entity001srp` automatisch gesetzt, sobald die Gruppe gespawnt ist.
- `overrideEngagementRadius` — Reichweite, in der die Turrets feuern (auf die Gruppe).
- `turretConfig` / `fireDuration` / `fireInterval` (je nach vorhandenem Skript).

Der Heli feuert weiter, auch wenn die Landung noch gesperrt ist.

---

## 3) `Entity001srp` (Flare-Auslöser → Gruppe + Heli)

Auf dem Entity-001(Gegner/Leuchtpistole)-Objekt sind bereits verdrahtet:

- `insurgentPrefab` — **Pflicht**: ein Death-Insurgency-Gegner-Prefab.
- `insurgentCount` (z.B. 6) — Anzahl der Gegner in der Gruppe.
- `insurgentSpawnDistance` (z.B. 200) — Entfernung der Gruppe vom Spieler (m).
- `insurgentSpawnDelay` — Verzögerung nach dem Flare, bis die Gruppe erscheint.
- `insurgentSpawnSpread` — Streuung, damit sie nicht auf einem Punkt stehen.
- `helicopterPrefab` — das Helikopter-Prefab (wird bei `arrivalDelay` gespawnt).
- `arrivalDelay` — Verzögerung, nach der der Heli vom Süden einfliegt.
- `landingGate` — ein Trigger (aktiver „Landesluftraum“); der Heli landet nur,
  wenn die gesamte Insurgenten-Gruppe tot ist.
- `FireExtractionFlare()` — wird per Button/Key/Leuchtpistole aufgerufen.

Ablauf im Code (`Entity001srp`):
1. `_ = StartInsurgentWave()` spawnt die Gruppe als `ForceEngagePlayer`
   (greifend + schießend).
2. Setzt `landingGateEnabled`, solange die Gruppe lebt — die Landung ist blockiert.
3. Spawnt den Heli erst nach `arrivalDelay` vom Süden (`insideOut`/Startpunkt
   südlich des Spielers).
4. Setzt `targetOverride` der Feuerunterstuetzung auf die Gruppe.

---

## 4) Nicht-Cover-Gegner: „takttaktisch + treffsicher“

Im **EnemyController** (auf jedem Insurgenten):
- `EffectiveEngageRange` wird automatisch aus `weaponLoadout` abgeleitet:
  bewaffnete Gegner greifen/schießen bis **80 m** (oder `shootRange`);
  Melee-Gegner bleiben bei `attackRange`.
- Aktivierst du `useCoverAI = true`, nutzen sie `EnemyCombatAI` (Deckung,
  Unterdrückung, „um die Ecke gucken“) — das ist die **taktische** Variante.
- Ist `useCoverAI = false`, treten sie beim Feuern leicht seitwärts (**Strafing**).

Im **EnemyWeaponLoadout** (am Gegner):
- `baseHitChance` (Standard 0.55) — Trefferquote je Schuss im Kernbereich.
- `hitSpreadDegrees` / `missSpreadDegrees` — Treffer- vs. Fehlschuss-Streuung.
- `effectiveRange` (80) und `hitChanceFalloff` — Abbau der Trefferquote im Fernkampf.
- `longRangeDistance` — lange Reichweite, aus der bewaffnete Gegner noch schießen.
- `spreadMultiplier` (1) — globale Streuungskorrektur.

> **Gewinnbar:** Die Trefferquote ist nach oben gedeckelt (`baseHitChance`)
> und fällt jenseits der effektiven Reichweite ab; Fehlschüsse streuen bewusst
> daneben. Auch gute Spieler überleben den Ansturm, wenn sie Deckung nutzen.

Treffer aus großer Distanz entstehen durch **Vorhalt (Führung)**: Das Skript
misst die Zielgeschwindigkeit des Spielers (`EstimatedPlayerVelocity`) und
schießt auf den vorausberechneten Punkt — ein laufender Spieler wird also
getroffen statt hinterlief zu werden.

---

## 5) Loot & Magazine von getöteten Gegnern

Wenn ein Gegner stirbt, wird via `EnemyController.SpawnLootableCorpse` ein
`CorpseSearchable` auf die Leiche gelegt. Dabei gilt:

- Die **Waffe** des Gegners (mit geladenem Magazin) hat eine Drop-Chance
  (`droppedWeaponChance`).
- `AddMagazineAmmoLoot` sammelt die **verbliebene Munition aus allen Magazinen**
  (geladen + Reserven) und legt sie als stapelbaren **Ammo-Loot** auf die Leiche.
- Der Spieler wählt die Leiche → **Durchsuchen** → erhält die Magazine-Patronen
  als Ammo-Item, die er später ins Inventar nimmt (u.a. zum Nachladen seiner
  Waffe gleichen Kalibers).

Fertige / Hinweis: Wenn du eine eigene LootTable willst, weise `deathLootTable`
(LootTableSO) auf dem EnemyController zu.

---

## 6) Das Seil (Rope) für den Drop-Off — Einrichtung im Detail

Beim Zielnordpunkt lässt der Heli den Spieler am **Seil** zu Boden gleiten.
Das ist kein „an einem Seil hängen“, sondern ein **automatischer, sanfter
Abrutsch-Transfer**: Der Heli schwebt ruhig auf `ropeHoverHeight` über dem
echten Boden, lässt das Seil herunter, und der Spieler wird interpolierend bis
auf den (per Raycast gemessenen) Boden abgesenkt.

### Relevante Felder (auf `HelicopterExtractionController`)
- `ropeVisual` (`GameObject`) — **Pflicht für die Darstellung.** Ein Child des
  Helis (z.B. ein langes dünnes Zylinder/Gleit-Seil), das die Treppe nach unten
  optisch repräsentiert. Wird beim Erreichen des Ziels aktiviert
  (`SetActive(true)`) und nach dem Abrutschen wieder ausgeblendet.
- `ropeHoverHeight` (Standard `30`) — Höhe, auf der der Heli **über dem Exit**
  schwebt, NICHT über dem Spieler. Je kleiner, desto kürzer das Seil.
  Wichtig: Diese Höhe wird **jeden Frame** neu an den tatsächlichen Boden
  gekoppelt (`RealGroundY(exitPoint)`), damit der Heli nie in Höhenunterschiede/
  Klippen hineinschwebt und beim Setzen nicht „vibriert“.
- `slideDuration` (Standard `3`) — Dauer des Abrutschens in Sekunden (0–1
  Interpolation).
- `arrivalSettleSpeed` (Standard `3`) — wie straff der Heli auf die Schwebehöhe
  gleitet (exponentielles Dämpfen + Snap am Ende → kein Schütteln).

### Der Ablauf im Code (Referenz `You` finden in `TickFlyingToExit`/`TickRopeDescent`)
1. Heli steigt auf `cruiseAltitude`, fliegt horizontal zum `exitPoint`.
2. Im `arrivalDistance` angekommen: Höhe wird exponential zu
   `RealGroundY(exitPoint) + ropeHoverHeight` geführt und am Ende exakt gesnap't.
3. `ExcitingRope()`: `ropeVisual.SetActive(true)`, `sliding = true`, `slideTimer = 0`.
4. `TickRopeDescent()`: jede Frame wird `t = slideTimer / slideDuration` gebildet;
   der Spieler wird auf `exitPoint` (x/z fix) von `SeatWorldPosition().y` nach
   `RealGroundY(exitPoint)` (y) interpoliert. `SetGroundContact` hält ihn am Boden.
5. Bei `t >= 1`: Spieler wird freigeben (`ExitSeat`), das Seil wird ausgeblendet,
   Zustand → `Done`, `ExitCondition` wird freigegeben.

### Kann der Spieler das Seil wirklich zum Absteigen nutzen? — JA
Der Abstieg ist **vollständig und automatisch**: Der Spieler muss *nur* während
der Schwebe gesessen haben (dass er bis zum Ziel fliegt). Sobald der Heli steht,
rutscht der Spieler von selbst bis zum echten Boden ab und wird danach wieder
frei beweglich — kein manuelles Tastendrücken nötig. Der Wert `RealGroundY`
wird pro Frame raycasst (mit `QueryTriggerInteraction.Ignore`, sodass die
eigenen Trigger-Collider des Helis das Ergebnis nicht verfälschen), wodurch der
Spieler auch über Löchern/Treppen sicher aufsetzt.

### Woran du siehst, ob es korrekt eingerichtet ist
- Das **Seil erscheint** über dem Ausstiegspunkt, kurz bevor der Spieler
  abrutscht, und verschwindet nach dem Absetzen.
- Der Heli schwebt während des Abrutschens **still** (kein Vibrieren), weil die
  Schwebehöhe an den realen Boden gekoppelt ist und alle Child-Collider Trigger
  sind.
- Der Spieler landet auf dem Boden genau unter dem `exitPoint`, kann sich sofort
  wieder bewegen, und der Exit wird freigegeben.

### Setup-Checkliste für das Seil
1. Erstelle/weise `ropeVisual` auf ein langes, schlankes Child-Mesh (Seil) zu.
2. Setze `ropeHoverHeight` und `slideDuration` passend (Höhe ≤ Halb-Szenenhöhe;
   Dauer im Sekundenbereich).
3. Prüfe, dass der `northExitPoint` (Ziel) über **wartbarem** Boden liegt —
   `RealGroundY` raycasst nach unten, der Zielpunkt sollte also über Terrain/
   Plattformen liegen, nicht über der Leere.
4. Im Test: Flare abfeuern → Gruppe besiegen → einsteigen → Ziel erreichen →
   Seil erscheint → Spieler rutscht ab → Exit frei.

---

## Kurzzeilige Checkliste

1. EnemyController (Insurgent): `insurgentPrefab` gefüllt, `useCoverAI` nach Geschmack.
2. EnemyWeaponLoadout: `baseHitChance`, `effectiveRange`, `longRangeDistance`.
3. Heli-Prefab: `HelicopterExtractionController` + `HelicopterFireSupport` vorhanden.
4. Heli-Controller: `northExitPoint`, Animator+Trigger, ggf. `seatPoint`, Audio.
5. Entity-001srp: `insurgentPrefab`, `helicopterPrefab`, Delays/Distanzen, `landingGate`.
6. Den Heli NIEMALS auf den Spieler parenten lassen — ist von vornherein so gebaut,
   dass er am Sitzpunkt schwebt und der Player per **F** einsteigt.

Viel Erfolg!