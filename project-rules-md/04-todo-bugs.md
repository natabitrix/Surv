# 04. Todo & Bugs

> Живой трекер. Обновляется после каждого закрытого пункта.
> Долгосрочный план — в `05-roadmap.md`.
> Закрытые баги — в git log, здесь не хранятся.

---

## Сетевая гигиена (до подключения NGO)

→ Полный чеклист: `network/07-refactor-checklist.md`.

---

## 🐛 Открытые баги

> Подтверждённые проблемы с известным воспроизведением или очевидной ошибкой в коде.
- [ ] **`PlayerInputHandler.OnEnable` падает с NRE, если `_hotbarActions` не инициализирован** — `OnEnable` вызывается из `SetPlayerId` до `Start`, а `_hotbarActions` создаётся в `Start`. Нужно перенести инициализацию в `Awake` и добавить null-проверки для `InputActionReference`. Файл: `PlayerInputHandler.cs`.
- [ ] **`EngramUI.OnEngramPointsChanged` обращается к удалённому `InventoryView.engramPointsText`** — теперь текст обновляется через `InventoryView.SetEngramPoints(int)`. Файл: `EngramUI.cs`.
- [ ] **`MainMenuManager` и `MainMenuNetwork` дублируют ответственность** — `MainMenuNetwork` знает про кнопки, `MainMenuManager` — про сеть. Требуется разделение: `MainMenuNetwork` только сеть, `MainMenuManager` — UI и блокировка кнопок. Файлы: `MainMenuManager.cs`, `MainMenuNetwork.cs`.
- [ ] **`CurrentSource is Creature` в `InventoryManager.DropItemsFromChest`** — источник инвентаря существа всегда `CreatureInteractable`, проверка никогда не срабатывает → `TamingManager.UpdateSave` не вызывается после «выбросить всё» из нокаутнутого существа → при перезагрузке предметы возвращаются. Файл: `InventoryManager.cs`.
- [ ] **`CreatureRiding._cameraManager` никогда не назначается** — в `Awake` `_rider == null`, поэтому `_cameraManager` остаётся null → обнуление `look` в Selfie не работает → существо продолжает поворачиваться мышью. Файл: `CreatureRiding.cs`.
- [ ] **`RidingController` не имеет `OnApplicationPause` / `OnApplicationFocus`** — при сворачивании игры состояние езды не сбрасывается. Файл: `RidingController.cs`.
- [ ] **`CreatureCommands.ExecuteRadialAction` без null-проверок** — обращается к `_creature.Riding` и `_creature.Interactable` без проверки; при вызове до инициализации возможен NRE. Файл: `CreatureCommands.cs`.
- [ ] **`Creature.Start` перезаписывает статы максимумами** — `health = maxHealth`, `stamina = maxStamina`, `food = maxFood` выполняются **после** `TamingManager.SpawnFromData`, который восстановил значения из сейва → прирученные/нокаутнутые существа загружаются с полными статами. Файл: `Creature.cs`.
- [ ] **`CreatureCombat.FindNearestEnemy` использует `GetComponent<Creature>` вместо `GetComponentInParent`** — враг, задетый за кость, игнорируется. Нарушает инвариант раздела 8. Файл: `CreatureCombat.cs`.
- [ ] **`ChaseAndAttack` тоже `GetComponent<Creature>`** — при передаче трансформа кости прирученный считает цель игроком (`_isAttackingPlayer = true`) и бьёт LocalPlayer. Файл: `CreatureCombat.cs`.
- [ ] **`Creature.IsSinglePlayerLoading()` без null-проверки** — `LoadingScreenManager.Instance.IsLoading` без проверки Instance → NRE, если существо тикает до появления менеджера. Файл: `Creature.cs`.
- [ ] **`DamageNumber.GetDamageColor`: Wild → Player/Tamed даёт жёлтый** — по комментарию «дикий игрока — не показывать», но код показывает жёлтый. Правило в коде и в описании расходятся. Файл: `DamageNumber.cs`.
- [ ] **`EntityInfoPanelManager`: `_lingerTime` не работает** — при потере цели `_currentTarget` обнуляется в том же кадре, ветка `if (_currentTarget == null) → Hide()` срабатывает мгновенно. Панель не держится после ухода цели. Файл: `EntityInfoPanelManager.cs`.
- [ ] **`EntityInfoPanel.Refresh`: torpor bar всегда включается** — тултип обещает скрывать при `torpor == 0 && !knockedOut`, но код безусловно ставит `SetActive(true)`. Файл: `EntityInfoPanel.cs`.
- [ ] **`NotificationManager.ShowTopNote`: параллельные корутины не отменяются** — новая нота может быть скрыта таймером предыдущей. Файл: `NotificationManager.cs`.
- [ ] **`GameTimeUpdater` рассинхрон offline/online** — тик на `unscaledDeltaTime` при проверке `timeScale > 0`: при `singleplayerPauseTimeScale` между 0 и 1 время копится в реальном темпе, а симуляция замедлена → деспавн и расход еды расходятся. Файл: `GameTimeUpdater.cs`.
- [ ] **`LoadingScreenManager.Awake` может удалить primary GameAssets** — `Destroy(gameObject)` удаляет весь объект; если порядок Awake иной, менеджер может уничтожить уже primary-объект. Файл: `LoadingScreenManager.cs`.
- [ ] **`PlayerProgress.Save` телепортирует при отсутствии контроллера** — если `_playerController == null` и кэша нет, используется дефолт `(140, 15, 0)`. Файл: `PlayerProgress.cs`.
- [ ] **`Structure.playerController` никогда не присваивается** — код в `Start` закомментирован → NRE при первом ударе по структуре, в `Die` (выдача лута) и `ExecuteRadialAction`. Структуры нельзя ни разрушить, ни подобрать. Файл: `Structure.cs`.
- [ ] **`PlayerBuildMode.CheckItemCountAndExit` берёт слот не у своего игрока** — `GetSlotByIndex` читает `_selectedSlotOwner`, а не переданный owner; `InventoryManager` найден через `FindAnyObjectByType` (может быть чужим). Режим стройки может выйти сразу или не выйти вовсе. Файл: `PlayerBuildMode.cs`.
- [ ] **`Structure.Die` передаёт `structureId` как `ownerPlayerId`** — у сумки владелец = ID предмета, а не игрок. Файл: `Structure.cs`.
- [ ] **`WorldManager.RegisterStructure` всегда с `parentId = null`** — привязки дверей к проёмам и структур к фундаменту после перезагрузки теряются (`InstantiateLoadedChunks` `parentId` не читает). Файл: `WorldManager.cs`.
- [ ] **`WorldManager.UnregisterStructure` не вызывается из `Structure.Die`** — разрушенная структура остаётся в сейве чанка и возрождается при следующей загрузке. Файлы: `WorldManager.cs`, `Structure.cs`.
- [ ] **`StructureIdentity` добавляется без проверки** — при повторной регистрации возможны дубли компонента. Файл: `WorldManager.cs`.
- [ ] **`Drinkable._localPlayer` берётся при инициализации поля** — если объект создан до назначения LocalPlayer, ссылка останется null → питьё не работает. Файл: `Drinkable.cs`.
- [ ] **`Gatherable.GiveResource` ищет игрока по тегу `"Player"`** — в мультиплеере выдаст ресурсы не тому. Файл: `Gatherable.cs`.
- [ ] **`ResourceNode.ApplyToolBonus` определяет ресурс по `itemName.Contains`** — хрупкая зависимость от локали и именования. Файл: `ResourceNode.cs`.
- [ ] **`DoorController` не сериализует состояние** — после перезагрузки все двери закрыты. Файл: `DoorController.cs`.
- [ ] **Сохранение по событию вместо таймера** — `ChestInventory.Save()` вызывается на каждое изменение. В коопе хост пишет файл при каждом чихе. Нужен dirty-флаг + автосейв по таймеру.
- [ ] **`InventorySlot.SyncDurability` vs `InitializeDurability`** — первый ставит `item.maxDurability`, второй хардкод `100f`. Разные значения при разных путях создания предмета.
- [ ] **Крафт: ресурсы разделены между main и hotbar → рецепт серый** — `HasIngredients` на каждом `InventoryData` отдельно, сумма не проверяется. Нужен `PlayerProgress.HasIngredientsTotal`/`ConsumeIngredientsTotal`.
- [ ] **Атака на зажатие E** — должна повторяться, пока зажата. Сейчас `OnAttackInteractFinished` из Animation Event, повтора нет.
- [ ] **«Выбросить всё» из сумки создаёт новую сумку** — `DropItemsFromChest` → `DropAllItemsToBag` всегда создаёт сумку. Нужно: если источник — `LootBag`, просто очистить + `ForceDespawn`.
- [ ] **Хардкод `"player_001"`** — `CreatureTaming` (RegisterCreature, UpdateSave ×3), `CreatureKnockout.KnockOut`, `WorldManager.RegisterStructure`.
- [ ] **`InventoryManager.MoveAllToChest` — сейв приручения не обновляется** — условие `CurrentSource is Creature`, но источник — `CreatureInteractable`. Проверка не срабатывает.
- [ ] **`Corpse.CreateCorpseInventory` — расхождение `Data.size` и `ChestInventory.size`** — при передаче существующего инвентаря `Data.slots` сохраняются, но `size` может остаться старым.

---

## 🔍 Проверить

> Потенциальные проблемы из анализа кода. Могут быть уже неактуальны, ложными срабатываниями или требовать подтверждения воспроизведением.

- [ ] **`CorpseManager.RemoveAliveComponentsFromCreatureCorpse`** — проверить, что `Animator` не остаётся включённым при загрузке трупа (`HealthMaterialBlender` требует T-позу).
- [ ] **`PlayerEquipment.Unequip` при поломке** — вызывается при `durability <= 0`, но `ItemHandler.DestroyItem` может не сработать (нет проверки).
- [ ] **`LootBagManager.CreateLootBagFromItems` при `items.Count == 0`** — warning не должен ронять создание. Проверить.
- [ ] **`InventoryUI.RefreshUI` при `equipment == null`** — возможен NRE. Добавить проверку.
- [ ] **`ChestController.OnDestroy`** — проверить, что не удаляет `Chest_*.save` при выходе в MainMenu (`IsCorpseInventory` для сундука = false, но `Save()` вызывается).
- [ ] **`Corpse.Awake` → `_creature == null`** — для ручного трупа игрока `_breakEffect` берётся из инспектора; проверить, что поле заполняется.
- [ ] **`Corpse` поля `centerBone` / `interactionAnchor`** — закомментированы. Если не нужны — удалить из класса.
- [ ] **`Creature.Awake` → `AddComponent<Corpse>()`** — порядок `AddComponent` и `Awake` может сыграть злую шутку; убедиться, что `_creature` в `Corpse` заполняется до первого использования.
- [ ] **`Creature.Awake` → `AddComponent<RagdollController>()`** — `RagdollControllerRagdollSettings` не передаётся в `RagdollController.ragdollSettings` (остаётся null).
- [ ] **`CreatureRiding`** — `RiderAttachPoint` и `DismountOffset` берутся из `Creature` в `Awake`; проверить, что ссылки живы после `AddComponent`.
- [ ] **`CreatureInteractable._interactionCollider`** — два разных поля с `Creature.InteractionCollider`; в `Creature.Awake` после `AddComponent` ссылка передаётся, но проверить порядок.
- [ ] **`Corpse.Awake` → `UnregisterCorpse(InstanceId)`** — удаляет файл сейва; сейчас не стреляет (InstanceId пуст), но проверить при сетевом спавне.
- [ ] **`CreatureKnockout.ExitKnockoutState`** — `CloseForDestroyedSource` вызывается до проверки `!tamed`; при приручении окно закрывается (возможно, это правильное поведение — уточнить).
- [ ] **`PlayerBuildMode.Update`** — `Mouse.current.delta` читается после `HandleInput`, где ЛКМ может уже поставить структуру; проверить «дёргание» при постановке фундамента.
- [ ] **`CameraManager.ApplyMode` при всех vcam == null** — молча пропускает, камера остаётся дефолтной.
- [ ] **`ItemUsageSystem.UseItem`** — реализовано только потребление еды; Weapon/Tool/Armor/Placeable/Resource — заглушки (лог, но нет эффекта). Уточнить, планируется ли реализация.
- [ ] **`Arrow.FixedUpdate` спамит warning при `speed < 0.01`** — стрела, застрявшая в геометрии, логирует каждый кадр.
- [ ] **`LootBag._capsuleCollider`** — сериализуется, но нигде не используется. Мёртвое поле.
- [ ] **`LootBag.CloseInventory()` проверяет `_isOpen`** — расходится с правилом «источник не решает по своему флагу».

---

## 🚧 В работе (текущий спринт)

- [ ] **Фикс-сессия после рефакторинга Creature** — проверить, что все автодобавляемые компоненты получают нужные ссылки из `Creature`.
- [ ] **`SettingsController`** — единая система настроек (MainMenu + Pause), JSON-хранение, громкость, качество, язык.

---

## 🧊 Отложено

- [ ] **«Кто ударил игрока»** — для `AttackOwnerTarget`.
- [ ] **Пищевая цепочка** — дикие бьют диких.
- [ ] **`Creature.cs` рефакторинг** — файл ~600 строк, AI/боевка/приручение/анимация смешаны.
- [ ] **`FindWildTarget` каждый кадр** — `OverlapSphere` в `Update`. Оптимизация: раз в 0.2 сек.
- [ ] **UI заголовок чужого инвентаря** — показать `OwnerPlayerId` / имя существа.
- [ ] **`EntityInfoPanel`** — показывать владельца для `LootBag` и `Corpse`.

---

## 📋 Ближайшее (следующая сессия)

- [ ] **Шаг 3.2 (`08-refactor-plan-nplayers.md`)** — `InventoryManager` + `ChestUIManager` per-player (Scoped-состояние).