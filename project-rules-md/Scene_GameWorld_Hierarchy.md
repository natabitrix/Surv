### Иерархия сцены: GameWorld
```text
├── 📦GameAssets
│   │  ✓ GameAssets
│   │  ✓ LoadingScreenManager
│   │  ✓ AudioManager
│   │  ✓ LanguageManager
│   └── LoadingScreenCanvas [выкл]
│       │  ✓ Canvas
│       │  ✓ CanvasScaler
│       │  ✓ GraphicRaycaster
│       │  ✓ CanvasRenderer
│       ├── LoadingScreenBackground [выкл]
│       │   │  ✓ CanvasRenderer
│       │   │  ✓ Image
│       │   └── LoadingScreenContent [выкл]
│       │       │  ✓ CanvasRenderer
│       │       │  ✓ ContentSizeFitter
│       │       │  ✓ LayoutElement
│       │       │  ✓ VerticalLayoutGroup
│       │       └── Status Text (TMP) [выкл]
│       │              ✓ CanvasRenderer
│       │              ✓ TextMeshProUGUI
│       └── LoadingScreenProggressBar [выкл]
│              ✓ CanvasRenderer
│              ✓ Image
│              ✓ LayoutElement
├── 🏁WorldBootstrap (WorldManagers)
│      ✓ WorldBootstrap
├── 🕹️GameManagers
│      ✓ HUDManager
│      ✓ UIManager
│      ✓ PauseManager
│      ✓ DeathScreenManager
│      ✓ NotificationManager
│      ✓ TooltipManager
│      ✓ ContextMenuManager
│      ✗ CharacterPreviewManager
│      ✓ CombatAudioManager
│      ✓ ArrowPool
│      ✓ AimUI
│      ✓ EntityInfoPanelManager
│      ✓ DamageNumberPool
│      ✓ ChestUIManager
├── 📟PanelsController
│      ✓ PanelsUIController
│      ✓ RadialMenuController
├── 📽️Cameras
│   ├── Directional Light
│   │      ✓ Light
│   │      ✓ UniversalAdditionalLightData
│   ├── MainCamera
│   │      ✓ Camera
│   │      ✓ AudioListener
│   │      ✓ CinemachineBrain
│   │      ✓ UniversalAdditionalCameraData
│   │      ✓ UnderwaterEffects
│   ├── ThirdPersonPlayerFollowCamera [выкл]
│   │      ✓ CinemachineCamera
│   │      ✓ CinemachineFollow
│   │      ✓ CinemachineRotateWithFollowTarget
│   │      ✓ CinemachineDeoccluder
│   │      ✓ CinemachineImpulseListener
│   ├── FirstPersonCamera [выкл]
│   │      ✓ CinemachineCamera
│   │      ✓ CinemachineFollow
│   │      ✓ CinemachineRotateWithFollowTarget
│   │      ✓ CinemachineDeoccluder
│   │      ✓ CinemachineImpulseListener
│   ├── SelfieCamera [выкл]
│   │      ✓ CinemachineCamera
│   │      ✓ CinemachineImpulseListener
│   │      ✓ SelfieCameraOrbit
│   ├── PostProcessingDefaultVolume
│   │      ✓ Volume
│   ├── UnderWaterVolume
│   │      ✓ Volume
│   ├── PlayerHurtVolume
│   │      ✓ Volume
│   └── CharacterPreviewCamera [выкл]
│          ✓ Camera
│          ✓ UniversalAdditionalCameraData
├── 🖼️UICanvases
│   ├── HUDCanvas [выкл]
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── Container [выкл]
│   │       │  ✓ VerticalLayoutGroup
│   │       │  ✓ CanvasRenderer
│   │       ├── OtherStats [выкл]
│   │       │   │  ✓ VerticalLayoutGroup
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✗ Image
│   │       │   ├── Health [выкл]
│   │       │   ├── Stamina [выкл]
│   │       │   ├── Food [выкл]
│   │       │   ├── Water [выкл]
│   │       │   └── Weight [выкл]
│   │       └── PlayerStats [выкл]
│   │              ✓ VerticalLayoutGroup
│   │              ✓ CanvasRenderer
│   │              ✗ Image
│   ├── InteractionCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── InteractionUI [выкл]
│   │       └── Text (TMP) [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ TextMeshProUGUI
│   ├── ➕AimCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── AimCrosshair [выкл]
│   │          ✓ CanvasRenderer
│   │          ✓ Image
│   ├── 🦖EntityInfoCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── EntityInfoPanel [выкл]
│   │       │  ✓ VerticalLayoutGroup
│   │       │  ✓ EntityInfoPanel
│   │       │  ✓ ContentSizeFitter
│   │       ├── PanelBg [выкл]
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✓ Image
│   │       │   │  ✓ Shadow
│   │       │   │  ✓ LayoutElement
│   │       │   └── PanelBgMask [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ Image
│   │       │          ✓ RectMask2D
│   │       ├── NameText [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ TextMeshProUGUI
│   │       ├── StatusText [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ TextMeshProUGUI
│   │       ├── BehaviorText [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ TextMeshProUGUI
│   │       ├── HealthBar [выкл]
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✓ Image
│   │       │   ├── HealthFill [выкл]
│   │       │   │      ✓ CanvasRenderer
│   │       │   │      ✓ Image
│   │       │   └── HealthText [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ TextMeshProUGUI
│   │       ├── TorporBar [выкл]
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✓ Image
│   │       │   ├── TorporFill [выкл]
│   │       │   │      ✓ CanvasRenderer
│   │       │   │      ✓ Image
│   │       │   └── TorporText [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ TextMeshProUGUI
│   │       ├── FoodBar [выкл]
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✓ Image
│   │       │   ├── FoodFill [выкл]
│   │       │   │      ✓ CanvasRenderer
│   │       │   │      ✓ Image
│   │       │   └── FoodText [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ TextMeshProUGUI
│   │       └── TamingBar [выкл]
│   │           │  ✓ CanvasRenderer
│   │           │  ✓ Image
│   │           ├── TamingFill [выкл]
│   │           │      ✓ CanvasRenderer
│   │           │      ✓ Image
│   │           └── TamingText [выкл]
│   │                  ✓ CanvasRenderer
│   │                  ✓ TextMeshProUGUI
│   ├── DamageNumberCanvas
│   │      ✓ Canvas
│   │      ✓ CanvasScaler
│   │      ✓ GraphicRaycaster
│   ├── DamageVignetteCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── DamageVignette
│   │          ✓ CanvasRenderer
│   │          ✓ Image
│   ├── 🎒InventoryCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   ├── TopButtons [выкл]
│   │   │   │  ✓ CanvasRenderer
│   │   │   │  ✗ HorizontalLayoutGroup
│   │   │   ├── InventoryButton [выкл]
│   │   │   │   └── InventoryButtonButton [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ Button
│   │   │   ├── EngramsButton [выкл]
│   │   │   │   └── EngramsButtonButton [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ Button
│   │   │   └── CloseAllButton [выкл]
│   │   │       │  ✓ LayoutElement
│   │   │       └── CloseAllButtonButton [выкл]
│   │   │              ✓ CanvasRenderer
│   │   │              ✓ Button
│   │   ├── EngramsPanel [выкл]
│   │   │   │  ✓ CanvasRenderer
│   │   │   ├── PanelBg [выкл]
│   │   │   │   │  ✓ CanvasRenderer
│   │   │   │   │  ✓ Image
│   │   │   │   │  ✓ Shadow
│   │   │   │   │  ✓ LayoutElement
│   │   │   │   └── PanelBgMask [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ Image
│   │   │   │          ✓ RectMask2D
│   │   │   ├── Header [выкл]
│   │   │   │   └── Title [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ TextMeshProUGUI
│   │   │   └── EngramUI--Engram Slots Scroll View [выкл]
│   │   │       │  ✓ CanvasRenderer
│   │   │       │  ✓ Image
│   │   │       │  ✓ ScrollRect
│   │   │       │  ✓ EngramUI
│   │   │       ├── Viewport [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Image
│   │   │       │      ✓ Mask
│   │   │       └── Scrollbar Vertical [выкл]
│   │   │              ✓ CanvasRenderer
│   │   │              ✓ Image
│   │   │              ✓ Scrollbar
│   │   ├── InventoryPanel [выкл]
│   │   │   │  ✓ HorizontalLayoutGroup
│   │   │   │  ✓ CanvasRenderer
│   │   │   ├── Left [выкл]
│   │   │   │   ├── PanelBg [выкл]
│   │   │   │   │      ✓ CanvasRenderer
│   │   │   │   │      ✓ Image
│   │   │   │   │      ✓ Shadow
│   │   │   │   │      ✓ LayoutElement
│   │   │   │   └── PlayerLeftPanel [выкл]
│   │   │   │          ✓ VerticalLayoutGroup
│   │   │   ├── Center [выкл]
│   │   │   │   ├── PanelBg [выкл]
│   │   │   │   │      ✓ CanvasRenderer
│   │   │   │   │      ✓ Image
│   │   │   │   │      ✓ Shadow
│   │   │   │   │      ✓ LayoutElement
│   │   │   │   ├── PlayerCenterPanel [выкл]
│   │   │   │   │      ✓ VerticalLayoutGroup
│   │   │   │   └── OtherCenterPanel [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ VerticalLayoutGroup
│   │   │   └── Right [выкл]
│   │   │       ├── PanelBg [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Image
│   │   │       │      ✓ Shadow
│   │   │       │      ✓ LayoutElement
│   │   │       ├── PlayerRightPanel [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       └── OtherRightPanel [выкл]
│   │   │              ✓ VerticalLayoutGroup
│   │   ├── HotbarUI--Hotbar
│   │   │      ✓ CanvasRenderer
│   │   │      ✗ Image
│   │   │      ✓ GridLayoutGroup
│   │   │      ✓ HotbarUI
│   │   ├── DragLayer
│   │   │      ✓ CanvasRenderer
│   │   └── ChestUI
│   │          ✓ ChestUI
│   ├── NotificationTopCanvas
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   │  ✓ CanvasRenderer
│   │   └── NoteTopUI [выкл]
│   │       │  ✓ CanvasRenderer
│   │       └── NoteTopLayout [выкл]
│   │           │  ✓ CanvasRenderer
│   │           ├── PanelBg2 [выкл]
│   │           │      ✓ CanvasRenderer
│   │           │      ✓ Image
│   │           │      ✓ Shadow
│   │           ├── Content [выкл]
│   │           └── CloseButton [выкл]
│   │                  ✓ CanvasRenderer
│   │                  ✓ Button
│   │                  ✓ LayoutElement
│   ├── NotificationLeftCanvas
│   │      ✓ Canvas
│   │      ✓ CanvasScaler
│   │      ✓ GraphicRaycaster
│   │      ✓ CanvasRenderer
│   │      ✓ VerticalLayoutGroup
│   ├── ContextMenuCanvas [выкл]
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   │  ✓ CanvasRenderer
│   │   └── FullOverlay [выкл]
│   │       │  ✓ CanvasRenderer
│   │       │  ✓ Image
│   │       │  ✓ CloseOnOutsideClick
│   │       └── Panel [выкл]
│   │           │  ✓ CanvasRenderer
│   │           │  ✓ LayoutElement
│   │           │  ✓ ContentSizeFitter
│   │           │  ✓ VerticalLayoutGroup
│   │           ├── PanelBg2 [выкл]
│   │           │      ✓ CanvasRenderer
│   │           │      ✓ Image
│   │           │      ✓ Shadow
│   │           │      ✓ LayoutElement
│   │           └── ContentPanel [выкл]
│   │                  ✓ CanvasRenderer
│   │                  ✓ VerticalLayoutGroup
│   │                  ✓ ContentSizeFitter
│   ├── ⚪RadialMenuCanvas [выкл]
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   └── Panel [выкл]
│   │       │  ✓ CanvasRenderer
│   │       │  ✓ Image
│   │       ├── Bg [выкл]
│   │       │      ✓ CanvasRenderer
│   │       │      ✓ Image
│   │       │      ✓ Shadow
│   │       ├── RadialMenuButtons [выкл]
│   │       │      ✗ GridLayoutGroup
│   │       ├── CloseRadialMenuButton [выкл]
│   │       │   │  ✓ LayoutElement
│   │       │   └── CloseRadialMenuButtonButton [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ Button
│   │       └── TargetName [выкл]
│   │              ✓ CanvasRenderer
│   │              ✓ TextMeshProUGUI
│   ├── ⏸️PauseCanvas [выкл]
│   │   │  ✓ Canvas
│   │   │  ✓ CanvasScaler
│   │   │  ✓ GraphicRaycaster
│   │   │  ✓ CanvasRenderer
│   │   ├── FullOverlay [выкл]
│   │   │      ✓ CanvasRenderer
│   │   │      ✓ Image
│   │   ├── PausePanel [выкл]
│   │   │   │  ✓ CanvasRenderer
│   │   │   │  ✓ ContentSizeFitter
│   │   │   │  ✓ LayoutElement
│   │   │   │  ✓ VerticalLayoutGroup
│   │   │   ├── PanelBg [выкл]
│   │   │   │   │  ✓ CanvasRenderer
│   │   │   │   │  ✓ Image
│   │   │   │   │  ✓ Shadow
│   │   │   │   │  ✓ LayoutElement
│   │   │   │   │  ✓ LayoutElement
│   │   │   │   └── PanelBgMask [выкл]
│   │   │   │          ✓ CanvasRenderer
│   │   │   │          ✓ Image
│   │   │   │          ✓ RectMask2D
│   │   │   └── Buttons [выкл]
│   │   │       │  ✓ VerticalLayoutGroup
│   │   │       │  ✓ ContentSizeFitter
│   │   │       ├── ResumeButton [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Button
│   │   │       │      ✓ LayoutElement
│   │   │       ├── DieButton [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Button
│   │   │       │      ✓ LayoutElement
│   │   │       ├── SettingsButton [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Button
│   │   │       │      ✓ LayoutElement
│   │   │       ├── ExitToMainMenuButton [выкл]
│   │   │       │      ✓ CanvasRenderer
│   │   │       │      ✓ Button
│   │   │       │      ✓ LayoutElement
│   │   │       └── ExitGameButton [выкл]
│   │   │              ✓ CanvasRenderer
│   │   │              ✓ Button
│   │   │              ✓ LayoutElement
│   │   └── SettingsPanel [выкл]
│   │       │  ✓ CanvasRenderer
│   │       │  ✓ VerticalLayoutGroup
│   │       ├── PanelBg [выкл]
│   │       │   │  ✓ CanvasRenderer
│   │       │   │  ✓ Image
│   │       │   │  ✓ Shadow
│   │       │   │  ✓ LayoutElement
│   │       │   │  ✓ LayoutElement
│   │       │   └── PanelBgMask [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ Image
│   │       │          ✓ RectMask2D
│   │       ├── Title [выкл]
│   │       │   └── Title Text (TMP) [выкл]
│   │       │          ✓ CanvasRenderer
│   │       │          ✓ TextMeshProUGUI
│   │       ├── Settings [выкл]
│   │       │   │  ✓ GridLayoutGroup
│   │       │   │  ✓ SettingsPanelController
│   │       │   ├── Language [выкл]
│   │       │   └── Volume [выкл]
│   │       └── ApplyButtons [выкл]
│   │           │  ✓ HorizontalLayoutGroup
│   │           ├── ApplyButton [выкл]
│   │           │      ✓ CanvasRenderer
│   │           │      ✓ Button
│   │           └── CanselButton [выкл]
│   │                  ✓ CanvasRenderer
│   │                  ✓ Button
│   └── 🪦DeathScreenCanvas [выкл]
│       │  ✓ Canvas
│       │  ✓ CanvasScaler
│       │  ✓ GraphicRaycaster
│       │  ✓ CanvasRenderer
│       └── FullOverlay [выкл]
│           │  ✓ CanvasRenderer
│           │  ✓ Image
│           └── DeathScreenPanel [выкл]
│               │  ✓ CanvasRenderer
│               │  ✓ ContentSizeFitter
│               │  ✓ LayoutElement
│               │  ✓ VerticalLayoutGroup
│               ├── PanelBg [выкл]
│               │      ✓ CanvasRenderer
│               │      ✓ Image
│               │      ✓ Shadow
│               │      ✓ LayoutElement
│               │      ✓ LayoutElement
│               └── Buttons [выкл]
│                      ✓ VerticalLayoutGroup
├── EventSystem
│      ✓ EventSystem
│      ✓ InputSystemUIInputModule
├── NavMeshBacker
│      ✓ NavMeshSurface
├── Interactables
│   ├── Chest
│   │   │  ✓ BoxCollider
│   │   │  ✓ ChestController
│   │   │  ✓ ChestInventory
│   │   │  ✓ Structure
│   │   │  ✓ RadialMenu
│   │   ├── ChestTop
│   │   │      ✓ MeshFilter
│   │   │      ✓ MeshRenderer
│   │   │      ✓ Animator
│   │   └── ChestBottom
│   │          ✓ MeshFilter
│   │          ✓ MeshRenderer
│   ├── LootBox
│   │   │  ✓ BoxCollider
│   │   │  ✓ ChestController
│   │   │  ✓ ChestInventory
│   │   │  ✓ Structure
│   │   │  ✓ RadialMenu
│   │   ├── ChestTop
│   │   │      ✓ MeshFilter
│   │   │      ✓ MeshRenderer
│   │   │      ✓ Animator
│   │   └── ChestBottom
│   │          ✓ MeshFilter
│   │          ✓ MeshRenderer
│   ├── ForestLadder
│   │      ✓ MeshFilter
│   │      ✓ MeshRenderer
│   │      ✓ BoxCollider
│   └── AxeMetall
│          ✓ MeshFilter
│          ✓ MeshRenderer
│          ✓ MeshCollider
│          ✓ Pickable
│          ✓ Rigidbody
└── George [выкл]
    │  ✓ Animator
    │  ✓ NavMeshAgent
    │  ✓ Creature
    ├── George [выкл]
    │      ✓ SkinnedMeshRenderer
    └── RobotArmature [выкл]
        └── Body [выкл]
            │  ✓ BoxCollider
            │  ✓ Rigidbody
            ├── Torso [выкл]
            │   │  ✓ BoxCollider
            │   │  ✓ Rigidbody
            │   │  ✓ CharacterJoint
            │   └── Chest [выкл]
            ├── UpperLeg.L [выкл]
            │   │  ✓ CapsuleCollider
            │   │  ✓ Rigidbody
            │   │  ✓ CharacterJoint
            │   └── MidLeg.L [выкл]
            │          ✓ CapsuleCollider
            │          ✓ Rigidbody
            │          ✓ CharacterJoint
            └── UpperLeg.R [выкл]
                │  ✓ CapsuleCollider
                │  ✓ Rigidbody
                │  ✓ CharacterJoint
                └── MidLeg.R [выкл]
                       ✓ CapsuleCollider
                       ✓ Rigidbody
                       ✓ CharacterJoint
```
✓ — активные компоненты, ✗ — неактивные, [выкл] — неактивный объект  
*На схеме отображена ограниченная вложенность до 4 уровня.*
