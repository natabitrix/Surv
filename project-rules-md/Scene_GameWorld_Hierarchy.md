### Иерархия сцены: GameWorld
```text
└── 🎒InventoryView
    │  ✓ InventoryView
    ├── CharacterPreviewCamera [выкл]
    │      ✓ Camera
    │      ✓ UniversalAdditionalCameraData
    ├── InventoryCanvas
    │   │  ✓ Canvas
    │   │  ✓ CanvasScaler
    │   │  ✓ GraphicRaycaster
    │   ├── TopButtons [выкл]
    │   │   │  ✓ CanvasRenderer
    │   │   │  ✗ HorizontalLayoutGroup
    │   │   ├── InventoryButton [выкл]
    │   │   │   └── InventoryButtonButton [выкл]
    │   │   │       │  ✓ CanvasRenderer
    │   │   │       │  ✓ Button
    │   │   │       ├── ButtonBg2 [выкл]
    │   │   │       │      ✓ CanvasRenderer
    │   │   │       │      ✓ Image
    │   │   │       │      ✓ Shadow
    │   │   │       └── Icon [выкл]
    │   │   │              ✓ CanvasRenderer
    │   │   │              ✓ Image
    │   │   │              ✓ Shadow
    │   │   ├── EngramsButton [выкл]
    │   │   │   └── EngramsButtonButton [выкл]
    │   │   │       │  ✓ CanvasRenderer
    │   │   │       │  ✓ Button
    │   │   │       ├── ButtonBg2 [выкл]
    │   │   │       │      ✓ CanvasRenderer
    │   │   │       │      ✓ Image
    │   │   │       │      ✓ Shadow
    │   │   │       ├── Icon [выкл]
    │   │   │       │      ✓ CanvasRenderer
    │   │   │       │      ✓ Image
    │   │   │       │      ✓ Shadow
    │   │   │       └── Points Count Text [выкл]
    │   │   │              ✓ CanvasRenderer
    │   │   │              ✓ TextMeshProUGUI
    │   │   └── CloseAllButton [выкл]
    │   │       │  ✓ LayoutElement
    │   │       └── CloseAllButtonButton [выкл]
    │   │           │  ✓ CanvasRenderer
    │   │           │  ✓ Button
    │   │           ├── ButtonBg2 [выкл]
    │   │           │      ✓ CanvasRenderer
    │   │           │      ✓ Image
    │   │           │      ✓ Shadow
    │   │           └── Icon [выкл]
    │   │                  ✓ CanvasRenderer
    │   │                  ✓ Image
    │   │                  ✓ Shadow
    │   ├── EngramsPanel [выкл]
    │   │   │  ✓ CanvasRenderer
    │   │   ├── PanelBg [выкл]
    │   │   │   │  ✓ CanvasRenderer
    │   │   │   │  ✓ Image
    │   │   │   │  ✓ Shadow
    │   │   │   │  ✓ LayoutElement
    │   │   │   └── PanelBgMask [выкл]
    │   │   │       │  ✓ CanvasRenderer
    │   │   │       │  ✓ Image
    │   │   │       │  ✓ RectMask2D
    │   │   │       └── PanelBg2 [выкл]
    │   │   │              ✓ CanvasRenderer
    │   │   │              ✓ Image
    │   │   ├── Header [выкл]
    │   │   │   └── Title [выкл]
    │   │   │          ✓ CanvasRenderer
    │   │   │          ✓ TextMeshProUGUI
    │   │   └── Engram Slots Scroll View [выкл]
    │   │       │  ✓ CanvasRenderer
    │   │       │  ✓ Image
    │   │       │  ✓ ScrollRect
    │   │       ├── Viewport [выкл]
    │   │       │   │  ✓ CanvasRenderer
    │   │       │   │  ✓ Image
    │   │       │   │  ✓ Mask
    │   │       │   └── Content [выкл]
    │   │       └── Scrollbar Vertical [выкл]
    │   │           │  ✓ CanvasRenderer
    │   │           │  ✓ Image
    │   │           │  ✓ Scrollbar
    │   │           └── Sliding Area [выкл]
    │   ├── InventoryPanel [выкл]
    │   │   │  ✓ HorizontalLayoutGroup
    │   │   │  ✓ CanvasRenderer
    │   │   ├── Left [выкл]
    │   │   │   ├── PanelBg [выкл]
    │   │   │   │   │  ✓ CanvasRenderer
    │   │   │   │   │  ✓ Image
    │   │   │   │   │  ✓ Shadow
    │   │   │   │   │  ✓ LayoutElement
    │   │   │   │   └── PanelBgMask [выкл]
    │   │   │   │          ✓ CanvasRenderer
    │   │   │   │          ✓ Image
    │   │   │   │          ✓ RectMask2D
    │   │   │   └── PlayerLeftPanel [выкл]
    │   │   │       │  ✓ VerticalLayoutGroup
    │   │   │       ├── Header [выкл]
    │   │   │       │      ✓ HorizontalLayoutGroup
    │   │   │       ├── Buttons [выкл]
    │   │   │       │      ✓ CanvasRenderer
    │   │   │       │      ✓ HorizontalLayoutGroup
    │   │   │       ├── Inventory Slots Scroll View [выкл]
    │   │   │       │      ✓ CanvasRenderer
    │   │   │       │      ✓ Image
    │   │   │       │      ✓ ScrollRect
    │   │   │       └── Crafting Slots Scroll View [выкл]
    │   │   │              ✓ CanvasRenderer
    │   │   │              ✓ Image
    │   │   │              ✓ ScrollRect
    │   │   │              ✓ CraftingUI
    │   │   ├── Center [выкл]
    │   │   │   ├── PanelBg [выкл]
    │   │   │   │   │  ✓ CanvasRenderer
    │   │   │   │   │  ✓ Image
    │   │   │   │   │  ✓ Shadow
    │   │   │   │   │  ✓ LayoutElement
    │   │   │   │   └── PanelBgMask [выкл]
    │   │   │   │          ✓ CanvasRenderer
    │   │   │   │          ✓ Image
    │   │   │   │          ✓ RectMask2D
    │   │   │   ├── PlayerCenterPanel [выкл]
    │   │   │   │   │  ✓ VerticalLayoutGroup
    │   │   │   │   ├── Header [выкл]
    │   │   │   │   │      ✗ HorizontalLayoutGroup
    │   │   │   │   ├── InfoPanel [выкл]
    │   │   │   │   │      ✓ CanvasRenderer
    │   │   │   │   │      ✗ Image
    │   │   │   │   │      ✓ HorizontalLayoutGroup
    │   │   │   │   ├── XP Bar [выкл]
    │   │   │   │   │      ✓ CanvasRenderer
    │   │   │   │   │      ✓ Image
    │   │   │   │   └── StatAllocationPanel [выкл]
    │   │   │   │          ✓ VerticalLayoutGroup
    │   │   │   └── OtherCenterPanel [выкл]
    │   │   │       │  ✓ CanvasRenderer
    │   │   │       │  ✓ VerticalLayoutGroup
    │   │   │       └── Header [выкл]
    │   │   │              ✓ HorizontalLayoutGroup
    │   │   └── Right [выкл]
    │   │       ├── PanelBg [выкл]
    │   │       │   │  ✓ CanvasRenderer
    │   │       │   │  ✓ Image
    │   │       │   │  ✓ Shadow
    │   │       │   │  ✓ LayoutElement
    │   │       │   └── PanelBgMask [выкл]
    │   │       │          ✓ CanvasRenderer
    │   │       │          ✓ Image
    │   │       │          ✓ RectMask2D
    │   │       ├── PlayerRightPanel [выкл]
    │   │       │   │  ✓ CanvasRenderer
    │   │       │   ├── CharacterPreviewImageBorder [выкл]
    │   │       │   │      ✓ CanvasRenderer
    │   │       │   │      ✓ Shadow
    │   │       │   │      ✓ Image
    │   │       │   └── CharacterPreviewImage [выкл]
    │   │       │          ✓ CanvasRenderer
    │   │       │          ✓ RawImage
    │   │       │          ✗ Shadow
    │   │       └── OtherRightPanel [выкл]
    │   │           │  ✓ VerticalLayoutGroup
    │   │           ├── Header [выкл]
    │   │           │      ✓ HorizontalLayoutGroup
    │   │           ├── Buttons [выкл]
    │   │           │      ✓ CanvasRenderer
    │   │           │      ✓ HorizontalLayoutGroup
    │   │           └── Inventory Slots Scroll View [выкл]
    │   │                  ✓ CanvasRenderer
    │   │                  ✓ Image
    │   │                  ✓ ScrollRect
    │   ├── Hotbar
    │   │      ✓ CanvasRenderer
    │   │      ✗ Image
    │   │      ✓ GridLayoutGroup
    │   │      ✗ HotbarUI
    │   └── DragLayer
    │          ✓ CanvasRenderer
    └── UIScripts
           ✓ InventoryUI
           ✓ CraftingUI
           ✓ EngramUI
           ✓ HotbarUI
           ✓ ChestUI
           ✓ CharacterPreviewManager
```
✓ — активные компоненты, ✗ — неактивные, [выкл] — неактивный объект  
*На схеме отображена ограниченная вложенность до 5 уровня.*
