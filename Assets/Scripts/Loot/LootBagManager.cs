using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Newtonsoft.Json;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Core;
using Assets.Scripts.Items;
using System.Collections;
using Assets.Scripts.UI;
using Assets.Scripts.Player.Profile;
using Unity.Netcode;

namespace Assets.Scripts.Loot
{
    /// <summary>
    /// Управляет сохранением и загрузкой сумок с вещами.
    /// Сумки могут появляться от:
    /// - Разбора трупа
    /// - Выбрасывания вещей игроком
    /// - Разрушения сундука
    /// - И т.д.
    /// </summary>
    public class LootBagManager : MonoBehaviour
    {
        public static LootBagManager Instance { get; private set; }

        private GameObject _lootBagPrefab;
        private ItemDatabase _itemDatabase;
        private GameSettings _gameSettings;
        private Dictionary<string, GameObject> _loadedLootBags = new();
        private string _saveDirectory;

        public void Initialize()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            var assets = GameAssets.Instance;
            if (assets == null)
            {
                Debug.LogError("[LootBagManager] GameAssets.Instance == null!");
                return;
            }

            _lootBagPrefab = assets.LootBagPrefab;
            _itemDatabase = assets.ItemDatabase;
            _gameSettings = assets.GameSettings;

            _saveDirectory = Path.Combine(LocalProfile.SaveDirectory, "LootBags");

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);


            // Debug.Log("===ЗАГРУЗКА===: LootBagManager Initialize");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ==========================================
        // === СОЗДАНИЕ СУМКИ ИЗ ПРЕДМЕТОВ ===
        // ==========================================

        /// <summary>
        /// Создает сумку с указанными предметами в заданной позиции.
        /// Используется для выбрасывания вещей, разрушения сундуков и т.д.
        /// </summary>
        public string CreateLootBagFromItems(
            List<(Item item, int count, float durability)> items,
            Vector3 position,
            string ownerPlayerId = "world")
        {
            // на клиенте в мультиплеере не создаём сумку — только сервер
            if (NetRole.IsPureClient)
                return null;

            if (items == null || items.Count == 0)
            {
                Debug.LogWarning("[LootBagManager] Попытка создать сумку без предметов.");
                return null;
            }

            if (_lootBagPrefab == null)
            {
                Debug.LogError("[LootBagManager] lootBagPrefab не назначен! Сумка не создана.");
                return null;
            }

            // Создаем GameObject сумки
            GameObject bagGO = Instantiate(_lootBagPrefab, position, Quaternion.identity);
            bagGO.name = $"LootBag_Dropped";

            // Создаем инвентарь для сумки
            var bagInventory = bagGO.GetComponent<ChestInventory>();
            if (bagInventory == null)
            {
                bagInventory = bagGO.AddComponent<ChestInventory>();
            }

            // Генерируем уникальный ключ сохранения
            string saveKey = $"LootBag_{Guid.NewGuid().ToString().Substring(0, 8)}";
            bagInventory.Initialize(items.Count, saveKey);

            // Наполняем инвентарь предметами
            foreach (var entry in items)
            {
                if (entry.item != null && entry.count > 0)
                {
                    bagInventory.Data.AddItemAnywhere(entry.item, entry.count, entry.durability);
                }
            }

            // Инициализируем компонент LootBag
            var lootBag = bagGO.GetComponent<LootBag>();
            if (lootBag == null)
            {
                Debug.LogError("[LootBagManager] Префаб сумки не имеет компонента LootBag!");
                Destroy(bagGO);
                return null;
            }

            float lifetime = SessionMode.LootBagLifetime;

            // Initialize(инвентарь, время_жизни, источник)
            lootBag.Initialize(bagInventory, lifetime, lootBag);

            // Регистрируем в системе сохранения
            string instanceId = RegisterLootBag(bagGO, ownerPlayerId);

            // === СЕТЕВОЙ SPAWN ===
            // Должен быть ПОСЛЕ заполнения инвентаря и ChestInventory.Initialize,
            // чтобы OnNetworkSpawn → TryBindServer → BindToInventoryData → SyncInventoryToNetworkList
            // увидел уже заполненный Data.
            if (NetRole.IsMultiplayer && NetRole.IsServer)
            {
                var netObj = bagGO.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn();
                }
                else
                {
                    Debug.LogWarning($"[LootBagManager] На префабе сумки нет NetworkObject — клиент не увидит сумку!");
                }
            }

            Debug.Log($"[LootBagManager] Сумка с {items.Count} типами предметов создана: {instanceId}");

            return instanceId;
        }

        // ==========================================
        // === РЕГИСТРАЦИЯ ===
        // ==========================================

        /// <summary>
        /// Регистрирует новую сумку и сохраняет её на диск.
        /// </summary>
        public string RegisterLootBag(GameObject bagGO, string ownerPlayerId = "world")
        {
            var lootBag = bagGO.GetComponent<LootBag>();
            if (lootBag == null)
            {
                Debug.LogError("[LootBagManager] GameObject не имеет компонента LootBag!");
                return null;
            }

            string instanceId = Guid.NewGuid().ToString();
            lootBag.InstanceId = instanceId;
            lootBag.OwnerPlayerId = ownerPlayerId;

            // float lifetime = gameSettings != null ? gameSettings.lootBagLifetime : 180f;
            float lifetime = SessionMode.LootBagLifetime;

            var saveData = new LootBagSaveData
            {
                instanceId = instanceId,
                ownerPlayerId = ownerPlayerId,

                posX = bagGO.transform.position.x,
                posY = bagGO.transform.position.y,
                posZ = bagGO.transform.position.z,
                rotX = bagGO.transform.rotation.x,
                rotY = bagGO.transform.rotation.y,
                rotZ = bagGO.transform.rotation.z,
                rotW = bagGO.transform.rotation.w,

                // creationTimeUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                savedAtTime = GameTime.Now,
                despawnDuration = lifetime,

                inventorySaveKey = lootBag.GetInventory()?.saveKey,
            };

            // Сохраняем инвентарь
            var inventory = lootBag.GetInventory();
            if (inventory?.Data != null)
            {
                int capacity = inventory.Data.slots.Count;
                saveData.inventoryData = inventory.Data.ToSerializable(capacity);
            }

            SaveToDisk(saveData);
            _loadedLootBags[instanceId] = bagGO;

            // Debug.Log($"[LootBagManager] Сумка зарегистрирована: {instanceId} (owner: {ownerPlayerId})");
            return instanceId;
        }

        /// <summary>
        /// Удаляет сумку из менеджера и с диска.
        /// </summary>
        public void ForgetLootBag(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            _loadedLootBags.Remove(instanceId);
        }

        public void UnregisterLootBag(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            _loadedLootBags.Remove(instanceId);

            string path = GetSavePath(instanceId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        // ==========================================
        // === СОХРАНЕНИЕ НА ДИСК ===
        // ==========================================

        private void SaveToDisk(LootBagSaveData data)
        {
            try
            {
                string path = GetSavePath(data.instanceId);
                string json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(path, json);
                Debug.Log($"[LootBagManager.SaveToDisk] сохранено в {path}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[LootBagManager] Ошибка сохранения: {e.Message}");
            }
        }

        private string GetSavePath(string instanceId)
            => Path.Combine(_saveDirectory, $"lootbag_{instanceId}.save");


        // ==========================================
        // === ЗАГРУЗКА С ДИСКА ===
        // ==========================================

        public IEnumerator LoadAllLootBagsAsync()
        {
            if (!Directory.Exists(_saveDirectory)) yield break;

            string[] files = Directory.GetFiles(_saveDirectory, "lootbag_*.save");
            int loaded = 0;

            // Debug.Log($"[LootBagManager] Найдено сумок: {files.Length}");

            for (int i = 0; i < files.Length; i++)
            {
                var file = files[i];

                // ✅ try-catch только для синхронной логики
                try
                {
                    string json = File.ReadAllText(file);
                    var data = JsonConvert.DeserializeObject<LootBagSaveData>(json);

                    if (data == null) continue;

                    float elapsed = GameTime.ElapsedSeconds(data.savedAtTime, GameTime.Now);
                    if (elapsed >= data.despawnDuration)
                    {
                        File.Delete(file);
                        continue;
                    }

                    SpawnLootBagFromData(data);
                    loaded++;
                }
                catch (Exception e)
                {
                    Debug.LogError($"[LootBagManager] Ошибка загрузки сумки из {file}: {e.Message}");
                    continue;
                }

                // ✅ yield return СНАРУЖИ try-catch
                if (i % 5 == 0)
                    yield return null;
            }

            // Debug.Log($"[LootBagManager] Загружено сумок: {loaded}");
        }

        private void SpawnLootBagFromData(LootBagSaveData data)
        {
            if (_loadedLootBags.ContainsKey(data.instanceId)) return;

            if (_lootBagPrefab == null)
            {
                Debug.LogError("[LootBagManager] lootBagPrefab не назначен!");
                return;
            }

            Vector3 position = new Vector3(data.posX, data.posY, data.posZ);
            Quaternion rotation = new Quaternion(data.rotX, data.rotY, data.rotZ, data.rotW);

            GameObject bagGO = Instantiate(_lootBagPrefab, position, rotation);
            bagGO.name = $"LootBag_{data.instanceId.Substring(0, 8)}";

            var lootBag = bagGO.GetComponent<LootBag>();
            if (lootBag == null)
            {
                Debug.LogError("[LootBagManager] Префаб сумки не имеет компонента LootBag!");
                Destroy(bagGO);
                return;
            }

            // Создаем инвентарь
            // ПРАВКА (Пункт 11b): размер сумки = количество слотов в сохранении (= содержимое).
            // Сумка не пополняется, поэтому размер не берётся из GameSettings.
            // Было: ?? 12 — магический fallback убран, пустая сумка не спавнится.
            //удалить: int inventorySize = data.inventoryData?.slots?.Length ?? 12;
            int inventorySize = data.inventoryData?.slots?.Length ?? 0;
            if (inventorySize <= 0)
            {
                UnregisterLootBag(data.instanceId);
                return;
            }

            var chestInv = bagGO.GetComponent<ChestInventory>();
            if (chestInv == null) chestInv = bagGO.AddComponent<ChestInventory>();
            chestInv.Initialize(inventorySize, data.inventorySaveKey);

            // Загружаем данные инвентаря
            if (data.inventoryData != null && _itemDatabase != null)
            {
                chestInv.Data.FromSerializable(data.inventoryData, _itemDatabase.ItemLookup);
            }

            // Инициализируем сумку
            float lifetime = data.despawnDuration;
            lootBag.Initialize(chestInv, lifetime, lootBag);

            // Устанавливаем данные для сохранения
            lootBag.SetPersistenceData(data.instanceId, data.ownerPlayerId);

            // Устанавливаем оставшееся время
            // float remainingTime = data.despawnDuration - (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - data.creationTimeUtc);
            float elapsed = GameTime.ElapsedSeconds(data.savedAtTime, GameTime.Now);
            float remainingTime = data.despawnDuration - elapsed;

            lootBag.SetRemainingTime(remainingTime);

            _loadedLootBags[data.instanceId] = bagGO;


            // Сетевой spawn
            if (NetRole.IsMultiplayer && NetRole.IsServer)
            {
                var netObj = bagGO.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn();
                }
            }



            // Debug.Log($"[LootBagManager] Сумка восстановлена: {data.instanceId}");
        }

    }
}