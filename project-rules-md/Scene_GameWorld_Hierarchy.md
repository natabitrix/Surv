### Иерархия сцены: GameWorld
```text
├── WorldBootstrap
│      ✓ WorldBootstrap
├── GameAssets
│   │  ✓ GameAssets
│   ├── ToolTipManager
│   │   │  ✓ TooltipManager
│   │   └── TooltipCanvas
│   │          ✓ Canvas
│   │          ✓ CanvasScaler
│   │          ✓ GraphicRaycaster
│   │          ✓ CanvasRenderer
│   ├── NotificationManager
│   │   │  ✓ NotificationManager
│   │   ├── NotificationLeftCanvas
│   │   │      ✓ Canvas
│   │   │      ✓ CanvasScaler
│   │   │      ✓ GraphicRaycaster
│   │   │      ✓ CanvasRenderer
│   │   │      ✓ VerticalLayoutGroup
│   │   └── NotificationTopCanvas
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       │  ✓ CanvasRenderer
│   │       └── NoteTopUI [выкл]
│   │              ✓ CanvasRenderer
│   ├── LoadingScreenManager
│   │   │  ✓ LoadingScreenManager
│   │   └── LoadingScreenCanvas [выкл]
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       │  ✓ CanvasRenderer
│   │       ├── LoadingScreenBackground [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ Image
│   │       └── LoadingScreenProggressBar [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ Image
│   │              ✓ LayoutElement
│   ├── PauseManager
│   │   │  ✓ PauseManager
│   │   └── PauseCanvas [выкл]
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       │  ✓ CanvasRenderer
│   │       ├── FullOverlay [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ Image
│   │       ├── PausePanel [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ ContentSizeFitter
│   │       │      ✓ LayoutElement
│   │       │      ✓ VerticalLayoutGroup
│   │       └── SettingsPanel [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ VerticalLayoutGroup
│   ├── PanelsUIController
│   │      ✓ PanelsUIController
│   ├── AudioManager
│   │      ✓ AudioManager
│   ├── LanguageManager
│   │      ✓ LanguageManager
│   └── InventoryEventsHub
│          ✓ InventoryEventsHub
├── GameManagers
│   ├── InventoryManager
│   │      ✓ InventoryManager
│   ├── HUDManager
│   │   │  ✓ HUDManager
│   │   └── HUDView
│   │       │  ✓ HUDView
│   │       └── HUDCanvas
│   │              ✓ Canvas
│   │              ✓ CanvasScaler
│   │              ✓ GraphicRaycaster
│   ├── AimUI
│   │   │  ✓ AimUI
│   │   └── AimCanvas
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       └── AimCrosshair [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ Image
│   ├── ChestUIManager
│   │      ✓ ChestUIManager
│   ├── RadialMenuController
│   │   │  ✓ RadialMenuController
│   │   └── RadialMenuCanvas [выкл]
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       └── Panel [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ Image
│   ├── ArrowPool
│   │      ✓ ArrowPool
│   ├── CombatAudioManager
│   │      ✓ CombatAudioManager
│   ├── EntityInfoPanelManager
│   │   │  ✓ EntityInfoPanelManager
│   │   └── EntityInfoCanvas
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       └── EntityInfoPanel [выкл]
│   │              ✓ VerticalLayoutGroup
│   │              ✓ EntityInfoPanel
│   │              ✓ ContentSizeFitter
│   ├── DamageNumberPool
│   │   │  ✓ DamageNumberPool
│   │   └── DamageNumberCanvas
│   │          ✓ Canvas
│   │          ✓ CanvasScaler
│   │          ✓ GraphicRaycaster
│   ├── DeathScreenManager
│   │   │  ✓ DeathScreenManager
│   │   └── DeathScreenCanvas [выкл]
│   │       │  ✓ Canvas
│   │       │  ✓ CanvasScaler
│   │       │  ✓ GraphicRaycaster
│   │       │  ✓ CanvasRenderer
│   │       └── FullOverlay [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ Image
│   └── CreatureSpawner [выкл]
│          ✓ CreatureSpawner
├── MainCamera
│      ✓ Camera
│      ✓ AudioListener
│      ✓ CinemachineBrain
│      ✓ UniversalAdditionalCameraData
│      ✓ UnderwaterEffects
├── Directional Light
│      ✓ Light
│      ✓ UniversalAdditionalLightData
├── PostProcessing
│   ├── PostProcessingDefaultVolume
│   │      ✓ Volume
│   ├── UnderWaterVolume
│   │      ✓ Volume
│   └── PlayerHurtVolume
│          ✓ Volume
├── EventSystem
│      ✓ EventSystem
│      ✓ InputSystemUIInputModule
├── NavMeshBacker
│      ✓ NavMeshSurface
└── Interactables
    ├── Chest
    │   │  ✓ BoxCollider
    │   │  ✓ ChestController
    │   │  ✓ ChestInventory
    │   │  ✓ Structure
    │   │  ✓ RadialMenu
    │   ├── ChestTop
    │   │      ✓ MeshFilter
    │   │      ✓ MeshRenderer
    │   │      ✓ Animator
    │   └── ChestBottom
    │          ✓ MeshFilter
    │          ✓ MeshRenderer
    ├── LootBox
    │   │  ✓ BoxCollider
    │   │  ✓ ChestController
    │   │  ✓ ChestInventory
    │   │  ✓ Structure
    │   │  ✓ RadialMenu
    │   ├── ChestTop
    │   │      ✓ MeshFilter
    │   │      ✓ MeshRenderer
    │   │      ✓ Animator
    │   └── ChestBottom
    │          ✓ MeshFilter
    │          ✓ MeshRenderer
    ├── ForestLadder
    │      ✓ MeshFilter
    │      ✓ MeshRenderer
    │      ✓ BoxCollider
    └── AxeMetall
           ✓ MeshFilter
           ✓ MeshRenderer
           ✓ MeshCollider
           ✓ Pickable
           ✓ Rigidbody
```
✓ — активные компоненты, ✗ — неактивные, [выкл] — неактивный объект  
*На схеме отображена ограниченная вложенность до 3 уровня.*
