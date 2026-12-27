# Справочник по подсистемам

Для каждой подсистемы: **папка → namespace**, назначение, ключевые классы, события/точки расширения,
подводные камни. Размеры файлов — ориентир, где искать сложность.

> Папки и namespace местами не совпадают (см. таблицу в конце и `REFACTORING_PLAN.md`).
> Ищите класс по имени, а не по пути.

---

## Core / Run — `Scripts/WAD/Core` → `WAD.Core`

| Класс | Роль |
|---|---|
| `RunStateManager` | Состояние забега (singleton, `DontDestroyOnLoad`): уровень, флаги, убийства, топливо |
| `LevelExitController` | По одному на сцену уровня. Intro-кат-сцена → опрос выходов → outro → `LoadScene` |
| `ExitCondition` (+7 наследников в `Core/Exits`) | Условия выхода как ScriptableObject |
| `LevelSO`, `EntitySO`, `ItemSO` | Данные уровня, Entity, обычного предмета |
| `ExtractionDecisionUI` | Заглушка выбора «идти дальше / эвакуироваться» |
| `UiPanelVisibility` | Статический помощник показа/скрытия панелей, **не** отключающий сам скрипт-владелец |

**Камни.** Поля рантайма в наследниках `ExitCondition` лежат в ассетах, которые редактор сохраняет между
Play-сессиями → `LevelExitController` обязан звать `ResetState()` на старте (уже делает).
`ChanceBasedExit` в `Update` не проверяется. Добавление нового типа выхода требует правки `switch` в
`LevelExitController.CheckExit`.

---

## Procedural — `Scripts/WAD/Procedural` → `WAD.Procedural` (+`WAD.Enemies`)

`ProceduralGridGenerator` (пул чанков, NavMesh на чанк, события `OnChunkSpawned/Despawned`),
`LootSpawner` + `LootSpawnPoint` + `LootTableSO`, `EnemySpawner` + `EnemySpawnPoint`,
`ProceduralChunkLayer`. `ChunkNavMeshBaker` и `ProceduralChunkNavMesh` помечены в коде как **LEGACY** (ничего не делают).

Чтобы добавить новый чанк: префаб на слое чанков → в `chunkPrefabs` (с весом) → расставить пустые дочерние
`LootSpawnPoint`/`EnemySpawnPoint`/`MagazineSpawnPoint`. Заглушки чанков создаёт
`Assets/Editor/PlaceholderChunkGenerator.cs`.

---

## Player — `Scripts/WAD/Movement`, `Health` → `WAD.Player`, `WAD.Combat`

| Класс | Роль |
|---|---|
| `TarkovMovementController` | Ходьба, спринт, присед, прыжок, выносливость, вес из инвентаря |
| `FirstPersonCameraLook` | Вращение камеры отдельно от тела, отдача (`ApplyRecoilKick`), блокировка курсора |
| `PlayerLean` | Наклоны за угол (Q/E), используются для стрельбы из-за укрытия |
| `FirstPersonArmsRig` | Руки/оружие от первого лица, покачивание |
| `PlayerHealth` | `IDamageable` для игрока; события `OnDamaged/OnHealed/OnDied` |
| `LimbHealthSystem` | Здоровье по частям тела (`LimbType`: Head, Thorax, обе руки и ноги) |
| `PlayerDeathSequence` | Последовательность смерти |
| `PlayerAudio` | Шаги и звуки игрока (лежит в папке `Music`) |

**Камни.** `FirstPersonCameraLook` блокирует курсор; `MainMenuController.Start` снимает блокировку
(иначе она переживает смену сцены).

---

## Weapons — `Scripts/WAD/Weapons` → `WAD.Weapons`, `.Attachments`, `.Casings`, `.UI`

* `WeaponSO` → данные; `WeaponController` (1845 строк) → рантайм: ввод, ADS-позиционирование, стрельба
  (`TryFire`, `TryFireAt`, raycast с разбросом), перезарядка, затвор, вес. События: `OnAmmoChanged`,
  `OnFired`, статический `GlobalOnFired` (используется тиром).
* `PlayerWeaponHolder` — до 2 слотов, `PickUpWeapon`, авто-связывание ссылок (`AutoWireReferences`) —
  нужно, потому что префаб не может ссылаться на объекты сцены.
* Магазины: `Magazine` (рантайм), `MagazineTypeSO`, `MagazineCatalogSO`, `MagazineTableSO`,
  `WorldMagazinePickup`, `MagazineSpawner` (по маркерам), `MagazineWorldSpawner` (свободно по миру).
* Насадки: `AttachmentSO`, `WeaponAttachmentManager`, `RailMount`, `RedDotReticle`, `LaserAttachmentController`.
* Эффекты: `Tracer`, `ShellCasingEjector`, `ShellCasingBehaviour`, `WeaponRecoil` (отдача → `FirstPersonCameraLook.ApplyRecoilKick`), `WeaponAnimationProfile`.
* UI: `AmmoHUD`, `WeaponInspectUI` (`V`).

**Реакция на стену / угол (`WeaponController`).**

| Метод | Что делает |
|---|---|
| `ComputeWallReaction` | `SphereCast` от камеры вперёд (`wallProbeDistance`, `wallProbeRadius`) + две угловые пробы (`cornerProbeAngle`); считает `currentForwardTuck`, `currentPeekAmount`, `currentWallPullback` |
| `ApplyWallReaction` | прячет оружие в нижний угол (`tuckDownAmount`, `tuckSideAmount`) или заводит ствол за угол (`peekSideAmount`, `peekTiltAmount`); на время скриптового клипа обнуляет реакцию |
| `ApplyWallSocketOffset` | отводит `WeaponSocket` назад по `-camera.forward`, по нормали стены и по `OverlapSphere` вокруг `MuzzlePoint` (`muzzleWallRadius`, `muzzleWallPullback`); итог ограничен `maxWallPullback` |

Ключевые флаги: `useWallReaction`, `useCornerPeek`, `wallLayers`, `suppressMuzzleAlignWhenReacting`.
`MuzzlePoint` — дочерний объект префаба оружия; его ось «вперёд» берётся из `sightForwardAxis` (+Y) или `muzzleForwardLocalAxis`.

**Камни (зафиксированы в `SETUP.md` и `WAD_bugfix_part2.patch`).**
* В один кадр пишут в `WeaponSocket`/`WeaponRoot` сразу несколько слоёв (таблица в `ARCHITECTURE.md`, «Слои позы оружия»). Любое новое поведение должно встраиваться в этот порядок, а не писать в трансформ напрямую.
* `FirstPersonCameraLook` каждый кадр заново задаёт поворот камеры (`Quaternion.Euler(finalPitch, 0, reloadRoll)`), оружие висит под камерой.
* Клавиши: `B` — canted-прицеливание, `X` — затвор (раньше `B`), `L` — лазер.
* Прицел определяется дочерним объектом **`ADS_AimPoint`** (поиск рекурсивный; нет — прицеливание по мушке).
* Оружие без `AudioSource` (`M1911`, `XM607`) получает его на старте автоматически.
* `WeaponController.alignRotationOnADS` выравнивает оружие по осям камеры (нужно для XM607).
* Гильзы игнорируют коллайдеры игрока в полёте; после остановки получают маленький `PlayerContact`-коллайдер.

---

## Enemies — `Scripts/WAD/Enemies` → `WAD.Enemies`, `WAD.Combat`

`EnemyController` (740 строк): состояния, зрение/слух, патруль/блуждание, атака, смерть и лут;
требует `NavMeshAgent` и `LimbHealthSystem`. `EnemyCombatAI` — укрытия (`CoverPoint`), подавляющий огонь.
`EnemySuppressionController` — паника при обстреле. `EnemyWeaponLoadout` — оружие врага (стреляет через тот же
`WeaponController`). `EnemyAudio`, `BodyPartHitbox` (`WAD.Combat`), `EnemyNoiseStimulus` (статическое событие шума).

Группы: `requireGroupToAttack` + `minGroupSize` + `groupCheckRadius` (враг не атакует в одиночку — «Death Insurgency»).
Префаб: `Assets/Prefabs/Enemies/Enemy_DeathInsurgency.prefab`.

---

## Inventory — `Scripts/WAD/Inventory` → `WAD.Inventory`, `WAD.Inventory.UI`

`InventoryManager` (v2, стеки и вес), `InventoryUIController` (`Tab`), `InventorySlotUI`, `EquippedWeaponsUI`,
`PlayerInteraction` (raycast + `F`), `IInteractable`, `IInventoryItem`, `WorldItemPickup`, `CorpseSearchable`
(лут с трупов, создаётся в `EnemyController.Die()`).

---

## Taskmaster — `Scripts/WAD/Core/Taskmaster` → `WAD.Taskmaster` (+`WAD.Core.ItemRequirement`)

`TaskmasterController` (NPC, `IInteractable`), `TaskmasterUI` (диалог, список в ScrollView), `QuestListEntryUI`,
`TaskmasterQuestSO`, `TaskmasterSpawner` (один раз в случайной точке на старте уровня), `ItemRequirement`
(предмет/магазин + количество; общий для требований и наград). Валидация квестов — `ValidateQuests()` при старте.
Ассет-пример: `Quest_DeathResistance` (**пустой `questId`** — надо заполнить).

---

## Vehicles — `Scripts/WAD/Vehicles` → `WAD.Vehicles`

`JetController` (полёт, посадка пилота, события `OnPilotEntered/Exited/ReadyToFly`), `JetFlightProfile`,
`JetRepairSystem` (случайный набор деталей из пула, события `OnRepaired/OnPartDelivered`), `JetWeaponSystem`
(пулемёты и ракеты, слоты `JetWeaponSlot`), `JetRocket`, `JetSpawner` (расстановка по чанкам),
`JetCutsceneTrigger`. Отдельно `BrokenJetRepair` (в `Core/Exits`, namespace `WAD.Levels`) — вариант разбитого самолёта для выхода.
Модели самолёта в проекте пока нет — только заглушка.

---

## Cutscenes — `Scripts/WAD/Cutscenes` → `WAD.Cutscenes`

`CutsceneSequence` (SO со списком шагов), `CutscenePlayer` (`Play(seq)`, `IsPlaying`, событие
`OnCutsceneFinished`), `CutsceneSubtitleUI`, `CutsceneTrigger`, `SceneStartTrigger`,
`FirstLevelFirstExitTrigger`, `FirstLevelSecondExitTrigger`, `FirstLevelThirdExitTrigger`
(жёстко привязаны к уровню 1; у второго в комментарии: имя файла = имя класса).

---

## CameraFx / Feedback / Music

`CameraAnimationController`, `FoundFootageController`, `ActionFeedbackPlayer` (445 строк, перечисление `ActionId`),
`MusicManager`, `DynamicMusicController`, `LevelMusicStarter`.
Контекстное меню `ActionFeedbackPlayer` → «Alle Aktionen als Eintraege anlegen» создаёт пустые записи под все действия.

---

## ShootingRange — `Scripts/WAD/ShootingRange` → `WAD.ShootingRange`

`ShootingRangeTarget` (`IDamageable`), `RangeStatsUI` (по `WeaponController.GlobalOnFired`), `MagazineRefillStation`,
`RangeExitTrigger` (в папке `Core`, возвращает в меню).

---

## Editor / Dev

* `Assets/Editor/PlaceholderChunkGenerator.cs` — генерация чанков-заглушек (меню редактора).
* `Assets/Editor/SceneValidator.cs` — проверка настройки сцены; `SmokeTestExtractionUI.cs` — smoke-тест окна эвакуации; `Assets/Editor/WADTools/`.
* `tools/*.ps1` — скрипты проверки (`check_integrity`, `check_stale`, `check_script_refs`, `check_aimpoint`, `map_script_attach` и др.); `tools/attach_map.txt` — карта «какой ассет к чему подключён».
* `Scripts/WAD/CustomEditor` (`ButtonEditor`, `EditorButtonAttribute`, namespace `Cheats`) — кнопки в Inspector;
  `ButtonEditor` обёрнут в `#if UNITY_EDITOR`.
* `Scripts/WAD/Dev Cheats` (`CheatManager`, `MagazinesCreator`) — читы; методы включения должны существовать и в билде.

---

## Несоответствия «папка ↔ namespace»

| Файл | Лежит в | Namespace |
|---|---|---|
| `LoadoutApplier` | `Core` | `WAD.Menu` |
| `RangeExitTrigger` | `Core` | `WAD.ShootingRange` |
| `CompassUI` | `Core` | `WAD.UI` |
| `DesertStormIntensity` | `Core` | `WAD.Levels.Level1` |
| `BrokenJetRepair` | `Core/Exits` | `WAD.Levels` |
| `Taskmaster*` | `Core/Taskmaster` | `WAD.Taskmaster` |
| `MagazineSpawner`, `MagazineSpawnPoint`, `MagazineTableSO` | `Weapons` | `WAD.Procedural` |
| `WorldMagazinePickup` | `Weapons` | `WAD.Inventory` |
| `EnemySpawner`, `EnemySpawnPoint` | `Procedural` | `WAD.Enemies` |
| `BodyPartHitbox` | `Enemies` | `WAD.Combat` |
| `LimbHealthSystem` | `Health` | `WAD.Combat` |
| `PlayerHealth`, `PlayerDeathSequence`, движение | `Health`, `Movement` | `WAD.Player` |
| `PlayerAudio` | `Music` | `WAD.Player` |
| `DynamicMusicController`, `LevelMusicStarter` | `Music` | `WAD.Levels` |
| `MainMenuController`, `PanelToggle` | `Menu` | `WAD.UI` |
| `IDamageable` | внутри `WeaponController.cs` | `WAD.Weapons` |
| `FirstLevelFirstExitTrigger`, `SceneStartTrigger`, `AssignMaterial` | — | **без namespace** |

> `Dev Cheats/MagazinesCreator` (клавиша `F6`) в данный момент подключён к префабу `WAD_XM607`.
