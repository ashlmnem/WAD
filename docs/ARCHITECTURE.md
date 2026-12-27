# Архитектура WAD

Документ описывает **как проект устроен сейчас** (по состоянию на ветку `main`).
Технический долг описан в конце документа (раздел 14).

## 1. Принципы, которые уже заложены в код

1. **Data-driven.** Баланс и контент живут в ScriptableObject-ассетах (`Create > WAD > …`), код читает их.
   Добавить оружие, магазин, квест, выход, таблицу лута — без программирования.
2. **Особая логика — в отдельных компонентах, а не в данных.** `EntitySO` хранит только данные;
   поведение вроде «вызвать вертолёт» лежит в `Entity001srp` на префабе.
3. **Связь через события C#.** Системы подписываются на `event Action` друг друга
   (`OnChunkSpawned`, `OnDamaged`, `OnDied`, `OnInventoryChanged`, …), а не вызывают друг друга напрямую.
4. **Интерфейсы для общих ролей:** `IDamageable` (получить урон), `IInteractable` (взаимодействие по `F`),
   `IInventoryItem` (всё, что может лежать в инвентаре).
5. **Детерминированная генерация.** Мир, лут и враги строятся от seed (`ProceduralGridGenerator.ActiveSeed`).

## 2. Слои

```
┌──────────────────────────────────────────────────────────────────────┐
│ Presentation   UI · CameraFx · Audio/Music · Feedback · Cutscenes    │
├──────────────────────────────────────────────────────────────────────┤
│ Gameplay       Player · Weapons · Enemies · Inventory · Vehicles     │
│                Taskmaster (квесты) · Entities                        │
├──────────────────────────────────────────────────────────────────────┤
│ World          Procedural (чанки, спавнеры лута/врагов/магазинов)    │
├──────────────────────────────────────────────────────────────────────┤
│ Run / Core     RunStateManager · LevelExitController · ExitCondition │
├──────────────────────────────────────────────────────────────────────┤
│ Data           ScriptableObject-ассеты в Assets/Data                 │
└──────────────────────────────────────────────────────────────────────┘
```

Слои — **соглашение, а не граница компиляции**: в проекте нет `.asmdef`, весь код собирается в один
`Assembly-CSharp`, и ничто не мешает, например, `WeaponController` ссылаться на `Enemies` и `Inventory.UI`.
Это главный структурный долг (см. раздел 14).

## 3. Сцены и поток управления

```
MainMenu ──New Game──► BeginNewRun() ──► SampleScene (Level 1)
   │                                          │
   │ Loadout (оружие + насадки)               ├─ ProceduralGridGenerator → чанки вокруг игрока
   │   └► WeaponLoadoutManager (DontDestroy)  ├─ Loot/Enemy/Magazine/Jet spawners (по событию чанка)
   │                                          ├─ LoadoutApplier → выдаёт выбранное оружие
   └──Shooting Range──► ShootingRange         └─ LevelExitController → проверка ExitCondition
                                                      │
                          Outro-кат-сцена → RunState (AdvanceToLevel / OnExtraction) → LoadScene
```

Имена сцен **не** захардкожены в логике: `MainMenuController.firstLevelSceneName`,
`LevelExitController.nextSceneName` / `hideoutSceneName`. Сцена обязана быть в *Build Settings* —
иначе в лог пишется понятная ошибка (`Application.CanStreamedLevelBeLoaded`).

## 4. Жизненный цикл забега (run)

Центральный объект — **`RunStateManager`** (`DontDestroyOnLoad`, singleton).

| Метод | Когда | Эффект |
|---|---|---|
| `BeginNewRun()` | «New Game» в меню | чистит `carriedItems`, `flags`, `jetFuel`, счётчики; уровень = 1 |
| `AdvanceToLevel(i)` | выход сработал, `returnsToHideout = false` | `currentLevelIndex = i`, `levelsSurvivedThisRun++`; каждые 5 уровней — `ExtractionDecisionUI.PromptDecision()` |
| `OnExtraction()` | выход с `returnsToHideout = true` | `carriedItems` → `stashItems`, сброс забега |
| `OnDeath()` | смерть игрока | всё потеряно, сброс (**TODO в коде:** переход в хаб/меню) |
| `SetFlag/HasFlag`, `RegisterKill`, `AddFuel` | по ходу игры | сюжетные флаги, счётчик убийств для квестов, топливо для самолёта |

> ⚠ **Два параллельных «инвентаря».** `RunStateManager.carriedItems/stashItems` (строки `itemId`) и
> `InventoryManager.stacks` (ссылки на ассеты) между собой не связаны: по коду к `carriedItems`/`stashItems`
> не обращается ничто, кроме самого `RunStateManager`. То есть «эвакуация сохраняет лут» пока работает
> только на уровне заготовки — реально подобранные предметы в `stashItems` не попадают.
>
> ⚠ Состояние хранится только в памяти. «Continue» в меню — заглушка (`PlayerPrefs["WAD_SaveExists"]`),
> реальной системы сохранений нет.

## 5. Выходы с уровней

`LevelSO.exits` → список `ExitCondition` (ScriptableObject, абстрактный базовый класс).
`LevelExitController` (один на сцену уровня) каждый кадр опрашивает невыполненные выходы, после
выполнения запускает: **outro-кат-сцена → `exit.OnTriggered(state)` → `LoadScene`**.

Реализации: `DistanceFromSpawnExit`, `AltitudeExit`, `TimeBasedExit`, `FlagCheckExit`, `EntityUseExit`,
`KillCountExit`, `ChanceBasedExit` (последний **не** опрашивается автоматически — его вызывает триггер
взаимодействия, «русская рулетка»).

Уровень 1 (`Assets/Data/Levels/Level 1`): `Exit_Distance_1500`, `Exit_Altitude_2500`,
`Exit_EntityUse_001srp`.

## 6. Процедурная генерация

`ProceduralGridGenerator` держит сетку чанков (`chunkSize = 50`, `viewDistanceInChunks = 3`) вокруг игрока:
чанки пулируются, ближайшие создаются сразу, дальние — не более `maxChunksPerFrame` за кадр, на каждый
чанк печётся один NavMesh. События:

* `OnChunkSpawned(GameObject chunk, Vector2Int coord)` — **после** активации/позиционирования/NavMesh;
* `OnChunkDespawned(...)` — **перед** деактивацией (спавнеры чистят свои объекты).

Подписчики: `LootSpawner` (по `LootSpawnPoint` + `LootTableSO`), `EnemySpawner` (по `EnemySpawnPoint`),
`MagazineSpawner` (по `MagazineSpawnPoint` + `MagazineTableSO`). Сид: мир + координата + собственный seed спавнера,
поэтому лут детерминирован, но уже подобранное не появляется заново.

## 7. Бой и здоровье

```
WeaponController.TryFire → raycast → IDamageable.ApplyDamage(amount, hitPoint, dir)
      │
      ├─ BodyPartHitbox (на каждом коллайдере части тела) ─► LimbHealthSystem (голова/торс/руки/ноги)
      │        ├─► EnemyController  (OnDied / OnLimbDamaged / OnLimbDestroyed)
      │        └─► PlayerHealth     (OnDamaged / OnHealed / OnDied)
      └─ ShootingRangeTarget (мишень)
```

* `EnemyController` — конечный автомат `Patrol → Investigate → Chase → Attack → Dead`
  (+ `EnemyCombatAI`: `Advancing / InCover / SuppressiveFire`, `EnemySuppressionController`).
* Шум выстрелов — статическое событие `EnemyNoiseStimulus.Emitted(pos, radius, source)`; враги слышат в `hearingRange`.
* Смерть врага: `RunStateManager.RegisterKill()`, выпадение лута (`deathLootTable`, `droppedWeapon`),
  добавление `CorpseSearchable`.

## 8. Оружие, магазины, насадки

* `WeaponSO` — данные оружия; `WeaponController` — рантайм (стрельба, ADS, перезарядка, затвор, спред, отдача).
* **Магазины** — отдельные рантайм-объекты `Magazine` (ссылка на `MagazineTypeSO`). Оружие принимает магазин,
  если он в его списке **или** совпадает калибр (`AmmoTypeSO`). `MagazineCatalogSO` — каталог всех типов.
* **Насадки** (`AttachmentSO`, категории в `AttachmentCategory`) ставятся на рельсы (`RailMount`) через
  `WeaponAttachmentManager`; прицелы дают точку `ADS_AimPoint`, магазин-насадка меняет тип магазина.
* Визуал: `Tracer`, `ShellCasingEjector/Behaviour`, `RedDotReticle`, `LaserAttachmentController`.

### Слои позы оружия

Оружие стоит в иерархии `Camera → WeaponSocket → WeaponRoot (WeaponController) → модель / MuzzlePoint / ArmPoint_*`.
Позу формирует **один** `WeaponController.LateUpdate` (`[DefaultExecutionOrder(50)]`), но в нём подряд пишут
несколько независимых слоёв:

| # | Слой | Метод | Куда пишет |
|---|---|---|---|
| 1 | Базовая/ADS-поза | `ComputeADSTarget`, lerp в `LateUpdate` | `WeaponRoot` (local) |
| 2 | Процедурный idle/ходьба | `ApplyProceduralAnimation` (профиль `WeaponAnimationProfile`) | `WeaponRoot` |
| 3 | Скриптовый клип аниматора | `Animator` (reload/inspect/fire) | `WeaponRoot`; при активном клипе процедурный слой добавляется **дельтой** |
| 4 | Реакция на стену/угол | `ApplyWallReaction` → `ApplyWallSocketOffset` | `weaponSocket.localPosition` |
| 5 | Canted-прицеливание (`B`) | `ApplyCantedAimToSocket` | `weaponSocket.localRotation` |
| 6 | Выравнивание ствола на центр экрана | `ApplyMuzzleAlignment` | трансформ оружия |
| 7 | Коррекция точки прицела при выстреле | `ApplyFiringAimPointCorrection` | `weaponSocket` |
| 8 | Руки | `FirstPersonArmsRig.LateUpdate` | точки рук/слоты кистей (дети оружия) |

Слои 4–7 выполняются каждый кадр поверх результата 1–3. Подробности — `HOWTO_PROCEDURAL_WEAPON_SOCKET.md`.

## 9. Инвентарь и взаимодействие

* `InventoryManager` (v2) — стеки `InventoryStack { itemAsset, quantity }`, вес рюкзака
  (`backpackCapacityKg`), событие `OnInventoryChanged` → вес передаётся в `TarkovMovementController`.
* Любой подбираемый предмет реализует `IInventoryItem` (`ItemSO`, `EntitySO`, `AmmoTypeSO`).
* `PlayerInteraction`: raycast из камеры, `F` вызывает `IInteractable.Interact(...)` у цели
  (`WorldItemPickup`, `WorldMagazinePickup`, `CorpseSearchable`, `WeaponController`, `TaskmasterController`,
  `JetController`, `BrokenJetRepair`, `MagazineRefillStation`).

## 10. Нарративные системы

* **Taskmaster** — NPC-квестодатель: `TaskmasterController` + `TaskmasterUI` + `TaskmasterQuestSO`
  (требования: предметы, убийства, флаги, предыдущие квесты; награды: предметы, оружие, топливо).
  У каждого квеста обязателен уникальный `questId`.
* **Cutscenes** — `CutsceneSequence` (шаги: режим камеры, субтитры, звук, FOV, тряска, time scale) +
  `CutscenePlayer`; запуск из `CutsceneTrigger`, `SceneStartTrigger`, выходов, `JetCutsceneTrigger`.
* **Vehicles** — реактивный самолёт: полёт (`JetController` + `JetFlightProfile`), ремонт случайными
  деталями (`JetRepairSystem`), оружие (`JetWeaponSystem`, `JetRocket`), расстановка (`JetSpawner`);
  топливо берётся из `RunStateManager.jetFuel`.

## 11. Подача (presentation)

* `ActionFeedbackPlayer` — единая точка «действие → звук/анимация/VFX» (перечисление `ActionId`).
  Старые клип-листы `PlayerAudio`/`EnemyAudio` остаются запасным вариантом.
* `CameraAnimationController` (+ `CameraAnimationProfile`) — аддитивные слои камеры (дыхание, шаг, спринт…).
* `FoundFootageController` (+ `FoundFootageProfile`) — «found footage»-постобработка через URP Volume
  (параметры достаются **рефлексией**, чтобы обновление URP не ломало скрипт).
* `MusicManager` / `DynamicMusicController` (`Idle / Combat / LowHealth`) / `LevelMusicStarter`.

## 12. Глобальное состояние (singletons)

| Класс | `Instance` | Живёт |
|---|---|---|
| `RunStateManager` | да | `DontDestroyOnLoad` |
| `WeaponLoadoutManager` | да | `DontDestroyOnLoad` (выбор в меню → уровень) |
| `MusicManager` | да | `DontDestroyOnLoad` |
| `ExtractionDecisionUI` | да | только в своей сцене (без `DontDestroyOnLoad`) |
| `MagazineCatalogSO` | да (из ассета) | ассет |

Плюс поиск объектов `FindFirstObjectByType` в 13 файлах (Taskmaster, UI, спавнеры, кат-сцены) — места,
где зависимость не задана явно в Inspector.

## 13. Зависимости пакетов

`com.unity.render-pipelines.universal 17.3.0`, `com.unity.ai.navigation 2.0.14` (NavMesh чанков),
`com.unity.timeline 1.8.12` (`CutsceneIntroTimeline.playable`), `com.unity.ugui 2.0.0` и TextMeshPro,
`com.unity.test-framework 1.6.0` (тестов в проекте пока нет), `com.unity.ai.assistant 2.18.0-pre.2` (preview).

## 14. Известный технический долг

* **Нет `.asmdef`.** Слои не защищены компилятором (см. раздел 2).
* **`WeaponController.cs` — 1845 строк.** Ввод, стрельба, перезарядка, ADS, процедурная анимация, реакция на стену, canted, выравнивание ствола и `IDamageable` в одном файле. Несколько слоёв (разд. 8) пишут в одни и те же трансформы; для XM607 (нет аниматора со скриптовыми клипами) ни один слой не гасится клипом — отсюда риск дёрганья при поворотах.
* **Реакция оружия на стену** считается по зонду от **камеры** (`ComputeWallReaction`); `MuzzlePoint` участвует лишь как дополнительный `OverlapSphere`. Оружие отводится назад и вниз, а не вверх.
* **Два «инвентаря»** (раздел 4) и отсутствие сохранений.
* **Пути с пробелами и дубли имён:** `Dev Cheats`, `Mag (1).prefab`, `WAD_M27 2 (1).prefab`, `WAD_Stacatto-9.prefab`.
* **Dev-код в боевых префабах:** `MagazinesCreator` (`F6`) подключён к префабу XM607.
* **Патч в корне:** `WAD_bugfix_part2.patch` уже применён и может быть удалён.
