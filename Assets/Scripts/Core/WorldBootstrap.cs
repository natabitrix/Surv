// Assets/Scripts/Core/WorldBootstrap.cs
using System.Collections;
using UnityEngine;
using Assets.Scripts.Corpses;
using Assets.Scripts.Loot;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.UI;
using System;
using Unity.Collections;
using UnityEngine.UIElements;
using System.Collections.Generic;
using Assets.Scripts.Player;
using Unity.Netcode;
using Assets.Scripts.Player.Profile;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Лежит на WorldManagers в сцене GameWorld.
    /// Создаёт сценовые менеджеры и запускает их загрузку через LoadingScreenManager.
    /// НЕ DontDestroyOnLoad — умирает вместе со сценой.
    /// </summary>
    public class WorldBootstrap : MonoBehaviour
    {
        [Header("CorpseManager; LootBagManager; TamingManager; WorldManager")]
        public static WorldBootstrap Instance { get; private set; }

        [Header("WorldManager Settings")]
        [SerializeField] private int _chunkSize = 32;
        [SerializeField] private int _loadRadiusInChunks = 2;
        [SerializeField] private float _saveInterval = 5f;

        [field: Header("Loading Managers for info only")]
        [field: SerializeField, ReadOnly, TextArea(4, 2)]
        public string LoadingManagers { get; private set; } = "CorpseManager\nLootBagManager\nTamingManager\nWorldManager";

        public CorpseManager CorpseManager { get; private set; }
        public LootBagManager LootBagManager { get; private set; }
        public TamingManager TamingManager { get; private set; }
        public WorldManager WorldManager { get; private set; }

        private bool _isBootstrapped = false;

        // ===== PRE-TASK 0: SAFE SPAWN =====
        [Header("Safe Spawn Settings")]
        [Tooltip("Максимальное время ожидания появления опоры под игроком (сек)")]
        [SerializeField] private float _groundCheckTimeout = 3f;

        [Tooltip("Высота, с которой пускается луч вниз для поиска опоры (метры)")]
        [SerializeField] private float _groundCheckRayHeight = 50f;

        [Tooltip("Fallback-высота спавна, если опора не найдена за таймаут")]
        [SerializeField] private float _safeSpawnFallbackY = 15f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            // НЕ создаём менеджеры здесь. GameAssets может быть ещё не готов
            // (порядок Awake в Unity не гарантирован между объектами).
            // Debug.Log("===ЗАГРУЗКА===: WorldBootstrap Awake");
        }

        private void Start()
        {
            if (_isBootstrapped) return;
            _isBootstrapped = true;
            // Debug.Log("===ПОРЯДОК ЗАГРУЗКИ===: WorldBootstrap Start");
            StartCoroutine(BootstrapRoutine());
        }

        private IEnumerator BootstrapRoutine()
        {
            // Debug.Log("[WorldBootstrap] Старт загрузки GameWorld...");

            // 1. Ждём GameAssets (DontDestroyOnLoad-объект, который мог быть создан
            //    как до, так и после Awake WorldBootstrap).
            float waitTimer = 0f;
            while (GameAssets.Instance == null)
            {
                waitTimer += Time.unscaledDeltaTime;
                if (waitTimer > 5f)
                {
                    Debug.LogError("[WorldBootstrap] GameAssets не появился за 5 секунд! " +
                                   "Проверь, что [GameAssets] есть в сцене GameWorld.");
                    yield break;
                }
                yield return null;
            }
            // Debug.Log("[WorldBootstrap] GameAssets OK.");

            // 2. Создаём сценовые менеджеры — теперь GameAssets гарантированно есть.
            CreateWorldManagers();


            // Проверка режима и спавн игрока 
            bool isMultiplayer = NetworkManager.Singleton != null &&
                                 (NetworkManager.Singleton.IsHost || NetworkManager.Singleton.IsClient);

            if (!isMultiplayer)
            {
                if (!LocalProfile.HasCharacter)
                {
                    Debug.LogError("[WorldBootstrap] Нет персонажа! Возврат в главное меню.");
                    UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
                    yield break;
                }
                Debug.Log("[WorldBootstrap] Режим: Синглплеер. Спавн игрока вручную.");
                SpawnLocalPlayerManual();
            }
            else
            {
                Debug.Log("[WorldBootstrap] Режим: Мультиплеер. Ожидание спавна от NGO.");
            }

            // 3. Ждём PlayerController — он регистрируется в PlayerProgress из PlayerController.Awake.
            // === Ожидание LocalPlayer (работает для обоих режимов) ===
            float timer = 0f;

            PlayerInitializer initializer = null;
            while (initializer == null || !initializer.IsInitialized)
            {
                if (PlayerController.LocalPlayer != null && initializer == null)
                    initializer = PlayerController.LocalPlayer.GetComponent<PlayerInitializer>();

                timer += Time.unscaledDeltaTime;
                if (timer > 15f)
                {
                    Debug.LogError("[WorldBootstrap] Инициализация игрока не завершилась за 15 секунд!");
                    yield break;
                }
                yield return null;
            }

            var playerController = PlayerController.LocalPlayer;

            // ===== PRE-TASK 0: Ожидание опоры под игроком =====
            // Корректируем позицию ДО загрузки мира, чтобы игрок не проваливался
            // при спавне на сохранённой позиции или дефолтной точке.
            if (playerController != null)
            {
                yield return WaitForGround(playerController);
            }
            
            // 4. Регистрируем задачи.
            var lsm = LoadingScreenManager.Instance;
            if (lsm == null)
            {
                Debug.LogError("[WorldBootstrap] LoadingScreenManager == null!");
                yield break;
            }

            var playerPos = playerController != null 
                ? playerController.transform.position 
                : SpawnPointRegistry.GetNewPlayerSpawnPoint();
            // Debug.Log($"[WorldBootstrap] Player Position: {playerPos.x}, {playerPos.y}, {playerPos.z}");

            lsm.RegisterTask("Загрузка трупов...", CorpseManager.LoadAllCorpsesAsync());
            lsm.RegisterTask("Загрузка сумок...", LootBagManager.LoadAllLootBagsAsync());
            lsm.RegisterTask("Загрузка прирученных...", TamingManager.LoadAllTamingCreaturesAsync());
            lsm.RegisterTask("Загрузка мира...", WorldManager.LoadWorldAsync(playerPos));

            yield return null;
            lsm.StartLoading();
        }

        /// <summary>
        /// Ручной спавн локального игрока в синглплеере.
        /// Всю инициализацию выполняет PlayerInitializer.InitializeForSingle.
        /// </summary>
        private void SpawnLocalPlayerManual()
        {
            GameObject playerPrefab = NetworkManager.Singleton?.NetworkConfig?.PlayerPrefab;
            if (playerPrefab == null)
            {
                Debug.LogError("[WorldBootstrap] PlayerPrefab не найден!");
                return;
            }

            Vector3 spawnPos = SpawnPointRegistry.GetNewPlayerSpawnPoint();
            GameObject playerGO = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

            // Сетевые компоненты в сингле не нужны — убираем до инициализации.
            var netObj = playerGO.GetComponent<NetworkObject>();
            if (netObj != null) Destroy(netObj);

            var initializer = playerGO.GetComponent<PlayerInitializer>();
            if (initializer == null)
            {
                Debug.LogError("[WorldBootstrap] PlayerInitializer не найден на префабе игрока!");
                return;
            }

            initializer.InitializeForSingle(LocalProfile.CharacterId);
        }

        /// <summary>
        /// PRE-TASK 0: Ждёт появления опоры (Ground или Buildings) под точкой спавна игрока.
        /// Пускает луч вниз каждые 0.05 сек. При успехе ставит игрока на найденную поверхность.
        /// При таймауте — ставит на fallback-высоту.
        /// </summary>
        private IEnumerator WaitForGround(PlayerController player)
        {
            // Слои Ground и Buildings — на них могут стоять игрок (земля) или структуры (пол/крыша)
            int groundAndBuildingsMask = LayerMask.GetMask("Ground", "Buildings");

            Vector3 spawnPos = player.transform.position;
            Vector3 rayOrigin = new Vector3(spawnPos.x, spawnPos.y + _groundCheckRayHeight, spawnPos.z);
            float maxRayDistance = _groundCheckRayHeight + 10f;

            float elapsed = 0f;
            float checkInterval = 0.05f;
            bool found = false;

            while (elapsed < _groundCheckTimeout)
            {
                if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, maxRayDistance, groundAndBuildingsMask))
                {
                    // Ставим игрока на найденную поверхность + половина высоты CharacterController
                    float halfHeight = player.CharacterController != null
                        ? player.CharacterController.height * 0.5f
                        : 1f;

                    Vector3 safePos = new Vector3(spawnPos.x, hit.point.y + halfHeight, spawnPos.z);
                    player.transform.position = safePos;

                    // Debug.Log($"[WorldBootstrap] SafeSpawn: опора найдена на Y={hit.point.y:F2}, " +
                    //           $"игрок поставлен на Y={safePos.y:F2} (слой: {LayerMask.LayerToName(hit.collider.gameObject.layer)})");

                    found = true;
                    break;
                }

                elapsed += checkInterval;
                yield return new WaitForSecondsRealtime(checkInterval);
            }

            if (!found)
            {
                // Fallback: ставим на безопасную высоту
                Vector3 fallbackPos = new Vector3(spawnPos.x, _safeSpawnFallbackY, spawnPos.z);
                player.transform.position = fallbackPos;

                // Debug.LogWarning($"[WorldBootstrap] SafeSpawn: опора не найдена за {_groundCheckTimeout} сек. " +
                //                  $"Игрок поставлен на fallback Y={_safeSpawnFallbackY}");
            }
        }

        private void CreateWorldManagers()
        {
            // Управляет сохранением и загрузкой трупов игроков и существ.
            CorpseManager = gameObject.AddComponent<CorpseManager>();
            CorpseManager.Initialize();

            // Управляет сохранением и загрузкой сумок с вещами. 
            LootBagManager = gameObject.AddComponent<LootBagManager>();
            LootBagManager.Initialize();

            // Управляет сохранением и загрузкой прирученных и приручаемых существ.
            TamingManager = gameObject.AddComponent<TamingManager>();
            TamingManager.Initialize();

            // Управляет сохранением и загрузкой построек мира через чанковую систему.
            WorldManager = gameObject.AddComponent<WorldManager>();
            WorldManager.Initialize(_chunkSize, _loadRadiusInChunks, _saveInterval);

            gameObject.AddComponent<NetworkDisconnectHandler>();
        }

        /// <summary>
        /// True, если сейчас идёт загрузка чанков/трупов/сумок через LoadingScreenManager.
        /// Используется PlayerSurvivalSystem для отложенного показа экрана смерти:
        /// нельзя показывать UI, пока мир не прогрузился (иначе конфликт курсора и гонка инициализации).
        /// </summary>
        public bool IsLoadingInProgress()
        {
            var lsm = LoadingScreenManager.Instance;
            return lsm != null && lsm.IsLoading;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}