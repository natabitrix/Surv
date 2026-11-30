# 03. Current State — что работает и как устроено

> **Карта архитектуры и инвариантов.** Не пересказ кода — только то, что НЕ очевидно из файлов.
> Обновляется после каждого закрытого пункта.

---

## 0. Архитектура менеджеров

**Три уровня жизни:**

| Уровень                 | Кто                                                                                                                                                                               | Где                                                                                      | DontDestroyOnLoad   |
| ----------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- | ------------------- |
| **Глобальные**          | `GameController`, `GameTimeUpdater`, `InventoryEventsHub`, `LoadingScreenManager`, `AudioManager`, `LanguageManager`                                                              | `[GameAssets]` (обе сцены)                                                               | ✅ (через родителя) |
| **Сценовые (мир)**      | `CorpseManager`, `LootBagManager`, `TamingManager`, `WorldManager`                                                                                                                | `===WorldManagers===` (GameWorld), создаются `WorldBootstrap` через `AddComponent`       | ❌                  |
| **Сценовые (UI/игрок)** | `HUDManager`, `UIManager`, `PauseManager`, `DeathScreenManager`, `ChestUIManager`, `InventoryManager`, `PanelsUIController`, `PlayerSurvivalSystem`, `RadialMenuController` и др. | `===GameManagers===`, `===InventoryManager===`, `===PanelsController===`, `---Player---` | ❌                  |
| **Per-player**          | `PlayerProgress`, `PlayerSurvivalSystem`, `InventoryManager`, `PlayerController`                                                                                                  | `---Player---` (компоненты на игроке)                                                    | ❌                  |

**Инварианты:**

- `[GameAssets]` **есть в обеих сценах**. При загрузке второй — `Destroy(gameObject)` (защита от дубликата). Флаг `_isPrimary` защищает `Instance` в `OnDestroy`.
- `WorldBootstrap` ждёт `GameAssets.Instance != null` в корутине `Start` — порядок `Awake` между объектами не гарантирован.
- `PlayerSurvivalSystem` — **сценовый (на игроке)**, в `Start()` берёт `PlayerProgress.GetLoadedSaveData()`.
- `PlayerController` регистрируется в `PlayerProgress` в `Awake`, дерегистрируется в `OnDestroy`.
- **`PlayerProgress` — per-player**: `PlayerId` (`[SerializeField] _playerId = "player_001"`), реестр `_progressByPlayerId`, `GetPlayerProgress(playerId)`. Файл сейва — `Player_{playerId}.save`.
- **`InventoryEventsHub`** — глобальный хаб на `[GameAssets]`, `Instance` + `Notify(kind)`. UI подписываются **только** на него, не на `InventoryData.OnInventoryChanged` напрямую.

**Bootstrap-порядок загрузки GameWorld:**

1. `WorldBootstrap.Start` → ждёт `GameAssets`.
2. `CreateWorldManagers()` — AddComponent + Initialize для 4 сценовых.
3. Ждёт `PlayerController.LocalPlayer`.
4. `LoadingScreenManager.RegisterTask(...)` × 4: трупы → сумки → прирученные → мир.
5. `LoadingScreenManager.StartLoading()`.

---

## 1. ScriptableObject базы данных

`Assets/Data/`:

- `GameSettings` — `isMultiplayer`, `corpseLifetime`, `lootBagLifetime`, `arrowLifetime`, `arrowPickupDelay`, `arrowPoolPrewarm`, `deathScreenFreezesWorld`, `singleplayerPauseTimeScale`.
- `ItemDatabase` — `allItems[]`, `ItemLookup` (lazy).
- `RecipeDatabase` — `AllRecipes[]`, `GetRecipeByName`, `GetRecipeForItem`.
- `CreatureDatabase` — `Lookup` (lazy), `GetCreature(id)`.
- `NotificationSoundConfig` — `entries[] {type, clip, volume}`.
- `RadialMenuGlobalConfig` — `tamedMenu`, `knockedOutMenu`, `corpseMenu`, `structureMenu`, `chestMenu`.
- `PlayerMovementSettings` — все настройки движения.
- `LevelTable.json` (Resources) — XP и энграмм-очки по уровням.
- `StatConfig.json` (Resources/Configs) — статы (base, rate, отображение).

**Инварианты:**

- Все базы — **ассеты**, НЕ MonoBehaviour. Ссылки — в `[GameAssets]`.
- `Lookup` строится лениво, кэшируется. `#if UNITY_EDITOR OnValidate()` сбрасывает кэш.

---

## 2. Инвентарь и ChestUI

**Файлы:** `InventorySystem/*.cs`

**Что делает:** `InventoryData` (слоты) + `InventoryManager` (логика игрока) + `ChestUI` (UI контейнеров) + `ChestUIManager` (singleton-роутер) + `InventoryEventsHub` (глобальный хаб событий).

**Ключевые инварианты:**

- **`ChestUIManager` — единственная легальная точка Open/Close инвентарей.** `ChestUI.OpenWith` / `Close` напрямую **не вызывать**.
- `ChestUIManager.CurrentSource` — единственный источник правды «какой инвентарь открыт». `ChestUI` больше не знает, кто его открыл.
- `IInventorySource : IInteractable` — реализуют `Corpse`, `Creature`, `ChestController`, `LootBag`, `Structure`. `OnInventoryOpened/Closed` вызываются менеджером.
- `ChestUI.Close()` **принудительно** вызывает `SetSlot(null)` для всех слотов. Иначе остаются «призраки» после закрытия.
- `ChestInventory.IsCorpseInventory()` — определяет по префиксу `saveKey`: `Corpse_`, `PlayerCorpse_`, `CreatureCorpse_`, `TamingCorpse_`, `LootBag_`. Для таких `Save()`/`Load()` — no-op, а `OnDestroy` удаляет `Chest_*.save`, если был.
- **`InventoryData`/`EngramData` не пересоздаются** при `LoadData`/`ReloadFromFile`. Используются `Clear(newSize)` / `Reset()` — подписки UI (`OnInventoryChanged`, `OnEngramsChanged`) не рвутся.
- **`InventoryUI.OnEnable` вызывает `RefreshUI`** после `Subscribe` — иначе при крафте на вкладке «Ремесло» (когда `InventoryUI` выключен) UI не обновляется до перетаскивания.
- **`InventoryEventsHub`** — глобальный хаб (`[GameAssets]`, DontDestroyOnLoad). `Notify(kind)` из `PlayerProgress`/`InventoryManager`/`EngramUI.UnlockRecipe`. UI подписываются **только** на хаб (`OnChanged`), не на `InventoryData.OnInventoryChanged` напрямую.
- `InventoryChangeKind`: `MainInventory`, `HotbarInventory`, `Engrams`, `Equipment`, `BuildMode`, `Stats`, `Survival`, `All`.
- `InventoryUI`/`HotbarUI`/`EngramUI`/`CraftingUI` — подписка в `OnEnable`/`Start`, отписка в `OnDisable`/`OnDestroy`. Реагируют на свой набор `InventoryChangeKind`.
- `CraftingSlotUI` — **не** подписывается на `InventoryData`, пересоздаётся `CraftingUI.RebuildUI`. `RefreshVisual` берёт **актуальные** `_progress.mainInventoryData`/`hotbarInventoryData` каждый раз.
- `InventoryData.AddItemAnywhere` — **чистая модель**, `Save` убран (был через `LocalPlayer`). Сохранение — на уровне `PlayerProgress`/`InventoryManager`.
- **`ChestUIManager.CurrentSource` = «что открыто у LocalPlayer»**, а не «глобально открытый сундук». Один менеджер на процесс = один клиент, реестр по игрокам не нужен. Данные сундука (`ChestInventory.Data`) — общие, UI у каждого свой.
- **Две разные операции закрытия:** `Close()` — «закрыть у меня» (Esc, клавиша, дистанция), требует `LocalPlayer != null`. `CloseForDestroyedSource(source)` — «источник исчез из мира» (`OnDestroy`/`Die`/`ForceDespawn`), работает даже если `LocalPlayer == null` (смерть/респавн). `ForceCloseIfSource` оставлен как обёртка для совместимости.
- **Сравнение источников — только через `ReferenceEquals`** (`IsSameSource`), проверка живости — через приведение к `UnityEngine.Object` (`IsSourceAlive`). Причина: `IInventorySource` — интерфейс, `==` разрешается в `object.==` и не ловит уничтоженные MonoBehaviour. По `saveKey` сравнивать нельзя — у сумок он может совпадать (`"LootBox"`).
- **`CloseInternal` сбрасывает `CurrentSource` ДО вызовов наружу.** `PanelsUIController.CloseAllPanels()` зовёт `ChestUIManager.Close()` обратно — раньше рекурсию гасил только порядок присваиваний.
- **Кто как закрывает (Пункт 11b-1, проверено по коду):** `CloseForDestroyedSource(this)` — `ChestController.OnDestroy`, `LootBag.OnDestroy`/`ForceDespawn`, `Corpse.OnDestroy`, `CreatureInteractable.OnDestroy`, `Structure.Die`/`OnDestroy`. `Close()` (требует LocalPlayer) остался в `CloseInventory()` у `ChestController` / `Corpse` / `LootBag` / `CreatureInteractable` / `Structure` — это закрытие по инициативе игрока.

**Ловушки:**

- `ReferenceEquals(CurrentSource, this)` вместо `==` — иначе CS0252 (Unity Object == null).
- `IInventorySource` **не дублирует** `GetInventory`/`HasInventory` (они уже в `IInteractable`) — иначе CS0108.
- `InventoryData.Clear(int newSize)` — **обязательный параметр**, восстанавливает `size`, если Unity-сериализация оставила `size = 0`.
- **`PanelsUIController` (Пункт 11b-1):** `CloseAllPanels` больше **не** зовёт `ChestUIManager.Close()` и не дублирует `CloseChestPanel()` — иначе рекурсия `CloseAllPanels → Close → CloseInternal → CloseAllPanels`. `CloseChestPanel` только просит менеджер закрыть; отписки `OnInteractTriggered`/`OnInteractStopPressed` делает `CloseInventoryPanel` (её зовёт `CloseInternal → CloseAllPanels`).
- **Смерть существа → труп (Пункт 11b-3):** инвентарь **не уничтожается**. Труп — тот же GameObject, поэтому `Corpse.CreateCorpseInventory` через `GetComponent` подхватывает тот же `ChestInventory` и меняет только `saveKey` (`TamingCorpse_*` → `CreatureCorpse_*`). Предметы и прочность сохраняются, подписка `ChestUI.RefreshUI` жива. В `CreatureDeath.CreateCorpse` инвентарь передаётся **явно** (`corpse.SetInventory(...)`) **до** `RemoveAliveComponentsFromCreatureCorpse`, иначе после `Destroy(CreatureInteractable)` ссылку взять неоткуда.
- **Рассинхрон `_isOpen` / `CurrentSource` устранён (Пункт 11b-7).** Раньше решение о закрытии окна принимал локальный флаг источника (`_isOpen`), который расходился с правдой менеджера (`CurrentSource`) при реентерабельных вызовах или если луч игрока не попадал в цель при нажатии F. Теперь:
  - Источники (`ChestController`, `Corpse`, `CreatureInteractable`) вызывают `ChestUIManager.Instance?.Close()` безусловно, без проверки `_isOpen`.
  - `OnInventoryOpened/Closed` сделаны идемпотентными (проверка флага перед анимацией) — это убирает лишние триггеры при гонках состояний.
  - Кнопка «Закрыть» в UI вызывает `PanelsUIController.CloseAllPanels()`, которая теперь уведомляет менеджер через защищённый от рекурсии вызов `ChestUIManager.Close()`.
  - Нажатие F (`HandleTargetInventory`) закрывает окно немедленно, без поиска цели под прицелом и без воспроизведения анимации открытия игрока.
  - `OpenPlayerInventory` сам выставляет `_isInventoryOpened = true` (ранее полагался на внешний вызов `PanelMode`).
  - `PanelMode` больше не трогает `_isInventoryOpened` (чтобы не ломать состояние при открытии радиального меню).
  - Подписки на события инвентаря в `OpenPlayerInventory`/`OpenOtherInventory` стали идемпотентными (`-=` перед `+=`).
- **Закрытие окна при смерти существа:** `CloseForDestroyedSource(_creature.Interactable)`, а не `CurrentSource == _creature`. `Creature` **не** реализует `IInventorySource` — источником инвентаря существа всегда выступает `CreatureInteractable`, поэтому сравнение с `Creature` не срабатывало никогда. Тот же класс ошибки — в `InventoryManager.MoveAllToChest` (см. `04-todo-bugs.md`).
- **Окно при смерти закрывается осознанно** (решение по 11b-2): не «ретаргет» источника, а закрыть + переиспользовать инвентарь; игрок открывает труп заново по F. Причина отказа от `RetargetSource`: ретаргет посреди drag&drop ломает `GetSlot`, а труп — тот же GameObject, так что копировать предметы незачем (при копировании теряется прочность — так уже происходит в `Corpse.CreateLootBag`).
- **Размеры существа/трупа (Пункт 11b-1):** только `GameSettings.creatureInventorySize` / `corpseInventorySize` (оба 100) + прокси `SessionMode.CreatureInventorySize` / `CorpseInventorySize`. Хардкоды убраны из `CreatureKnockout.KnockOut`, `Corpse.CreateCorpseInventory`, `Corpse.GetInventoryCapacity`. Размер сумки = количество содержимого (пустая не спавнится), сундука — `ChestInventory.size` с префаба. **Размеры игрока НЕ выносились**: `PlayerProgress.INVENTORY_SIZE = 100` (const), хотбар `new InventoryData(10)`, `HotbarUI.HOTBAR_SIZE = 10` — в `GameSettings`/`SessionMode` полей `playerMainInventorySize`/`playerHotbarSize` нет.
- **`SessionMode.IsServer` был `!IsMultiplayer || true`** (тождественно `true` → guard'ы Пунктов 9/10 не работали). Стало `!IsMultiplayer`.
- **`Corpse.CreateCorpseInventory(string corpseName)`** — параметра `invCapacity` **нет**, размер из `SessionMode.CorpseInventorySize`. Реализация get-or-add: если `ChestInventory` уже есть (инвентарь перешёл от живого существа), `Data` не пересоздаётся, меняется только `saveKey`. Есть `SetInventory(ChestInventory)` — для передачи инвентаря существа трупу (11b-3, вариант B).

---

## 3. Игрок

**Файлы:** `Player/*.cs`

**Ключевые инварианты:**

- **`PlayerController._input.look` обнуляется** после `CameraRotation`. Иначе Input System выдаёт то же значение каждый кадр → yaw/pitch накапливаются бесконечно.
- `PlayerController.Start` сбрасывает `_input.look` и `mouseScrollDelta` — Input System при инициализации может выдать гигантскую дельту.
- `IsMounted` → `CharacterController.enabled = false`, физика не толкает игрока в седле. `RidingController.Mount` переприцепляет игрока к `riderAttachPoint` с компенсацией `lossyScale`.
- `PlayerInteraction.OnAttackInteractFinished` берёт контакт через `OverlapBox` по модели оружия / `OverlapSphere` вокруг рук. Вызывается из Animation Event.
- `GetComponents<IInteractable>()` возвращает и **отключённые** MonoBehaviour — обязательно фильтровать по `.enabled`.
- `PlayerAimingSystem.IsCrosshairVisible` — независимо от `IsAiming`. Прицел виден всегда, когда экипировано ranged-оружие (не в Selfie, не в панелях, не в паузе, не на экране смерти).
- `PlayerEquipment` при экипировке лука ищет `ArrowSpawnPoint` в модели и передаёт в `PlayerRangedCombat`.
- **`PlayerController.LocalPlayer` + `AllPlayers`** — `LocalPlayer` выбирается в `Awake` (`player_001` приоритет), `OnDestroy` переизбирает из `AllPlayers` (не сбрасывает в `null`).
- **`PlayerProgress` per-player**: `_playerId`, `_progressByPlayerId`, `GetPlayerProgress`. `LoadData`/`Save` используют **свой** `_playerController` (не `LocalPlayer`) для `PlayerSurvivalSystem`.
- **`PlayerSurvivalSystem.OnPlayerDeathRoutine`** — берёт `_progress.playerController` (свой), `playerId` из `_progress.PlayerId`. `TogglePlayerActive` **не** вызывает `gameObject.SetActive(false)` (иначе корутина смерти умирает) — только `enabled = false` на компонентах + скрывает `VisualCharacter`.
- **`PlayerInputHandler`** — `IsLocalPlayer()` проверка в колбэках (`OnInteractStarted`, `OnFireStarted`, `OnTargetInventoryStarted`, `FireHotbarEvent`) и в `Update`. Болванчик не реагирует.
- **`PlayerInteraction`** — в `Start` при `_playerController != GetComponent<PlayerController>()` → `enabled = false`. Иначе `CheckInventoryTargetDistance` болванчика закрывает чужие панели.
- **`AnimationEvents`** — в `Start` берёт `GetComponentInParent<PlayerController>()` (**свой**), не `LocalPlayer`. Иначе Animation Events болванчика проксируют в `LocalPlayer` → двойное срабатывание (`Open` + `Close`).
- **`PlayerController.Attack`** — ранний выход `if (this != LocalPlayer) return;`.
- **`CreatureCombat.DealDamageToTarget`** — бьёт `_wildTargetTransform` (если игрок), fallback на `LocalPlayer`.

**Ловушки:**

- `PlayerInputHandler` обрабатывает `Cancel` (Esc), `Hotbar1..0`, `Interact` (E), `TargetInventory` (F), `Attack` (ЛКМ), `RightClick` (ПКМ) через события. Хотбар — через `OnHotbarSlotPressed` с удержанием.
- При открытии панели `E` в инвентаре **не должна** уходить в мир — `PlayerInteraction.HandleInteractStarted/Ended` проверяет `PanelsUIController.IsInventoryOpened()`.
- Болванчик (`player_002`) — «живой», но не управляется: `PlayerInput.enabled = false`, `PlayerInteraction.enabled = false`, `AnimationEvents.enabled = false`. Статы тикают (`PlayerSurvivalSystem` свой).
- Если у болванчика `_health <= 0` (форс-смерть через инспектор) — `OnPlayerDeathRoutine` создаёт труп **ему** (свой `_progress.playerController`), но `OnPlayerDied` — экран смерти **только у LocalPlayer** (по дизайну).

---

## 4. Трупы

**Файлы:** `Corpses/*.cs`

**Инварианты:**

- **Один префаб = живой + труп.** `Corpse.enabled = false` у живого, `= true` у мёртвого.
- `Corpse.OnDestroy` → только `ForgetCorpse(instanceId)` (in-memory). **Файл не трогает.**
- Файл удаляется **только** через `UnregisterCorpse(instanceId)` — при harvest/despawn.
- При смерти существа `SetLayerRecursively(Corpse)` — иначе `EntityInfoPanel` найдёт труп как живого.
- `CorpseManager.RemoveAliveComponentsFromCreatureCorpse` выставляет `Creature.Health = 0` — для `HealthMaterialBlender`. Также **удаляет** (Destroy) все живые компоненты (`CreatureCombat`, `CreatureDeath`, `CreatureKnockout`, `CreatureTaming`, `CreatureCommands`, `CreatureAudio`, `CreatureWildAI`, `CreatureTamedAI`, `CreatureRiding`), чтобы они не мешали трупу.
- `Corpse.ActivateRagdoll` перед `isKinematic = false` сбрасывает позы в T-позу (`ResetPosesToInitial` + `Physics.SyncTransforms`).
- **E на трупе существа**: `CreatureInteractable` может оставаться `enabled` на трупе (не удаляется в `RemoveAliveComponentsFromCreatureCorpse` по историческим причинам). `PlayerInteraction.PickPrimaryInteractTarget()` всегда отдаёт приоритет `Corpse` над `RadialMenu`/`CreatureInteractable`, иначе `OnInteractFinished` вызовет не тот `IInteractable` и drag не стартует.

**Ловушки:**

- **`Corpse` бывает двух типов:** «существо» (добавляется через `Creature.Awake`) и «ручной» (например, для трупа игрока). Для ручного типа в инспекторе есть блок `[Header("Заполнять если компонент добавлен вручную")]` — поля `dragRigidbody`, `centerBone`, `interactionCollider`, `interactionAnchor`, `breakEffect`. Они **не используются**, если `_creature != null` (ссылки берутся из `Creature`).
- В `Corpse.Awake` при наличии `Creature` поля берутся из `_creature.CorpseDragRigidbody`, `_creature.InteractionCollider`, `_creature.DamageEffect`. Поля `centerBone` и `interactionAnchor` сейчас **не используются** (закомментированы).
- При загрузке из сейва **слой не сохраняется** — `SpawnCorpseFromData` выставляет `Corpse` вручную.
- `IsQuitting` **удалён** (был утечкой состояния между сценами).

---

## 5. Сумки (LootBag)

**Файлы:** `Loot/LootBag*.cs`

**Инварианты:**

- `LootBag.OnDestroy` → только `ForgetLootBag(instanceId)`. **Файл не трогает.**
- Удаление файла — через `UnregisterLootBag` (в `ForceDespawn`).
- `ForceDespawn` вызывается при: истечении `_bagDisappearTime`, опустошении инвентаря.
- `LootBagManager.CreateLootBagFromItems` — единая точка создания сумки из списка предметов.
- `ownerPlayerId` — из `_progress.PlayerId` (не хардкод `"player_001"`).
- **`LootBag` не деспавнится во время drag&drop.** `OnInventoryChanged`/`DespawnAfterTime` при пустом инвентаре проверяют `IsDragInProgressFromThisBag()` и ставят `_despawnPending`; добивает `Update`, когда драг завершён. Иначе `Destroy` внутри `OnBeginDrag` → `EndDrag` не приходит → иконка зависает, предмет теряется.
- **`ChestUI.RefreshUI` не закрывает окно и не сохраняет.** Закрытие — только через `ChestUIManager`, сохранение — на уровне мутаций.
- **`InventorySlotUI.GetOriginalSlot`** берёт **свой** `chestUI` (сохранённый в `_dragSourceChestUI` на `OnBeginDrag`), не `ChestUI.Instance`.

---

## 6. Приручение (Taming)

**Файлы:** `Creatures/Components/CreatureTaming.cs`, `Creatures/Taming/*.cs`

**Инварианты:**

- `TamingManager` — сценовый, `DontDestroyOnLoad` убран.
- Папка `persistentDataPath/Taming/`, файлы `taming_{guid}.save`.
- `saveKey` инвентаря нокаута — **`TamingCorpse_{instanceId}`** (единый префикс, чтобы `IsCorpseInventory` его распознавал).
- `TamingInstanceId` создаётся **до** `ChestInventory` — иначе `saveKey` плавает.
- `OnApplicationQuit/Pause/Focus` → `SaveAll()`.
- Периодическое сохранение — раз в 10 сек из `CreatureTaming.Tick` (при `knockedOut || tamed`).
- `LoadAllTamingCreaturesAsync` пересчитывает `torpor` и `food` по `elapsed = GameTime.ElapsedSeconds(savedAt, Now)`. Если нокаутнутый и `torpor <= 0` — файл удаляется, существо не спавнится.
- При смерти — `UnregisterCreature` (удаляет файл) + `Destroy(ChestInventory)`.
- `TamingFromLoad` / `KnockOutFromLoad` — восстанавливают состояние без регистрации.

**Ловушки:**

- `CreatureCombat.DealDamageToTarget` должен вызывать `target.NotifyAttackedBy(_creature)` **на цели**, а не на себе.
- `TamingManager.SpawnFromData` использует `creature.Interactable` сразу после `Instantiate`. Поэтому `Creature.Awake` **создаёт подсистемы** (`AddComponent`), а `Creature.Start` (корутина) **грузит `_data`** и статы — после `GameAssets`. `TamingManager` не ждёт `Start`.

---

## 7. Радиальное меню

**Файлы:** `UI/RadialMenuUI/*.cs`, `Interactables/RadialMenu.cs`

**Инварианты:**

- `RadialMenuEntry.children` — `[SerializeReference]` (иначе warning про serialization depth).
- `MAX_DEPTH = 3` (корень + 2 подменю).
- `[Назад]` добавляется автоматически на уровнях > 0.
- Radio → `SetRadioValue` + автовозврат на уровень выше.
- Action → `ExecuteAction` + `Rebuild` (обновить dynamic labels) + `CloseRadialMenu(setPanelMode = actionId == "open_inventory")`.
- `RadialMenu.ExecuteAction` делегирует в `Creature` / `Corpse` / `Structure` / `Chest`.
- `RadialMenuCanvas.sortingOrder = 1`, `HUDCanvas.sortingOrder = 0` — иначе HUD перехватывает raycast.
- `Panel.Image.RaycastTarget = false` для декоративных фонов.

**Ловушки:**

- При закрытии меню → `_input.ForceResetInteract()`. Иначе «зажатая E» продолжает дёргать `OnInteractTriggered` → `UseSelectedSlot` в новом UI.
- Флаг `_interactWasForceReset` защищает от повторного `OnInteractCanceled` при физическом отпускании E.

---

## 8. Боевка существ (CreatureCombat) и Статы

**Файлы:** `Creatures/Components/CreatureCombat.cs`, `Creatures/Creature.cs`, `Creatures/CreatureData.cs`, `Creatures/CreatureGlobalConfig.cs`, `UI/DamageNumber*.cs`

**Архитектура данных:**

- **`CreatureData`** (SO) — уникальные данные вида. Разбит на блоки:
  - `BaseStats` (здоровье, стамина, макс. скорость, макс. урон и т.д.).
  - `CombatProps` (радиус агрессии, дальность, кулдаун).
  - `RiddenProps` (кулдаун атаки верхом).
  - `tamable`, `tamableKO`, `tamablePassive` — флаги приручения.
  - `impactType` — тип звука удара (Flesh, Metal, Wood, ...). **Единственный источник правды** для звука удара (и по живому, и по трупу).
  - `damageEffect`, звуки (footstep, attack, takeDamage, death).
- **`CreatureGlobalConfig`** (SO, один на игру) — общие настройки: наркотики, разрешения на добычу инструментами, радиусы блуждания и т.д. Ссылка в `GameAssets`.
- **`Creature.cs`** — геттеры вычисляют финальные статы (например, `RideSpeed` = `maxSpeed * 3`, `TamedAttackDamage` = `maxDamage * 10`). Это задел на прокачку уровней.
- **Дублирующие поля удалены.** `Creature` больше не хранит `tamable`, `tamableKO`, `tamablePassive`, `damageEffect`. Вместо них — свойства: `Tamable => _data != null && _data.tamable`, `DamageEffect => _data?.damageEffect` и т.д.

**Ключевые инварианты:**

- **Атрибуция урона (`CombatMember`)**: Enum `Player`, `Wild`, `Tamed`, `Mounted`, `OtherPlayer`, `OtherTamed` передается в `TakeDamage` и `DamageNumberPool` для определения цвета цифры.
  - Свой (Игрок, Прирученный, Верхом) по врагу = **Зеленый**.
  - Дикий по своему (Игроку/Прирученному) = **Желтый**.
  - Дикий по дикому = **урон не отображается** (скрыт в `DamageNumberPool`).
- **Атака верхом**: В `DealDamageToTarget` проверяется `if (_creature.tamed && _creature.Riding.IsRidden)`. Если да — используется `OverlapBox` перед мордой и передается `CombatMember.Mounted`.
- **Поиск целей (Targeting)**: В `FindWildTarget`, `FindNearestEnemy`, `FindEnemyNearPlayer` **обязательно** используется `hit.GetComponentInParent<Creature>()`.
  - _Ловушка:_ `OverlapSphere` часто задевает коллайдеры костей (головы, ног). `GetComponent<Creature>()` вернет `null`, и ИИ проигнорирует цель.
- **Ленивая инициализация `CreatureGlobalConfig`**: В `Creature.cs` свойство `Config` пытается получить `GameAssets.Instance.CreatureGlobalConfig` при первом обращении. Это защищает от `NullReferenceException`, если существо заспавнилось раньше, чем `GameAssets` (порядок `Awake` не гарантирован).
- **Множитель зоны урона**: `hitCollider.GetComponent<CreatureHitZone>()?.damageMultiplier ?? 1f`.
- **Память об атакующем**: `LastAttacker` живет 15 сек (`ATTACKER_MEMORY_DURATION`), потом `null`.
- **Звук удара (impactType)**: `CreatureInteractable.GetImpactType()` и `Corpse.GetImpactType()` читают из `_creature.Data.impactType`. В `PlayerInteraction.OnAttackInteractFinished` провайдер ищется на `Creature` (а не на `Corpse`), чтобы избежать перехвата звука трупом.
- **`CreatureCombat.DealDamageToTarget`** — если `_isAttackingPlayer` и `_wildTargetTransform != null` → бьёт `PlayerSurvivalSystem` на этом трансформе. Fallback на `LocalPlayer` — если `_wildTargetTransform == null` (сингл).
- **`Creature.playerProgress` / `survivalSystem`** — **ленивые свойства** (не поля). `Creature.Awake` не зависит от `LocalPlayer`.

---

## 8.1. Создание существа

**Файлы:** `Creatures/Creature.cs` (инструкция в комментарии в начале файла), `Creatures/CreatureData.cs`.

**На префабе (вручную):**

- `Animator` (Controller + Avatar)
- `NavMeshAgent`
- `Creature` (с полями: `creatureId`, `CorpseDragRigidbody`, `InteractionCollider`, `CreatureRidingRiderAttachPoint`, `RagdollControllerRagdollSettings`)

**Автодобавляемые (в `Creature.Awake`):**

- `CreatureCombat`, `CreatureDeath`, `CreatureKnockout`, `CreatureTaming`, `CreatureCommands`, `CreatureAudio`, `CreatureWildAI`, `CreatureTamedAI`, `CreatureRiding`, `CreatureInteractable`
- `RagdollController`, `HealthMaterialBlender`
- `Corpse` (disabled), `RadialMenu` (disabled)

**Загружается в `Creature.Start` (корутина):**

- Ждёт `GameAssets.Instance` (до 5 сек).
- `_creatureDatabase`, `_config`, `_data` (по `creatureId`).
- `_audio.Initialize(_data)`.
- Статы: `maxHealth`, `health`, `maxStamina`, `stamina`, `maxFood`, `food`.

**Данные (в `CreatureData`):**

- Все статы, лут, звуки, эффекты, `impactType`, `tamable` и т.д.

**Animation Events (на клипах):**

- Атака: `DealDamageToTarget()`, `SoundOnAttack(AnimationEvent)`
- Урон: `SoundOnTakeDamage(AnimationEvent)`
- Смерть: `SoundOnDeath(AnimationEvent)`
- Шаги: `SoundOnFootstep(AnimationEvent)`

**Ловушки:**

- `RagdollParts` заполняется в `Creature.RagdollControllerRagdollSettings` (а не в отдельном компоненте `RagdollController`).
- `CreatureDatabase` берётся из `GameAssets.CreatureDatabase` (поле `creatureDatabase` в `Creature` удалено).
- `InteractionCollider` в `Creature` и `CreatureInteractable._interactionCollider` — это **два разных поля**. В `Creature.Awake` после `AddComponent<CreatureInteractable>()` нужно передать ссылку (публичный сеттер или `Initialize`).
- Animation Events ищут методы **на GameObject**, поэтому прокси-методы `SoundOn*` и `DealDamageToTarget` живут в `Creature`, а не в `CreatureAudio`/`CreatureCombat`.
- `Creature.Update` — ранний выход `if (_data == null || _taming == null) return;` (Start ещё не отработал).

---

## 9. Оседлание (Riding)

**Файлы:** `Creatures/Components/CreatureRiding.cs`, `Player/RidingController.cs`

**Инварианты:**

- `CreatureRiding.Mount` → `Agent.updateRotation = false` (иначе A/D крутят существо).
- `RidingController.Mount` переприцепляет игрока к `riderAttachPoint` с компенсацией `lossyScale` (иначе scale дино ломает игрока).
- `TickRidden` — прямое управление `Agent.velocity`, не `SetDestination`.
- `ForceDismount` при: `CreatureKnockout`, `CreatureDeath`, `PlayerSurvivalSystem.OnPlayerDeath`, `OnApplicationQuit/Pause/Focus/Destroy` у `RidingController`.
- В Selfie `look = Vector2.zero` — иначе камера крутит существо.

**Ловушки:**

- `E` работает **без наведения на цель**, если `IsMounted` или `_currentlyDraggingCorpse`.

---

## 10. Инфо-панель существ

**Файлы:** `UI/EntityInfoPanel*.cs`

**Инварианты:**

- Raycast из **центра экрана** (`ViewportPointToRay(0.5, 0.5)`), не из курсора.
- `_holdTime = 0.2` (задержка перед показом), `_lingerTime = 1–2` (держится после ухода).
- Игнорирует мёртвых и не-нокаутнутых трупов (`!IsAlive && !knockedOut`).
- Мгновенно переключается на новую цель.

---

## 11. Уведомления (top-note + звуки)

**Файлы:** `UI/Notifications/*.cs`

**Инварианты:**

- `NotificationType`: `None`, `LevelUp`, `TameComplete`.
- `NotificationSoundConfig` — ScriptableObject, ссылка в `GameAssets`.
- `_uiAudioSource` создаётся в `Awake`, если не назначен (2D, `spatialBlend = 0`).
- Если тип не найден — молчание + warning в редакторе (`#if UNITY_EDITOR`).

---

## 12. Время (GameTime) и сохранения

**Файлы:** `Core/GameTime*.cs`

**Инварианты:**

- `GameTime.Now` — SinglePlayer: накопленное игровое время. Multiplayer: Unix timestamp UTC.
- `GameTimeUpdater` тикает только при `timeScale > 0` и `Application.isFocused`.
- **Все системы сохранений используют `savedAtTime` вместо `creationTimeUtc`.** Трупы, сумки, прирученные.
- `GameTime.Save()` вызывается раз в 30 сек + на pause/focus/quit.
- `PlayerProgress` — файл `Player_{playerId}.save`. `_progressByPlayerId` — реестр, `GetPlayerProgress(playerId)` — доступ.

---

## 13. Строительство

**Файлы:** `Player/PlayerBuildMode.cs`, `Core/WorldManager.cs`, `Structures/*.cs`

**Инварианты:**

- `WorldManager.RegisterStructure(placed, itemId, parentId = null)` — запись в чанк + `StructureIdentity`.
- Фундамент: два клика (поставить → повернуть мышью → поставить).
- Стены/потолки/двери: один клик по снапу.
- `_previewInstance` — временный объект, все коллайдеры и `SnapPoint` удаляются.
- `_baseObject` — структура, к которой крепимся (для `StructureAttachment`).

**Ловушки:**

- Тэги структур (`Foundation`, `Wall`, ...) должны быть в Tag Manager.
- `ClearExistingStructures` удаляет всё по тегам при загрузке мира.

## 14. Сетевая готовность

→ Вынесено в отдельную папку: `network/`. Точка входа — `network/00-network-overview.md`.
Там: стратегия, метод аудита, глоссарий, аудиты по системам, чеклист «переделать до сети».
