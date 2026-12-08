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

            Debug.Log("===ПОРЯДОК ЗАГРУЗКИ===: WorldBootstrap Awake");
        }

        private void Start()
        {
            if (_isBootstrapped) return;
            _isBootstrapped = true;
            Debug.Log("===ПОРЯДОК ЗАГРУЗКИ===: WorldBootstrap Start");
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


            // === НОВОЕ: Проверка режима и спавн игрока ===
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
            // while (PlayerController.LocalPlayer == null)
            //     yield return null;
            // === Ожидание LocalPlayer (работает для обоих режимов) ===
            float timer = 0f;
            while (PlayerController.LocalPlayer == null)
            {
                timer += Time.deltaTime;
                if (timer > 5f)
                {
                    Debug.LogError("[WorldBootstrap] LocalPlayer не появился за 5 секунд!");
                    yield break;
                }
                yield return null;
            }

            var playerController = PlayerController.LocalPlayer;
            yield return null; // дать PlayerController.Start() выполниться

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

            Vector3 defaultPlayerSpawnPoint = new(140f, 10f, 1f);
            var playerPos = playerController != null ? playerController.transform.position : defaultPlayerSpawnPoint;
            // Debug.Log($"[WorldBootstrap] Player Position: {playerPos.x}, {playerPos.y}, {playerPos.z}");

            lsm.RegisterTask("Загрузка трупов...", CorpseManager.LoadAllCorpsesAsync());
            lsm.RegisterTask("Загрузка сумок...", LootBagManager.LoadAllLootBagsAsync());
            lsm.RegisterTask("Загрузка прирученных...", TamingManager.LoadAllTamingCreaturesAsync());
            lsm.RegisterTask("Загрузка мира...", WorldManager.LoadWorldAsync(playerPos));

            yield return null;
            lsm.StartLoading();
        }

        private void SpawnLocalPlayerManual()
        {
            // 1. Находим префаб игрока. 
            // Можно взять его из NetworkManager (он там всё равно лежит) или назначить в инспектор.
            GameObject playerPrefab = NetworkManager.Singleton?.NetworkConfig?.PlayerPrefab;

            if (playerPrefab == null)
            {
                Debug.LogError("[WorldBootstrap] PlayerPrefab не найден в NetworkManager!");
                return;
            }

            // 2. Инстанцируем
            Vector3 spawnPos = new Vector3(140f, 15f, 0f); // Дефолтная точка или из настроек
            GameObject playerGO = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

            // 3. Назначаем LocalPlayer
            var pc = playerGO.GetComponent<PlayerController>();
            if (pc != null)
            {
                // В сингле этот игрок всегда локальный
                // БЫЛО: pc.SetPlayerId("player_single", true);
                string id = LocalProfile.HasCharacter ? LocalProfile.CharacterId : "player_single";
                pc.SetPlayerId(id, true);

                // Важно: отключаем сетевые компоненты, если они есть на префабе, чтобы не было ошибок
                var netObj = playerGO.GetComponent<Unity.Netcode.NetworkObject>();
                if (netObj != null)
                {
                    // В сингле NetworkObject не должен быть активен/зарегистрирован, 
                    // но если он просто висит disabled - ок.
                    // Лучше вообще удалить его в сингле, если он мешает.
                    Destroy(netObj);
                }
            }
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
            CorpseManager = gameObject.AddComponent<CorpseManager>();
            CorpseManager.Initialize();

            LootBagManager = gameObject.AddComponent<LootBagManager>();
            LootBagManager.Initialize();

            TamingManager = gameObject.AddComponent<TamingManager>();
            TamingManager.Initialize();

            WorldManager = gameObject.AddComponent<WorldManager>();
            WorldManager.Initialize(_chunkSize, _loadRadiusInChunks, _saveInterval);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}