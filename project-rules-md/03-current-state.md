# 03. Current State — что работает и как устроено

> **Карта архитектуры и инвариантов.** Не пересказ кода — только то, что НЕ очевидно из файлов.
> Обновляется после каждого закрытого пункта.

## 0. Архитектура менеджеров

**Четыре уровня жизни:**

| Уровень | Кто | Где | DontDestroyOnLoad |
| --- | --- | --- | --- |
| **Глобальные (компоненты)** | `GameAssets`, `LoadingScreenManager`, `AudioManager`, `LanguageManager` | `[GameAssets]` — есть в обеих сценах | ✅ сам объект |
| **Глобальные (дочерние GO)** | `InventoryEventsHub`, `GameController`, `GameTimeUpdater` | создаются `GameAssets.CreateChildManager<T>()` в `Awake` | ✅ через родителя |

| **Сценовые (мир)** | `CorpseManager`, `LootBagManager`, `TamingManager`, `WorldManager` | `WorldManagers` (GameWorld), `AddComponent` из `WorldBootstrap` | ❌ |

| **Сценовые (UI)** | `HUDManager`, `UIManager`, `PauseManager`, `DeathScreenManager`, `NotificationManager`, `TooltipManager`, `ContextMenuManager`, `CharacterPreviewManager` [off], `CombatAudioManager`, `ArrowPool`, `AimUI`, `EntityInfoPanelManager`, `DamageNumberPool`, `ChestUIManager` — на `GameManagers`; `PanelsUIController`, `RadialMenuController` — на `PanelsController` | GameWorld | ❌ |

| **Per-player (UI)** | `InventoryView` | создаётся `InventoryManager` из префаба (внутри DDOL-игрока) | ✅ через `DontDestroyOnLoad(_view.gameObject)` 

**Инварианты:**
- **`InventoryView` — префаб, создаётся `InventoryManager` только для `LocalPlayer`.** Живёт в `DontDestroyOnLoad`, чтобы переживать загрузку сцены (`MainMenu` → `GameWorld`). При создании сравнение идёт по компонентам: `PlayerController == PlayerController.LocalPlayer` (сравнение `this == LocalPlayer` ошибочно — это разные типы компонентов).
- **`CharacterPreviewManager` переехал внутрь префаба `InventoryView`.** Больше не висит на игроке. Использует отдельный URP Renderer с Alpha Processing для прозрачного фона при сохранении постобработки. `ItemUsageRouter` остался на игроке.
- **`PanelsUIController` не управляет панелями напрямую.** Все вызовы показа/скрытия идут через `_inventoryManager.View` (`ShowPlayerInventory`, `ShowOtherInventory`, `HideAllPanels`). Прямых `[SerializeField]` на `InventoryPanel`, `TopButtons`, кнопки и т.д. больше нет.
- `[GameAssets]` есть в обеих сценах; повторный экземпляр делает `Destroy(gameObject)` целиком (вместе с Loading/Audio/Language). `Instance` сбрасывается в `OnDestroy` только при `_isPrimary`.
- `LoadingScreenManager` / `AudioManager` / `LanguageManager` — компоненты на объекте, кодом не создаются (иначе дубли). Дочерним менеджерам `DontDestroyOnLoad` не вызывается.
- `GameAssets` — единая точка доступа к SO-базам, префабам и UI-ссылкам; пустые ссылки логируются в `ValidateReferences()`.
- `GameController.Initialize(GameSettings)` → `SessionMode.Initialize(settings)`; сейв игрока в `OnApplicationQuit`; `QuitGame()` гасит и Editor.
- `GameTime.Initialize()` вызывается сразу после создания `GameTimeUpdater`.
- `SessionMode` (static) — источник правды по режиму: `IsMultiplayer`, `IsServer` (`!IsMultiplayer || NetworkManager.Singleton.IsServer`), `ShouldPauseTimeScale`, `DeathScreenFreezesWorld`, `SingleplayerPauseTimeScale`, времена жизни трупов/сумок/стрел, размеры инвентарей существ/трупов, параметры пула стрел.
- `WorldBootstrap` — синглтон на `WorldManagers`, не DDOL. В `Awake` только `Instance`; менеджеры создаются в `Start`-корутине, т.к. порядок `Awake` между объектами не гарантирован. Настройки чанков (`_chunkSize`, `_loadRadiusInChunks`, `_saveInterval`) сериализуются на нём.
- `PlayerController` регистрируется в `PlayerProgress` в `Awake`, дерегистрируется в `OnDestroy`. `LocalPlayer` выбирается в `Awake` (приоритет `player_001`), в `OnDestroy` переизбирается из `AllPlayers`.
- `PlayerProgress` — per-player: `PlayerId` (`_playerId = "player_001"`), реестр `_progressByPlayerId`, `GetPlayerProgress(playerId)`, файл `Player_{playerId}.save`.
- `PlayerSurvivalSystem` — на игроке, в `Start()` берёт `PlayerProgress.GetLoadedSaveData()`.
- `InventoryEventsHub` — глобальный хаб на `[GameAssets]`: `Instance` + `Notify(kind)`. UI подписываются **только** на него, не на `InventoryData.OnInventoryChanged` напрямую.
- Сеть (задел NGO): `NetworkStarter` в MainMenu (`NetworkManager`, `UnityTransport`, `MainMenuNetwork`). Хост — `StartHost()`, при успехе `NetworkManager.SceneManager.LoadScene("GameWorld", Single)`; клиент — только `StartClient()`, сцену получает от хоста. Обычный `SceneManager.LoadScene` для сетевой игры не используется.

**Bootstrap-порядок загрузки GameWorld:**

1. `WorldBootstrap.Awake` — только `Instance`.
2. `Start` → корутина: ожидание `GameAssets.Instance` (таймаут 5 с → LogError + выход).
3. `CreateWorldManagers()` — `AddComponent` + `Initialize` × 4 (`WorldManager` получает настройки чанков).
4. Ожидание `PlayerController.LocalPlayer`, затем `yield return null` (чтобы отработал его `Start`).
5. Позиция игрока (fallback `(140, 10, 1)`) → `RegisterTask` × 4: трупы → сумки → прирученные → мир (`LoadWorldAsync(playerPos)`).
6. `yield return null` → `StartLoading()`.

## 1. ScriptableObject базы и конфиги

Все ссылки на базы/конфиги — в `[GameAssets]` (кроме `PlayerMovementSettings` — на игроке).

| Ассет | Содержимое / API |
| --- | --- |
| `GameSettings` (`Core`) | `corpseLifetime`, `lootBagLifetime`, `creatureInventorySize` (100), `corpseInventorySize` (100), `isMultiplayer`, `singleplayerPauseTimeScale` [0..1], `deathScreenFreezesWorld` (false), `arrowLifetime` (300), `arrowPickupDelay` (1), `arrowPoolPrewarm` (20) |
| `ItemDatabase` (`Items`) | `allItems[]`, `ItemLookup` — lazy Dictionary по `item.Id`, дубликат ID → LogError |
| `RecipeDatabase` (`Crafting`) | `AllRecipes`, `GetRecipeByName(name)` — ключ = **имя ассета** `Recipe.name`; `GetRecipeForItem(item)` — ключ = `recipe.craftedItem`. Оба словаря строятся в `EnsureInitialized()` |
| `CreatureDatabase` (`Creatures`) | `Lookup` (lazy, по `creatureId`), `GetCreature(id)`, `HasCreature(id)`, `AllCreatures`. Пустая запись → warning, пустой/дублирующийся `creatureId` → LogError и пропуск |
| `CreatureData` (`Creatures`) | Данные вида: `creatureId`, `displayName`, `icon`, `prefab`, `behaviorType` (Passive/Aggressive/Skittish/Territorial); блоки `baseStats`, `combatProps`, `riddenProps`; приручение (`tamable`, `tamableKO`, `tamablePassive`, `tamingFoodPreferences[] {food, progressAmount}`, `torporRecoveryRate`, `foodDrainRateKnockedOut`/`Tamed`, `foodEatThresholdPercent`, `starvationDamagePerSecond`); лут (`inventoryLootTable`, `harvestDrops`, `maxHarvestHits`); звуки + `damageEffect` + `impactType`; флаги `canBePickedUp`, `canBeRidden` |
| `CreatureGlobalConfig` (`Creatures`) | Один на игру: `narcoticItem`, `narcoticTorporAmount`; разрешения добычи (`allowFists/Axe/Pickaxe/Sword/Sickle`); блуждание диких (`wanderRange`, `min/maxWanderDelay`); радиусы прирученных (`tamedFleeDistance`, `tamedFleeMaxThreatDistance`, `tamedNeutralChaseRadius`, `tamedAttackOwnerRadius`) |
| `NotificationSoundConfig` (`UI.Notifications`) | `entries[] {type, clip, volume}`, `TryGet(type, out clip, out volume)` — false, если тип не найден или clip пустой |
| `RadialMenuGlobalConfig` (`UI.RadialMenuUI`) | Набор `RadialMenuConfig`: `tamedMenu`, `knockedOutMenu`, `corpseMenu`, `structureMenu`, `chestMenu` |
| `RadialMenuConfig` (`UI.RadialMenuUI`) | `titleOverride` (пусто → имя из контекста), `rootEntries[]` |
| `PlayerMovementSettings` (`Player.Data`) | Все настройки движения: земля (ходьба/спринт/сглаживание), прыжок и гравитация, лестница, плавание и погружение (скорости, углы камеры), Ground/Water LayerMask, клампы камеры, высота коллайдера лёжа, звуки шагов/приземления |

**JSON в Resources:**

- `LevelTable.json` — XP и очки энграмм по уровням.
- `Configs/StatConfig.json` — статы игрока (base, rate, отображение).

**Инварианты:**

- Все базы — **ассеты ScriptableObject**, не MonoBehaviour; `DontDestroyOnLoad` им не нужен.
- Кэши (`ItemLookup`, словари рецептов, `CreatureDatabase.Lookup`) строятся лениво при первом обращении. Сброс кэша в `#if UNITY_EDITOR OnValidate()` есть **только** у `CreatureDatabase` — после правки списка предметов/рецептов в рантайме кэш не обновится.
- Размеры инвентарей существа/трупа берутся только из `GameSettings` через прокси `SessionMode.CreatureInventorySize` / `CorpseInventorySize`. Размеров инвентаря игрока в `GameSettings` нет.


## 2. Инвентарь и ChestUI

**Файлы:** `InventorySystem/*.cs`, `Core/InventoryEventsHub.cs`, `Interactables/IInteractable.cs`, `UI/PanelsUIController.cs`

**Роли:** `InventoryData` — чистая модель слотов; `ChestInventory` — MonoBehaviour-обёртка с сейвом на диск; `InventoryManager` — логика игрока (на игроке); `ChestUI` — визуал чужого инвентаря; `ChestUIManager` — состояние «что открыто» и единственная точка Open/Close; `PanelsUIController` — Canvas'ы, курсор, PanelMode, кнопки; `InventoryEventsHub` — глобальная шина событий для UI.
- **`InventoryManager`** — логика игрока (на игроке). Создаёт `InventoryView` для `LocalPlayer`, хранит ссылку в `View`. Ленивые геттеры компонентов.
- **`InventoryView`** — визуал всего инвентаря (префаб). Содержит левую колонку (слоты/крафт), центральную (статы), правую (превью или чужой инвентарь), верхние кнопки, энграммы и хотбар. Управляет кнопками и панелями.
- **`ChestUI`** — визуал чужого инвентаря. Находится внутри `InventoryView`. `ChestUIManager` получает его через `_inventoryManager.View.ChestUI`.
- **`ChestUIManager`** — состояние «что открыто» и единственная точка Open/Close. Прямой ссылки на `ChestUI` больше не хранит.

### Открытие/закрытие

- **`ChestUIManager` — единственная легальная точка Open/Close/Toggle.** `ChestUI.OpenWith` / `ChestUI.Close` напрямую не вызывать.
- `CurrentSource` — единственный источник правды «какой инвентарь открыт **у LocalPlayer**». Один менеджер на процесс = один клиент, реестр по игрокам не нужен. Данные контейнера общие, UI у каждого свой.
- `IsOpened` = `IsSourceAlive(CurrentSource)` (учитывает Unity-уничтоженный объект), а не `!= null`.
- Сравнение источников — только `ReferenceEquals` (`IsSameSource`). По `saveKey` сравнивать нельзя: у сумок он совпадает (`"LootBox"`). Живость — через приведение к `UnityEngine.Object` (`IsSourceAlive`).
- `Open` / `Close` / `Toggle` требуют `LocalPlayer != null` (`CanLocalPlayerOperate`, иначе warning + пропуск). Повторное открытие того же источника — no-op; toggle живёт только в `Toggle()`.
- Две разные операции закрытия:
  - `Close()` — «закрыть у меня» (Esc, клавиша, дистанция, кнопка UI).
  - `CloseForDestroyedSource(source)` — «источник исчез из мира»; **не** проверяет LocalPlayer, работает при смерти/респавне. Вызывается из `ChestController.OnDestroy`, `LootBag.OnDestroy`/`ForceDespawn`, `Corpse.OnDestroy`, `CreatureInteractable.OnDestroy`, `Structure.Die`/`OnDestroy`. `ForceCloseIfSource` — обёртка совместимости.
- `CloseInternal` сбрасывает `CurrentSource` **до** любых внешних вызовов (`OnInventoryClosed` → `ChestUI.Close` → `PanelsUIController.CloseAllPanels`), иначе рекурсия.
- Источники не решают, закрывать ли окно, по своему флагу `_isOpen` — зовут менеджер безусловно. `OnInventoryOpened/Closed` идемпотентны (проверка флага перед анимацией).
- Порядок в `Open`: `OpenWith` → `CurrentSource = source` → `source.OnInventoryOpened()` → `PanelsUIController.OpenOtherInventory()`.
- **Источник инвентаря существа — `CreatureInteractable`, не `Creature`.** При смерти закрывать `CloseForDestroyedSource(_creature.Interactable)`.
- Смерть существа: окно закрывается осознанно, ретаргета источника нет. Труп — тот же GameObject, инвентарь переиспользуется; игрок открывает его заново по F.

### Панели (`PanelsUIController`)

- Флаг `_isInventoryOpened` выставляют **только** `OpenPlayerInventory` / `OpenOtherInventory` / `CloseInventoryPanel`. `PanelMode(on)` трогает лишь `LockCamera` и курсор — он общий с радиальным меню.
- `CloseAllPanels` защищён флагом `_isClosingAllPanels` и вызывает `ChestUIManager.Close()` → `CloseInventoryPanel` → `CloseEngramsPanel` → `PanelMode(false)`. `ToggleInventory` при закрытии зовёт только `CloseAllPanels`.
- `CloseChestPanel` только просит менеджер закрыть; отписки `OnInteractTriggered` / `OnInteractStopPressed` делает `CloseInventoryPanel`.
- `OpenPlayerInventory` / `OpenOtherInventory` не открываются, пока `InventoryManager == null` (иначе `StatUI` включится до `InitializeStatRows`). Подписки идемпотентны (`-=` перед `+=`).
- `OtherInventoryDropButton.interactable = false`, если источник — `ChestController` (из сундука «выбросить всё» нельзя).
- `_inventoryManager` и `_input` — ленивые свойства от `LocalPlayer`, не поля из `Start`.
- **`CloseAllPanels` не вызывает `CloseEngramsPanel`.** В новой архитектуре `CloseEngramsPanel` — это `View.ShowInventoryPanel()`, который *включает* панель обратно. `HideAllPanels` (внутри `CloseInventoryPanel`) уже скрывает всё, включая `EngramsPanel` и `TopButtons`.
- **`OpenPlayerInventory` / `OpenOtherInventory`** вызывают `View.ShowPlayerInventory()` / `View.ShowOtherInventory()`. Подписки на ввод (`OnInteractTriggered`, `OnInteractStopPressed`) идемпотентны (`-=` перед `+=`).
- **Хотбар** управляется через `View.SetHotbarVisible(bool)`, а не напрямую через `_hotbarRoot`.

### Данные и модели

- **`InventoryData` / `EngramData` не пересоздаются** при загрузке: `Clear(newSize)` / `Reset()`, чтобы подписки UI не рвались. `Clear(int newSize)` — параметр обязателен (восстанавливает `size`, если сериализация оставила 0).
- `InventoryData` — чистая модель без `Save`; сохранение на уровне `PlayerProgress` / `InventoryManager` / `ChestInventory`.
- Прочность: `-2f` в `AddItemAnywhere` = «взять из Item» (`maxDurability` или `-1`, если прочности нет); `-1f` = прочности нет. `ClearSlot` всегда ставит `-1`.
- `FromSerializable` пропускает загрузку целиком при несовпадении `slots.Length` и `size` (warning). Прочность клампится максимумом, отрицательная у предмета с прочностью → max.
- `TransferAllTo` переносит стак целиком одним вызовом и возвращает `Dictionary<Item,int>` для уведомлений; хотбар не затрагивает.
- Ремонт: `GetRepairMultiplier` = доля утраченной прочности (0 — целый), `GetRepairAmount` = `Ceil(base * multiplier)`, минимум 1. Ресурсы берутся из `mainInventoryData`.
- Размеры: существо/труп — `SessionMode.CreatureInventorySize` / `CorpseInventorySize` (из `GameSettings`, оба 100). Игрок — `PlayerProgress.INVENTORY_SIZE = 100` (const), хотбар — `new InventoryData(10)` и `HotbarUI.HOTBAR_SIZE = 10`; в `GameSettings` этих полей нет.
- Глобальные индексы слотов: хотбар `0–9`, основной инвентарь `10–109` (`GetGlobalSlotIndex` / `GetLocalSlotIndex`). Экипировка сохраняется глобальным индексом, владелец вычисляется по индексу (`<10` → Hotbar).
- `InventoryManager` берёт компоненты игрока ленивыми свойствами (`PlayerController`, `InputHandler`, `Progress`, `Survival`, `Equipment`, `BuildMode`, `ItemUsage`, `ItemUsageRouter`) — порядок Awake/Start не важен. В `Start` ждёт `LocalPlayer`, затем `Progress.RegisterInventoryManager(this)`.
- Строки статов создаются неактивными → `Initialize(Progress, Survival)` → `SetActive(true)`, иначе `StatUI.OnEnable` падает на пустых ссылках. Создаются только у LocalPlayer.
- Выброс: данные стака копируются **до** удаления; сумка создаётся через `LootBagManager.CreateLootBagFromItems` в точке перед игроком (raycast вниз), экипировка снимается до очистки слота.

### `ChestInventory` (сейв контейнера)

- Файл `Chest_{saveKey}.save` в `persistentDataPath`. `Awake` создаёт `Data`, `Load()` — в `Start` после ожидания `GameAssets`.
- `IsCorpseInventory()` — по префиксам `saveKey`: `Corpse_`, `PlayerCorpse_`, `CreatureCorpse_`, `TamingCorpse_`, `LootBag_`. Для них `Save`/`Load` — no-op, а `OnDestroy` удаляет файл, если он был.
- `saveKey == "LootBox"` тоже не пишется на диск.
- На клиенте в мультиплеере `Save` — no-op (`SessionMode.IsMultiplayer && !IsServer`).
- `Initialize(newSize, newSaveKey)` — get-or-clear: `Data` не пересоздаётся (`Clear(size)`), подписки живы.
- `OnDestroy` обычного сундука → `Save()`.

### События UI

- `InventoryEventsHub` (на `[GameAssets]`, DDOL): `Notify(kind)`, `None` игнорируется. UI подписывается **только** на `OnChanged`, не на `InventoryData.OnInventoryChanged`.
- `InventoryChangeKind`: `None`, `MainInventory`, `HotbarInventory`, `Engrams`, `Equipment`, `BuildMode`, `Stats`, `Survival`, `All`.
- `InventoryUI` / `HotbarUI` / `EngramUI` / `CraftingUI` — подписка в `OnEnable`/`Start`, отписка в `OnDisable`/`OnDestroy`, реагируют на свой набор kind.
- `InventoryUI.OnEnable` вызывает `RefreshUI` после подписки — иначе крафт на вкладке «Ремесло» не обновляет скрытый инвентарь.
- `CraftingSlotUI` не подписывается на `InventoryData`, пересоздаётся `CraftingUI.RebuildUI`; `RefreshVisual` каждый раз берёт актуальные `mainInventoryData` / `hotbarInventoryData`.
- Исключение из правила хаба: `ChestUI` подписан на `Data.OnInventoryChanged += RefreshUI` своего контейнера (в `OpenWith`, отписка в `Close`/`OnDestroy`).
- **`InventoryView` сам подписан на `OnProgressChanged`** (`PlayerProgress`) для обновления текстов уровня/опыта. Внешние скрипты (например, `EngramUI`) обновляют текст очков энграмм через метод `SetEngramPoints(int)`, а не через прямое обращение к `TMP_Text`.

### Ловушки

- `IInventorySource : IInventorySource` наследует `IInteractable` и добавляет только `OnInventoryOpened/Closed`. `GetInventory` / `HasInventory` в нём **не дублировать** (CS0108); они уже в `IInteractable`.
- `ReferenceEquals(...)` вместо `==` для интерфейсов — иначе CS0252 и неверное сравнение с Unity-null.
- `ChestUI.Close()` обязан вызвать `SetSlot(null)` для всех слотов, иначе «призраки» после закрытия.
- `ChestUI.RefreshUI` не закрывает окно и не сохраняет на диск: закрытие — только менеджер, сейв — на уровне мутаций (иначе посреди drag пишется «дырявое» состояние).
- `InventorySlotUI.GetOriginalSlot` берёт свой `chestUI`, сохранённый в `_dragSourceChestUI` на `OnBeginDrag`, не `ChestUI.Instance`.
- `Corpse.CreateCorpseInventory(string corpseName)` — без параметра ёмкости; если `ChestInventory` уже есть, меняется только `saveKey`. `SetInventory(...)` вызывается до `RemoveAliveComponentsFromCreatureCorpse`, иначе ссылку на инвентарь взять неоткуда.


## 3. Игрок

**Файлы:** `Player/*.cs` (`PlayerController`, `PlayerProgress`, `PlayerSurvivalSystem`, `PlayerInputHandler`, `PlayerInteraction`, `AnimationEvents`)

### Идентичность и LocalPlayer

- `PlayerController.AllPlayers` (static List) заполняется в `Awake`; `_playerId` — сериализуемое поле, дефолт `"player_001"`.
- **`LocalPlayer` назначается только в `SetPlayerId(playerId, isLocalOwner)`** (вызов из сетевого спавна). В `Awake` выбора нет. Для не-владельца: `PlayerInput`/`PlayerInputHandler` выключаются, `CameraManager.enabled = false`, всем дочерним `CinemachineCamera` ставится `Priority = 0` (иначе его vcam перебивает локальную).
- `OnDestroy`: удаление из `AllPlayers`, `LocalPlayer` переизбирается из списка (не сбрасывается в null), `_progress.UnregisterPlayerController()`.
- `Update` / `LateUpdate` / `Attack` — ранний выход `if (this != LocalPlayer) return;`.
- **Регистрация в прогрессе — в `PlayerController.Start`**: `_progress.RegisterPlayerController(this)` → `ApplyData()` (позиция/поворот + экипировка). В `Awake` только проверка наличия компонента.

### Движение и камера

- Все параметры — в `PlayerMovementSettings` (`settings` на игроке).
- Состояния: `Grounded` (CheckSphere), вода (`OnTriggerEnter/Exit` по `WaterLayers`), лестница (тег `Ladder`). Плавание = голова под водой **или** в воде без опоры. Приоритет движения: лестница → плавание → обычное.
- `CharacterController.center/height` меняются под crouch/crawl/плавание (`ChangeCharacterCollider`).
- **`_input.look` обнуляется в конце `CameraRotation`** — иначе Input System отдаёт то же значение каждый кадр и yaw/pitch копятся бесконечно. В `Start` дополнительно сбрасываются `look` и `mouseScrollDelta` (мусорная дельта при инициализации).
- `CameraRotation` не работает при: потере фокуса, `LockCamera`, Selfie, вращении превью фундамента, активном загрузочном экране. На лестнице yaw ограничен ±90° от тела; верхом тело не поворачивается.
- `LockCamera` в `LateUpdate` замораживает позицию/поворот `CinemachineCameraTarget`.
- `IsMounted`: `CharacterController.enabled = false`, в `Update` только анимация езды; при оседлании yaw камеры берётся от существа.
- Кислород тратится по флагу `IsLossingOxygen()` (OverlapSphere в точке `EyeCenterForCamera`), подводный пост-эффект — по положению камеры.

### Ввод (`PlayerInputHandler`)

- Проверка `IsLocalPlayer()` в колбэках и `Update`; если игрок мёртв — ввод обнуляется и обработчики выходят.
- `OnDisable` **не отключает Actions у не-локального игрока** — иначе смерть болванчика гасит ввод всем.
- События: `OnInteractPressed` / `OnInteractTriggered` (повтор при удержании) / `OnInteractStopPressed`, `OnTargetInventoryPressed`, `OnFireTriggered` / `OnFireEnded`, `OnHotbarSlotPressed(int)`.
- Повторы: fire — задержка 0.4 / интервал 0.1; interact и хотбар — 0.4 / 0.1. Повтор E блокируется при открытом радиальном меню или паузе.
- Хотбар: 10 действий `Hotbar1..Hotbar10`, ищутся по имени в `Awake`; удержание обрабатывается отдельной корутиной на слот.
- `attack` живёт один кадр и только если не открыт UI и курсор не над UI.
- `ForceResetInteract()` — принудительный сброс «зажатой E»; на время синхронного `Invoke` взводится `IsForceReset`, чтобы физическое отпускание E не сработало повторно.
- Прочие входы — через `On*(InputValue)`; для каждого флага есть `Reset*()`.

### Взаимодействие (`PlayerInteraction`)

- Поиск цели: Raycast, затем SphereCast (0.35) из `Head` вперёд на `_playerInteractionRadius`, `QueryTriggerInteraction.Collide`. Корень ищется вверх по иерархии (до 10 уровней) с приоритетом активного `Corpse`, затем живого `Creature`.
- Если на объекте есть активный `Corpse`, `Creature` и `CreatureInteractable` в список целей не добавляются.
- `PickPrimaryInteractTarget()`: сначала активный `Corpse`, затем любой `IInteractable` кроме `RadialMenu`/`CreatureInteractable`, затем fallback. Отключённые MonoBehaviour фильтруются (`GetComponents<IInteractable>()` возвращает и disabled).
- E короткое: верхом — спешиться, при перетаскивании — отпустить труп, иначе оседлать ездовое приручённое существо под прицелом или проиграть `Pickup` (завершение — Animation Event).
- E удержание ≥ `_holdThreshold` (0.5) → радиальное меню. Верхом удержание не начинается.
- F: если инвентарь открыт — `CloseAllPanels` без поиска цели и без анимации; верхом — сразу инвентарь маунта через `CreatureInteractable`; иначе цель с `OpenTargetInventory` + анимация `OpenInventory`.
- Закрытие инвентаря из `OnOpenInventoryFinished` — единая точка: `ChestUIManager.Close()`. Открытие — только `target.Interact(context)`, `OpenOtherInventory` вызывает сам менеджер.
- Дистанция: радиальное меню и открытый инвентарь закрываются при удалении дальше `_radialMenuMaxDistance` (5). Инвентарь — через `ChestUIManager.Close()`.
- Атака (`OnAttackInteractFinished`, из Animation Event): ranged-оружие выходит сразу; контакт — `OverlapBox` по bounds модели инструмента либо `OverlapSphere` вокруг костей рук. Урон живому существу — `CombatMember.Player`. Провайдер звука удара ищется на объекте цели (`IImpactSoundProvider`).
- Попадание: прочность экипированного слота −10, при обнулении — `Unequip` + уведомление; далее `Interact` с `IsAttack = true` для Harvest/Corpse/Structure.
- Перетаскиваемый труп стабилизируется каждый кадр (`StabilizeRagdoll`), атака прерывает перетаскивание.

### Прогресс (`PlayerProgress`)

- Per-player: `_playerId`, static реестр `_progressByPlayerId`, `GetPlayerProgress(playerId)`, файл `Player_{playerId}.save`. Регистрация в реестре происходит в `SetPlayerId` (сетевой спавн), снятие — в `OnDestroy`. Дубликат id в `Awake` — только warning.
- `SetPlayerId` перечитывает сейв из нового файла и рассылает `InventoryChangeKind.All`.
- Контейнеры создаются один раз: `hotbarInventoryData` (10), `mainInventoryData` (`INVENTORY_SIZE = 100`), `engramData`; при перезагрузке — `Clear` / `Reset`, подписки не рвутся.
- `Awake`: `StatConfigManager.Initialize()`, `InitializeLevelTable()` (Resources/LevelTable), `InitializeStats()`, `LoadData()`.
- `Start`-корутина доинициализирует энграммы и инвентарь, если в `Awake` не был готов `GameAssets`, ждёт регистрацию контроллера, затем `ShowLevelUpNote(false)` и `OnPlayerLoaded`.
- `Save` на клиенте в мультиплеере — no-op. Позиция берётся из своего `_playerController`, при его отсутствии — из кэша `LateUpdate`, иначе дефолт `(140, 15, 0)`. Статы выживания и экипировка дописываются через свой контроллер и `inventoryManager`.
- `StatPointsAvailable` вычисляется из накопленного XP относительно текущего уровня; `AllocateStatPoint` имеет cooldown 0.2 сек (`Time.unscaledTime`), повышает уровень, добавляет очки энграмм за пройденный уровень.
- `GetMaxValue`: `base * (1 + statLevel * RATE)`, `RATE = 0.1`; для `Fortitude` значение = уровень стата.
- Энграммы: стоимость берётся из `recipe.engramPointsCost`; доступность пересчитывается по уровню и очкам (`UpdateEngramAvailability`).
- `AddItemToPlayerInventory` сначала кладёт в «предпочтительный» хотбар-слот (`hotbarSlotMap`), остаток — в основной инвентарь; возвращает реально добавленное количество и уведомляет хаб по контейнерам.
- Уведомления хаба: `Stats` — опыт/статы, `Engrams` — доступность, `MainInventory`/`HotbarInventory` — добавление, `All` — загрузка/респавн.

### Выживание (`PlayerSurvivalSystem`)

- Тик — корутина с шагом 0.1 сек (`WaitForSeconds`, зависит от `timeScale`), останавливается при смерти.
- Расход: еда/вода постоянно; стамина пропорционально `CurrentMovementSpeed / MaxMovementSpeed`, иначе восстановление; кислород — по флагу `IsUnderwater` (выставляет `PlayerController`).
- Критическое состояние (кислород/еда/вода/стамина на нуле или torpor на максимуме) → потеря здоровья, иначе реген.
- Максимумы берутся из `PlayerProgress.GetMaxValue`. **`LoadFrom` восстанавливает из сейва только `Weight`**, остальные значения выставляются в максимум, torpor = 0.
- Смерть проверяется в `Update` (работает и при `timeScale = 0`), флаг `_isDead` защищает от повтора; есть ручной триггер `DieManually`.
- `OnPlayerDeathRoutine`: спешивание → снятие экипировки → выход из build mode → `TogglePlayerActive(false)` → создание трупа из `CorpseManager.CorpseBodyPrefab` (ragdoll, инвентарь `"PlayerCorpse"`, копирование предметов, `RadialMenu.enabled`) → регистрация трупа → очистка инвентарей и `Save` → `WaitForSecondsRealtime(_deathScreenDelay = 2.5)` → `OnPlayerDied`.
- `TogglePlayerActive` выключает только `enabled` у компонентов и скрывает `VisualCharacter`; `gameObject.SetActive(false)` не вызывается — иначе корутина смерти умрёт.
- `Respawn`: `ReloadFromFile` → включение компонентов → сброс статов до максимумов → `OnPlayerRespawned` → перезапуск корутины тика.
- События: `OnSurvivalStatsChanged`, `OnPlayerDamaged(float)`, `OnPlayerDied`, `OnPlayerRespawned`.

### Болванчик (не-локальный игрок)

- `PlayerInput` и `PlayerInputHandler` выключены, `AnimationEvents` выключает себя в `Start`, если его `PlayerController != LocalPlayer`.
- Статы тикают (свой `PlayerSurvivalSystem`), при обнулении здоровья создаётся собственный труп; экран смерти показывается только локальному игроку.

### Ловушки

- `AnimationEvents` берёт `GetComponentInParent<PlayerController>()` — **свой**, не `LocalPlayer`; иначе события чужого игрока проксируются в локального и дают двойное срабатывание.
- Animation Events ищут метод на GameObject, поэтому прокси (`OnInteractFinished`, `OnOpenInventoryFinished`, `OnAttackInteractFinished`, `OnArrowReleased`) живут в `AnimationEvents`. Имя `OnOpenInventoryFinisheddAnimationEvent` (две `d`) — историческое, переименовывать нельзя: ссылки в клипах.
- При открытой панели E не должна уходить в мир: `HandleInteractStarted` проверяет `IsPanelOpened()`, `HandleInteractEnded` — `IsInventoryOpened()`.
- `PlayerInteraction.Start` берёт `PlayerController.LocalPlayer`; методы дистанционных проверок дополнительно требуют, чтобы это был свой контроллер — иначе чужой игрок закрывает мои панели.
- Вода/лестница определяются триггерами и тегами — тег `Ladder` должен быть в Tag Manager.


## 4. Трупы

**Файлы:** `Corpses/Corpse.cs`, `Corpses/CorpseManager.cs`, `Corpses/CorpseSaveData.cs`, `Creatures/Components/CreatureDeath.cs`

### Модель

- **Один префаб = живое существо + труп.** `Corpse` есть на префабе всегда; в `Awake` выключается, если `Creature.IsAlive()`. При смерти — `enabled = true`.
- `Corpse` реализует `IInteractable`, `IInventorySource`, `IImpactSoundProvider`. Типы взаимодействия: основной — `OpenTargetInventory` (F), второй — `Interact` (E: тащить/отпустить).
- Ссылки на ragdoll/коллайдер/эффект берутся из `Creature` (`CorpseDragRigidbody`, `InteractionCollider`, `DamageEffect`). Инспекторные поля (`dragRigidbody`, `interactionCollider`, `breakEffect`) используются только для «ручного» трупа без `Creature`; `centerBone` / `interactionAnchor` не используются.
- `GetImpactType()` → `_creature.Data.impactType`, fallback `Flesh` (труп игрока).
- Время жизни — `SessionMode.CorpseLifetime` (из `GameSettings`), читается в `Awake`.

### Смерть существа (`CreatureDeath.Die`)

Порядок: `ForceDismount` → `SetDead` → `CloseForDestroyedSource(_creature.Interactable)` → `TamingManager.UnregisterCreature` + очистка `TamingInstanceId` → `CancelInvoke` → `CreateCorpse` → `SetBodyRagdoll` → `OnDeath`.

- **Инвентарь не уничтожается.** Труп — тот же GameObject; `corpse.SetInventory(aliveInventory)` вызывается **до** `RemoveAliveComponentsFromCreatureCorpse` (она уничтожает `CreatureInteractable`, после неё ссылку взять неоткуда).
- `CreateCorpseInventory("CreatureCorpse")` — get-or-add: существующий `ChestInventory` переиспользуется, меняется только `saveKey` (`{corpseName}_{GUID}`), `Data` и размер сохраняются. Новый создаётся с `SessionMode.CorpseInventorySize`.
- Лут из `inventoryLootTable` докладывается **поверх** содержимого (`AddItemAnywhere`, стаки не затираются), может не выпасть.
- Слой `Corpse` выставляется рекурсивно **до** регистрации; `RadialMenu.enabled = true`.
- `SetBodyRagdoll`: `Animator.WriteDefaultValues()` + `enabled = false`, активация ragdoll, `NavMeshAgent.isStopped` (если на NavMesh) + `enabled = false`.

### `CorpseManager`

- Сценовый, `Initialize()` из `WorldBootstrap`. Префаб тела игрока и базы берутся из `GameAssets`. Папка `persistentDataPath/Corpses/`, файлы `corpse_{guid}.save`.
- `RegisterCorpse(go, ownerPlayerId, creatureId = null)`: тип = `PlayerCorpse` (без `creatureId`) или `CreatureCorpse`; генерирует GUID, пишет позицию/поворот, `savedAtTime = GameTime.Now`, `despawnDuration`, инвентарь целиком внутрь JSON (`ToSerializable(GetInventoryCapacity())`), данные добычи. Для существ владелец — `"world"`.
- **`ForgetCorpse(id)`** — только in-memory словарь, файл не трогает (вызывается из `Corpse.OnDestroy`).
- **`UnregisterCorpse(id)`** — удаляет и файл, и запись. Только при harvest/despawn/явном удалении.
- Загрузка `LoadAllCorpsesAsync`: если `GameTime.ElapsedSeconds(savedAtTime, Now) >= despawnDuration` — файл удаляется, труп не спавнится. `yield return null` каждые 5 файлов и **вне** try-catch.
- `SpawnCorpseFromData`: префаб тела игрока или `CreatureDatabase.GetCreature(creatureId).prefab`; для `CreatureCorpse` — `RemoveAliveComponentsFromCreatureCorpse`; слой `Corpse` выставляется вручную (в сейве не хранится); ragdoll → `InitializeCorpse` → `LoadHarvestData` → `CreateCorpseInventory(corpseType)` → `LoadFromCorpseData` → `StartDespawnTimer(remaining)`.
- `RemoveAliveComponentsFromCreatureCorpse`: `Creature.enabled = false` + `Health = 0` (для `HealthMaterialBlender`); **Destroy**: `NavMeshAgent`, `Animator`, `CreatureCombat`, `CreatureDeath`, `CreatureKnockout`, `CreatureTaming`, `CreatureCommands`, `CreatureAudio`, `CreatureWildAI`, `CreatureTamedAI`, `CreatureRiding`, `CreatureInteractable`.
- Запросы для сети: `GetCorpsesByOwner`, `GetCorpsesByCreatureId`.

### Добыча (harvest)

- Разрешение инструмента — из `CreatureGlobalConfig` (`allowFists/Axe/Pickaxe/Sword/Sickle`); эффект удара играется даже при запрете, ресурсы не выдаются.
- Счётчик ударов ограничен `maxHarvestHits`; выдача за удар — случайная доля от остатка (`avg = ceil(remaining / actionsLeft)`, диапазон `1 .. avg*1.5`).
- Выдача ресурсов: сначала `ItemHandler.PickupItem` на объекте с тегом `Player`, иначе `LocalPlayer.PlayerProgress.AddItemToPlayerInventory`.
- `OnHarvestComplete`: флаг `_isDepleted`/`IsHarvested` → **сразу** `CloseForDestroyedSource(this)` → анимация `BreakLast` + `Shatterer.LastBreak` → сумка из остатков (если есть) через `LootBagManager.CreateLootBagFromItems` → остановка таймера → `UnregisterCorpse` (файл удаляется) → `Destroy(go, 0.5f)`.
- `ShouldDetachAfterInteract()` возвращает `_isDepleted` — цель сбрасывается после разбора.

### Перетаскивание

- `StartDragging`: ragdoll активируется, `_dragRigidbody.isKinematic = false`, точка захвата — `PlayerEquipment.corpseDragAnchor` (fallback — трансформ игрока), `_interactionCollider.enabled = false`, регистрация в `PlayerInteraction`.
- `FixedUpdate`: `linearVelocity = (grabPoint - rb.position) * 100`.
- `StopDragging`: дерегистрация, сброс скоростей, `WakeAllRigidbodies`, коллайдер обратно включён, `StopMovingRagdoll`. Атака прерывает перетаскивание (`InterruptByAttack`).
- Стабилизация вызывается из `PlayerInteraction.CheckCorpsePhysicsState` каждый кадр.

### Инварианты

- Файл трупа удаляется **только** через `UnregisterCorpse`; `OnDestroy` его не трогает.
- `OnDestroy` вызывает `CloseForDestroyedSource(this)` — окно закрывается даже при `LocalPlayer == null`.
- Инвентарь трупа не имеет собственного файла: префиксы `PlayerCorpse_` / `CreatureCorpse_` распознаёт `ChestInventory.IsCorpseInventory`, данные лежат в `corpse_*.save`.
- `PlayerInteraction.PickPrimaryInteractTarget()` отдаёт приоритет активному `Corpse`, поэтому E на трупе всегда про труп.
- Слой `Corpse` должен существовать в Layer Manager, иначе warning и труп определяется как живое существо.

### Ловушки

- Два перегруза `DespawnAfterTime` ведут себя по-разному: без параметра (из `Start`) — только `Destroy`, файл остаётся; с параметром (`StartDespawnTimer`) — `UnregisterCorpse` + `Destroy`.
- `Corpse.Awake` вызывает `UnregisterCorpse(InstanceId)`, если `InstanceId` уже задан — при загрузке из сейва id присваивается после `Instantiate`, поэтому файл не стирается.
- `LoadFromCorpseData` требует совпадения размера инвентаря с сейвом, иначе загрузка молча пропускается (warning в `InventoryData`).
- Труп игрока создаётся отдельным префабом (`CorpseManager.CorpseBodyPrefab`) и регистрируется с `ownerPlayerId` игрока; труп существа — на том же GameObject, что и живое существо.


## 5. Сумки (LootBag)

**Файлы:** `Loot/LootBag.cs`, `Loot/LootBagManager.cs`, `Loot/LootBagSaveData.cs`, `Loot/LootTable.cs`

### Модель

- `LootBag : IInteractable, IInventorySource`. Единственное взаимодействие — `OpenTargetInventory` (F), второго типа нет, `ShouldDetachAfterInteract() = false`.
- Открытие — `ChestUIManager.Toggle(this)`; закрытие по инициативе игрока — `Close()`; при исчезновении — `CloseForDestroyedSource(this)`.
- Размер инвентаря = **число переносимых стаков** (`items.Count`), сумка не рассчитана на пополнение. Пустая сумка не создаётся и не спавнится из сейва.
- Время жизни — `SessionMode.LootBagLifetime` (инспекторное `_bagDisappearTime = 180` перезаписывается при `Initialize`).
- Инвентарь сумки не имеет своего файла: `saveKey = "LootBag_{8 символов GUID}"`, префикс распознаёт `ChestInventory.IsCorpseInventory`; содержимое лежит внутри `lootbag_*.save`.

### Физика

- В `Start`: `Rigidbody.isKinematic = false`, `detectCollisions = true`, случайный импульс по XZ (`±100`, `ForceMode.Impulse`) — сумка «вылетает».
- Корутина `CheckSettling`: пауза `_settleCheckDelay` (0.5), затем ожидание, пока линейная и угловая скорости < `_settlingThreshold` (0.1) → `SettleBag`: обнуление скоростей, `isKinematic = true`, позиция/поворот фиксируются.
- Коллайдеры **остаются включёнными** — расчёт на настройку Physics Collision Matrix (упоминание слоя `LootGhost` в коде закомментировано, слой не используется).

### Деспавн

- Причины: истечение времени (`DespawnAfterTime`, проверка раз в 1 сек) или опустошение инвентаря (`OnInventoryChanged`).
- **Во время drag&drop сумка не уничтожается.** Если тащат именно из неё — ставится `_despawnPending`, корутина выходит; `Update` добивает, когда драг завершён **и** инвентарь всё ещё пуст (если предмет вернули — despawn отменяется).
- `IsDragInProgressFromThisBag()`: `DragContext.draggedItem != null && draggedCount > 0 && isDragFromChest` **и** `ReferenceEquals(ChestUIManager.CurrentSource, this)` — DragContext глобальный, нужна сверка источника.
- `ForceDespawn` идемпотентен (`_isDespawning`): остановка корутины → отписка от `OnInventoryChanged` → `CloseForDestroyedSource` → `UnregisterLootBag` (удаляет файл) → `Destroy`.

### `LootBagManager`

- Сценовый, `Initialize()` из `WorldBootstrap`; префаб/базы из `GameAssets`. Папка `persistentDataPath/LootBags/`, файлы `lootbag_{guid}.save`.
- **`CreateLootBagFromItems(items, position, ownerPlayerId)` — единая точка создания сумки.** На клиенте в мультиплеере возвращает `null` (guard `IsMultiplayer && !IsServer`). Пустой список → warning + `null`.
- Порядок создания: `Instantiate` → get-or-add `ChestInventory` → `Initialize(items.Count, saveKey)` → наполнение с сохранением прочности → `LootBag.Initialize(inv, lifetime)` → `RegisterLootBag`.
- `RegisterLootBag` пишет позицию/поворот, `savedAtTime = GameTime.Now`, `despawnDuration`, `inventorySaveKey` и весь инвентарь внутрь JSON.
- **`ForgetLootBag(id)`** — только in-memory (из `LootBag.OnDestroy`), файл не трогает. **`UnregisterLootBag(id)`** — удаляет файл и запись (окончательный despawn).
- Загрузка `LoadAllLootBagsAsync`: просроченные (`elapsed >= despawnDuration`) удаляются; `yield return null` каждые 5 файлов и вне try-catch.
- `SpawnLootBagFromData`: размер = `inventoryData.slots.Length`; если 0 — `UnregisterLootBag` и выход. Далее `Initialize` → `FromSerializable` → `SetPersistenceData` → `SetRemainingTime(despawnDuration - elapsed)`.
- `ownerPlayerId` передаётся вызывающим: игрок — `_progress.PlayerId`, труп существа — `OwnerPlayerId` трупа (`"world"`), дефолт метода — `"world"`.

### Лут-таблицы

- `LootEntry` (`[Serializable]`, не SO): `item`, `minAmount`, `maxAmount`, `dropChance` [0..1]. Используется в `CreatureData.inventoryLootTable` и `Corpse.inventoryLootTable`.

### Ловушки

- `LootBag.Start` подписывается на `_inventory.Data.OnInventoryChanged` сам — если `Initialize` ещё не вызван (порядок `Instantiate` → `AddComponent`), подписки не будет; при создании из менеджера `Initialize` идёт до первого кадра, поэтому работает.
- `LootBag.CloseInventory()` всё ещё проверяет локальный `_isOpen` — расходится с правилом «источник не решает по своему флагу» (см. раздел 2).
- Прочность предметов сохраняется при переносе в сумку (`AddItemAnywhere(item, count, durability)`); терять её нельзя — иначе ремонт/износ обнуляются.


## 6. Приручение (Taming)

**Файлы:** `Creatures/Taming/TamingManager.cs`, `Creatures/Taming/TamingSaveData.cs`, `Creatures/Components/CreatureTaming.cs`, `Creatures/Components/CreatureKnockout.cs`, `Creatures/Components/CreatureTamedAI.cs`

### Нокаут (`CreatureKnockout`)

- Вход: `torpor >= maxTorpor` (через `CreatureTaming.AddTorpor`) → `KnockOut()`. Требует живой `TamingManager.Instance`.
- Порядок `KnockOut`: спешивание → `knockedOut = true` → ragdoll (`Animator.WriteDefaultValues` + off, `Agent.isStopped` + off) → `Corpse.enabled = false` → `RadialMenu.enabled = true` → создание инвентаря (если нет) → `TamingManager.RegisterCreature`.
- Инвентарь нокаута: `AddComponent<ChestInventory>` + `Initialize(SessionMode.CreatureInventorySize, "TamingCorpse_{8 символов GUID}")`, ссылка кладётся в `CreatureInteractable.SetInventory`. Префикс `TamingCorpse_` обязателен — его распознаёт `IsCorpseInventory`.
- `TamingInstanceId` присваивается **после** создания инвентаря; повторный нокаут не перерегистрирует.
- `KnockOutFromLoad` — только состояние (ragdoll, слой, радиальное меню), без регистрации и без создания инвентаря.
- `ExitKnockoutState` (просыпание или завершение приручения): `knockedOut = false`, `torpor = 0`; если стал диким — `UnregisterCreature` (файл удаляется); деактивация ragdoll; возврат на NavMesh через `SamplePosition`/`Warp` (радиус 5); `Animator.Rebind` + `Update(0)`; `Creature.enabled = true`; `Corpse.enabled = false`.
- **Окно закрывается при любой смене состояния**: `CloseForDestroyedSource(_creature.Interactable)` — до удаления инвентаря и работает без LocalPlayer.
- Если существо осталось диким — `ChestInventory` уничтожается **вместе с содержимым**, сумка не создаётся (осознанное решение).

### Прогресс и еда (`CreatureTaming.Tick` из `Creature.Update`)

- Тик еды только при `knockedOut || tamed`. Расход = `foodDrainRateKnockedOut` / `foodDrainRateTamed`; у прирученного дополнительно `+ health/maxHealth` (чем целее — тем больше расход).
- Голодание: при `food <= 0` отнимается `starvationDamagePerSecond`, при обнулении здоровья — `Die()`.
- Поедание при `food <= baseStats.maxFood * foodEatThresholdPercent`: ищется первый подходящий слот по порядку `tamingFoodPreferences`, съедается **1 штука**, восстанавливается `item.foodRecoveryAmount` (fallback 10) и лечит на ту же величину.
- Нокаутнутому каждое поедание добавляет `pref.progressAmount` к `tamingProgress`; при 100% — `FinishTaming`. После поедания сразу `UpdateSave`.
- `FinishTaming`: `tamed = true`, дефолты команд (`isFollowing = true`, `isWandering = false`, `tamedBehavior = AttackOwnerTarget`, `followDistance = Medium`), `RecoverFromKnockout`, установка слоя, `UpdateSave`, включение радиального меню, уведомление `TameComplete` со звуком.
- `Unclaim`: сброс в дикое состояние, `UnregisterCreature`, закрытие окна, уничтожение инвентаря с содержимым.
- Периодический сейв — раз в 10 сек внутри `Tick`, только при наличии `TamingInstanceId`.

### AI прирученного (`CreatureTamedAI.Tick`)

Приоритет состояний (первое сработавшее выходит):
1. `Flee` — бежать от `LastAttacker`, пока он жив и ближе `TamedFleeMaxThreatDistance`; иначе сброс памяти об обидчике.
2. `Neutral` — атаковать обидчика в пределах `TamedNeutralChaseRadius`.
3. `AttackOwnerTarget` — если владелец ближе `TamedAttackOwnerRadius`, атаковать врага рядом с ним (`FindEnemyNearPlayer`).
4. `Aggressive` — `UpdateCurrentEnemy` + `ChaseAndAttack`; в остальных режимах цели очищаются (`ClearTargets`).
5. `Follow` — гистерезис: дальше `stopDist + 2` догонять на `baseStats.maxSpeed`, ближе `stopDist` стоять. Дистанции: Lowest 1.5 / Low 2.5 / Medium 3.5 / High 5 / Highest 7.
6. `Wander` — случайная точка в `WanderRange`, скорость `TamedWanderSpeed`, пауза `Min/MaxWanderDelay`; факт прибытия ловится в `LateUpdate` по `remainingDistance < stoppingDistance`.
7. `Idle` — `isStopped = true`, `velocity = 0`.

Все ветки требуют `Agent.enabled && isOnNavMesh`.

### `TamingManager`

- Сценовый, `Initialize()` из `WorldBootstrap`, базы из `GameAssets`. Папка `persistentDataPath/Taming/`, файлы `taming_{guid}.save`. Не DDOL.
- `RegisterCreature(go, ownerPlayerId)` — новый GUID, `BuildSaveData` + запись на диск. `UpdateSave(id, owner)` — перезапись существующего (если объекта нет в словаре — no-op). `UnregisterCreature(id)` — удаление записи **и файла**.
- В сейв пишутся: состояние (`knockedOut`, `tamed`, `torpor`, `maxTorpor`, `tamingProgress`, `health`, `food`, `stamina`), скорости восстановления/расхода для пересчёта офлайн, позиция/поворот, команды прирученного, `ownerPlayerId`, `savedAtTime = GameTime.Now`, `despawnDuration = 0` (прирученные не деспавнятся), инвентарь целиком.
- Загрузка `LoadAllTamingCreaturesAsync`: `elapsed = GameTime.ElapsedSeconds(savedAtTime, Now)`; для нокаута пересчитывается `torpor` (при `<= 0` файл удаляется, существо не спавнится) и `food`; для прирученного — только `food`. Пересчёт идёт **до** спавна, значения подставляются в данные.
- `SpawnFromData`: префаб из `CreatureDatabase` (нет префаба → файл удаляется); восстановление статов и команд; инвентарь создаётся с размером из сейва и ключом `TamingCorpse_{instanceId}`; затем `KnockOutFromLoad` либо `TamedFromLoad`.
- `SaveAll()` — по всем живым загруженным существам, вызывается в `OnApplicationQuit` (ставит `IsQuitting`), `OnApplicationPause(true)`, `OnApplicationFocus(false)`. Мёртвые пропускаются.
- Владелец во всех вызовах из `CreatureTaming`/`CreatureKnockout`/`SaveAll` сейчас хардкод `"player_001"`.

### Инварианты

- `TamingManager.SpawnFromData` обращается к `creature.Interactable` сразу после `Instantiate`, поэтому подсистемы создаются в `Creature.Awake`, а `_data`/статы грузятся в `Start`-корутине. Менеджер `Start` не ждёт.
- Инвентарь нокаута/прирученного не имеет своего файла — данные внутри `taming_*.save`.
- При смерти существа сейв приручения удаляется (`CreatureDeath.Die` → `UnregisterCreature`), а инвентарь переходит трупу.

### Ловушки

- Ключ инвентаря различается: при нокауте `TamingCorpse_{короткий GUID}`, при загрузке `TamingCorpse_{instanceId}`. Сравнивать инвентари по `saveKey` нельзя.
- `LoadAllTamingCreaturesAsync` без try-catch: битый JSON прервёт загрузку всех остальных существ.
- Размер инвентаря при загрузке берётся из сейва (`slots.Length`), fallback 100 — не из `GameSettings`.


## 7. Радиальное меню

**Файлы:** `UI/RadialMenuUI/*.cs` (`RadialMenu.cs` лежит там же, но namespace `Assets.Scripts.Interactables`)

### Структура данных

- Вложенность задана **типами классов**, а не полиморфной сериализацией: `RadialMenuEntryBase` (abstract) → `RadialMenuEntry.children: RadialMenuSubEntry[]` → `RadialMenuSubEntry.children: RadialMenuSubSubEntry[]` → у последнего детей нет. Глубина ограничена статически, `[SerializeReference]` не используется.
- Общие поля базы: `label`, `icon`, `type` (Action / Submenu / Radio), `actionId`, `radioGroupId`, `radioValue`, `useDynamicLabel`, `hideIfUnavailable`.
- `MAX_DEPTH = 3` в контроллере — дополнительная проверка при переходе в подменю.
- `RadialMenuGlobalConfig` (один ассет, ссылка в `GameAssets`) содержит пять `RadialMenuConfig`: `tamedMenu`, `knockedOutMenu`, `corpseMenu`, `structureMenu`, `chestMenu`. Конфиги общие для всех видов, различия скрываются через `hideIfUnavailable`.

### Контекст (`RadialMenu` на объекте)

- Реализует `IRadialMenuContext` + `IInteractable` (`GetInteractType() = RadialMenu`, инвентаря нет). В `Awake` сам находит `Creature`, `Corpse`, `Structure`, `ChestController` на своём GameObject.
- `GetMenuConfig()` — приоритет: нокаутнутое существо → прирученное → активный труп → сундук → структура.
- `IsActionAvailable`: `pick_up` ← `Data.canBePickedUp`, `ride` ← `Data.canBeRidden`, `unclaim` ← `tamed`, `open_inventory` ← наличие инвентаря у трупа/существа/структуры; остальные действия доступны всегда.
- `ExecuteAction` делегирует в `Creature` / `Corpse` / `Structure` (по `enabled`).
- Radio-значения и динамические подписи пробрасываются только в `Creature` (`GetRadialRadioValue`, `SetRadialRadioValue`, `GetRadialDynamicLabel`).
- Заголовок: `titleOverride` конфига, иначе `GetMenuTitle()` контекста (имя существа / `Corpse.GetDisplayName()` / имя структуры / предмета).

### Контроллер (`RadialMenuController`, на `PanelsController`)

- Стек уровней `_stack` (`List<RadialMenuEntryBase[]>`), `Open(context)` кладёт `rootEntries`, `GoBack` снимает верхний, `CanGoBack() = _stack.Count > 1`.
- `Rebuild`: фильтрация по `hideIfUnavailable` → вставка кнопки «← Назад» первой (Action с `actionId = "__back__"`) → создание кнопок из префаба → раскладка.
- Раскладка по кругу: `_radius = 160`, `_startAngleDeg = 0` (0° = верх), при количестве > `_maxButtonsPerRing` (12) — второе кольцо с шагом `_ringStep` (80). GridLayoutGroup на контейнере выключен.
- Подписи: Action с `useDynamicLabel` берёт `GetDynamicLabel(actionId)` (fallback — `label`), Submenu отображается как `[label]`.
- Обработка клика:
  - **Submenu** — push детей в стек + `Rebuild` (с проверкой `MAX_DEPTH`).
  - **Radio** — `SetRadioValue(groupId, value)` + автоматический `GoBack()`.
  - **Action** — `__back__` → `GoBack()`; иначе `ExecuteAction` → `Rebuild` (обновить динамические подписи) → `CloseRadialMenu()`; для `open_inventory` дополнительно вызывается `OpenOtherInventory()`.
- `Close()` очищает стек, контекст и кнопки, выключает `_menuRoot`.

### Открытие/закрытие

- Открывает `PlayerInteraction` при удержании E ≥ 0.5 сек → `PanelsUIController.OpenRadialMenu(targetGO)` (требует `IRadialMenuContext` на объекте) → `RadialMenuController.Open`.
- Закрывается: клик по Action, кнопка «Закрыть», отпускание E после открытия меню, уход дальше 5 м, `CloseAllPanels`.
- `PanelMode` управляет курсором и `LockCamera`; флаг `_isRadialMenuOpened` живёт в `PanelsUIController`.
- `RadialMenuCanvas.sortingOrder = 1`, `HUDCanvas.sortingOrder = 0` — иначе HUD перехватывает raycast. Декоративные фоны — `RaycastTarget = false`.

### Ловушки

- При закрытии меню обязателен `_input.ForceResetInteract()`, иначе «зажатая E» продолжает дёргать `OnInteractTriggered` → `UseSelectedSlot` в новом UI. Флаг `IsForceReset` защищает от повторного срабатывания при физическом отпускании E.
- `RadialMenu` включается не всегда: у живого существа — при нокауте/приручении, у трупа — при смерти. На префабе компонент выключен.
- Поиск цели для E (`PickPrimaryInteractTarget`) намеренно пропускает `RadialMenu` — он только для долгого E.


## 8. Боевка существ и статы

**Файлы:** `Creatures/Creature.cs`, `Creatures/Components/CreatureCombat.cs`, `Creatures/Components/CreatureWildAI.cs`, `UI/DamageNumberPool.cs`, `UI/DamageNumber.cs`

### Данные

- **`CreatureData`** (SO, вид) — единственный источник правды по статам, луту, звукам, `impactType`, флагам приручения и езды. В `Creature` дублирующих полей нет: `Tamable`, `TamableKO`, `TamablePassive`, `DamageEffect` — свойства к `_data`.
- **`CreatureGlobalConfig`** (SO, один на игру) — наркотик, разрешения добычи, блуждание, радиусы поведения прирученных. Доступ через ленивое свойство `Creature.Config` (страховка от порядка Awake).
- Финальные статы вычисляются геттерами `Creature` из `baseStats.maxSpeed` / `maxDamage` — задел под прокачку:

| Свойство | Формула |
| --- | --- |
| `Speed` / `SprintSpeed` | `maxSpeed` / `×2` |
| `TamedSpeed` / `TamedSprintSpeed` / `TamedWanderSpeed` | `×2` / `×4` / `×0.5` |
| `RideSpeed` / `RideSprintSpeed` | `×3` / `×5` |
| `AttackDamage` / `TamedAttackDamage` | `maxDamage` / `×10` |
| `AggressionRadius`, `AttackRange`, `AttackCooldown` | из `combatProps` |
| `RideAttackCooldown` | из `riddenProps` |
| `WanderRange`, `Min/MaxWanderDelay`, `Tamed*Radius/Distance` | из `Config` |

### Получение урона (`CreatureCombat.TakeDamage`)

- Множитель зоны: `hitCollider.GetComponent<CreatureHitZone>()?.damageMultiplier ?? 1f`; коллайдер берётся из аргумента или `PlayerInteraction.GetTargetHitCollider()`.
- Порядок: `ReduceHealth` → цифра урона → torpor (если жив) → триггер `TakeDamage` → партикл `DamageEffect` → при `health <= 0` `RequestDeath()`.
- Точка попапа: `hitPoint` → `PlayerInteraction.GetTargetHitPosition()` → `transform.position + up`.
- `receiver` вычисляется как `tamed ? Tamed : Wild`.
- Память об атакующем: `NotifyAttackedBy(creature)` вызывается **на цели**, живёт 15 сек (`ATTACKER_MEMORY_DURATION`), читается через свойство `LastAttacker` (по таймауту возвращает null).

### Атрибуция и цвета (`CombatMember` → `DamageColor`)

- Enum `CombatMember`: `Player`, `Wild`, `Tamed`, `Mounted`, `OtherPlayer`, `OtherTamed`.
- `Player` / `Tamed` / `Mounted` → **зелёный**; `Wild` по `Player`/`Tamed` → **жёлтый**; `Wild` по `OtherPlayer`/`OtherTamed` → **красный**; прочее → белый.
- **`Wild → Wild` не отображается** — фильтр стоит в `DamageNumberPool.ShowDamage`, до взятия из пула.
- Пул:预热 20 штук под `DamageNumberCanvas` (Screen Space Overlay), позиция каждый кадр = `Camera.main.WorldToScreenPoint(worldPos + up * rise)`, alpha по кривой, время жизни 1.2 сек, возврат в очередь.

### Атака (`DealDamageToTarget`, из Animation Event)

Приоритет веток:
1. **Верхом** (`tamed && Riding.IsRidden`): `OverlapBox` перед мордой (центр = `position + forward * AttackRange*2`, halfExtents = тот же радиус), слои `Creature` + `Default`, урон `TamedAttackDamage` с меткой `Mounted`, бьёт первую найденную цель.
2. **Своя цель** (`!_isAttackingPlayer && _currentAttackTarget != null`): `NotifyAttackedBy` на цели, урон `TamedAttackDamage`/`AttackDamage`, метка `Tamed`/`Wild`.
3. **По игроку**: если LocalPlayer верхом — урон уходит маунту; иначе `PlayerSurvivalSystem` берётся с `_wildTargetTransform` (цель, найденная AI), fallback — LocalPlayer.
- `PerformAttack` ставит триггер `Attack` (без Animator — `Invoke(DealDamageToTarget, 0.5)`), сброс состояния через `AttackCooldown`. `AttackFromRider` — то же, но с `RideAttackCooldown` и без поиска целей.
- `ResetAttackState`: у прирученного очищает цель; у дикого возвращает в `Chase` (игрок в радиусе агрессии) или `Wander`.
- `ChaseAndAttack(target)`: если на цели есть `Creature` — это цель существа, иначе считается игроком; в радиусе атаки — стоп + удар по кулдауну, дальше — погоня на `SprintSpeed`/`TamedSprintSpeed`.

### Поиск целей

- `FindWildTarget()` — ближайшая из: игрок (`PlayerTransform`) и прирученные в радиусе агрессии. Заполняет `_currentAttackTarget`, `_isAttackingPlayer`, `_wildTargetTransform`.
- `FindNearestEnemy()` — дикие в радиусе агрессии (для прирученного Aggressive); `UpdateCurrentEnemy` сбрасывает цель, если она умерла, приручилась или ушла дальше `aggressionRadius * 1.5`; поиск не чаще раза в 0.5 сек.
- `FindEnemyNearPlayer()` — дикие вокруг владельца (для `AttackOwnerTarget`).
- Во всех трёх — `hit.GetComponentInParent<Creature>()`: `OverlapSphere` задевает коллайдеры костей, `GetComponent` вернул бы null.
- `FleeFrom(threat)` — точка в 5 м от угрозы через `NavMesh.SamplePosition`, скорость `TamedSprintSpeed`.

### Дикий AI (`CreatureWildAI.Tick`)

- Нет игрока → `Wander`. Идёт атака → ждём. Иначе `FindWildTarget` → если цель в `AttackRange + 1.0` и кулдаун прошёл → `Attack` + `PerformAttack`, иначе `Chase` на `SprintSpeed`. Нет цели → `Wander`.
- `SetState` меняет скорость/остановку агента только при реальной смене состояния.
- Блуждание: случайная точка в `WanderRange`, пауза `Min/MaxWanderDelay`; прибытие ловится в `LateUpdate`.

### Цикл `Creature.Update`

1. Ранний выход при `_data == null || _taming == null` (Start ещё не отработал).
2. `UpdatePlayerTarget()` — ближайший **живой** игрок из `PlayerController.AllPlayers` (не только LocalPlayer).
3. Выход, если мёртв или идёт синглплеерная загрузка (`LoadingScreenManager.IsLoading`).
4. Torpor убывает всегда, даже в нокауте (`torporRecoveryRate`).
5. `_taming.Tick()` — еда + периодический сейв.
6. Нокаут: при `torpor <= 0 && !tamed` — `RecoverFromKnockout` + сброс прогресса; AI не работает.
7. Прирученный: верхом — `TickRidden(move, look, sprint)` из LocalPlayer (при `LockCamera` ввод обнуляется), иначе `TamedAI.Tick()`.
8. Иначе — `WildAI.Tick()`.
9. `UpdateAnimation()` — `Speed`/`IsMoving` по `Agent.velocity`, пропускается во время атаки.

### Инварианты

- Звук удара берётся из `Data.impactType` через `IImpactSoundProvider` (`CreatureInteractable` для живого, `Corpse` для трупа). Провайдер ищется на объекте цели, чтобы труп не перехватывал звук живого.
- `playerProgress` / `survivalSystem` в `Creature` — ленивые свойства, `Awake` не зависит от LocalPlayer.
- Слои `Creature` и `Corpse` обязательны: на них завязаны поиск целей, инфо-панель и луч взаимодействия.

---

## 8.1. Создание существа

**Инструкция — в комментарии в начале `Creature.cs`.**

**На префабе вручную:** `Animator` (Controller + Avatar), `NavMeshAgent`, `Creature` с полями `creatureId`, `CorpseDragRigidbody`, `InteractionCollider`, `CreatureRidingRiderAttachPoint`, `CreatureRidingDismountOffset`, `RagdollControllerRagdollSettings` (список костей + демпферы + наследование скорости).

**Создаётся кодом в `Creature.Awake`:** `CreatureCombat`, `CreatureDeath`, `CreatureKnockout`, `CreatureTaming`, `CreatureCommands`, `CreatureAudio`, `CreatureWildAI`, `CreatureTamedAI`, `CreatureRiding`, `CreatureInteractable`, `RagdollController`, `HealthMaterialBlender`, `Corpse` (disabled), `RadialMenu` (disabled). На префабе их быть не должно — иначе дубли.

**Грузится в `Creature.Start` (корутина):** ожидание `GameAssets` (таймаут 5 с) → `CreatureDatabase` → `_config` → `_data` по `creatureId` → `_audio.Initialize(_data)` → максимумы и текущие `health`/`stamina`/`food` из `baseStats`.

**Animation Events на клипах:** атака — `DealDamageToTarget()`, `SoundOnAttack()`; урон — `SoundOnTakeDamage()`; смерть — `SoundOnDeath()`; шаги — `SoundOnFootstep()`. Прокси-методы живут в `Creature` (события ищут метод на GameObject).

**Ассеты:** `CreatureData` с тем же `creatureId` + ссылка на префаб, добавить в `CreatureDatabase`.

**Ловушки:**

- `RagdollParts` заполняются в `Creature.RagdollControllerRagdollSettings`, а не в компоненте `RagdollController`.
- `Creature.InteractionCollider` и `CreatureInteractable._interactionCollider` — разные поля; ссылку нужно передать после `AddComponent`.
- `TamingManager.SpawnFromData` обращается к `Interactable` сразу после `Instantiate` — поэтому подсистемы в `Awake`, а данные в `Start`.


## 9. Оседлание (Riding) и команды прирученного

**Файлы:** `Creatures/Components/CreatureRiding.cs`, `Player/RidingController.cs`, `Creatures/Components/CreatureCommands.cs`

### Оседлание

- Условия `CanBeMounted()`: не оседлано, `tamed`, не нокаут, жив, `Data.canBeRidden`, задан `RiderAttachPoint`.
- Точки входа: короткое E по ездовому прирученному под прицелом (`PlayerInteraction`) или радиальная команда `ride`.
- `CreatureRiding.Mount(rider)`: `Agent.isStopped = true`, `velocity = 0`, **`updateRotation = false`** (иначе A/D крутят существо через агента), затем `RidingController.Mount(this)`.
- `RidingController.Mount`: сохраняет родителя/localPosition/localRotation/localScale → `SetMounted(true)` → триггер анимации `Mounting` → `SetParent(RiderAttachPoint, worldPositionStays: false)` → localPosition = 0, localRotation = identity → **компенсация масштаба** `localScale = 1 / attachPoint.lossyScale` (иначе масштаб динозавра ломает игрока).
- `PlayerController.SetMounted(true)`: `CharacterController.enabled = false`, анимация `IsRiding`, yaw камеры синхронизируется с существом, pitch = 0. В `Update` остаётся только анимация езды.
- Управление верхом идёт из `Creature.Update` → `TickRidden(move, look, sprint, jump)` ввода LocalPlayer; при `LockCamera` ввод обнуляется. Поворот — `transform.Rotate(up, look.x * Time.deltaTime)`, движение — прямая установка `Agent.velocity` (не `SetDestination`), скорость `RideSpeed` / `RideSprintSpeed`. Требуется `Agent.enabled && isOnNavMesh`.
- Атака верхом: `PlayerController.Attack` → `Creature.Combat.AttackFromRider()` (анимация + урон по Animation Event, кулдаун `RideAttackCooldown`).
- Спешивание: короткое E без наведения на цель, команда `ride` повторно, либо принудительно. `Dismount` возвращает сохранённые parent/rotation/scale, позицию ищет через `NavMesh.SamplePosition(base + TransformDirection(DismountOffset), 3f)`, fallback — центр существа + 0.1 вверх; триггер `Dismounting`.
- `ForceDismount` вызывают: `CreatureDeath.Die`, `CreatureKnockout.KnockOut`, `PlayerSurvivalSystem.OnPlayerDeathRoutine`, `RidingController.OnApplicationQuit` / `OnDestroy`.
- E и F верхом работают **без наведения**: E — спешиться, F — инвентарь маунта через `CreatureInteractable`.

### Команды (`CreatureCommands`)

- Все сеттеры требуют `tamed`. `Follow` и `Wander` взаимоисключающие; включение блуждания сбрасывает состояние AI (`ResetWanderState`).
- Радиальные Action: `ride`, `toggle_follow`, `toggle_wander`, `toggle_mating`, `open_inventory`, `unclaim`, а также прямые установки поведения (`passive`, `flee`, `neutral`, `attack_owner_target`, `aggressive`). `pick_up` и `rename` — заглушки (лог TODO).
- Radio-группы: `behavior` (`TamedBehavior`) и `follow_distance` (`FollowDistance`), конвертация enum ↔ string через статические хелперы; неизвестный id → `Neutral` / `Medium`.
- Динамические подписи: `toggle_follow` / `toggle_wander` / `toggle_mating` — «Включить/Отключить …», `ride` — «Оседлать/Спешиться».
- После любого действия или смены radio-значения — `TamingManager.UpdateSave(TamingInstanceId, "player_001")`, если существо приручено.
- `TamedBehaviorToText()` для инфо-панели берёт label кнопки из активного `RadialMenuConfig` по actionId, fallback — строковый id.

### Ловушки

- `CreatureRiding.Awake` пытается взять `CameraManager` у `_rider`, который в этот момент всегда null → `_cameraManager` остаётся null, и обнуление `look` в Selfie не срабатывает. Камеру нужно брать при `Mount`.
- Компенсация `lossyScale` обязательна при каждом `Mount`; без неё игрок масштабируется вместе с существом.
- `Agent.updateRotation` должен возвращаться в `true` при `Dismount`, иначе прирученное перестанет поворачиваться при ходьбе.


## 10. Инфо-панель существ

**Файлы:** `UI/EntityInfoPanelManager.cs`, `UI/EntityInfoPanel.cs`

**Инварианты:**

- Менеджер на `GameManagers`, синглтон; панель — под `EntityInfoCanvas` (Screen Space), не наклоняется и не масштабируется.
- Raycast из **центра экрана** (`ViewportPointToRay(0.5, 0.5)`), не от курсора; камера — сериализованная ссылка или `Camera.main`. Дистанция `_maxDistance = 100`, слои `_targetLayers`, `QueryTriggerInteraction.Collide`.
- Цель ищется через `hit.collider.GetComponentInParent<Creature>()` (коллайдеры костей).
- Мёртвые и не-нокаутнутые игнорируются: `!IsAlive() && !knockedOut` → цель сбрасывается. Труп как отдельная сущность панель не показывает.
- Задержка показа `_holdTime = 0.2` сек от момента появления цели; смена цели происходит мгновенно (таймер сбрасывается).
- Содержимое: имя + `(Lvl N)`, статус, поведение, бары Health / Food / Torpor, бар Taming.
- Статус: `Tamed` (зелёный) · `Wild · Tamable (KO / Passive)` / `(KO)` / `(Passive)` (жёлтый) · `Wild · Not Tamable` (красный). Флаги берутся из `CreatureData` через свойства `TamableKO` / `TamablePassive`.
- Поведение показывается только прирученным: `GetBehaviorText()` (label из радиального конфига) + состояние «Следует / Гуляет / Стоит».
- Бар Taming виден только при `knockedOut && !tamed`, прогресс в процентах (0–100).

**Ловушки:**

- Панель обновляется каждый кадр через `Show → Refresh`, отдельных подписок на события нет.
- Слой `Corpse` должен отличаться от `Creature`, иначе труп будет распознаваться как живая цель.

---

## 11. Уведомления

**Файлы:** `UI/Notifications/NotificationManager.cs`, `NotificationType.cs`, `NotificationSoundConfig.cs`

**Два канала:**

| Канал | Метод | Поведение |
| --- | --- | --- |
| Левый список | `Show(text, icon = null, duration = 3f)` | Создаёт префаб под `notificationLeftPanel`, текст + иконка (иконка выключается, если null), автоудаление через `duration` |
| Верхняя нота | `ShowTopNote(type, text, autoHide = true, duration = 5f, playSound = true)` | Включает `noteTopUI`, ставит текст, играет звук типа, автоскрытие через `duration`; есть кнопка закрытия и `HideTopNote()` |

**Инварианты:**

- `NotificationType`: `None`, `LevelUp`, `TameComplete`. `None` звук не играет.
- Звук берётся из `GameAssets.NotificationSoundConfig.TryGet(type, out clip, out volume)`; тип не найден → тишина + warning только в редакторе.
- Итоговая громкость = `volume * AudioManager.masterVolume`. Источник `_uiAudioSource` создаётся в `Awake`, если не назначен: 2D (`spatialBlend = 0`), `playOnAwake = false`, `loop = false`.
- Таймеры используют `WaitForSeconds` — при `timeScale = 0` (пауза, экран смерти) уведомления не исчезают.
- Верхняя нота одна на все типы: новый вызов перезаписывает текст предыдущего; корутины автоскрытия не отменяются, поэтому ранний таймер может скрыть более свежую ноту.
- Использование: `LevelUp` — доступные очки статов и повышение стата (`PlayerProgress`), `TameComplete` — завершение приручения (`CreatureTaming`). Левый канал — выброс/перенос предметов, поломка инструмента, ремонт.


## 12. Время (GameTime), сохранения и загрузочный экран

**Файлы:** `Core/GameTime.cs`, `Core/GameTimeUpdater.cs`, `UI/LoadingScreenManager.cs`

### GameTime (static)

- `Now`: синглплеер — накопленное игровое время в секундах (`long`); мультиплеер — Unix timestamp UTC.
- `Initialize()` вызывается из `GameAssets.CreateGlobalManagers()` сразу после создания `GameTimeUpdater`; идемпотентен (`_initialized`). В сингле поднимает накопленное время с диска.
- `AddTime(delta)` — только сингл, только положительные значения.
- `ElapsedSeconds(from, to)` = `Max(0, to - from)` — защита от сейва «из будущего».
- Файл `game_time.save` в `persistentDataPath`, одно число (`double`, `InvariantCulture`, формат F3). Битое значение → warning и старт с 0.
- **Все системы используют `savedAtTime` (метка `GameTime.Now`)**, а не реальное время создания: трупы, сумки, прирученные.
- **UI-префабы (HUD, Inventory), создаваемые в `MainMenu`, обязаны быть в `DontDestroyOnLoad`.** Иначе при смене сцены (`NetworkSceneManager.LoadScene` или обычный `LoadScene`) они уничтожаются, потому что созданы в контексте старой сцены. `InventoryManager.CreateView` делает `DontDestroyOnLoad(_view.gameObject)`.

### GameTimeUpdater (дочерний объект `GameAssets`)

- Тик в `Update` при трёх условиях: не мультиплеер, `Time.timeScale > 0`, `Application.isFocused`. Шаг — `Time.unscaledDeltaTime`.
- Периодический `GameTime.Save()` раз в `_saveInterval = 30` сек, плюс `OnApplicationPause(true)`, `OnApplicationFocus(false)`, `OnApplicationQuit`.

### Карта сейвов

| Система | Папка / файл | Ключ | Когда пишется | Когда удаляется |
| --- | --- | --- | --- | --- |
| Игрок | `Player_{playerId}.save` | `PlayerProgress.PlayerId` | Мутации инвентаря/статов, смерть, `OnApplicationQuit` | Не удаляется |
| Сундук | `Chest_{saveKey}.save` | `ChestInventory.saveKey` | `Save()` при мутациях и `OnDestroy` | Вручную (разрушение) |
| Труп | `Corpses/corpse_{guid}.save` | `Corpse.InstanceId` | `RegisterCorpse` | `UnregisterCorpse` (harvest, despawn по таймеру с параметром, явное удаление) |
| Сумка | `LootBags/lootbag_{guid}.save` | `LootBag.InstanceId` | `RegisterLootBag` | `UnregisterLootBag` (`ForceDespawn`), просрочка при загрузке |
| Приручение | `Taming/taming_{guid}.save` | `Creature.TamingInstanceId` | Регистрация, каждые 10 сек, команды, `SaveAll` | `UnregisterCreature` (смерть, просыпание диким, unclaim), просрочка torpor |
| Мир | чанки (`WorldManager`) | позиция чанка | Таймер `_saveInterval` | — |
| Время | `game_time.save` | — | 30 сек + pause/focus/quit | — |

**Инварианты:**

- Инвентари трупов/сумок/нокаута **не имеют своих файлов** — содержимое лежит внутри JSON владельца (`ChestInventory.IsCorpseInventory` по префиксам `saveKey`).
- На клиенте в мультиплеере запись на диск запрещена: `PlayerProgress.Save`, `ChestInventory.Save`, `LootBagManager.CreateLootBagFromItems` имеют guard `IsMultiplayer && !IsServer`.
- Разделение «забыть» и «удалить»: `Forget*` — только in-memory реестр (выгрузка сцены, `OnDestroy`), `Unregister*` — файл + реестр (окончательное исчезновение).
- Просроченные объекты удаляются **при загрузке**, до спавна: `elapsed >= despawnDuration` для трупов/сумок; для нокаута — `torpor <= 0` после пересчёта.

### LoadingScreenManager (компонент на `GameAssets`)

- Задачи регистрируются как `IEnumerator` (`RegisterTask(name, routine)`), затем `StartLoading()` запускает их **последовательно** через вложенные корутины.
- Фазы: показ экрана → задачи (прогресс `i / count`) → ожидание физики ragdoll `_physicsSettleTime = 2` сек → добивка до `_minShowTime = 1` сек → «Готово» 0.2 сек → скрытие, очистка задач, возврат курсора в locked.
- Все ожидания — `WaitForSecondsRealtime`, работают при `timeScale = 0`.
- Публичный флаг `IsLoading` (по умолчанию `true`) читают `PlayerController.CameraRotation` и `Creature.Update` — во время загрузки камера не вращается, AI существ не тикает.
- `ForceReset()` — аварийный сброс: остановить корутину, очистить задачи, снять флаги, скрыть экран.
- Повторный `StartLoading` во время загрузки — warning и выход.

**Ловушки:**

- `GameTime.Now` в сингле — не дата, а счётчик секунд; сравнивать его с `DateTimeOffset` нельзя.
- `IsLoading` и приватный `_isLoading` — два разных флага; внешний код читает публичный, он снимается только в конце корутины или в `ForceReset`.
- Загрузочный экран живёт на `GameAssets` (DDOL), поэтому его Canvas переживает смену сцен — ссылки на UI назначаются один раз в префабе/сцене MainMenu.


## 13. Строительство

**Файлы:** `Player/PlayerBuildMode.cs`, `Core/WorldManager.cs` (+ `StructureIdentity`, `SerializableStructure`, `ChunkSaveData` внутри него), `Structures/Structure.cs`, `Structures/SnapPoint.cs`

### Режим стройки (`PlayerBuildMode`, на игроке)

- Вход: `StartBuildMode(blueprint, slotIndex)` из хотбара/инвентаря; выход — ПКМ, окончание предметов в слоте (`CheckItemCountAndExit`), смерть игрока. События: `OnBuildActive`, `OnStructurePlaced`, `OnBuildExit`.
- Тип структуры определяется **по тегу префаба**: `Foundation`, `Wall`, `Ceiling`, `Door`, `DoorFrame`, `Gate`, `GateFrame`. Все теги обязаны быть в Tag Manager.
- Пока активен режим, `Update` каждый кадр: расчёт позиции → создание/обновление превью → валидация → цвет (зелёный/красный) → ввод. При `LockCamera` (открыты панели) расчёт пропускается.
- Превью: `Instantiate(placeablePrefab)`, удаляются все `Collider`, `SnapPoint`, `DoorController` и дочерние объекты (кроме двери), назначается `previewMaterial`, слой ставится `Ignore Raycast`.
- Раскладка ввода: ЛКМ — поставить; для фундамента/ворот первый ЛКМ фиксирует позицию и включает вращение мышью (`Mouse.current.delta.x * 0.3`), второй — ставит. Остальные структуры — один клик по снапу. В состоянии `Rotating` камера не вращается (`IsRotatingPreview()` читает `PlayerController.CameraRotation`).

### Позиционирование и снапы

- `SnapPoint` — дочерний объект префаба, задаёт только позицию/поворот; структуру своим ребёнком **не делает**. Поля: `direction`, `attachmentType` (Wall / Ceiling / Door / DoorFrame / Gate / GateFrame / Foundation / Any), `snapRadius` (только для gizmos).
- Фундамент / GateFrame: приоритет — точка крепления под курсором; иначе луч **по направлению взгляда** в землю, автоподбор ближайшей точки соседнего фундамента (дистанция < `foundationGridSize * 0.75`); иначе свободная постановка на земле с включённым вращением; земли нет — превью висит в 10 м перед камерой.
- Стена / DoorFrame / Ceiling / Door: только снап соответствующего типа под курсором (луч из позиции мыши, слой структур, ближайшая точка в пределах `foundationGridSize`). Без снапа позиция невалидна.
- `_baseObject` — объект, на котором найдена точка; при постановке на него добавляется `StructureAttachment` (`attachedTo`, `snapPoint`) — связь хранится ссылкой, не иерархией.

### Валидация

- Фундамент: пять лучей вниз (центр + углы) от нижней грани; если ни один не нашёл землю в пределах высоты фундамента — невалидно. Плюс `OverlapBox` по слою структур с буфером 50%, игнорируются само превью и `_baseObject`.
- Стена / DoorFrame: нужен снап + отсутствие пересечения с другими стенами/проёмами.
- Ceiling: нужен снап + отсутствие другого потолка (проверка фундамента под потолком написана, но отключена).
- Door: достаточно снапа.

### Постановка и списание

- `PlaceStructure`: `Instantiate` префаба в трансформе превью → `StructureAttachment` (если есть база) → `WorldManager.RegisterStructure(placed, item.Id, parentId: null)` → `OnStructurePlaced`.
- Списание одной штуки делает `InventoryManager.HandleStructurePlaced` по выбранному слоту (хотбар или инвентарь), затем `Save` + уведомление хаба.

### `WorldManager` (чанки)

- Сценовый, `Initialize(chunkSize, loadRadiusInChunks, saveInterval)` из `WorldBootstrap` (32 / 2 / 5 сек). `ItemDatabase` берётся из `GameAssets`.
- Ключ чанка = `floor(x / chunkSize), floor(z / chunkSize)`. Файл `World_{имяСцены}_Chunk_{x}_{y}.save` в `persistentDataPath`, перед перезаписью делается `.bak`.
- `RegisterStructure`: новый GUID → `StructureIdentity` на объекте → запись `SerializableStructure` (позиция, кватернион, `itemId`, `parentId`, `ownerPlayerId`) в чанк → пометка «грязный» → **немедленное сохранение**.
- `UnregisterStructure`: удаление записи по `instanceId`, пометка чанка грязным (файл обновится автосейвом).
- Автосейв в `Update` раз в `saveInterval` при наличии грязных чанков; `OnApplicationQuit` → `SaveAllChunks`. Пустой чанк — файл и `.bak` удаляются, чанк убирается из памяти.
- `LoadWorldAsync(playerPosition)`: очистка существующих построек по тегам → чтение файлов чанков **в радиусе `loadRadiusInChunks`** (квадрат, `yield return null` каждые 2 чанка) → `InstantiateLoadedChunks` создаёт объекты по `item.placeablePrefab` и вешает `StructureIdentity`.
- Динамической подгрузки чанков при перемещении игрока нет — мир грузится один раз при входе в сцену.

### `Structure`

- Реализует `IInteractable`, `IInventorySource`, `IImpactSoundProvider`. Основной тип взаимодействия — `OpenTargetInventory`, если есть `ChestInventory`, иначе `None`. Атака обрабатывается в `Interact` при `IsAttack`.
- Здоровье: `maxHealth = 5000`, `InitializeStats()` в `Start` ставит полное. Урон берётся из `PlayerController.GetAttackDamage()`, цифра урона показывается как `Player → Tamed` (зелёная).
- Смерть: `CloseForDestroyedSource(this)` → анимация `BreakLast` + `Shatterer.LastBreak` → содержимое инвентаря в сумку через `InventoryManager.DropAllItemsToBag` → `Destroy(go, 0.5f)` → `OnDeath`.
- Радиальные действия: `pick_up` (выдать предмет и удалить объект), `destroy`, `open_inventory`, `rename` (заглушка).
- `ImpactType`结构的 задаётся полем `_impactType` (по умолчанию `Wood`), не из базы предметов.

### Ловушки

- Теги структур используются и для определения типа, и для очистки мира перед загрузкой — отсутствующий тег ломает и то, и другое.
- `ClearExistingStructures` удаляет объекты по тегам, а не по `StructureIdentity`: любой посторонний объект с таким тегом будет уничтожен.
- Инвентарь структуры — обычный `ChestInventory` со своим файлом `Chest_{saveKey}.save`, отдельно от чанка; в сейве чанка содержимого нет.
- `StructureAttachment` не участвует в сохранении: после загрузки связи между структурами не восстанавливаются (`parentId` пишется, но не читается).


## 14. Предметы, крафт и энграммы

**Файлы:** `Items/Item.cs`, `Crafting/Recipe.cs`, `Crafting/EngramData.cs`, `Crafting/EngramSlotData.cs`, `InventorySystem/InventorySlot.cs`, `InventorySystem/DragContext.cs`, `Core/StatConfigData.cs`, `Core/StatConfigManager.cs`, `Core/LevelEntry.cs`, `Player/AttackAnimationType.cs`

### Предмет (`Item`, ScriptableObject)

- **ID** = имя файла ассета (`OnValidate` синхронизирует `_id` с `name`). Пустой ID → fallback на `name`. Дубликаты ID ловит `ItemDatabase.ItemLookup` (LogError).
- Базовые поля: `itemName`, `description`, `icon`, `maxStack`, `model`, `placeablePrefab`, `isLeftHand`.
- Типы (`ItemType`): `None`, `Food`, `Resource`, `Tool`, `Weapon`, `Armor`, `Placeable`, `Ammo`.
- Еда: `foodRecoveryAmount`, `healthRecoveryAmount`. Опыт за подбор: `experienceOnPickup`.
- Прочность: `hasDurability`, `maxDurability`. В слоте `-1f` = нет прочности, `-2f` в `AddItemAnywhere` = «взять из Item».
- Урон: `damage`, `torporDamage`. Анимация атаки: `attackAnimation` (`AttackAnimationType`: Fists / Axe / Pickaxe / Sickle / Sword / Bow) — определяет и звук удара через `CombatAudioManager`.
- Дальний бой: `isRanged`, `projectileItem` (стрела), `projectileSpeed`, `projectileGravityScale`. Прицеливание: `aimFov` (0 = не менять), `aimBlendTime`.

### Рецепт (`Recipe`, ScriptableObject)

- `craftedItem`, `craftedAmount`, `requiredLevel`, `engramPointsCost`, `experienceReward`.
- `ingredients[]` — `{item, amount}`.
- Поиск: `RecipeDatabase.GetRecipeByName(name)` — ключ = **имя ассета**; `GetRecipeForItem(item)` — по `craftedItem`. Оба словаря ленивые.
- Стоимость энграмм берётся из `recipe.engramPointsCost` (не передаётся снаружи).

### Энграммы (`EngramData`, `EngramSlotData`)

- `EngramSlotData`: `recipe`, `isUnlocked`, `isAvailableByLevel`, `isAvailableByPoints`. `IsEmpty` = `recipe == null`.
- `EngramData.slots` — список всех рецептов. `InitializeFromDatabase(db)` создаёт слоты из `RecipeDatabase.AllRecipes` (все `isUnlocked = false`).
- `UnlockRecipe(recipe)` — ставит `isUnlocked = true` + `NotifyChanged()`.
- `Reset()` — сбрасывает `isUnlocked` у всех, не пересоздаёт список (подписки живы).
- Сериализация: `SerializableEngramSlot {recipeName, isUnlocked}`. `FromSerializable` сначала `InitializeFromDatabase`, затем применяет сохранённые состояния по имени рецепта. Защита от `db == null`.
- Доступность пересчитывается в `PlayerProgress.UpdateEngramAvailability()` при повышении уровня / трате очков: `isAvailableByLevel = Level >= requiredLevel`, `isAvailableByPoints = EngramPoints >= engramPointsCost`.

### Слот инвентаря (`InventorySlot`)

- `item`, `count`, `currentDurability` (internal set). `IsEmpty` = `item == null`.
- `InitializeDurability(item)` — ставит 100f при `hasDurability` (исторический метод, сейчас не используется; реальная инициализация — в `InventoryData.AddItemAnywhere`).
- `SyncDurability()` — если `currentDurability < 0` и у предмета есть прочность, ставит `maxDurability`.

### Контекст перетаскивания (`DragContext`, static)

- Глобальные поля: `draggedItem`, `draggedCount`, `draggedDurability`, `isDragFromChest`, `fromSlotIndex`, `fromOwner`.
- Один на процесс — используется для проверки «тащат ли сейчас из этой сумки» в `LootBag.IsDragInProgressFromThisBag()` (сверка через `ReferenceEquals(ChestUIManager.CurrentSource, this)`).
- Не хранит ссылки на инвентари — только данные и индексы.

### Статы игрока (`StatConfigData`, `StatConfigManager`)

- `StatConfigData` (JSON-сериализуемый): `statTypeString` → `StatType`, `displayName`, `baseValue`, `showPlusButton`, `affectsMaxValue`, `isDynamic`, `displayFormat` (ValueSlashMax / Percentage / DecimalOnly), `progressDirection` (Decreasing / Increasing).
- `StatConfigContainer {stats[]}` — обёртка для `JsonUtility.FromJson`.
- `StatConfigManager.Initialize()` — загружает `Resources/Configs/StatConfig.json`, строит словарь `Dictionary<StatType, StatConfigData>`. Идемпотентен. Вызывается в `PlayerProgress.Awake`.
- `Get(StatType)` — линейный поиск по словарю (не по ключу, а перебором значений).
- Формула максимума: `baseValue * (1 + statLevel * RATE)`, `RATE = 0.1f`. Исключение: `Fortitude` = уровень стата напрямую. Если `affectsMaxValue = false` → максимум = `baseValue`.

### Таблица уровней (`LevelEntry`, `LevelTableData`)

- `LevelEntry {xpToNext, engramPoints}`. `LevelTableData {levels[]}`.
- Загружается из `Resources/LevelTable.json` через `JsonUtility.FromJson`. Кэшируется в `PlayerProgress._levelTable`.
- `GetTotalXPForLevel(n)` — сумма `xpToNext` для уровней 1..n-1. `GetEngramPointsForLevel(n)` — очки за конкретный уровень.
- `StatPointsAvailable` = потенциальный уровень (по накопленному XP) минус текущий `_level`.

### Enum'ы

- `ItemType`: None / Food / Resource / Tool / Weapon / Armor / Placeable / Ammo.
- `AttackAnimationType`: Fists / Axe / Pickaxe / Sickle / Sword / Bow.
- `StatType`: Health / Stamina / Oxygen / Food / Water / Weight / MeleeDamage / MovementSpeed / CraftingSpeed / Fortitude / Torpor / XP.
- `SlotOwner`: Inventory / Hotbar / Chest.
- `DisplayFormat`: ValueSlashMax / Percentage / DecimalOnly.
- `ProgressDirection`: Decreasing / Increasing.

### Инварианты

- Все базы предметов/рецептов/энграмм — ScriptableObject, не MonoBehaviour. Ссылки — в `[GameAssets]`.
- `Item.Id` = имя файла; переименование ассета меняет ID. Ссылки в сейвах по строковому ID.
- `EngramData` не пересоздаётся при загрузке — `Reset()` + `FromSerializable()`, подписки UI не рвутся.
- `DragContext` глобален; при проверке источника обязательна сверка через `ReferenceEquals`, иначе чужой драг считается своим.
- `StatConfigManager.Get` ищет перебором, а не по ключу словаря — O(n), но n мало (~12 статов).


## 15. Экипировка, стрельба и использование предметов

**Файлы:** `Player/PlayerEquipment.cs`, `Player/PlayerRangedCombat.cs`, `Player/PlayerAimingSystem.cs`, `Player/CameraManager.cs`, `Player/ItemUsageSystem.cs`, `Combat/Arrow.cs`, `Combat/ArrowPool.cs`, `Items/ItemHandler.cs`

### Камеры (`CameraManager`)

- Три режима: `ThirdPerson` / `FirstPerson` / `Selfie`. Переключение через приоритеты Cinemachine: неактивные = 0, активные TPS/FPS = 100, Selfie = 150.
- Колесо мыши: вверх → FPS, вниз → TPS (в Selfie колесо уходит в `SelfieCameraOrbit`). K — toggle Selfie (запоминает предыдущий режим).
- При `LockCamera` (панели, пауза) переключение блокируется. Не-локальному игроку `enabled = false` + все vcam Priority = 0 (иначе чужая камера перебивает локальную).
- Событие `OnCameraModeChanged(CameraMode)`.

### Прицеливание (`PlayerAimingSystem`)

- **Прицел UI** (`IsCrosshairVisible`): виден, когда экипировано `isRanged` оружие и камера не в Selfie. Не зависит от `IsAiming`. Событие `OnCrosshairVisibilityChanged`.
- **Зум по ПКМ** (`IsAiming`): только при экипированном `isRanged`, не в Selfie, не при открытых панелях. Целевой FOV = `item.aimFov` (0 = не менять), плавный переход за `item.aimBlendTime`. Базовый FOV запоминается при первом зуме.
- FOV применяется к активной камере через `CinemachineCamera.Lens.FieldOfView`. Событие `OnAimingChanged`.

### Экипировка (`PlayerEquipment`)

- `Equip(item, slotIndex)`: валидация — `slotIndex >= 0` требует, чтобы предмет реально лежал в этом слоте `PlayerProgress` (хотбар 0–9, инвентарь 10+). Несовпадение → warning + отмена.
- Модель предмета (`item.model`) инстансится под `toolAttachPoint` (правая рука) или `toolAttachPointLeft`; удаляется `Pickable` на модели. При смене предмета старая модель уничтожается (`DestroyImmediate` при открытом инвентаре, иначе `Destroy`).
- Для `isRanged` ищется дочерний `ArrowSpawnPoint` на модели лука → передаётся в `PlayerRangedCombat.SetArrowSpawnPoint`.
- `Unequip()` → `Equip(null, -1)`, сброс точки спавна стрелы.
- События `OnEquipped` / `OnUnequipped` — подписываются `InventoryManager.RefreshAllUIs`, `CharacterPreviewManager.RefreshPreview`.
- `GetCurrentEquippedSlot()` возвращает `InventorySlot` из правильного контейнера по глобальному индексу.
- `corpseDragAnchor` — точка захвата трупа для перетаскивания.

### Стрельба (`PlayerRangedCombat`)

- Вызывается из Animation Event `OnArrowReleased` (прокси в `AnimationEvents`).
- Порядок: проверка экипировки `isRanged` → `TryConsumeArrow(projectileItem)` (сначала хотбар, потом основной инвентарь; первая найденная стрела) → точка спавна (`ArrowSpawnPoint` или fallback камера + forward * 0.5) → направление (из точки спавна к точке прицеливания камеры на `_aimDistance = 100`, компенсирует параллакс) → `ArrowPool.GetArrow` → `arrow.Launch(damage + projectile.damage, torpor + projectile.torpor, direction, speed, gravityScale)`.
- Урон и torpor суммируются из лука и стрелы. Владелец стрелы — коллайдеры игрока (`SetOwnerColliders`), чтобы стрела не попадала в стрелявшего.
- Нет стрел → уведомление «Нет стрел!».

### Стрела (`Arrow`, пул)

- `Launch`: `Rigidbody.isKinematic = false`, `useGravity = true`, `linearVelocity = direction * speed`, коллайдер включён (не триггер), `Pickable` выключен.
- Полёт через `FixedUpdate` + `RaycastAll` на `speed * fixedDeltaTime + 0.1` (max `_maxRayDistance = 2`). Попадания сортируются по дистанции; игнорируются коллайдеры владельца и другие стрелы.
- `OnHit`: урон существу (`TakeDamage` с коллайдером и точкой для зон), `isKinematic = true`, коллайдер → триггер, через `ArrowPickupDelay` включается `Pickable`, через `ArrowLifetime` → возврат в пул.
- `OnCollisionEnter` — fallback для случаев, когда Raycast пропустил (тонкие коллайдеры).
- Подбор (`IPickupCallback.OnPickedUp`) → отмена таймеров → возврат в пул.
- `ArrowPool`: синглтон на `GameManagers`, `ObjectPool<Arrow>` с prewarm из `SessionMode.ArrowPoolPrewarm` (20).

### Использование предметов (`ItemUsageSystem`)

- `UseItem(item, count)` — роутер по `ItemType`: Food → `Consume` (AddFood + RecoveryHealth), Weapon/Tool → `EquipWeapon` (заглушка), Armor → `EquipArmor` (заглушка), Placeable → `PrepareToPlace` (заглушка), Resource → `UseResource` (заглушка).
- Реализовано только потребление еды; остальное — TODO.
- Берёт `PlayerSurvivalSystem` с того же GameObject.

### Подбор и удаление (`ItemHandler`, на игроке)

- `PickupItem(item, amount, durability)`: `PlayerProgress.AddItemToPlayerInventory` → опыт за подбор (`item.experienceOnPickup * amount`) → уведомление → Save. Возвращает bool.
- `DestroyItem(obj)`: `WorldManager.UnregisterStructure` (если структура) → `Destroy` → Save. Используется радиальными действиями `pick_up` / `destroy` на структурах.
- `PlayerProgress` берётся с себя, fallback — `LocalPlayer`.

### Ловушки

- `PlayerEquipment.Equip` при открытом инвентаре использует `DestroyImmediate` — это нужно для корректного обновления превью, но может вызывать проблемы, если модель ссылается на другие объекты.
- `PlayerRangedCombat.TryConsumeArrow` берёт первую попавшуюся стрелу без учёта прочности/стека — для стрел это нормально (стек = 1), но если появятся стакающиеся снаряды с прочностью, нужна доработка.
- `Arrow.FixedUpdate` логирует warning при `speed < 0.01` — стрела, застрявшая в геометрии, будет спамить каждый кадр.
- `CameraManager` не обрабатывает случай, когда все три vcam null — `ApplyMode` молча пропустит, камера останется дефолтной.
- `ItemUsageSystem` реализует только еду; вызов `UseItem` для оружия/инструмента/брони ничего не делает (лог, но нет эффекта). Экипировка оружия идёт через `PlayerEquipment.Equip`, а не через этот класс.


## 16. Интерактаблы мира

**Файлы:** `Interactables/ChestController.cs`, `DoorController.cs`, `Pickable.cs`, `Gatherable.cs`, `Drinkable.cs`, `ResourceNode.cs`, `Creatures/Components/CreatureInteractable.cs`

### Общий контракт (`IInteractable`)

- `GetInteractType()` / `GetInteractType2()` — основное и дополнительное действие (E / F / ЛКМ).
- `Interact(InteractContext)` — контекст: `Tool` (AttackAnimationType), `IsAttack`, `isTargetInventory`, `PlayerInteraction`.
- `HasInventory()` / `GetInventory()` — наличие инвентаря (для F).
- `ShouldDetachAfterInteract()` — если true, цель сбрасывается после взаимодействия (исчерпанный ресурс, подобранный предмет).
- Все интерактаблы — MonoBehaviour; отключённые (`enabled = false`) фильтруются в `PlayerInteraction.PickPrimaryInteractTarget()` и `ProcessHitObject()`.

### Сундук (`ChestController`)

- `IInteractable` + `IInventorySource`. Тип: `OpenTargetInventory` (F).
- Анимация: `OnInventoryOpened/Closed` идемпотентны (проверка `_isOpen` перед триггером) — защита от рассинхрона при реентерабельных вызовах.
- `Close()` зовёт `ChestUIManager.Close()` **без проверки `_isOpen`** — решение принимает менеджер, не источник.
- `OnDestroy` → `CloseForDestroyedSource(this)` (работает без LocalPlayer).

### Дверь (`DoorController`)

- Только `IInteractable`, тип `Interact` (E). Инвентаря нет.
- Плавное открытие через `SmoothDampAngle` к `openAngle`; коллайдер становится триггером только во время движения (защита от застревания).
- Защита от спама: повторное E игнорируется, пока дверь едет (`|current - target| > 1°`).
- `_isLogicallyOpen` переключается мгновенно (для UI-текста «Открыть/Закрыть»), визуальный угол догоняет плавно.
- Не сохраняется в сейве — после перезагрузки все двери закрыты.

### Подбираемый предмет (`Pickable`)

- Тип `Pickup` (E). Поля: `item`, `amount`.
- `Interact`: `ItemHandler.PickupItem(item, amount)` из `context.PlayerInteraction` → при успехе `_isPickedUp = true` → `IPickupCallback.OnPickedUp()` (если есть, например у стрелы) или `Destroy`.
- `ShouldDetachAfterInteract()` = `_isPickedUp`.
- Используется на стрелах после попадания (включается через `ArrowPickupDelay`), на предметах в мире, на луте.

### Сбор руками (`Gatherable`)

- Тип `Gather` (E). Атака (ЛКМ) игнорируется.
- Поля: `item`, `maxGatherAmount`, `amountPerGather`, `emptyVersion` (опциональная модель после истощения).
- За одно E выдаётся `min(amountPerGather, remaining)`. При достижении лимита — `_isDepleted = true`, спавн `emptyVersion`, `Destroy`.
- Выдача через `GameObject.FindGameObjectWithTag("Player")` → `ItemHandler.PickupItem`.

### Питьё (`Drinkable`)

- Тип `Drink` (E). Инвентаря нет.
- `Interact`: `PlayerSurvivalSystem.AddWater()` на LocalPlayer (полное восстановление воды).
- Берёт `PlayerController.LocalPlayer` в поле при инициализации — если LocalPlayer ещё не назначен, ссылка останется null.

### Ресурсный узел (`ResourceNode`)

- Два режима: `allowGather` (E, сбор руками) и `allowHarvest` (ЛКМ, добыча инструментом). Тип возвращается как `Gather` или `Harvest` соответственно.
- Разрешения инструментов: `allowFists/Axe/Pickaxe/Sickle` (независимо от глобального `CreatureGlobalConfig`).
- `drops[]` с `totalAmount` на каждый ресурс; `_remainingAmounts` отслеживает остаток.
- Распределение ресурсов: случайная доля от остатка (`avg = ceil(remaining / actionsLeft)`, диапазон `1 .. avg*1.5`), аналогично трупу.
- **Бонусы инструментов** (`ApplyToolBonus`) по имени предмета (contains): дерево ×2 топором / ×0.3 кулаками; солома ×2 киркой / ×0.5 топором; камень ×2 топором; кремень/металл ×2 киркой / ×0.5 топором.
- Визуал: `Animator.SetTrigger("Hit"/"Break"/"BreakLast")`, партиклы `breakEffect`, `Shatterer.Shatter/LastBreak`, `HitDecaler`, опциональное затемнение материала (`enableBreakDarkeningEffect`).
- Финальный звук: `finalDestructionClips[]` (случайный), опционально двухчастный (`isTwoPartDestruction` + `groundImpactClip` с задержкой через `DelayedSoundPlayer`).
- `Deplete`: флаг `_isDepleted`, финальные эффекты, `Destroy` (если `destroyAfterDepleted`).
- `IImpactSoundProvider.GetImpactType()` → `_impactType` (по умолчанию Wood).

### Взаимодействие с существами (`CreatureInteractable`)

- `IInteractable` + `IInventorySource` + `IImpactSoundProvider`. Создаётся кодом в `Creature.Awake`.
- Основной тип (F): `OpenTargetInventory` — если `tamed` или (`TamableKO && knockedOut`). Иначе `None`.
- Дополнительный тип (E): `Interact` — если `TamablePassive` или (`tamed && canBeRidden`). Используется для оседлания/спешивания и пассивного приручения.
- `Interact(context)`: при `isTargetInventory` → `ToggleInventory()` через `ChestUIManager`.
- `GetImpactType()` → `Creature.Data.impactType`, fallback `Flesh`.
- `SetInventory(ChestInventory)` — вызывается при нокауте (`CreatureKnockout`) и загрузке (`TamingManager.SpawnFromData`).
- `OnDestroy` → `CloseForDestroyedSource(this)`.

### Поиск целей (`PlayerInteraction`)

- Raycast + SphereCast (0.35) из `Head` вперёд на `_playerInteractionRadius`.
- `FindInteractableRoot`: подъём по иерархии (до 10 уровней) с приоритетом: активный `Corpse` → живой `Creature` → любой `IInteractable`.
- `ProcessHitObject`: если на объекте есть активный `Corpse`, фильтруются `Creature` и `CreatureInteractable` (иначе они перехватывают E на трупе).
- `PickPrimaryInteractTarget`: приоритет Corpse → прочие IInteractable (кроме RadialMenu и CreatureInteractable) → fallback.
- Триггеры: `OnTriggerEnter/Exit` добавляют/убирают цели через те же методы.

### Ловушки

- `Drinkable._localPlayer` берётся в момент инициализации поля, а не в `Interact` — если объект создан до назначения LocalPlayer, питьё не работает.
- `Gatherable.GiveResource` ищет игрока по тегу `"Player"` — в мультиплеере выдаст ресурсы не тому.
- `ResourceNode.ApplyToolBonus` определяет тип ресурса по `itemName.Contains(...)` — хрупкая зависимость от локали и именования.
- `DoorController` не сериализует состояние — после перезагрузки все двери закрыты, даже если были открыты.
- `CreatureInteractable.GetInteractType` возвращает `None` для диких не-KO существ — они невидимы для F, но E по ним может работать через `GetInteractType2` (пассивное приручение).







## Сетевая готовность

→ Вынесено в отдельную папку: `network/`. Точка входа — `network/00-network-overview.md`.
Там: стратегия, метод аудита, глоссарий, аудиты по системам, чеклист «переделать до сети».


