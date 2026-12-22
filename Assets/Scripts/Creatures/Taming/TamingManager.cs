using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Newtonsoft.Json;
using Assets.Scripts.Core;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Unity.Netcode;
using Assets.Scripts.Creatures.Components;
using Assets.Scripts.Player.Profile;

namespace Assets.Scripts.Creatures.Taming
{
    public class TamingManager : MonoBehaviour
    {
        public static TamingManager Instance { get; private set; }

        [Header("Базы данных")]
        public CreatureDatabase creatureDatabase;
        public ItemDatabase itemDatabase;

        public bool IsQuitting { get; private set; } = false;

        private Dictionary<string, GameObject> _loadedCreatures = new();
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
            if (assets != null)
            {
                creatureDatabase = assets.CreatureDatabase;
                itemDatabase = assets.ItemDatabase;
            }
            else
            {
                Debug.LogError("[TamingManager] GameAssets.Instance == null!");
            }

            _saveDirectory = Path.Combine(LocalProfile.SaveDirectory, "Taming");

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);

            // Debug.Log("===ЗАГРУЗКА===: TamingManager Initialize");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ==========================================
        // === РЕГИСТРАЦИЯ ===
        // ==========================================

        /// <summary>
        /// Регистрирует нокаутнутое или прирученное существо.
        /// </summary>
        public string RegisterCreature(GameObject creatureGO)
        {
            var creature = creatureGO.GetComponent<Creature>();
            if (creature == null || creature.Data == null)
            {
                Debug.LogError("[TamingManager] Нет Creature/Data!");
                return null;
            }

            string instanceId = Guid.NewGuid().ToString();
            SaveToDisk(BuildSaveData(instanceId, creature));
            _loadedCreatures[instanceId] = creatureGO;
            return instanceId;
        }

        /// <summary>
        /// Обновляет сохранение существа.
        /// </summary>
        public void UpdateSave(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            if (!_loadedCreatures.TryGetValue(instanceId, out var go)) return;
            if (go == null) { _loadedCreatures.Remove(instanceId); return; }

            var creature = go.GetComponent<Creature>();
            if (creature == null) return;

            SaveToDisk(BuildSaveData(instanceId, creature));

            // Debug.Log($"[TamingManager] Saved: progress={saveData.tamingProgress:F1}, " +
            //           $"torpor={saveData.torpor:F1}, food={saveData.food:F1}, " +
            //           $"inv={saveData.inventoryData != null}, tamed={saveData.tamed}");
        }

        /// <summary>
        /// Удаляет регистрацию (просыпание дикого, смерть, отмена).
        /// </summary>
        public void UnregisterCreature(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            _loadedCreatures.Remove(instanceId);

            string path = GetSavePath(instanceId);
            // if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path))
            {
                File.Delete(path);
                // Debug.Log($"[TamingManager] Удалён файл: {instanceId}");
            }
            else
            {
                Debug.LogWarning($"[TamingManager] Файл не найден: {instanceId}");
            }
        }

        // ==========================================
        // === ЗАГРУЗКА ===
        // ==========================================

        public IEnumerator LoadAllTamingCreaturesAsync()
        {
            // В мультиплеере только сервер загружает и спавнит существ.
            // Клиенты получают их автоматически через NGO после Spawn().
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
                yield break;

            if (!Directory.Exists(_saveDirectory)) yield break;

            string[] files = Directory.GetFiles(_saveDirectory, "taming_*.save");
            int loaded = 0;

            for (int i = 0; i < files.Length; i++)
            {
                var file = files[i];
                // try
                // {
                string json = File.ReadAllText(file);
                var data = JsonConvert.DeserializeObject<TamingSaveData>(json);
                if (data == null) Debug.LogError($"[TamingManager] data null");
                if (data == null) continue;

                // === Проверка времени ===
                float elapsed = GameTime.ElapsedSeconds(data.savedAtTime, GameTime.Now);

                // Если нокаутнутый и torpor упадёт до 0 — удаляем, не спавним
                if (data.knockedOut && !data.tamed)
                {
                    float torporNow = data.torpor - data.torporRecoveryRate * elapsed;
                    if (torporNow <= 0f)
                    {
                        File.Delete(file);
                        continue;
                    }

                    // Пересчитываем food
                    float foodNow = data.food - data.foodDrainRateKnockedOut * elapsed;
                    data.torpor = torporNow;
                    data.food = Mathf.Max(0f, foodNow);
                }
                else if (data.tamed)
                {
                    // Прирученные — food падает со временем
                    float foodNow = data.food - data.foodDrainRateTamed * elapsed;
                    data.food = Mathf.Max(0f, foodNow);
                }

                SpawnFromData(data);
                loaded++;
                // }
                // catch (Exception e)
                // {
                //     Debug.LogError($"[TamingManager] Ошибка загрузки {file}: {e.Message}");
                // }

                if (i % 5 == 0) yield return null;
            }
        }


        private void SpawnFromData(TamingSaveData data)
        {
            if (_loadedCreatures.ContainsKey(data.instanceId)) return;

            var creatureData = creatureDatabase?.GetCreature(data.creatureId);
            if (creatureData == null || creatureData.prefab == null)
            {
                Debug.LogWarning($"[TamingManager] Не найден префаб для '{data.creatureId}', файл удалён.");
                File.Delete(GetSavePath(data.instanceId));
                return;
            }

            Vector3 pos = new Vector3(data.posX, data.posY, data.posZ);
            Quaternion rot = new Quaternion(data.rotX, data.rotY, data.rotZ, data.rotW);

            GameObject go;
            bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

            if (isNetworked)
            {
                // === СЕТЕВОЙ СПАВН ===
                var prefabNetObj = creatureData.prefab.GetComponent<NetworkObject>();
                if (prefabNetObj == null)
                {
                    Debug.LogError($"[TamingManager] Префаб '{data.creatureId}' не имеет NetworkObject!");
                    File.Delete(GetSavePath(data.instanceId));
                    return;
                }

                // Создаём экземпляр NetworkObject
                var spawnedNetObj = Instantiate(prefabNetObj, pos, rot);

                // ВАЖНО: Сначала Spawn(), потом настройка данных.
                // Spawn() триггерит OnNetworkSpawn на всех клиентах.
                spawnedNetObj.Spawn();

                go = spawnedNetObj.gameObject;
            }
            else
            {
                // === СИНГЛПЛЕЕР ===
                go = Instantiate(creatureData.prefab, pos, rot);
            }

            string statusName = data.tamed ? "tamed" : "knockedout";
            go.name = $"{data.creatureId}_{statusName}_{data.instanceId.Substring(0, 6)}";

            var creature = go.GetComponent<Creature>();
            if (creature == null)
            {
                Debug.LogError("[TamingManager] Префаб без Creature!");
                if (isNetworked)
                {
                    var netObj = go.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned) netObj.Despawn(true);
                    else Destroy(go);
                }
                else Destroy(go);
                return;
            }

            // Инициализируем данные ДО восстановления статов
            if (!creature.EnsureDataInitialized())
            {
                Debug.LogError($"[TamingManager] Не удалось инициализировать '{data.creatureId}', файл удалён.");
                File.Delete(GetSavePath(data.instanceId));
                if (isNetworked)
                {
                    var netObj = go.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned) netObj.Despawn(true);
                    else Destroy(go);
                }
                else Destroy(go);
                return;
            }

            // Восстанавливаем состояние
            creature.torpor = data.torpor;
            creature.maxTorpor = data.maxTorpor;
            creature.tamingProgress = data.tamingProgress;
            creature.tamed = data.tamed;
            creature.knockedOut = data.knockedOut;
            creature.TamingInstanceId = data.instanceId;

            creature.ownerPlayerId = data.ownerPlayerId ?? "";
            creature.ownerTribeId = data.ownerTribeId ?? "";

            creature.SetHealth(data.health);
            creature.SetFood(data.food);
            creature.SetStamina(data.stamina);

            creature.SetFollowing(data.isFollowing);
            creature.SetWandering(data.isWandering);
            creature.SetMating(data.isMating);
            creature.SetTamedBehavior(data.tamedBehavior);
            creature.SetFollowDistance(data.followDistance);

            // Инвентарь
            if (data.inventoryData != null && itemDatabase != null)
            {
                var chestInv = go.GetComponent<ChestInventory>();
                if (chestInv == null) chestInv = go.AddComponent<ChestInventory>();

                int size = data.inventoryData.slots?.Length ?? 100;
                chestInv.Initialize(size, $"TamingCorpse_{data.instanceId}");
                chestInv.Data.FromSerializable(data.inventoryData, itemDatabase.ItemLookup);

                chestInv.Data.Context = new InventoryData.InventoryContext
                {
                    creature = creature,
                    actingPlayerId = () =>
                    {
                        var lp = Player.PlayerController.LocalPlayer;
                        return lp != null ? lp.PlayerId : null;
                    }
                };

                if (creature.Interactable == null)
                    Debug.LogError("[SpawnFromData] creature.Interactable is null");
                else
                    creature.Interactable.SetInventory(chestInv);
            }

            // Применяем визуальное состояние
            if (data.knockedOut && !data.tamed)
                creature.KnockOutFromLoad();
            else if (data.tamed)
                creature.TamedFromLoad();

            // === СЕТЕВАЯ СИНХРОНИЗАЦИЯ ===
            // После загрузки всех полей и применения состояний,
            // инициализируем NetworkVariable из локальных значений Creature.
            // Это гарантирует, что все клиенты получат корректное состояние
            // (tamed, owner, behavior, following и т.д.).
            var netState = go.GetComponent<CreatureNetworkState>();
            if (netState != null && netState.IsSpawned)
            {
                netState.InitializeFromCreature();
            }

            _loadedCreatures[data.instanceId] = go;
        }
        // ==========================================
        // === УТИЛИТЫ ===
        // ==========================================

        private TamingSaveData BuildSaveData(string instanceId, Creature creature)
        {
            var data = new TamingSaveData
            {
                instanceId = instanceId,
                creatureId = creature.creatureId,

                ownerPlayerId = creature.ownerPlayerId ?? "",
                ownerTribeId = creature.ownerTribeId ?? "",

                knockedOut = creature.knockedOut,
                tamed = creature.tamed,
                torpor = creature.torpor,
                maxTorpor = creature.maxTorpor,
                tamingProgress = creature.tamingProgress,
                health = creature.GetHealth(),
                food = creature.GetFood(),
                stamina = creature.GetStamina(),

                torporRecoveryRate = creature.Data.torporRecoveryRate,
                foodDrainRateKnockedOut = creature.Data.foodDrainRateKnockedOut,
                foodDrainRateTamed = creature.Data.foodDrainRateTamed,

                posX = creature.transform.position.x,
                posY = creature.transform.position.y,
                posZ = creature.transform.position.z,
                rotX = creature.transform.rotation.x,
                rotY = creature.transform.rotation.y,
                rotZ = creature.transform.rotation.z,
                rotW = creature.transform.rotation.w,


                savedAtTime = GameTime.Now,
                despawnDuration = 0f,   // прирученные не деспавнятся

                // Команды прирученного
                isFollowing = creature.GetIsFollowing(),
                isWandering = creature.GetIsWandering(),
                isMating = creature.GetIsMating(),
                tamedBehavior = creature.GetTamedBehavior(),
                followDistance = creature.GetFollowDistance(),


            };

            var inv = creature.Interactable.GetInventory();
            if (inv?.Data != null)
                data.inventoryData = inv.Data.ToSerializable(inv.Data.size);

            return data;
        }

        private void SaveToDisk(TamingSaveData data)
        {
            try
            {
                string path = GetSavePath(data.instanceId);
                string json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(path, json);
                Debug.Log($"[TamingManager.SaveToDisk] сохранено в {path}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[TamingManager] Ошибка сохранения: {e.Message}");
            }
        }

        private string GetSavePath(string instanceId)
            => Path.Combine(_saveDirectory, $"taming_{instanceId}.save");

        /// <summary>
        /// Сохраняет ВСЕ загруженные существа (нокаутнутые + прирученные).
        /// Вызывается при выходе, паузе, потере фокуса.
        /// </summary>
        public void SaveAll()
        {
            if (_loadedCreatures == null || _loadedCreatures.Count == 0) return;

            // Копируем ключи, потому что UpdateSave может изменять словарь
            var keys = new List<string>(_loadedCreatures.Keys);

            foreach (var id in keys)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (!_loadedCreatures.TryGetValue(id, out var go)) continue;
                if (go == null) { _loadedCreatures.Remove(id); continue; }

                var creature = go.GetComponent<Creature>();
                if (creature == null) continue;
                if (creature.IsDead()) continue;

                var data = BuildSaveData(id, creature);
                SaveToDisk(data);
            }

            // Debug.Log($"[TamingManager] SaveAll: {_loadedCreatures.Count} существ сохранено");
        }

        /// <summary>Все загруженные существа указанного владельца.</summary>
        public List<GameObject> GetCreaturesByOwner(string ownerPlayerId)
        {
            var result = new List<GameObject>();
            if (string.IsNullOrEmpty(ownerPlayerId)) return result;

            foreach (var kv in _loadedCreatures)
            {
                if (kv.Value == null) continue;
                var c = kv.Value.GetComponent<Creature>();
                if (c != null && c.ownerPlayerId == ownerPlayerId) result.Add(kv.Value);
            }
            return result;
        }

        /// <summary>Освобождает существ владельца (при удалении персонажа / будущем decay).</summary>
        public void ReleaseAllByOwner(string ownerPlayerId, bool makeWild)
        {
            foreach (var go in GetCreaturesByOwner(ownerPlayerId))
            {
                var c = go.GetComponent<Creature>();
                if (c == null) continue;

                if (makeWild && c.tamed)
                {
                    c.Unclaim();
                }
                else if (makeWild && c.knockedOut)
                {
                    // нокаутнутый: просто снимаем с учёта, он останется лежать ничьим
                    if (!string.IsNullOrEmpty(c.TamingInstanceId))
                        UnregisterCreature(c.TamingInstanceId);
                    c.TamingInstanceId = "";
                    c.ownerPlayerId = "";
                    c.ownerTribeId = "";
                }
                else
                {
                    c.ownerPlayerId = "";
                    UpdateSave(c.TamingInstanceId);
                }
            }
        }

        private void OnApplicationQuit()
        {
            IsQuitting = true;
            SaveAll();
        }

        private void OnApplicationPause(bool pause)
        {
            if (pause) SaveAll();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus) SaveAll();
        }

    }
}