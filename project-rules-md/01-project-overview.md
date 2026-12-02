# 01. Project Overview

## Что это

ARK Survival Evolved clone на Unity 6.5. Синглплеер, мультиплеер.
Стиль: сурвайвал, крафт, строительство, приручение динозавров, PvE/PvP.

**Версия Unity:** 6000.5.0f1 (Unity 6.5)
**Рендер:** URP
**Язык:** C# (.NET Standard 2.1)

## Стек

| Пакет           | Назначение                                   |
| --------------- | -------------------------------------------- |
| Input System    | Все контролы (`MyInputActions.inputactions`) |
| Addressables    | Загрузка ассетов (задел)                     |
| TextMeshPro     | UI + world text                              |
| Localization    | Мультиязычность                              |
| Cinemachine     | Камеры (TPS/FPS/Selfie)                      |
| Newtonsoft.Json | Сериализация сейвов                          |

## Структура проекта

Assets/  
├── Animations/  
├── Art/  
├── Audio/  
├── Data/ ← ScriptableObjects (ItemDatabase, CreatureDatabase, RecipeDatabase, GameSettings)  
├── InputSystem/  
├── Localization/  
├── Resources/ ← LevelTable.json, Configs/StatConfig.json  
├── Scenes/ ← MainMenu, GameWorld  
├── Scripts/ ← весь C#  
├── Settings/  
├── Shaders/  
└── TextMesh Pro/

## Ссылки на документацию

**Unity:**

- [Unity 6 Manual](https://docs.unity3d.com/6000.0/Documentation/Manual/)
- [Scripting API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/)
- [URP](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@16.0/manual/)
- [Addressables](https://docs.unity3d.com/Packages/com.unity.addressables@1.21/manual/)
- [Input System](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.7/manual/)
- [Localization](https://docs.unity3d.com/Packages/com.unity.localization@1.4/manual/)

**ARK-референс:**

- [ARK Wiki](https://ark.wiki.gg/wiki/ARK_Survival_Evolved_Wiki)
- [ARK Dev Kit](https://devkit.ark.wiki.gg/)

**Паттерны:**

- [Game Programming Patterns](https://gameprogrammingpatterns.com/)
- [Unity Best Practices](https://resources.unity.com/games/unity-best-practices-guide-2022-lp)

---

## Структура сцен (верхний уровень)

**MainMenu:**
[Scene_MainMenu_Hierarchy_AI_Context.md](./project-rules-md/Scene_MainMenu_Hierarchy_AI_Context.md)
**GameWorld:**
[Scene_GameWorld_Hierarchy_AI_Context.md](./project-rules-md/Scene_GameWorld_Hierarchy_AI_Context.md)



**Архитектурное решение:**

*1. Глобальный слой — `GameAssets` (MainMenu + GameWorld, `DontDestroyOnLoad`)*

- Компоненты прямо на объекте `GameAssets`: `GameAssets`, `LoadingScreenManager`, `AudioManager`, `LanguageManager`. Их `Awake` вызывает Unity — кодом не создаются (иначе дубли).
- `GameAssets` = единая точка доступа к данным: `GameSettings`, `ItemDatabase`, `RecipeDatabase`, `CreatureDatabase`, `CreatureGlobalConfig`, префабы (`PlayerCorpsePrefab`, `LootBagPrefab`), ссылки UI (`CharacterPreviewImageRect`, `PanelsUIController`), конфиги (`NotificationSoundConfig`, `RadialMenuGlobalConfig`). Ссылки проверяются в `ValidateReferences()` (LogError при пустых).
- Дочерние GameObject'ы создаются в `Awake` через `CreateChildManager<T>()`:
  - `InventoryEventsHub` — глобальный хаб событий инвентаря;
  - `GameController` — `Initialize(GameSettings)` → `SessionMode.Initialize(settings)`, сохранение прогресса в `OnApplicationQuit`, `QuitGame()`;
  - `GameTimeUpdater` — после создания вызывается `GameTime.Initialize()`.
- `PlayerProgress` **больше не глобальный менеджер** (создание в `GameAssets` закомментировано) — это компонент игрока, доступ через `player.GetComponent<PlayerProgress>()`.
- Защита от дубликата: повторный `GameAssets` при возврате в MainMenu уничтожает свой GameObject целиком; `Instance` сбрасывается в `OnDestroy` только у primary-экземпляра (`_isPrimary`).
- Дочерним менеджерам `DontDestroyOnLoad` не вызывается — наследуется от родителя.

*2. Режим сессии — `SessionMode` (static)*

- Кэширует `GameSettings`; инициализируется из `GameController.Initialize`.
- `IsMultiplayer`, `ShouldPauseTimeScale`, `DeathScreenFreezesWorld`, `SingleplayerPauseTimeScale`.
- `IsServer` = `!IsMultiplayer || NetworkManager.Singleton.IsServer` — используется как guard для сейвов и спавна лута (на клиенте no-op).
- Централизованные значения: время жизни трупов/сумок/стрел, размеры инвентарей существ и трупов, параметры пула стрел.

*3. Сценовый мир-слой — `WorldBootstrap` на `WorldManagers` (GameWorld)*

- Не `DontDestroyOnLoad` — умирает вместе со сценой; синглтон с защитой от дубликата.
- В `Awake` менеджеры **не** создаются (порядок `Awake` между объектами не гарантирован) — только в `Start` → корутина.
- Создаёт через `AddComponent` + `Initialize(...)`: `CorpseManager`, `LootBagManager`, `TamingManager`, `WorldManager(chunkSize, loadRadiusInChunks, saveInterval)`.
- Настройки чанков сериализуются на самом `WorldBootstrap`.

*4. Сценовый UI-слой (GameWorld)*

- `GameManagers`: `HUDManager`, `UIManager`, `PauseManager`, `DeathScreenManager`, `NotificationManager`, `TooltipManager`, `ContextMenuManager`, `CharacterPreviewManager` [off], `CombatAudioManager`, `ArrowPool`, `AimUI`, `EntityInfoPanelManager`, `DamageNumberPool`, **`ChestUIManager`** (перенесён сюда с `InventoryManager`).
- `PanelsController`: `PanelsUIController`, `RadialMenuController`.
- Игрок: `PlayerController`, `PlayerSurvivalSystem`, `PlayerProgress`, `InventoryManager` — на `---Player---` / дочернем `InventoryManager`, создаются в рантайме.
- UI-презентация — отдельные Canvas'ы под `UICanvases` (HUD, Inventory, RadialMenu, Pause, DeathScreen, ContextMenu, Notifications, EntityInfo, DamageNumber и т.д.), логика — в менеджерах выше.

*5. Сетевой слой (задел NGO)*

- `NetworkStarter` в MainMenu: `NetworkManager`, `UnityTransport`, `MainMenuNetwork`.
- Хост: `StartHost()` → при успехе `NetworkManager.SceneManager.LoadScene("GameWorld", Single)`; при `false` сцена не грузится.
- Клиент: только `StartClient()`, сцену получает от хоста через SceneEvent (`EnableSceneManagement`).
- Обычный `SceneManager.LoadScene` для сетевой игры не используется — иначе динамические `NetworkObject`'ы (игрок) уничтожаются.

*6. Правила размещения новых менеджеров*

- Нужен между сценами / без UI-ссылок → дочерний объект `GameAssets`.
- Нужны ссылки на сценовый UI → компонент на `GameManagers` / `PanelsController`.
- Живёт только в мире и грузит сейвы → создаётся `WorldBootstrap`'ом на `WorldManagers`.
- Полный дамп иерархии: `Scene_GameWorld_Hierarchy_AI_Context.md`, `Scene_MainMenu_Hierarchy_AI_Context.md` (+ скриншот `Screenshots/scene-hierarchy.png` при необходимости).

**Порядок загрузки GameWorld:**

1. `WorldBootstrap.Awake` — только `Instance`, без создания менеджеров.
2. `WorldBootstrap.Start` → `BootstrapRoutine()`: ожидание `GameAssets.Instance` (таймаут 5 с → LogError и выход).
3. `CreateWorldManagers()` — 4 менеджера + `Initialize`.
4. Ожидание `PlayerController.LocalPlayer` (регистрируется в `PlayerController.Awake`), затем `yield return null`, чтобы отработал `PlayerController.Start()`.
5. Берётся позиция игрока (fallback `(140, 10, 1)`), `LoadingScreenManager.RegisterTask(...)` × 4: трупы → сумки → прирученные → мир (`LoadWorldAsync(playerPos)`).
6. `yield return null` → `lsm.StartLoading()`.

## Правила работы в чате + Формат выдачи файлов в чате

**Главное:** не пиши сразу весь код. Обсуждаем → идём по пунктам → после каждого пункта тестируем → чиним баги → только потом дальше.

**Пиши cs-код отформатированным (да и любой друго код) с подсветкой синтаксиса**  
**Не пиши сразу весь код.** Сначала обсуждаем подход, потом идём по пунктам.  
**Не пиши код (или пиши минимально) в обсуждениях, обсуждай кратко и заостряй внимание только на важных моментах.** Предлагай сразу лучший вариант решения на твой взгяд, если есть другие решения просто скажи о их существовании, и если я захочу о них узнать я спрошу и ты тогда расскажешь.  
**После каждого пункта — тест.** Подтвердили → идём к следующему. Есть баги — чиним до перехода.  
**Если пришли логи/описание бага — не строй предположения сразу.** Задавай вопросы: в какой ситуации, скриншоты, логи, актуальные файлы.  
**Если правишь мои файлы/методы не удаляй комментарии, тултипы полей, добавляй комментарии правок.** Также добавляй описания классов/полей/методов. То что нужно удалить из кода - не удаляй, а комментируй с пометкой //удалить.  
**После закрытия пункта — обновления файлов правил проекта и коммит на русском** (краткий) + обновление `03-current-state.md` и `04-todo-bugs.md`.  
**Файлы, которые ассистент должен прикреплять к новому чату:** все 5 файлов в `project-rules-md/rules/` + актуальные `.cs` файлы по теме.

**Формат выдачи `.md`-файла (обязательно):**
   - Весь файл оборачивается в **четыре бэктика** (`` ````md ``) — это **единственное** место, где используются бэктики. Они обозначают, что это именно `.md`-разметка.
   - **Внутри файла тройные бэктики не используются вообще** — ни для `md`, ни для `csharp`, ни для чего-либо ещё.
   - Код внутри файла оформляется **отступом в 4 пробела** — Markdown покажет его как код-блок, а парсер чата не сломается.
   - Если нужно показать код именно с ` ```csharp ` — это делается **после** закрытия ` ````md `, отдельным блоком в чате, не внутри `.md`.
   - **Один файл в сообщении** → маркеры `===== НАЧАЛО/КОНЕЦ ФАЙЛА =====` не нужны, достаточно ` ````md ` … ` ```` `.
   - **Несколько файлов в одном сообщении** → перед каждым файлом обычным текстом писать `Файл 1: <путь>`, `Файл 2: <путь>` и т.д., и каждый оборачивать в свой ` ````md `.
   - Если файл длинный и разбит на части — в конце каждой части писать `===== ПРОДОЛЖЕНИЕ СЛЕДУЕТ =====`, а в начале следующей — `===== ПРОДОЛЖЕНИЕ ФАЙЛА: <путь> =====`.
