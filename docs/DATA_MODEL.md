# Модель данных (ScriptableObject)

Все ассеты создаются через **Project → ПКМ → `Create > WAD > …`**. Лежат в `Assets/Data/`.

| Тип | Меню | Папка ассетов | Что описывает | Ссылается на |
|---|---|---|---|---|
| `LevelSO` | WAD/Level | `Data/Levels/<Level N>` | индекс, имя, сцена, генерация, выходы, пул Entities | `ExitCondition[]`, `EntitySO[]` |
| `ExitCondition` (абстр.) | (наследники) | `Data/Levels/<Level N>` | условие выхода, `targetLevelIndex`, `returnsToHideout`, `outroCutscene` | `CutsceneSequence` |
| `EntitySO` | WAD/Entity | `Data/Entities` | аномальный предмет, категория, префабы, вес | `GameObject` (world/equipable) |
| `ItemSO` | WAD/Item | `Data/Items` | обычный лут (еда, аптечка…) | — |
| `WeaponSO` | WAD/Weapon | `Data/Weapons` | параметры оружия, режим огня, префаб вьюмодели | `AmmoTypeSO`, `MagazineTypeSO[]`, анимации |
| `AmmoTypeSO` | WAD/Ammo Type | `Data/Ammo` | калибр: урон, трассер, гильза, VFX | префабы |
| `MagazineTypeSO` | WAD/Magazine Type | `Data/Magazines` | калибр, ёмкость, вес, класс, множители | `AmmoTypeSO` |
| `MagazineCatalogSO` | — | `Data/Magazines/MagazineCatalog.asset` | каталог всех типов магазинов | `MagazineTypeSO[]` |
| `MagazineTableSO` | WAD/… | — | взвешенная таблица магазинов для маркеров | `MagazineTypeSO` |
| `AttachmentSO` | WAD/Attachment | `Data/Attachments` | насадка: категория, вес, бонусы, `Magazine Type Override` | префаб визуала |
| `LootTableSO` | WAD/… | — | взвешенная таблица лута уровня/трупа | `EntitySO`/`ItemSO`/… |
| `TaskmasterQuestSO` | WAD/… | `Data/Taskmaster` | квест: `questId`, диалог, требования, награды | `ItemRequirement`, другие квесты |
| `JetFlightProfile` | WAD/Jet Flight Profile | `Data/Vehicles` | физика полёта | — |
| `CutsceneSequence` | WAD/Cutscene Sequence | — | шаги кат-сцены | сцена-объекты через Inspector |
| `CameraAnimationProfile` | WAD/Camera Animation Profile | `Data/Camera` | слои анимации камеры | — |
| `FoundFootageProfile` | WAD/Found Footage Profile | `Data/Camera` | параметры пост-обработки | — |
| `WeaponAnimationProfile` | — | `Data/Weapons` | процедурная анимация оружия | — |

> Точные имена пунктов меню для типов, помеченных «WAD/…», смотрите в атрибуте `[CreateAssetMenu]` соответствующего файла.

## Что лежит в `Assets/Data/` сейчас

| Папка | Ассеты |
|---|---|
| `Weapons` | AKM, G3, M1911, M27, RSh-12, Staccato-9, XM607, `WeaponAnimationProfile_Default` |
| `Ammo` | .45 ACP, 12.7x55, 5.56x45, 7.62x39, 7.62x51, 9x19, Lightrocket |
| `Magazines` | `MagazineCatalog` + 14 типов (STANAG 20/30, AKM 30/60/75/10, G3 20, Glock 15/17/33, M1911 7/10, RSh-12 5, 001srp) |
| `Attachments` | 19 насадок (оптика Romeo1Pro/T-1 с и без райзера, ANPEQ-15, компенсаторы, ПБС, приклады, магазины-насадки) |
| `Items`, `Entities`, `Levels`, `Vehicles`, `Taskmaster`, `Camera`, `Audio` | предметы и лор, `Entity_001srp`, `Level 1`, `JetFlight_VTOL`, `Quest_DeathResistance`, профили камеры, звуки |

## Схема связей

```
LevelSO ──► ExitCondition ──► CutsceneSequence
   │
   └──► EntitySO ──► (префабы) ──► Entity001srp / WeaponController
                                        │
WeaponSO ──► AmmoTypeSO ◄── MagazineTypeSO ◄── MagazineCatalogSO
   │                              ▲
   └──► AttachmentSO (категория Magazine → Magazine Type Override)

TaskmasterQuestSO ──► ItemRequirement ──► ItemSO / EntitySO / AmmoTypeSO / MagazineTypeSO
EnemyController ──► LootTableSO, WeaponSO (droppedWeapon)
```

## Правила

1. **Идентификаторы уникальны и обязательны:** `questId`, `entityId`, `levelIndex`, `railId`.
2. **Рантайм-состояние не хранить в SO.** Исключение, о котором надо помнить: поля внутри `ExitCondition`
   (`HasTriggered` и состояние наследников) — сбрасываются через `ResetState()`.
3. **Новое оружие/магазин/насадка** — только ассеты + префаб; код трогать не нужно. Порядок для магазина:
   `Magazine Type` → вписать в `MagazineCatalog.asset` → (опционально) `Attachment` категории `Magazine`.
4. **Не переименовывать ассеты без `.meta`:** ссылки в Unity идут по GUID из `.meta`.
