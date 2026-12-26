# Showing Limb Health and Magazines in the Inventory

This guide explains how players can view limb health and equipped-weapon magazines from the inventory screen.

## Runtime behavior

When the inventory opens with **Tab**, `LimbHealthUI` creates a list in the inventory canvas:

- Head, thorax, left arm, right arm, left leg, and right leg
- Each equipped weapon and its loaded/reserve magazines

Colors indicate health:

- White: healthy, above 50%
- Yellow: wounded, 26–50%
- Red: critical, 25% or lower, or destroyed

The display updates after damage, healing, and ammunition changes.

## Requirements

The scene must contain:

| Script | Location | Purpose |
|---|---|---|
| `LimbHealthUI` | Inventory canvas object | Builds and updates HP/magazine rows |
| `LimbHealthSystem` | Player object | Stores per-limb health |
| `PlayerWeaponHolder` | Player object | Supplies equipped weapons and magazines |
| `InventoryManager` | Player object | Supplies inventory stacks and change events |
| `InventoryUIController` | Inventory canvas | Opens/closes the panel and handles ammunition loading |

References are resolved automatically where possible. Inspector assignments are optional but deterministic.

## Configure `LimbHealthUI`

| Field | Default | Purpose |
|---|---|---|
| `contentParent` | First canvas | Parent for generated rows |
| `rowPrefab` | `null` | Optional row prefab containing a `Text` child |
| `showMagazines` | `true` | Shows or hides magazine rows |
| `magazineLabelFormat` | `{weapon} ({caliber}): {current}/{capacity}` | Magazine row format |
| `labelFormat` | `{name}: {percent}%` | Limb row format |
| `limbCustomNames` | Empty | Optional names for head through right leg |
| `weaponHolder` | Automatic | Optional direct reference |
| `inventoryManager` | Automatic | Optional direct reference |

Place `LimbHealthUI` in the same active canvas used by `InventoryUIController`. It can be a child of the inventory panel.

## Loading ammunition

1. Open the inventory with **Tab**.
2. Click an ammunition stack.
3. The `AmmoReloadService` fills the loaded magazine first, then reserve magazines.
4. Only the rounds that fit are removed from inventory.
5. The status text reports the amount loaded.

The result can be formatted, for example: `Magazine loaded: +25x 7.62x39`.

## Troubleshooting

- **No limb rows:** Ensure `LimbHealthSystem` exists on the player and `LimbHealthUI` is in an active canvas.
- **No magazine rows:** Equip a weapon and keep `showMagazines` enabled.
- **Rows appear outside the inventory:** Assign `contentParent` explicitly to the inventory panel.
