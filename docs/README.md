# War after Death (WAD)

> It's like war. Like, the actual damn war. Just after death!

Однопользовательский шутер от первого лица на **Unity 6000.3.22f1** (URP 17.3).
Реалистичная лиминальная атмосфера, тактическое управление в духе Tarkov, процедурные уровни и
«Entities» — аномальные предметы, которые открывают выход с уровня.

## Сеттинг и игровой цикл

**Мир.** Зария — вымышленная пост-югославская республика в гражданской войне
(националистические фракции, коммунистические группы, войска ООН). После смерти герой попадает в
**Realm of Eternal War** — измерение с бесконечными лиминальными пространствами. Все уровни вместе
(и сама игра) называются **WAD**.

**Цикл забега (run):**

1. Старт на случайной точке спавна на уровне 1.
2. Найти выход: убивать монстров, собирать лут (оружие, патроны, магазины, еда) и Entities.
3. Выход открывают **ExitCondition** (расстояние, высота, использование Entity, время, флаги, убийства…).
4. Каждые **5 уровней** — выбор: идти дальше с добычей или **эвакуироваться** и сохранить лут.
5. Смерть = потеря всего, что принесено в забеге.

Примеры Entities: `Entity-001srp` (сигнальный пистолет — вызывает вертолёт к выходу),
`Entity-003mn` (магазинная снайперская винтовка — даёт выход с уровня).

## Быстрый старт

| Что | Значение |
|---|---|
| Движок | Unity **6000.3.22f1** (точная версия — `ProjectSettings/ProjectVersion.txt`) |
| Рендер | Universal Render Pipeline 17.3 |
| Ввод | **Старый Input Manager** (`activeInputHandler: 0`), `UnityEngine.Input` |
| Сцены в билде | `MainMenu` → `SampleScene` (уровень 1) · `ShootingRange` (тир) — все три включены в Build Settings |
| Тестовая сцена | `TestScene` (в Build Settings **не** включена) |

1. Открыть папку проекта в Unity Hub с версией 6000.3.22f1.
2. Открыть `Assets/Scenes/MainMenu.unity`, нажать Play.
3. «New Game» → `SampleScene`; «Shooting Range» → `ShootingRange`.
4. Читы: объект с `CheatManager` (`are_cheats_enabled_by_default`).

Проверка целостности ассетов (`.meta`, дубли GUID): `tools/check_integrity.ps1` (PowerShell).

## Управление (по умолчанию)

| Клавиша | Действие |
|---|---|
| `Shift` / `Ctrl` | спринт / присед (`TarkovMovementController`) |
| `Q` / `E` | наклон влево/вправо (`PlayerLean`) |
| `F` | взаимодействие с объектом, на который смотришь |
| `Tab` | инвентарь |
| `1` / `2` | выбор оружия в слоте (`PlayerWeaponHolder`) |
| ЛКМ / ПКМ | выстрел / прицеливание (ADS) |
| `R` | перезарядка |
| `X` | передёрнуть затвор (`boltCycleKey`; раньше было `B`) |
| `B` | canted-прицеливание: оружие кренится на 45°, включается лазер (`cantedAimKey`) |
| `L` | лазерный целеуказатель (`LaserAttachmentController`) |
| `V` | осмотр оружия, список магазинов (пока зажата) |
| `F6` | dev-чит: создание магазинов (`MagazinesCreator`) |

Управление реактивным самолётом — в [`SETUP.md`](SETUP.md), раздел «Jet».

## Документация

| Файл | Для чего |
|---|---|
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Слои, потоки данных, жизненный цикл забега, зависимости. **Начинать отсюда.** |
| [`docs/SYSTEMS.md`](docs/SYSTEMS.md) | Справочник по каждой подсистеме: что делает, ключевые классы, события, подводные камни |
| [`docs/DATA_MODEL.md`](docs/DATA_MODEL.md) | Все ScriptableObject-типы, пункты меню `Create > WAD`, связи между ассетами |
| [`SETUP.md`](SETUP.md) | Пошаговая настройка в Inspector (на немецком, лежит в корне репозитория) |
| [`HOWTO_PROCEDURAL_WEAPON_SOCKET.md`](HOWTO_PROCEDURAL_WEAPON_SOCKET.md) | Слои процедурной анимации оружия и `WeaponSocket` (на немецком). **Читать перед правкой оружия** |
| [`HOWTO_HELI_SETUP.md`](HOWTO_HELI_SETUP.md), [`HOWTO_LIMB_UND_MAGAZINE_SICHTBAR.md`](HOWTO_LIMB_UND_MAGAZINE_SICHTBAR.md) | Настройка вертолёта эвакуации; видимость конечностей и магазинов |

## Структура репозитория

```
Assets/
  Scripts/WAD/      весь игровой код (138 .cs в проекте, ≈22 000 строк, namespace WAD.*)
  Editor/           редакторские утилиты (PlaceholderChunkGenerator, SceneValidator, SmokeTestExtractionUI, WADTools)
  Data/             ScriptableObject-ассеты: оружие, патроны, магазины, предметы, уровни, квесты
  Prefabs/          оружие, насадки, враги, чанки-заглушки, Entities
  Scenes/           MainMenu, SampleScene, ShootingRange, TestScene
Packages/           manifest.json (URP, AI Navigation, Timeline, …)
ProjectSettings/    настройки Unity
tools/              PowerShell-скрипты проверки (integrity, stale, sizes, script refs, aim point…) и attach_map.txt
SETUP.md, HOWTO_*.md   инструкции по настройке (немецкий)
WAD_bugfix_part2.patch  применённый патч исправлений (FoundFootage, гильзы, ADS XM607, оптика)
```
