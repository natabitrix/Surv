// Assets/Scripts/Core/WorldManager.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json;
using Assets.Scripts.Player;
using System.Collections;
using Assets.Scripts.Items;
using Unity.Netcode;
using Assets.Scripts.Structures;
using Assets.Scripts.Player.Profile;
using Assets.Scripts.InventorySystem;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Управляет сохранением и загрузкой построек мира через чанковую систему.
    /// Поддерживает синглплеер и подготовлен к мультиплееру.
    /// </summary>
    public class WorldManager : MonoBehaviour
    {
        public static WorldManager Instance { get; private set; }

        // ===== НАСТРОЙКИ =====
        [Header("Чанковая система")]
        [Tooltip("Размер чанка в метрах (рекомендуется 32 или 64)")]
        public int chunkSize = 32;

        [Tooltip("Радиус загрузки чанков вокруг игрока (в чанках)")]
        public int loadRadiusInChunks = 2;

        [Tooltip("Интервал автосохранения изменённых чанков (сек)")]
        public float saveInterval = 5f;

        [Header("Системные ссылки")]
        public ItemDatabase itemDatabase; // Назначьте в инспекторе

        // ===== ВНУТРЕННИЕ ДАННЫЕ =====
        private Dictionary<Vector2Int, List<SerializableStructure>> _chunks = new();
        private Dictionary<string, GameObject> _instanceMap = new(); // instanceId → GameObject
        private HashSet<Vector2Int> _dirtyChunks = new();
        private float _lastSaveTime = 0f;
        private bool _isQuitting = false;
        private bool _canSave;
        private bool _isInitialized;
        private bool _isLoading;
        private string _saveDirectory;

        /// <summary>True после Initialize() — менеджер готов принимать регистрации.</summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>True, пока идёт загрузка чанков (регистрация новых структур заблокирована).</summary>
        public bool IsLoading => _isLoading;

        public void Initialize(int chunkSize, int loadRadiusInChunks, float saveInterval)
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            var assets = GameAssets.Instance;
            if (assets != null)
                itemDatabase = assets.ItemDatabase;
            else
                Debug.LogError("[WorldManager] GameAssets.Instance == null!");

            this.chunkSize = chunkSize;
            this.loadRadiusInChunks = loadRadiusInChunks;
            this.saveInterval = saveInterval;

            // Debug.Log("===ЗАГРУЗКА===: WorldManager Initialize");

            // В сингле и на хосте — пишем. На чистом клиенте — нет.
            bool isMultiplayer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            _canSave = !isMultiplayer || NetworkManager.Singleton.IsHost;

            _isInitialized = true;
            _lastSaveTime = Time.time;

            _saveDirectory = Path.Combine(LocalProfile.SaveDirectory, "World");

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Автосохранение изменённых чанков. Работает только после Initialize()
        /// и не во время загрузки мира.
        /// </summary>
        void Update()
        {
            if (!_isInitialized || _isQuitting || _isLoading || !_canSave) return;

            if (Time.time - _lastSaveTime > saveInterval && _dirtyChunks.Count > 0)
            {
                SaveDirtyChunks();
                _lastSaveTime = Time.time;
            }
        }

        /// <summary>
        /// Финальное сохранение всех чанков перед выходом из приложения.
        /// </summary>
        void OnApplicationQuit()
        {
            if (!_isInitialized) return;
            _isQuitting = true;
            SaveAllChunks();
        }

        // ===== РЕГИСТРАЦИЯ НОВОЙ ПОСТРОЙКИ =====
        /// <summary>
        /// Регистрирует новую постройку в чанке и помечает чанк для сохранения.
        /// ownerId должен приходить от игрока, который строит (GUID персонажа).
        /// </summary>
        public void RegisterStructure(GameObject structure, string itemId,
                                      string parentId = null, string ownerId = null)
        {
            if (!_isInitialized)
            {
                Debug.LogError("[WorldManager] RegisterStructure до Initialize()!", this);
                return;
            }

            if (structure == null || string.IsNullOrEmpty(itemId))
            {
                Debug.LogError("[WorldManager] Invalid structure registration data");
                return;
            }

            if (string.IsNullOrEmpty(ownerId))
            {
                ownerId = PlayerController.LocalPlayer != null
                    ? PlayerController.LocalPlayer.PlayerId
                    : "unknown";
                Debug.LogWarning($"[WorldManager] ownerId не передан — использован {ownerId}.", this);
            }

            // Защита от повторной регистрации того же объекта.
            var existing = structure.GetComponent<StructureIdentity>();
            if (existing != null && !string.IsNullOrEmpty(existing.instanceId))
            {
                Debug.LogWarning("[WorldManager] Структура уже зарегистрирована — пропуск.", structure);
                return;
            }

            // Генерируем уникальный ID
            string instanceId = Guid.NewGuid().ToString();
            var identity = structure.AddComponent<StructureIdentity>();
            identity.instanceId = instanceId;

            // Определяем чанк
            Vector2Int chunkKey = GetChunkKey(structure.transform.position);

            // Создаём чанк, если не существует
            if (!_chunks.ContainsKey(chunkKey))
                _chunks[chunkKey] = new List<SerializableStructure>();

            // Добавляем структуру в чанк
            _chunks[chunkKey].Add(new SerializableStructure(
                instanceId,
                itemId,
                structure.transform.position,
                structure.transform.rotation,
                parentId,
                ownerId
            ));

            // Регистрируем в мапе для восстановления связей
            _instanceMap[instanceId] = structure;

            // Помечаем чанк как "грязный"
            _dirtyChunks.Add(chunkKey);
            _lastSaveTime = Time.time; // Сбрасываем таймер для быстрого сохранения

            // Мгновенное сохранение при постройке
            SaveDirtyChunks();
        }

        public void UnregisterStructure(GameObject structure)
        {
            if (structure == null)
            {
                Debug.LogError("[WorldManager] UnregisterStructure: structure is null");
                return;
            }

            // Получаем ID структуры
            var identity = structure.GetComponent<StructureIdentity>();
            if (identity == null || string.IsNullOrEmpty(identity.instanceId)) return;

            string instanceId = identity.instanceId;
            Vector2Int chunkKey = GetChunkKey(structure.transform.position);

            // Удаляем из чанка
            if (_chunks.TryGetValue(chunkKey, out var structures))
            {
                structures.RemoveAll(s => s.instanceId == instanceId);
                // Debug.Log($"[WorldManager] Удалена структура {instanceId} из чанка {chunkKey}");
            }

            // Удаляем из мапы инстансов
            _instanceMap.Remove(instanceId);

            // Помечаем чанк как грязный для сохранения
            _dirtyChunks.Add(chunkKey);
            _lastSaveTime = Time.time;

            // Debug.Log($"[WorldManager] Чанк {chunkKey} помечен для сохранения");
        }

        // ===== ЗАГРУЗКА МИРА (СТРУКТУР) =====
        public IEnumerator LoadWorldAsync(Vector3 playerPosition)
        {
            _isLoading = true;

            ClearExistingStructures();
            _chunks.Clear();
            _instanceMap.Clear();

            var chunksToLoad = GetChunksInRadius(playerPosition, loadRadiusInChunks);
            int totalStructures = 0;

            for (int i = 0; i < chunksToLoad.Count; i++)
            {
                var chunkKey = chunksToLoad[i];
                string path = GetChunkSavePath(chunkKey);
                if (!File.Exists(path)) continue;

                try
                {
                    string json = File.ReadAllText(path);
                    var chunkData = JsonConvert.DeserializeObject<ChunkSaveData>(json);

                    if (chunkData?.structures != null && chunkData.structures.Count > 0)
                    {
                        _chunks[chunkKey] = chunkData.structures;
                        totalStructures += chunkData.structures.Count;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[WorldManager] Ошибка загрузки чанка {chunkKey}: {e.Message}");
                }

                // Даем кадр каждые 2 чанка
                if (i % 2 == 0) yield return null;
            }

            InstantiateLoadedChunks();
            _isLoading = false;
            _lastSaveTime = Time.time;
        }

        // ===== ИНСТАНЦИРОВАНИЕ СТРУКТУР =====
        private void InstantiateLoadedChunks()
        {
            var itemDb = itemDatabase?.ItemLookup;
            if (itemDb == null)
            {
                Debug.LogError("[WorldManager] ItemDatabase не найден! Загрузка построек невозможна.");
                return;
            }

            // Этап 1: Создаём ВСЕ объекты без иерархии
            foreach (var chunk in _chunks.Values)
            {
                foreach (var data in chunk)
                {
                    // Пропускаем уже загруженные (защита от дубликатов)
                    if (_instanceMap.ContainsKey(data.instanceId)) continue;

                    // Ищем префаб по itemId
                    if (!itemDb.TryGetValue(data.itemId, out var item) || item.placeablePrefab == null)
                    {
                        Debug.LogWarning($"[WorldManager] Предмет '{data.itemId}' не найден в базе или нет префаба");
                        continue;
                    }

                    // Создаём объект
                    GameObject instance = Instantiate(
                        item.placeablePrefab,
                        data.GetPosition(),
                        data.GetRotation()
                    );

                    // Добавляем идентификатор
                    var identity = instance.AddComponent<StructureIdentity>();
                    identity.instanceId = data.instanceId;

                    var chestInv = instance.GetComponent<ChestInventory>();
                    if (chestInv != null)
                        chestInv.saveKey = data.instanceId;   // <-- уникальный ключ из сейва

                    // Регистрируем в мапе
                    _instanceMap[data.instanceId] = instance;

                    // === СЕТЕВОЙ СПАВН ===
                    if (NetRole.IsMultiplayer && NetRole.IsServer)
                    {
                        var netObj = instance.GetComponent<NetworkObject>();
                        if (netObj != null)
                        {
                            netObj.Spawn();   // <-- запускает OnNetworkSpawn на сервере и реплику на клиентах
                        }
                        else
                        {
                            Debug.LogWarning($"[WorldManager] На префабе '{item.Id}' нет NetworkObject — сундук не будет реплицироваться.");
                        }
                    }
                }
            }

            RestoreStructureAttachments();
        }

        /// <summary>
        /// Второй проход загрузки: восстанавливает StructureAttachment по parentId.
        /// Без этого после перезагрузки стены/потолки теряют опору,
        /// и логика каскадного разрушения не работает.
        /// </summary>
        private void RestoreStructureAttachments()
        {
            int restored = 0;

            foreach (var chunk in _chunks.Values)
            {
                foreach (var data in chunk)
                {
                    if (string.IsNullOrEmpty(data.parentId)) continue;
                    if (!_instanceMap.TryGetValue(data.instanceId, out var child)) continue;
                    if (!_instanceMap.TryGetValue(data.parentId, out var parent)) continue;
                    if (child == null || parent == null) continue;

                    var attachment = child.GetComponent<StructureAttachment>();
                    if (attachment == null) attachment = child.AddComponent<StructureAttachment>();

                    attachment.attachedTo = parent;
                    attachment.snapPoint = FindClosestSnapPoint(child.transform.position, parent);
                    restored++;
                }
            }

            if (restored > 0)
                Debug.Log($"[WorldManager] Восстановлено связей структур: {restored}");
        }

        /// <summary>
        /// Подбирает ближайшую точку крепления на базовом объекте к позиции дочерней структуры.
        /// Точный snapPoint в сейве не хранится, поэтому восстанавливаем по расстоянию.
        /// </summary>
        private SnapPoint FindClosestSnapPoint(Vector3 childPosition, GameObject parent)
        {
            var points = parent.GetComponentsInChildren<SnapPoint>();
            SnapPoint best = null;
            float bestDist = float.MaxValue;

            foreach (var sp in points)
            {
                float d = Vector3.Distance(childPosition, sp.transform.position);
                if (d < bestDist) { bestDist = d; best = sp; }
            }
            return best;
        }

        // ===== СОХРАНЕНИЕ =====
        private void SaveDirtyChunks()
        {
            if (!_canSave) return;
            int savedCount = 0;

            // Создаем копию списка, чтобы избежать ошибок при изменении коллекции
            foreach (var chunkKey in _dirtyChunks.ToList())
            {
                if (!_chunks.TryGetValue(chunkKey, out var structures)) continue;

                try
                {
                    string path = GetChunkSavePath(chunkKey);
                    string backupPath = path + ".bak";

                    // ✅ 1. Если структур нет — удаляем файл чанка и бэкап
                    if (structures.Count == 0)
                    {
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                            // Debug.Log($"[WorldManager] Удалён пустой чанк {chunkKey}");
                        }

                        // Удаляем старый бэкап, если он остался
                        if (File.Exists(backupPath))
                        {
                            File.Delete(backupPath);
                        }

                        _chunks.Remove(chunkKey); // Удаляем из памяти
                    }
                    else
                    {
                        // ✅ 2. Создаем резервную копию перед записью
                        if (File.Exists(path))
                        {
                            File.Copy(path, backupPath, true); // true = перезаписать старый бэкап
                        }

                        // ✅ 3. Сериализуем и записываем данные
                        var saveData = new ChunkSaveData { structures = structures };
                        string json = JsonConvert.SerializeObject(saveData, Formatting.None);
                        File.WriteAllText(path, json);

                        savedCount++;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[WorldManager] Ошибка сохранения чанка {chunkKey}: {e.Message}");
                }
            }

            if (savedCount > 0)
            {
                // Debug.Log($"[WorldManager] Сохранено {savedCount} чанков");
            }

            // Очищаем список грязных чанков только после успешной попытки записи
            _dirtyChunks.Clear();
        }

        private void SaveAllChunks()
        {
            foreach (var chunkKey in _chunks.Keys.ToList())
            {
                _dirtyChunks.Add(chunkKey); // Помечаем все чанки как грязные
            }
            SaveDirtyChunks(); // Сохраняем всё
            // Debug.Log("[WorldManager] Все чанки сохранены перед выходом");
        }

        // ===== ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ =====
        public Vector2Int GetChunkKey(Vector3 position)
        {
            return new Vector2Int(
                Mathf.FloorToInt(position.x / chunkSize),
                Mathf.FloorToInt(position.z / chunkSize)
            );
        }

        public List<Vector2Int> GetChunksInRadius(Vector3 center, int radiusInChunks)
        {
            var chunks = new List<Vector2Int>();
            Vector2Int centerKey = GetChunkKey(center);

            for (int x = -radiusInChunks; x <= radiusInChunks; x++)
            {
                for (int z = -radiusInChunks; z <= radiusInChunks; z++)
                {
                    chunks.Add(new Vector2Int(centerKey.x + x, centerKey.y + z));
                }
            }
            return chunks;
        }

        private string GetChunkSavePath(Vector2Int key)
        {
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            return Path.Combine(
                _saveDirectory,
                $"World_{sceneName}_Chunk_{key.x}_{key.y}.save"
            );
        }

        /// <summary>
        /// Удаляет ранее загруженные постройки. Идёт по реестру instanceId,
        /// а не по тегам: иначе сносились бы превью стройки и сценовые объекты
        /// с теми же тегами, а постройки без тега оставались бы висеть.
        /// </summary>
        private void ClearExistingStructures()
        {
            foreach (var kvp in _instanceMap)
            {
                if (kvp.Value != null) Destroy(kvp.Value);
            }
            _instanceMap.Clear();
        }

        /// <summary>
        /// Возвращает instanceId зарегистрированной структуры или null.
        /// Используется при постройке, чтобы записать связь база→структура в сейв.
        /// </summary>
        public string GetStructureId(GameObject structure)
        {
            if (structure == null) return null;

            var identity = structure.GetComponent<StructureIdentity>();
            if (identity != null && !string.IsNullOrEmpty(identity.instanceId))
                return identity.instanceId;

            // Fallback: объект мог быть создан без компонента (сценовая застройка).
            foreach (var kvp in _instanceMap)
                if (kvp.Value == structure) return kvp.Key;

            return null;
        }

        // ===== ОТЛАДКА =====
        void OnDrawGizmos_()
        {
            if (!Application.isPlaying || _chunks == null) return;

            Gizmos.color = new Color(1, 0.7f, 0, 0.3f);
            foreach (var key in _chunks.Keys)
            {
                Vector3 center = new Vector3(
                    key.x * chunkSize + chunkSize * 0.5f,
                    1f,
                    key.y * chunkSize + chunkSize * 0.5f
                );
                Gizmos.DrawWireCube(center, new Vector3(chunkSize, 2f, chunkSize));

                // Подсвечиваем грязные чанки красным
                if (_dirtyChunks.Contains(key))
                {
                    Gizmos.color = new Color(1, 0, 0, 0.5f);
                    Gizmos.DrawWireCube(center, new Vector3(chunkSize * 0.9f, 3f, chunkSize * 0.9f));
                }
            }
        }
    }

    // ===== СЕРИАЛИЗУЕМЫЕ КЛАССЫ =====
    [System.Serializable]
    public class SerializableStructure
    {
        public string instanceId;
        public string itemId;          // ID предмета из ItemDatabase
        public float posX, posY, posZ; // Позиция (разбитая для сериализации)
        public float rotX, rotY, rotZ, rotW; // Вращение (кватернион по компонентам)
        public string parentId;        // Только для дверей (instanceId дверного проёма)
        public string ownerPlayerId;   // Для будущего мультиплеера

        // Конструктор для удобства
        public SerializableStructure(
            string instanceId,
            string itemId,
            Vector3 position,
            Quaternion rotation,
            string parentId = null,
            string ownerId = null
        )
        {
            this.instanceId = instanceId;
            this.itemId = itemId;
            this.posX = position.x;
            this.posY = position.y;
            this.posZ = position.z;
            this.rotX = rotation.x;
            this.rotY = rotation.y;
            this.rotZ = rotation.z;
            this.rotW = rotation.w;
            this.parentId = parentId;
            this.ownerPlayerId = ownerId;
        }

        // Вспомогательные методы (НЕ сериализуются!)
        public Vector3 GetPosition() => new Vector3(posX, posY, posZ);
        public Quaternion GetRotation() => new Quaternion(rotX, rotY, rotZ, rotW);
    }

    [System.Serializable]
    public class ChunkSaveData
    {
        public List<SerializableStructure> structures = new();
    }

    // ===== КОМПОНЕНТ ИДЕНТИФИКАЦИИ =====
    public class StructureIdentity : MonoBehaviour
    {
        public string instanceId;
    }
}