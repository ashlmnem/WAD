# Wie du deine Gliedmaßen-Gesundheit und deine Magazine im Inventar sichtbar machst

Dieses Dokument erklärt Schritt für Schritt, wie Spieler die eigene
**Gliedmaßen-HP** (Kopf, Brust, Arme, Beine) und die **Magazine** der getragenen
Waffen direkt aus dem Inventarbildschirm heraus sehen können – und wie du es
technisch im Unity-Editor einrichtest.

---

## 1. Was jetzt im Spiel passiert (Spieler-Sicht)

Wenn das Inventar geöffnet wird (Standardtaste **Tab**), zeigt das
`LimbHealthUI`-Skript automatisch eine Liste direkt im Inventar-Canvas an:

- **Gliedmaßen-Zeilen**, z.B.:
  - `Kopf: 100%`
  - `Brustkorb: 85%`
  - `Linker Arm: 30% (zerstört)`
  - `Rechtes Bein: 64%`
- Darunter **Magazin-Zeilen** für jede getragene Waffe, z.B.:
  - `AK-47 [Geladen] (7.62x39): 30/30`
  - `AK-47 [Reserve 1] (7.62x39): 15/30`

Die Farbe wechselt automatisch:
- **weiß** = gesund (> 50 %),
- **gelb** = angeschlagen (26–50 %),
- **rot** = kritisch (≤ 25 %) oder zerstört.

Die Anzeige aktualisiert sich live bei jedem Treffer, beim Heilen und sobald sich
Munition ändert (also auch, wenn du Munition aus dem Inventar in ein Magazin
lädst – siehe Punkt 3).

**Wichtig:** Damit die Zeilen sichtbar sind, muss der Spieler eine
`LimbHealthSystem`-Komponente besitzen (steckt normal im `PlayerHealth` des
Spielers) und die Inventory-Szene muss das Skript in einem aktiven Canvas
enthalten. Da das Skript prozedural Zeilen erzeugt, braucht es **kein** manuelles
UI-Prefab – es funktioniert ohne weitere Verdrahtung sofort.

---

## 2. Für den Spieler: Wo öffne ich das Inventar?

1. Drücke **Tab**, um das Inventar zu öffnen.
2. Am **linken Rand** (bzw. am eingestellten `contentParent`) erscheinen die
   Gliedmaßen- und Magazin-Zeilen.
3. Drücke **Tab** erneut, um zu schließen.

Falls die Zeilen an einer ungünstigen Stelle erscheinen, verschiebe das
`contentParent`-GameObject im Canvas oder ändere die Layout-Werte (siehe unten).

---

## 3. Wichtig: Munition aus dem Inventar ins Magazin laden (diese Funktion ist verknüpft)

Damit die Magazin-Anzeige sinnvoll ist, kannst du jetzt auch **lose Munition** aus
dem Inventar in die Magazine deiner Waffe laden:

- Öffne das Inventar (**Tab**).
- **Klicke auf einen Munitions-Stack** (z. B. `7.62x39`), der zum Kaliber einer
  getragenen Waffe passt.
- Die Munition wird zuerst in das **geladene Magazin**, danach in die
  **Reserve-Magazine** gepackt und aus dem Inventar abgezogen.
- Eine Statuszeile zeigt z. B. `Magazin geladen: +25x 7.62x39`.

Das macht `AmmoReloadService.LoadAmmoFromInventory(...)`, aufgerufen aus dem
`InventoryUIController`.

---

## 4. Technische Einrichtung im Unity-Editor

### Schritt A – Skript-Einträge sicherstellen

Die folgenden Skripte müssen in der Szene existieren:

| Skript | Wo | Zweck |
|---|---|---|
| `LimbHealthUI` | auf einem Objekt im **Inventar-Canvas** | Zeigt HP + Magazine |
| `LimbHealthSystem` | auf dem Spieler (normal über `PlayerHealth`) | Liefert die HP je Körperteil |
| `PlayerWeaponHolder` | auf dem Spieler | Liefert die ausgerüsteten Waffen + Magazine |
| `InventoryManager` | auf dem Spieler | Liefert das Ausrüsten + das OnInventoryChanged-Event |
| `InventoryUIController` | im Inventar-Canvas | Öffnet/schließt das Inventar, lädt Munition |

Alle Referenzen werden **automatisch** über `FindFirstObjectByType`/
`FindAnyObjectByType` aufgelöst. Ein manuelles Zuweisen im Inspector ist also
nicht zwingend nötig – tut aber nicht weh und macht die Reihenfolge deterministisch.

> **Tipp:** Stelle sicher, dass `LimbHealthUI` unter dem **selben Canvas** hängt,
> das auch `InventoryUIController` verwendet, sonst ist die Anzeige ggf. immer
> sichtbar statt nur bei geöffnetem Inventar. Du kannst sie als Kind des
> Inventory-Panels platzieren.

### Schritt B – Felder von `LimbHealthUI` (optional)

Alle Felder sind optional; die Defaults produzieren eine sofort nutzbare Anzeige:

| Feld | Standard | Bedeutung |
|---|---|---|
| `contentParent` | automatisch (erstes Canvas) | Parent, unter dem die Zeilen erzeugt werden. Setze es z. B. auf dein Inventar-Slot-Panel. |
| `rowPrefab` | `null` → prozeduraler Text | Optional: dein eigenes Zeilen-Prefab (erwartet ein `Text`-Kind für den Inhalt). |
| `showMagazines` | `true` | Schaltet die Magazin-Zeilen ein/aus. |
| `magazineLabelFormat` | `{weapon} ({caliber}): {current}/{capacity}` | Format der Magazin-Zeile. Platzhalter: `{weapon}`, `{caliber}`, `{current}`, `{capacity}`. |
| `labelFormat` | `{name}: {percent}%` | Format der Gliedmaßen-Zeile. Platzhalter: `{name}`, `{percent}`. |
| `limbCustomNames` | leer (deutsche Namen) | Optional eigene Namen pro Körperteil in Reihenfolge Head, Thorax, LeftArm, RightArm, LeftLeg, RightLeg. |
| `weaponHolder` | automatisch | Optional: zur Performance direkt zuweisen. |
| `inventoryManager` | automatisch | Optional: zur Performance direkt zuweisen. |
| `rowHeight`, `firstRowTopOffset`, `rowSpacing` | 26 / -14 / 28 | Layout-Abstände der erzeugten Zeilen. |
| Farben `healthyColor`, `warnColor`, `lowColor`, `destroyedColor` + Schwellen | – | Einfärbung je HP-Bereich. |

### Schritt C – Felder von `InventoryUIController` (für das Munitionsladen)

| Feld | Standard | Bedeutung |
|---|---|---|
| `weaponHolder` | automatisch (aus `inventory`) | Zum Auffüllen der Waffen-Magazine aus Inventar-Munition. |
| `statusText` | `null` | Optional: ein `Text`, der `Magazin geladen: +25x …` anzeigt. |

### Schritt D – `AmmoReloadService.LoadAmmoFromInventory`

Neue statische Methode, die von `InventoryUIController.HandleSlotClicked` bei
Klick auf einen Munitions-Stack aufgerufen wird:

```
public static int LoadAmmoFromInventory(InventoryManager inventory,
                                        PlayerWeaponHolder weaponHolder,
                                        AmmoTypeSO ammo)
```

- Übergibt die vorhandene lose Munition des Kalibers aus dem Inventar in das
  **geladene Magazin** zuerst, dann in **Reserve-Magazine** (leerste zuerst).
- Zieht nur die tatsächlich untergekommenen Patronen aus dem Inventar.
- Liefert die verbrauchte Anzahl zurück (0 = nichts geladen).

---

## 5. Fehlerbehebung

- **Keine Zeilen sichtbar:** Sicherstellen, dass im Spieler ein
  `LimbHealthSystem` existiert (vorher `PlayerHealth`), und dass `LimbHealthUI`
  in einem aktiven Canvas liegt.
- **Keine Magazin-Zeilen:** Trägst du gerade gar keine Waffe? Dann gibt es
  nichts anzuzeigen. `showMagazines` muss `true` sein.
- **Zeilen erscheinen außerhalb des Inventars:** `contentParent` explizit auf
  das Inventar-Panel setzen.

---

## 6. Zusammenfassung der beteiligten Skripte

- `Assets/Scripts/WAD/Health/LimbHealthSystem.cs` – speichert HP je Körperteil.
- `Assets/Scripts/WAD/Inventory/LimbHealthUI.cs` – baut/aktualisiert die
  HP- und Magazin-Anzeige im Inventar.
- `Assets/Scripts/WAD/Weapons/AmmoReloadService.cs` – `LoadAmmoFromInventory`.
- `Assets/Scripts/WAD/Inventory/InventoryUIController.cs` – ruft beim Klick auf
  Munition das Laden auf und zeigt eine Statuszeile (`statusText`).
- `Assets/Scripts/WAD/Weapons/PlayerWeaponHolder.cs` – Quelle der Magazine.