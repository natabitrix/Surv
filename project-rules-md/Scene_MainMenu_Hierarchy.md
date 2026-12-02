### Иерархия сцены: MainMenu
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
├── MainMenuManager
│      ✓ MainMenuManager
│      ✓ SettingsPanelController
├── MainMenuCanvas [выкл]
│   │  ✓ Canvas
│   │  ✓ CanvasScaler
│   │  ✓ GraphicRaycaster
│   │  ✓ CanvasRenderer
│   └── FullOverlay [выкл]
│       │  ✓ CanvasRenderer
│       │  ✓ Image
│       ├── MainMenuPanel [выкл]
│       │   │  ✓ CanvasRenderer
│       │   │  ✓ ContentSizeFitter
│       │   │  ✓ LayoutElement
│       │   │  ✓ VerticalLayoutGroup
│       │   ├── PanelBg [выкл]
│       │   │   │  ✓ CanvasRenderer
│       │   │   │  ✓ Image
│       │   │   │  ✓ Shadow
│       │   │   │  ✓ LayoutElement
│       │   │   │  ✓ LayoutElement
│       │   │   └── PanelBgMask [выкл]
│       │   │          ✓ CanvasRenderer
│       │   │          ✓ Image
│       │   │          ✓ RectMask2D
│       │   └── Buttons [выкл]
│       │       │  ✓ VerticalLayoutGroup
│       │       ├── Title [выкл]
│       │       ├── StartHostButton [выкл]
│       │       │      ✓ CanvasRenderer
│       │       │      ✓ Button
│       │       ├── StartClientButton [выкл]
│       │       │      ✓ CanvasRenderer
│       │       │      ✓ Button
│       │       ├── StartSingleButton [выкл]
│       │       │      ✓ CanvasRenderer
│       │       │      ✓ Button
│       │       ├── SettingsButton [выкл]
│       │       │      ✓ CanvasRenderer
│       │       │      ✓ Button
│       │       └── ExitGameButton [выкл]
│       │              ✓ CanvasRenderer
│       │              ✓ Button
│       └── SettingsPanel [выкл]
│           │  ✓ CanvasRenderer
│           │  ✓ VerticalLayoutGroup
│           ├── PanelBg [выкл]
│           │   │  ✓ CanvasRenderer
│           │   │  ✓ Image
│           │   │  ✓ Shadow
│           │   │  ✓ LayoutElement
│           │   │  ✓ LayoutElement
│           │   └── PanelBgMask [выкл]
│           │          ✓ CanvasRenderer
│           │          ✓ Image
│           │          ✓ RectMask2D
│           ├── Title [выкл]
│           │   └── Title Text (TMP) [выкл]
│           │          ✓ CanvasRenderer
│           │          ✓ TextMeshProUGUI
│           ├── Settings [выкл]
│           │   │  ✓ GridLayoutGroup
│           │   │  ✓ SettingsPanelController
│           │   ├── Language [выкл]
│           │   └── Volume [выкл]
│           └── ApplyButtons [выкл]
│               │  ✓ HorizontalLayoutGroup
│               ├── ApplyButton [выкл]
│               │      ✓ CanvasRenderer
│               │      ✓ Button
│               └── CanselButton [выкл]
│                      ✓ CanvasRenderer
│                      ✓ Button
├── Main Camera
│      ✓ Camera
│      ✓ AudioListener
│      ✓ UniversalAdditionalCameraData
├── Directional Light
│      ✓ Light
│      ✓ UniversalAdditionalLightData
├── EventSystem
│      ✓ EventSystem
│      ✓ InputSystemUIInputModule
└── NetworkStarter
       ✓ NetworkManager
       ✓ UnityTransport
       ✓ MainMenuNetwork
```
✓ — активные компоненты, ✗ — неактивные, [выкл] — неактивный объект  
*На схеме отображена ограниченная вложенность до 4 уровня.*
