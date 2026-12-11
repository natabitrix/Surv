### Иерархия сцены: MainMenu
```text
└── PlayerController
    │  ✓ PlayerController
    │  ✓ PlayerProgress
    │  ✓ PlayerSurvivalSystem
    │  ✓ PlayerInteraction
    │  ✓ NetworkObject
    │  ✓ PlayerNetworkIdentity
    │  ✓ NetworkTransform
    │  ✓ PlayerInputHandler
    │  ✓ CameraManager
    │  ✓ PlayerEquipment
    │  ✓ PlayerRangedCombat
    │  ✓ PlayerBuildMode
    │  ✓ ItemHandler
    │  ✓ ItemUsageSystem
    │  ✓ ItemUsageRouter
    │  ✓ PlayerAimingSystem
    │  ✓ PlayerDamageFeedback
    │  ✓ CinemachineImpulseSource
    │  ✓ RidingController
    │  ✓ CharacterController
    │  ✓ CapsuleCollider
    │  ✓ PlayerInput
    │  ✓ BasicRigidBodyPush
    │  ✓ NetworkAnimator
    ├── ThirdPersonPlayerFollowCamera
    │      ✓ CinemachineCamera
    │      ✓ CinemachineFollow
    │      ✓ CinemachineRotateWithFollowTarget
    │      ✓ CinemachineDeoccluder
    │      ✓ CinemachineImpulseListener
    ├── FirstPersonCamera
    │      ✓ CinemachineCamera
    │      ✓ CinemachineFollow
    │      ✓ CinemachineRotateWithFollowTarget
    │      ✓ CinemachineDeoccluder
    │      ✓ CinemachineImpulseListener
    ├── SelfieCamera
    │      ✓ CinemachineCamera
    │      ✓ CinemachineImpulseListener
    │      ✓ SelfieCameraOrbit
    ├── PlayerCameraRoot
    ├── PlayerCharacter
    │   │  ✓ Animator
    │   │  ✓ AnimationEvents
    │   ├── Mesh
    │   │      ✓ SkinnedMeshRenderer
    │   └── metarig.004
    │       └── spine
    ├── Directional Light
    │      ✓ Light
    │      ✓ UniversalAdditionalLightData
    ├── InteractionCanvas
    │   │  ✓ Canvas
    │   │  ✓ CanvasScaler
    │   │  ✓ GraphicRaycaster
    │   └── InteractionUI [выкл]
    │       └── Text (TMP) [выкл]
    │              ✓ CanvasRenderer
    │              ✓ TextMeshProUGUI
    └── DamageVignetteCanvas
        │  ✓ Canvas
        │  ✓ CanvasScaler
        │  ✓ GraphicRaycaster
        └── DamageVignette
               ✓ CanvasRenderer
               ✓ Image
```
✓ — активные компоненты, ✗ — неактивные, [выкл] — неактивный объект  
*На схеме отображена ограниченная вложенность до 3 уровня.*
