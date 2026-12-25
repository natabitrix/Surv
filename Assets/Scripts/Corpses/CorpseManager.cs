using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Newtonsoft.Json;
using Assets.Scripts.Creatures;
using Assets.Scripts.Player;
using Assets.Scripts.Items;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using UnityEngine.InputSystem;
using UnityEngine.AI;
using System.Collections;
using Assets.Scripts.UI;
using Assets.Scripts.Creatures.Components;
using Unity.Netcode.Components;
using Assets.Scripts.Player.Profile;
using Unity.Netcode;

namespace Assets.Scripts.Corpses
{
    /// <summary>
    /// Управляет сохранением и загрузкой трупов игроков и существ.
    /// Поддерживает синглплеер и подготовлен к мультиплееру.
    /// </summary>
    public class CorpseManager : MonoBehaviour
    {
        public static CorpseManager Instance { get; private set; }

        // Ссылки на ассеты (берутся из GameAssets в Initialize)
        private GameObject _corpseBodyPrefab;
        private GameObject _lootBagPrefab;

        private CreatureDatabase _creatureDatabase;
        private ItemDatabase _itemDatabase;

        public GameObject CorpseBodyPrefab => _corpseBodyPrefab;
        public GameObject LootBagPrefab => _lootBagPrefab;


        private Dictionary<string, GameObject> _loadedCorpses = new();
        private string _saveDirectory;

        /// <summary>
        /// Вызывается из WorldBootstrap.Awake().
        /// </summary>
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
                Debug.LogError("[CorpseManager] GameAssets.Instance == null!");
                return;
            }

            _corpseBodyPrefab = assets.PlayerCorpsePrefab;
            _creatureDatabase = assets.CreatureDatabase;
            _itemDatabase = assets.ItemDatabase;

            _saveDirectory = Path.Combine(LocalProfile.SaveDirectory, "Corpses");

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);


            // Debug.Log("===ЗАГРУЗКА===: CorpseManager Initialize");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }


        public IEnumerator LoadAllCorpsesAsync()
        {
            if (NetRole.IsPureClient) yield break;

            if (!Directory.Exists(_saveDirectory)) yield break;

            string[] files = Directory.GetFiles(_saveDirectory, "corpse_*.save");
            int loaded = 0;

            // Debug.Log($"[CorpseManager] Найдено трупов: {files.Length}");

            for (int i = 0; i < files.Length; i++)
            {
                var file = files[i];

                // try-catch только для синхронной логики
                try
                {
                    string json = File.ReadAllText(file);
                    var data = JsonConvert.DeserializeObject<CorpseSaveData>(json);

                    if (data == null) continue;

                    float elapsed = GameTime.ElapsedSeconds(data.savedAtTime, GameTime.Now);
                    if (elapsed >= data.despawnDuration)
                    {
                        File.Delete(file);
                        continue;
                    }

                    SpawnCorpseFromData(data);
                    loaded++;
                }
                catch (Exception e)
                {
                    Debug.LogError($"[CorpseManager] Ошибка загрузки трупа из {file}: {e.Message}");
                    continue;
                }

                // yield return СНАРУЖИ try-catch
                if (i % 5 == 0)
                    yield return null;
            }

            // Debug.Log($"[CorpseManager] Загружено трупов: {loaded}");
        }


        // ==========================================
        // === РЕГИСТРАЦИЯ ===
        // ==========================================

        /// <summary>
        /// Регистрирует новый труп и сохраняет его на диск.
        /// </summary>
        /// <param name="corpseGO">GameObject с компонентом Corpse</param>
        /// <param name="ownerPlayerId">ID владельца ("player_001" или "world" для существ)</param>
        /// <param name="corpseType">"PlayerCorpse" или "CreatureCorpse"</param>
        /// <param name="creatureId">ID существа из CreatureDatabase (null для игрока)</param>
        public string RegisterCorpse(
            GameObject corpseGO,
            string ownerPlayerId,
            string creatureId = null)
        {
            var corpse = corpseGO.GetComponent<Corpse>();
            if (corpse == null)
            {
                Debug.LogError("[CorpseManager] GameObject не имеет компонента Corpse!");
                return null;
            }

            string corpseType = string.IsNullOrEmpty(creatureId) ? "PlayerCorpse" : "CreatureCorpse";

            Debug.Log($"RegisterCorpse: {corpseType}");
            string instanceId = Guid.NewGuid().ToString();
            corpse.InstanceId = instanceId;
            corpse.OwnerPlayerId = ownerPlayerId;
            corpse.CorpseId = string.IsNullOrEmpty(creatureId) ? corpseType : creatureId;

            float lifetime = SessionMode.CorpseLifetime;

            // ЗАПОЛНЯЕМ ВСЕ ПОЛЯ
            var saveData = new CorpseSaveData
            {
                instanceId = instanceId,
                ownerPlayerId = ownerPlayerId,
                corpseType = corpseType,
                creatureId = creatureId,

                // Позиция и поворот
                posX = corpseGO.transform.position.x,
                posY = corpseGO.transform.position.y,
                posZ = corpseGO.transform.position.z,
                rotX = corpseGO.transform.rotation.x,
                rotY = corpseGO.transform.rotation.y,
                rotZ = corpseGO.transform.rotation.z,
                rotW = corpseGO.transform.rotation.w,

                // Время
                // creationTimeUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                savedAtTime = GameTime.Now,
                despawnDuration = lifetime,
                isLootBag = false,

                // Инвентарь
                inventorySaveKey = corpse.GetInventory()?.saveKey,

                // Добыча
                harvestHits = corpse.GetHarvestHits(),
                isDepleted = corpse.IsHarvested,
            };

            // СОХРАНЯЕМ ИНВЕНТАРЬ ВНУТРЬ JSON ТРУПА
            var inventory = corpse.GetInventory();
            if (inventory?.Data != null)
            {
                int capacity = corpse.GetInventoryCapacity();
                saveData.inventoryData = inventory.Data.ToSerializable(capacity);
            }
            else
            {
                Debug.LogWarning($"[CorpseManager] У трупа {instanceId} нет инвентаря — inventoryData = null");
            }

            corpse.SaveHarvestData(saveData);
            corpseGO.name = CorpseFileName(saveData);
            SaveToDisk(saveData);

            _loadedCorpses[instanceId] = corpseGO;

            // Debug.Log($"[CorpseManager] Труп зарегистрирован: {instanceId} ({corpseType}, creatureId: {creatureId ?? "none"}, owner: {ownerPlayerId})");
            return instanceId;
        }

        /// <summary>
        /// Убирает труп из in-memory словаря, НЕ трогая файл.
        /// Вызывается из Corpse.OnDestroy (выгрузка сцены, реальное удаление).
        /// </summary>
        public void ForgetCorpse(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            _loadedCorpses.Remove(instanceId);
        }

        /// <summary>
        /// Удаляет труп и с диска, и из памяти.
        /// Вызывать только при harvest/despawn.
        /// </summary>
        public void UnregisterCorpse(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return;
            _loadedCorpses.Remove(instanceId);

            string path = GetSavePath(instanceId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }


        // ==========================================
        // === СОХРАНЕНИЕ НА ДИСК ===
        // ==========================================

        private void SaveToDisk(CorpseSaveData data)
        {
            try
            {
                string path = GetSavePath(data.instanceId);
                string json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(path, json);
                Debug.Log($"[CorpseManager.SaveToDisk] сохранено в {path}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[CorpseManager] Ошибка сохранения трупа {data.instanceId}: {e.Message}");
            }
        }

        private string GetSavePath(string instanceId)
            => Path.Combine(_saveDirectory, $"corpse_{instanceId}.save");

        // TODO for .save files
        private string CorpseFileName(CorpseSaveData data)
        {
            string corpseId = "";
            if (data.creatureId != null) corpseId = data.creatureId;
            else if (data.ownerPlayerId != null) corpseId = data.ownerPlayerId;
            return $"{data.corpseType}_{corpseId.Substring(0, 6)}_{data.instanceId}";
        }


        // ==========================================
        // === ЗАГРУЗКА С ДИСКА ===
        // ==========================================

        private void SpawnCorpseFromData(CorpseSaveData data)
        {
            if (_loadedCorpses.ContainsKey(data.instanceId)) return;

            GameObject prefab = null;

            if (data.corpseType == "PlayerCorpse")
            {
                prefab = _corpseBodyPrefab;  // ← префаб тела
            }
            else if (!string.IsNullOrEmpty(data.creatureId))
            {
                prefab = _creatureDatabase?.GetCreature(data.creatureId)?.prefab;
            }

            if (prefab == null) return;

            Vector3 position = new Vector3(data.posX, data.posY, data.posZ);
            Quaternion rotation = new Quaternion(data.rotX, data.rotY, data.rotZ, data.rotW);

            GameObject corpseGO = Instantiate(prefab, position, rotation);

            corpseGO.name = CorpseFileName(data);

            // Отключаем живые компоненты для существ
            if (data.corpseType == "CreatureCorpse")
            {
                RemoveAliveComponentsFromCreatureCorpse(corpseGO);
            }

            // Устанавливаем слой Corpse для восстановленного трупа,
            // чтобы инфо-панель и другие системы, ищущие живых существ, его игнорировали.
            int corpseLayer = LayerMask.NameToLayer("Corpse");
            if (corpseLayer != -1)
            {
                SetLayerRecursively(corpseGO, corpseLayer);
            }
            else
            {
                Debug.LogWarning("[CorpseManager] Слой 'Corpse' не найден в проекте!");
            }

            var corpse = corpseGO.GetComponentInChildren<Corpse>(true);
            if (corpse == null) return;

            // Настраиваем Corpse
            corpse.enabled = true;
            corpse.InstanceId = data.instanceId;
            corpse.OwnerPlayerId = data.ownerPlayerId;
            corpse.CorpseId = data.corpseType;

            corpse.ActivateRagdoll();
            corpse.StartCoroutine(corpse.StopMovingRagdoll());
            corpse.InitializeCorpse();
            corpse.LoadHarvestData(data);

            // Создаём инвентарь (размер из сохранения)
            corpse.CreateCorpseInventory(
                data.corpseType  // ← "PlayerCorpse" или "CreatureCorpse"
            );
            // Загружаем вещи из сохранения
            corpse.LoadFromCorpseData(data.inventoryData, _itemDatabase);

            // RadialMenu
            if (corpse.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            // Таймер
            // float remainingTime = data.despawnDuration - (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - data.creationTimeUtc);
            float elapsed = GameTime.ElapsedSeconds(data.savedAtTime, GameTime.Now);
            float remainingTime = data.despawnDuration - elapsed;

            corpse.StartDespawnTimer(remainingTime);

            _loadedCorpses[data.instanceId] = corpseGO;

            // === СЕТЕВОЙ СПАВН ===
            // Для сетевого трупа: выставить IsDead = true до Spawn, чтобы клиент
            // получил IsDead == true в OnNetworkSpawn и применил ApplyDeathVisuals.
            if (NetRole.IsMultiplayer && NetRole.IsServer)
            {
                var creature = corpseGO.GetComponent<Creature>();
                var netState = corpseGO.GetComponent<CreatureNetworkState>();
                if (creature != null)
                {
                    creature.SetDead();   // локальный флаг _isDead = true (до Spawn)
                }

                var netObj = corpseGO.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn();   // OnNetworkSpawn → _creature инициализирован, IsServer == true

                    // Теперь NetworkVariable можно писать (NetworkBehaviour привязана)
                    if (netState != null)
                    {
                        netState.InitializeFromCreature();   // IsDead.Value = _creature.IsDead() = true → OnIsDeadChanged → ApplyDeathVisuals (клиент)
                    }
                }
                else
                {
                    Debug.LogWarning($"[CorpseManager] На префабе '{corpseGO}' нет NetworkObject — тело не будет реплицироваться.");
                }
            }

        }

        /// <summary>
        /// Переключает слой объекта и всех его детей.
        /// </summary>
        private void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        public void RemoveAliveComponentsFromCreatureCorpse(GameObject corpseGO)
        {
            // можем обращаться к полям и методам Creature
            if (corpseGO.TryGetComponent<Creature>(out var creature))
            {
                creature.enabled = false;
                creature.Health = 0f; // для HealthMaterialBlender
                creature.SetDead(); // для CreatureNetworkState 
            }

            if (corpseGO.TryGetComponent<CreatureCombat>(out var cc)) Destroy(cc);
            // CreatureDeath НЕ уничтожаем — он больше не тикает (Update выходит по !IsAlive()),
            // но нужен для ApplyDeathVisuals на клиенте и для серверных подписчиков OnDeath.
            // if (corpseGO.TryGetComponent<CreatureDeath>(out var cd)) Destroy(cd);
            if (corpseGO.TryGetComponent<CreatureKnockout>(out var ck)) Destroy(ck);
            if (corpseGO.TryGetComponent<CreatureTaming>(out var ct)) Destroy(ct);
            if (corpseGO.TryGetComponent<CreatureCommands>(out var ccs)) Destroy(ccs);
            if (corpseGO.TryGetComponent<CreatureAudio>(out var ca)) Destroy(ca);
            if (corpseGO.TryGetComponent<CreatureWildAI>(out var cwai)) Destroy(cwai);
            if (corpseGO.TryGetComponent<CreatureTamedAI>(out var ctai)) Destroy(ctai);
            if (corpseGO.TryGetComponent<CreatureRiding>(out var cr)) Destroy(cr);
            if (corpseGO.TryGetComponent<CreatureInteractable>(out var ci)) Destroy(ci);
            if (corpseGO.TryGetComponent<CreatureTargeting>(out var cta)) Destroy(cta);
            if (corpseGO.TryGetComponent<NetworkAnimator>(out var na)) Destroy(na);
            if (corpseGO.TryGetComponent<CreatureRidingNetworkState>(out var ns)) Destroy(ns);
            if (corpseGO.TryGetComponent<NavMeshAgent>(out var agent)) Destroy(agent);

            // if (corpseGO.TryGetComponent<Animator>(out var anim)) anim.enabled = false;
            if (corpseGO.TryGetComponent<Animator>(out var anim)) Destroy(anim);

        }

        // ==========================================
        // === МУЛЬТИПЛЕЕР (задел) ===
        // ==========================================

        /// <summary>
        /// Возвращает все трупы, принадлежащие игроку.
        /// </summary>
        public List<GameObject> GetCorpsesByOwner(string ownerPlayerId)
        {
            var result = new List<GameObject>();
            foreach (var kvp in _loadedCorpses)
            {
                var corpse = kvp.Value?.GetComponent<Corpse>();
                if (corpse != null && corpse.OwnerPlayerId == ownerPlayerId)
                {
                    result.Add(kvp.Value);
                }
            }
            return result;
        }

        /// <summary>
        /// Возвращает все трупы указанного типа существа.
        /// </summary>
        public List<GameObject> GetCorpsesByCreatureId(string creatureId)
        {
            var result = new List<GameObject>();
            foreach (var kvp in _loadedCorpses)
            {
                var corpse = kvp.Value?.GetComponent<Corpse>();
                if (corpse != null && corpse.CorpseId == creatureId)
                {
                    result.Add(kvp.Value);
                }
            }
            return result;
        }

    }
}