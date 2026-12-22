using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Creatures;
using Assets.Scripts.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Сценовый спавнер существ.
    /// В мультиплеере спавнит существ только сервер/хост через NGO.
    /// В синглплеере работает обычным Instantiate.
    /// 
    /// ВАЖНО:
    /// - На корневом объекте каждого creaturePrefab должен быть NetworkObject.
    /// - Каждый creaturePrefab должен быть добавлен в NetworkManager NetworkPrefabs.
    /// </summary>
    public class CreatureSpawner : MonoBehaviour
    {
        [Header("Creature Settings")]
        [Tooltip("Список префабов существ для случайного спавна. Заполняется вручную в инспекторе.")]
        [SerializeField] private List<Creature> creaturePrefabs = new();

        [SerializeField] private int maxCreatures = 10;
        [SerializeField] private float spawnRadius = 50f;

        [Header("Spawn Timing")]
        [Tooltip("Как часто спавнер пытается создать новое существо.")]
        [SerializeField] private float spawnInterval = 5f;

        [Header("Respawn Delay")]
        [Tooltip("Минимальная задержка перед спавном нового существа вместо погибшего (сек).")]
        [SerializeField] private float respawnDelayMin = 30f;

        [Tooltip("Максимальная задержка перед спавном нового существа вместо погибшего (сек).")]
        [SerializeField] private float respawnDelayMax = 120f;

        [Tooltip("Если true — первый спавн при старте сцены тоже происходит с задержкой. " +
                 "Если false — стартовое население появляется сразу.")]
        [SerializeField] private bool delayInitialPopulation = false;

        [Header("NavMesh")]
        [Tooltip("Сколько раз пробовать найти точку на NavMesh за одну попытку спавна.")]
        [SerializeField] private int navMeshAttempts = 10;

        [Tooltip("Максимальная дистанция поиска NavMesh от случайной точки.")]
        [SerializeField] private float navMeshSampleDistance = 5f;

        [Header("Debug")]
        [SerializeField] private bool logWarnings = true;

        [Tooltip("Логировать постановку слота в очередь возрождения.")]
        [SerializeField] private bool logRespawnQueue = false;

        // Живые существа, созданные этим спавнером.
        private readonly List<GameObject> spawnedCreatures = new();

        // Временные метки (Time.time), когда освободившиеся слоты снова станут доступны.
        private readonly List<float> _pendingRespawns = new();

        private Coroutine _spawnRoutine;
        private bool _warningAboutNoPlayersLogged;

        private void Start()
        {
            if (!ValidatePrefabs())
                return;

            // Защита от кривых значений из инспектора.
            respawnDelayMin = Mathf.Max(0f, respawnDelayMin);
            respawnDelayMax = Mathf.Max(respawnDelayMin, respawnDelayMax);

            CleanupDestroyedReferences();

            if (delayInitialPopulation)
            {
                // Стартовые слоты тоже «заряжаем» задержкой.
                for (int i = 0; i < maxCreatures; i++)
                    _pendingRespawns.Add(Time.time + GetRandomRespawnDelay());
            }
            else
            {
                // Первый спавн сразу, как раньше.
                TrySpawnOne();
            }

            _spawnRoutine = StartCoroutine(SpawnRoutine());
        }

        private IEnumerator SpawnRoutine()
        {
            var wait = new WaitForSeconds(spawnInterval);

            while (isActiveAndEnabled)
            {
                yield return wait;

                TrySpawnOne();
            }
        }

        private void TrySpawnOne()
        {
            // Если NGO запущен, но мы не сервер — ничего не спавним.
            if (IsNgoRunning() && !NetworkManager.Singleton.IsServer)
                return;

            CleanupDestroyedReferences();
            CleanupExpiredRespawns();

            if (creaturePrefabs == null || creaturePrefabs.Count == 0)
                return;

            // Сколько слотов вообще можно занять прямо сейчас.
            // Живые + те, что ещё «на кулдауне», занимают место.
            int occupiedSlots = spawnedCreatures.Count + _pendingRespawns.Count;

            if (occupiedSlots >= maxCreatures)
                return;

            PlayerController targetPlayer = FindRandomAlivePlayer();

            if (targetPlayer == null)
            {
                if (logWarnings && !_warningAboutNoPlayersLogged)
                {
                    Debug.LogWarning("[CreatureSpawner] Нет живых игроков для спавна существ.", this);
                    _warningAboutNoPlayersLogged = true;
                }

                return;
            }

            _warningAboutNoPlayersLogged = false;

            CreateClone(targetPlayer);
        }

        private void CreateClone(PlayerController targetPlayer)
        {
            Creature selectedPrefab = GetRandomValidPrefab();

            if (selectedPrefab == null)
                return;

            Vector3 playerPosition = targetPlayer.transform.position;

            if (!TryGetSpawnPosition(playerPosition, out Vector3 finalSpawnPos))
                return;

            Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject newCreatureGO;

            if (IsNgoRunning())
            {
                NetworkObject prefabNetworkObject = selectedPrefab.GetComponent<NetworkObject>();

                if (prefabNetworkObject == null)
                {
                    Debug.LogError(
                        $"[CreatureSpawner] На префабе '{selectedPrefab.name}' нет NetworkObject на корне!",
                        selectedPrefab
                    );
                    return;
                }

                NetworkObject spawnedNetworkObject = Instantiate(prefabNetworkObject);
                spawnedNetworkObject.transform.SetPositionAndRotation(finalSpawnPos, rotation);
                spawnedNetworkObject.Spawn();

                newCreatureGO = spawnedNetworkObject.gameObject;
            }
            else
            {
                newCreatureGO = Instantiate(
                    selectedPrefab.gameObject,
                    finalSpawnPos,
                    rotation
                );
            }

            spawnedCreatures.Add(newCreatureGO);

            Creature creatureScript = newCreatureGO.GetComponent<Creature>();

            if (creatureScript != null)
            {
                creatureScript.SetTarget(targetPlayer.transform);
                creatureScript.OnDeath += OnCreatureDied;
                creatureScript.OnTamed += OnCreatureTamed;
                
            }
        }

        private Creature GetRandomValidPrefab()
        {
            if (creaturePrefabs == null || creaturePrefabs.Count == 0)
                return null;

            for (int i = 0; i < creaturePrefabs.Count; i++)
            {
                Creature prefab = creaturePrefabs[Random.Range(0, creaturePrefabs.Count)];

                if (prefab != null)
                    return prefab;
            }

            return null;
        }

        private bool TryGetSpawnPosition(Vector3 center, out Vector3 result)
        {
            for (int i = 0; i < navMeshAttempts; i++)
            {
                Vector3 randomOffset = Random.insideUnitSphere * spawnRadius;
                Vector3 candidatePosition = center + randomOffset;

                if (NavMesh.SamplePosition(
                        candidatePosition,
                        out NavMeshHit hit,
                        navMeshSampleDistance,
                        NavMesh.AllAreas))
                {
                    result = hit.position;
                    return true;
                }
            }

            result = center;
            return false;
        }

        private PlayerController FindRandomAlivePlayer()
        {
            int count = PlayerController.AllPlayers.Count;

            if (count > 0)
            {
                int startIndex = Random.Range(0, count);

                for (int i = 0; i < count; i++)
                {
                    PlayerController player = PlayerController.AllPlayers[(startIndex + i) % count];

                    if (player != null && player.IsAliveSynced())
                        return player;
                }
            }

            PlayerController localPlayer = PlayerController.LocalPlayer;

            if (localPlayer != null && localPlayer.IsAliveSynced())
                return localPlayer;

            return null;
        }

        // ==========================================
        // === RESPAWN DELAY ===
        // ==========================================

        private float GetRandomRespawnDelay()
        {
            return Random.Range(respawnDelayMin, respawnDelayMax);
        }

        /// <summary>
        /// Освободившийся слот не доступен сразу — ставим его в очередь ожидания.
        /// </summary>
        private void QueueRespawnSlot()
        {
            float delay = GetRandomRespawnDelay();
            _pendingRespawns.Add(Time.time + delay);

            if (logRespawnQueue)
            {
                Debug.Log($"[CreatureSpawner] Слот освобождён. Новое существо через {delay:F1} сек. " +
                          $"В очереди: {_pendingRespawns.Count}", this);
            }
        }

        /// <summary>
        /// Убираем из очереди те слоты, время ожидания которых уже истекло.
        /// После этого они считаются свободными и могут быть заняты в TrySpawnOne().
        /// </summary>
        private void CleanupExpiredRespawns()
        {
            float now = Time.time;

            for (int i = _pendingRespawns.Count - 1; i >= 0; i--)
            {
                if (now >= _pendingRespawns[i])
                    _pendingRespawns.RemoveAt(i);
            }
        }

        private void OnCreatureDied(Creature entity)
        {
            if (entity == null) return;

            GameObject go = entity.gameObject;

            if (spawnedCreatures.Remove(go))
            {
                entity.OnDeath -= OnCreatureDied;
                entity.OnTamed -= OnCreatureTamed;
                QueueRespawnSlot();
            }
        }

        private void OnCreatureTamed(Creature entity)
        {
            if (entity == null) return;

            GameObject go = entity.gameObject;

            if (spawnedCreatures.Remove(go))
            {
                entity.OnDeath -= OnCreatureDied;
                entity.OnTamed -= OnCreatureTamed;
                QueueRespawnSlot();
            }
        }

        private void CleanupDestroyedReferences()
        {
            for (int i = spawnedCreatures.Count - 1; i >= 0; i--)
            {
                GameObject go = spawnedCreatures[i];

                if (go == null)
                {
                    spawnedCreatures.RemoveAt(i);
                    QueueRespawnSlot();
                    continue;
                }

                Creature creature = go.GetComponent<Creature>();

                if (creature != null && creature.IsDead())
                {
                    creature.OnDeath -= OnCreatureDied;
                    creature.OnTamed -= OnCreatureTamed;
                    spawnedCreatures.RemoveAt(i);
                    QueueRespawnSlot();
                }
            }
        }

        private bool ValidatePrefabs()
        {
            if (creaturePrefabs == null || creaturePrefabs.Count == 0)
            {
                if (logWarnings)
                    Debug.LogWarning($"[CreatureSpawner] Список creaturePrefabs пуст на объекте {gameObject.name}", this);

                return false;
            }

            bool hasAtLeastOneValidPrefab = false;

            foreach (Creature prefab in creaturePrefabs)
            {
                if (prefab == null)
                {
                    if (logWarnings)
                        Debug.LogWarning("[CreatureSpawner] В списке creaturePrefabs есть пустая ссылка.", this);

                    continue;
                }

                NetworkObject networkObject = prefab.GetComponent<NetworkObject>();

                if (networkObject == null)
                {
                    Debug.LogError(
                        $"[CreatureSpawner] Префаб '{prefab.name}' не имеет NetworkObject на корне. " +
                        $"Для NGO-спавна добавь NetworkObject на корень префаба.",
                        prefab
                    );

                    continue;
                }

                hasAtLeastOneValidPrefab = true;
            }

            return hasAtLeastOneValidPrefab;
        }

        private static bool IsNgoRunning()
        {
            NetworkManager nm = NetworkManager.Singleton;

            return nm != null && (nm.IsListening || nm.IsServer || nm.IsClient);
        }

        private void OnDestroy()
        {
            if (_spawnRoutine != null)
            {
                StopCoroutine(_spawnRoutine);
                _spawnRoutine = null;
            }

            for (int i = spawnedCreatures.Count - 1; i >= 0; i--)
            {
                GameObject go = spawnedCreatures[i];

                if (go == null)
                    continue;

                Creature creature = go.GetComponent<Creature>();

                if (creature != null)
                {
                    creature.OnDeath -= OnCreatureDied;
                    creature.OnTamed -= OnCreatureTamed;
                }

                if (IsNgoRunning() && NetworkManager.Singleton.IsServer)
                {
                    NetworkObject networkObject = go.GetComponent<NetworkObject>();

                    if (networkObject != null && networkObject.IsSpawned)
                    {
                        networkObject.Despawn(true);
                        continue;
                    }
                }

                Destroy(go);
            }

            spawnedCreatures.Clear();
            _pendingRespawns.Clear();
        }
    }
}