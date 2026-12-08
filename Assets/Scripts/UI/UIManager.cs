// // Assets/Scripts/UI/UIManager.cs
// using Assets.Scripts.Core;
// using Assets.Scripts.InventorySystem;
// using Assets.Scripts.Player;
// using UnityEngine;

// namespace Assets.Scripts.UI
// {
//     /// <summary>
//     /// Глобальный координатор экранов UI: HUD, hotbar, пауза, смерть.
//     /// Не знает про внутренности HUD — общается с HUDManager.
//     /// Хотбар теперь часть префаба InventoryView, поэтому UIManager
//     /// получает его через InventoryManager.View локального игрока.
//     /// </summary>
//     public class UIManager : MonoBehaviour
//     {
//         public static UIManager Instance { get; private set; }

//         // [Header("HUD")]
//         // [Tooltip("Менеджер HUD. Управляет созданием/показом HUD через HUDView.")]
//         // [SerializeField] private HUDManager _hudManager;

//         // [Header("Экраны")]
//         // [Tooltip("Fallback-объект экрана смерти, если DeathScreenManager не найден.")]
//         // [SerializeField] private GameObject _deathScreenRoot;

//         // [Tooltip("Корневой объект экрана паузы.")]
//         // [SerializeField] private GameObject _pauseScreenRoot;

//         // [Header("Ссылки на менеджеры")]
//         // [Tooltip("Менеджер паузы.")]
//         // [SerializeField] private PauseManager _pauseManager;

//         [Header("Прочее")]
//         [Tooltip("Автоматически подписываться на события смерти/респавна локального игрока.")]
//         [SerializeField] private bool _autoSubscribe = true;

//         private bool _isSubscribed = false;

//         private void Awake()
//         {
//             if (Instance != null && Instance != this)
//             {
//                 Destroy(gameObject);
//                 Debug.LogWarning($"UIManager Destroyed!");
//                 return;
//             }
//             Instance = this;
//         }

//         private void OnEnable()
//         {
//             if (_autoSubscribe) TrySubscribe();
//         }

//         private void OnDisable()
//         {
//             Unsubscribe();
//         }

//         private void Start()
//         {
//             if (_autoSubscribe && !_isSubscribed) TrySubscribe();
//         }

//         /// <summary>
//         /// Ленивый доступ к InventoryManager локального игрока.
//         /// Через него получаем InventoryView и хотбар.
//         /// </summary>
//         private InventoryManager GetInventoryManager()
//         {
//             var localPlayer = PlayerController.LocalPlayer;

//             if (localPlayer == null)
//             {
//                 Debug.LogError("[UIManager] Не удалось получить PlayerController!");
//                 return null;
//             }

//             var progress = localPlayer.GetComponent<PlayerProgress>();
//             if (progress == null)
//             {
//                 Debug.LogError("[UIManager] Не удалось получить PlayerProgress!");
//                 return null;
//             }
            
//             var inventoryManager = progress.inventoryManager;
//             if (inventoryManager == null)
//             {
//                 Debug.LogError("[UIManager] Не удалось получить InventoryManager!");
//                 return null;
//             }

//             // return localPlayer.GetComponent<InventoryManager>();

//             return inventoryManager;
//         }

//         private void TrySubscribe()
//         {
//             if (_isSubscribed) return;

//             var localPlayer = PlayerController.LocalPlayer;
//             if (localPlayer != null)
//             {
//                 var survival = localPlayer.GetComponent<PlayerSurvivalSystem>();
//                 if (survival != null)
//                 {
//                     survival.OnPlayerDied += HandlePlayerDied;
//                     survival.OnPlayerRespawned += HandlePlayerRespawned;
//                     _isSubscribed = true;
//                 }
//             }
//         }

//         private void Unsubscribe()
//         {
//             if (!_isSubscribed) return;

//             var localPlayer = PlayerController.LocalPlayer;
//             if (localPlayer != null)
//             {
//                 var survival = localPlayer.GetComponent<PlayerSurvivalSystem>();
//                 if (survival != null)
//                 {
//                     survival.OnPlayerDied -= HandlePlayerDied;
//                     survival.OnPlayerRespawned -= HandlePlayerRespawned;
//                 }
//             }

//             _isSubscribed = false;
//         }

//         // ==========================================
//         // === ОБРАБОТЧИКИ ===
//         // ==========================================

//         private void HandlePlayerDied()
//         {
//             Debug.Log("[UIManager] Игрок умер.");

//             // if (_pauseManager != null)
//             //     _pauseManager.ResumeFromPause();

//             if (PauseManager.Instance != null && PauseManager.Instance.IsPauseOpened())
//                 PauseManager.Instance.ResumeFromPause();

//             // _hudManager?.SetVisible(false);
//             SetHotbarVisible(false);

//             if (DeathScreenManager.Instance != null)
//                 DeathScreenManager.Instance.Show();
//             // else
//             //     SetActiveSafe(_deathScreenRoot, true);
//         }

//         private void HandlePlayerRespawned()
//         {
//             Debug.Log("[UIManager] Игрок возродился.");

//             if (DeathScreenManager.Instance != null)
//                 DeathScreenManager.Instance.Hide();
//             // else
//             //     SetActiveSafe(_deathScreenRoot, false);

//             // _hudManager?.SetVisible(true);
//             SetHotbarVisible(true);

//             var inventoryManager = GetInventoryManager();
//             inventoryManager?.View?.RefreshPlayerStatsDisplay();
//         }

//         // ==========================================
//         // === ПУБЛИЧНЫЕ МЕТОДЫ ===
//         // ==========================================

//         // public void SetPauseVisible(bool visible)
//         // {
//         //     SetActiveSafe(_pauseScreenRoot, visible);
//         //     SetHotbarVisible(!visible && !IsDeathScreenVisible());
//         // }

//         // public void SetHudVisible(bool visible) => _hudManager?.SetVisible(visible);

//         /// <summary>
//         /// Показывает/скрывает хотбар. Хотбар теперь часть InventoryView,
//         /// поэтому делегируем в view локального игрока.
//         /// </summary>
//         public void SetHotbarVisible(bool visible)
//         {
//             var inventoryManager = GetInventoryManager();
//             inventoryManager?.View?.SetHotbarVisible(visible);
//         }

//         /// <summary>
//         /// Обновляет UI инвентаря/хотбара. Вызывается после респавна и т.п.
//         /// </summary>
//         // public void RefreshAll()
//         // {
//         //     var inventoryManager = GetInventoryManager();
//         //     inventoryManager?.View?.RefreshPlayerStatsDisplay();
//         // }

//         // ==========================================
//         // === ВСПОМОГАТЕЛЬНОЕ ===
//         // ==========================================

//         // private static void SetActiveSafe(GameObject go, bool active)
//         // {
//         //     if (go != null && go.activeSelf != active)
//         //         go.SetActive(active);
//         // }

//         // private bool IsDeathScreenVisible()
//         // {
//         //     if (DeathScreenManager.Instance != null)
//         //         return DeathScreenManager.Instance.IsDeathScreenOpened();
//         //     return _deathScreenRoot != null && _deathScreenRoot.activeSelf;
//         // }
//     }
// }