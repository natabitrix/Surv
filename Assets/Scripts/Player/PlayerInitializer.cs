// Assets/Scripts/Player/PlayerInitializer.cs
using System;
using System.Collections;
using UnityEngine;
using Unity.Netcode;
using Assets.Scripts.Core;
using Assets.Scripts.Corpses;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Player.Profile;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Единственная точка входа инициализации игрока (оркестратор).
    /// Все остальные компоненты пассивны: в Awake только кэш ссылок.
    /// Гарантирует строгий порядок запуска систем и отсутствие race conditions
    /// между загрузкой сейва, выживанием и мировыми менеджерами (CorpseManager и др.).
    /// Порядок для владельца: Identity → Data → Binding → Visuals&amp;Stats → Activation.
    /// Для чужого болванчика: только временный ID и отключение ввода/камеры.
    /// </summary>
    [DefaultExecutionOrder(-100)] // Awake оркестратора раньше остальных компонентов игрока
    [RequireComponent(typeof(PlayerController))]
    [RequireComponent(typeof(PlayerProgress))]
    [RequireComponent(typeof(PlayerSurvivalSystem))]
    public class PlayerInitializer : MonoBehaviour
    {
        private PlayerController _controller;
        private PlayerProgress _progress;
        private PlayerSurvivalSystem _survival;
        private InventoryManager _inventory;
        private PlayerInteraction _interaction;
        private PlayerEquipment _equipment;
        private CameraManager _camera;
        private PlayerDamageFeedback _damageFeedback;
        private PlayerItemHandler _itemHandler;
        private PlayerItemUsageSystem _itemUsage;
        private PlayerItemUsageRouter _itemUsageRouter;
        private PlayerBuildMode _buildMode;
        private PlayerRangedCombat _rangedCombat;
        private PlayerInputHandler _inputHandler;
        private PlayerAimingSystem _aimingSystem;
        private PlayerRidingController _ridingController;
        private PlayerInventoryNetworkState _inventoryNetState;
        private CharacterController _characterController;

        private bool _initialized;
        private Coroutine _routine;

        /// <summary>True, когда цепочка инициализации полностью завершена.</summary>
        public bool IsInitialized => _initialized;

        /// <summary>True, если этот объект — локальный владелец (не болванчик).</summary>
        public bool IsLocalOwner { get; private set; }

        /// <summary>
        /// Кэш ссылок на компоненты игрока. Никакой бизнес-логики здесь быть не должно.
        /// </summary>
        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _progress = GetComponent<PlayerProgress>();
            _survival = GetComponent<PlayerSurvivalSystem>();
            _inventory = GetComponent<InventoryManager>();
            _interaction = GetComponent<PlayerInteraction>();
            _equipment = GetComponent<PlayerEquipment>();
            _camera = GetComponent<CameraManager>();
            _damageFeedback = GetComponent<PlayerDamageFeedback>();
            _itemHandler = GetComponent<PlayerItemHandler>();
            _itemUsage = GetComponent<PlayerItemUsageSystem>();
            _itemUsageRouter = GetComponent<PlayerItemUsageRouter>();
            _buildMode = GetComponent<PlayerBuildMode>();
            _rangedCombat = GetComponent<PlayerRangedCombat>();
            _inputHandler = GetComponent<PlayerInputHandler>();
            _aimingSystem = GetComponent<PlayerAimingSystem>();
            _ridingController = GetComponent<PlayerRidingController>();
            _inventoryNetState = GetComponent<PlayerInventoryNetworkState>();
            _characterController = GetComponent<CharacterController>();


            // Страховка: до Activation игрок не читает ввод и не двигается.
            _controller.EnableInput(false);
            if (_camera != null) _camera.Deactivate();
            if (_interaction != null) _interaction.Deactivate();
            if (_damageFeedback != null) _damageFeedback.Deactivate();
            if (_itemHandler != null) _itemHandler.Deactivate();
            if (_itemUsage != null) _itemUsage.Deactivate();
            if (_itemUsageRouter != null) _itemUsageRouter.Deactivate();
            if (_buildMode != null) _buildMode.Deactivate();
            if (_rangedCombat != null) _rangedCombat.Deactivate();
            if (_inputHandler != null) _inputHandler.Deactivate();
            if (_aimingSystem != null) _aimingSystem.Deactivate();
            if (_ridingController != null) _ridingController.Deactivate();
            if (_characterController != null) _characterController.enabled = false;
        }

        /// <summary>
        /// Точка входа для сетевого спавна. Вызывается из PlayerNetworkIdentity.OnNetworkSpawn.
        /// </summary>
        /// <param name="isOwner">Является ли этот объект локальным игроком.</param>
        /// <param name="ownerClientId">OwnerClientId из NGO (для временного ID болванчика).</param>
        public void InitializeForNetwork(bool isOwner, ulong ownerClientId)
        {
            if (!isOwner)
            {
                RunDummyInitialization(ownerClientId);
                return;
            }

            string guid = LocalProfile.HasCharacter
                ? LocalProfile.CharacterId
                : Guid.NewGuid().ToString("N");

            StartOwnerInitialization(guid);
        }


        /// <summary>
        /// Точка входа для синглплеера. Вызывается из WorldBootstrap.SpawnLocalPlayerManual.
        /// </summary>
        /// <param name="guid">GUID персонажа из LocalProfile.</param>
        public void InitializeForSingle(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                Debug.LogError("[PlayerInitializer] InitializeForSingle: пустой GUID!", this);
                return;
            }
            StartOwnerInitialization(guid);
        }

        /// <summary>
        /// Запускает цепочку инициализации владельца (идемпотентно — повторный вызов игнорируется).
        /// </summary>
        private void StartOwnerInitialization(string guid)
        {
            if (_initialized || _routine != null)
            {
                Debug.LogWarning($"[PlayerInitializer] Повторная инициализация {_progress.PlayerId} проигнорирована.", this);
                return;
            }
            IsLocalOwner = true;
            _routine = StartCoroutine(OwnerInitializationRoutine(guid));
        }

        /// <summary>
        /// Жёсткая последовательность шагов инициализации локального игрока.
        /// Новые системы (Крафт, Строительство) добавляются своими Configure()/Activate() в этот список.
        /// </summary>
        private IEnumerator OwnerInitializationRoutine(string guid)
        {
            // --- ШАГ 0: мир должен быть готов (иначе смерть создаст труп без CorpseManager) ---
            yield return WaitForWorldManagers();

            // --- ШАГ 1: Identity ---
            _progress.AssignIdentity(guid);

            // --- ШАГ 2: Data (сейв или новый персонаж) ---
            _progress.LoadData();

            // --- ШАГ 3: Binding (регистрация систем в прогрессе, без применения данных) ---
            _controller.BindSystems(_progress, _survival, _inventory);
            _progress.BindSystems(_controller, _inventory);
            _inventory.Bind(_progress);
            if (_equipment != null) _equipment.Bind(_progress);
            if (_camera != null) _camera.Bind(_controller);
            if (_interaction != null) _interaction.Bind(_controller, _progress, _equipment);
            if (_damageFeedback != null) _damageFeedback.Bind(_survival);
            if (_itemHandler != null) _itemHandler.Bind(_progress);
            if (_itemUsage != null) _itemUsage.Bind(_survival);
            if (_buildMode != null) _buildMode.Bind(_controller, _progress, _inventory, _controller.PlayerInputHandler);
            if (_itemUsageRouter != null) _itemUsageRouter.Bind(_equipment, _buildMode, _itemUsage, _progress);
            if (_rangedCombat != null) _rangedCombat.Bind(_equipment, _progress, _controller, _camera);
            if (_inputHandler != null) _inputHandler.Bind(_controller, _survival);
            if (_aimingSystem != null) _aimingSystem.Bind(_inputHandler, _equipment, _camera);
            if (_ridingController != null) _ridingController.Bind(_controller);
            // === Сетевой инвентарь: bind после InventoryManager.Bind ===
            if (_inventoryNetState != null && NetworkManager.Singleton != null)
            {
                // PlayerInventoryNetworkState не требует явного Bind — 
                // он сам берёт PlayerProgress в OnNetworkSpawn.
                // Но для синглплеера компонент может быть на объекте без NetworkObject,
                // поэтому ничего дополнительного здесь не нужно.
            }

            // --- ШАГ 4: Visuals & Stats (позиция, экипировка, survival.Configure + MarkReady) ---
            _progress.ApplyVisualsAndStats();

            // --- ШАГ 5: Activation (ввод, камера, корутина потребления) ---
            _controller.EnableInput(true);
            if (_camera != null) _camera.Activate();
            if (_equipment != null) _equipment.Activate();
            if (_interaction != null) _interaction.Activate();
            if (_inventory != null) _inventory.Activate();
            if (_survival != null) _survival.StartConsumption();
            if (_damageFeedback != null) _damageFeedback.Activate();
            if (_itemHandler != null) _itemHandler.Activate();
            if (_itemUsage != null) _itemUsage.Activate();
            if (_itemUsageRouter != null) _itemUsageRouter.Activate();
            if (_buildMode != null) _buildMode.Activate();
            if (_rangedCombat != null) _rangedCombat.Activate();
            if (_inputHandler != null) _inputHandler.Activate();
            if (_aimingSystem != null) _aimingSystem.Activate();
            if (_ridingController != null) _ridingController.Activate();
            // Сетевой инвентарь болванчика: компонент остаётся, но без NetworkObject
            // OnNetworkSpawn не вызывается → подписки не оформляются → безопасен.
            // Ничего делать не нужно — guard'ы внутри компонента защитят.


            // Отложенный первый сейв нового персонажа — только теперь, когда всё применено.
            _progress.FlushFirstSave();
            _characterController.enabled = true;

            _initialized = true;
            _routine = null;

            Debug.Log($"[PlayerInitializer] Инициализация завершена: {guid}", this);
        }

        /// <summary>
        /// Инициализация чужого болванчика: временный ID + отключение ввода/камеры.
        /// Шаги Data / Binding / Visuals &amp; Stats пропускаются полностью — файлы сейва не трогаем.
        /// </summary>
        private void RunDummyInitialization(ulong ownerClientId)
        {
            _progress.AssignIdentity($"remote_{ownerClientId}", isDummy: true);

            // === ДОБАВИТЬ: привязка ссылок для dummy ===
            // Иначе _progress._playerController == null, и OnPlayerDeathRoutine
            // (вызываемая на сервере при смерти клиента) упадёт на pc == null.
            _controller.BindSystems(_progress, _survival, _inventory);
            _progress.BindSystems(_controller, _inventory);
            // ===========================================

            _controller.EnableInput(false);
            if (_camera != null) _camera.Deactivate();
            if (_inventory != null) _inventory.Deactivate();
            if (_equipment != null) _equipment.Deactivate();
            if (_interaction != null) _interaction.Deactivate();
            if (_damageFeedback != null) _damageFeedback.Deactivate();
            if (_itemHandler != null) _itemHandler.Deactivate();
            if (_itemUsage != null) _itemUsage.Deactivate();
            if (_itemUsageRouter != null) _itemUsageRouter.Deactivate();
            if (_buildMode != null) _buildMode.Deactivate();
            if (_rangedCombat != null) _rangedCombat.Deactivate();
            if (_inputHandler != null) _inputHandler.Deactivate();
            if (_aimingSystem != null) _aimingSystem.Deactivate();
            if (_ridingController != null) _ridingController.Deactivate();

            IsLocalOwner = false;
            _initialized = true;
        }

        /// <summary>
        /// Ждёт появления мировых менеджеров (GameAssets + CorpseManager).
        /// В синглплеере ждёт завершения BootstrapRoutine, чтобы не гоняться с WorldBootstrap.
        /// </summary>
        private IEnumerator WaitForWorldManagers()
        {
            float timer = 0f;
            const float timeout = 15f;

            while (true)
            {
                bool networkActive = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
                bool managersReady = GameAssets.Instance != null && CorpseManager.Instance != null;

                // В сингле дополнительно требуем, чтобы Bootstrap уже создал менеджеры.
                bool bootstrapDone = networkActive
                    || (WorldBootstrap.Instance != null && WorldBootstrap.Instance.CorpseManager != null);

                if (managersReady && bootstrapDone) yield break;

                timer += Time.unscaledDeltaTime;
                if (timer > timeout)
                {
                    Debug.LogError("[PlayerInitializer] Мировые менеджеры не появились за 15 сек! " +
                                   "Инициализация продолжается, обработка смерти будет заблокирована " +
                                   "до появления CorpseManager.", this);
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>
        /// Сброс состояния при уничтожении объекта (пул/переспавн).
        /// </summary>
        private void OnDestroy()
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = null;
            _initialized = false;
        }
    }
}