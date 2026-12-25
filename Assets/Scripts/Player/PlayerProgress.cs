using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Crafting;
using Assets.Scripts.UI;
using Newtonsoft.Json;
using Assets.Scripts.Player;
using Assets.Scripts.Items;
using System.Collections;
using UnityEngine.SceneManagement;
using Assets.Scripts.UI.Notifications;
using System;
using Assets.Scripts.Core;
using Assets.Scripts.Player.Profile;
using Unity.Netcode;

namespace Assets.Scripts.Player
{
    public enum StatType
    {
        Health,
        Stamina,
        Oxygen,
        Food,
        Water,
        Weight,
        MeleeDamage,
        MovementSpeed,
        CraftingSpeed,
        Fortitude,
        Torpor,
        XP
    }

    public class PlayerProgress : MonoBehaviour
    {
        [SerializeField] private int _level = 1;
        [SerializeField] private float _experience = 0;
        [SerializeField] private int _engramPoints = 0;

        // ДОБАВЛЕНО (Шаг 3.1): per-player id + реестр прогрессов
        [SerializeField] private string _playerId = "player_001";
        public string PlayerId => _playerId;

        private static readonly Dictionary<string, PlayerProgress> _progressByPlayerId = new();

        /// <summary>
        /// Возвращает прогресс игрока по playerId. null — если не зарегистрирован.
        /// </summary>
        public static PlayerProgress GetPlayerProgress(string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return null;
            return _progressByPlayerId.TryGetValue(playerId, out var p) ? p : null;
        }

        // Статы: сколько раз улучшали каждый параметр
        private Dictionary<StatType, int> _statLevels = new();

        public int Level => _level;
        public float Experience => _experience;
        public int EngramPoints => _engramPoints;

        // Данные систем
        [NonSerialized] public InventoryData hotbarInventoryData; // 10 слотов
        [NonSerialized] public InventoryData mainInventoryData;   // 100 слотов
        [NonSerialized] public EngramData engramData;

        private Dictionary<string, int> hotbarSlotMap = new();

        // Начальный набор выдаваемых предметов новому игроку
        public BeginnerItems[] beginnerItems;
        public bool GiveBeginnerItemsToPlayer = false;

        private PlayerController _playerController;
        private InventoryManager _inventoryManager;

        // Публичные свойства для доступа
        public PlayerController playerController => _playerController;
        public InventoryManager inventoryManager => _inventoryManager;

        public Action OnProgressChanged; // Событие обновления
        public Action OnPlayerLoaded; // Событие после полной загрузки

        private PlayerSaveData _loadedSaveData;
        private bool _isNewPlayer = false;

        // ДОБАВЛЕНО (Пункт 7): защита от повторного вызова AllocateStatPoint в одном кадре
        private float _lastAllocateTime = -1f;
        private const float AllocateCooldown = 0.2f;

        public int StatPointsAvailable
        {
            get
            {
                if (_levelTable == null) return 0;
                float totalXP = _experience;
                int potentialLevel = 1;
                for (int i = 0; i < _levelTable.levels.Length; i++)
                {
                    if (totalXP >= _levelTable.levels[i].xpToNext)
                    {
                        totalXP -= _levelTable.levels[i].xpToNext;
                        potentialLevel++;
                    }
                    else
                        break;
                }
                return potentialLevel - _level;
            }
        }


        /// <summary>True, если это новый игрок без сейва.</summary>
        public bool IsNewPlayer => _isNewPlayer;

        /// <summary>
        /// True, если playerId подтверждён и данные загружены (или создан новый персонаж).
        /// False у чужих болванчиков — они прогресс не грузят вообще.
        /// </summary>
        public bool IsIdentityReady => _identityReady;
        private bool _isDummy = false;          // чужой болванчик: сейвы не читаем и не пишем
        public bool IsDummy => _isDummy;

        private string GetSaveFileName() => $"Player_{_playerId}.save";

        public const int INVENTORY_SIZE = 100;
        public const float RATE = 0.1f;
        private static LevelTableData _levelTable;
        private Vector3 _lastKnownPlayerPosition;
        private Quaternion _lastKnownPlayerRotation;
        private bool _hasLastKnownPosition = false;
        private bool _identityReady = false;   // персонаж подтверждён, можно грузить/писать
        private bool _pendingFirstSave = false;   // новый игрок: сохранить после готовности компонентов

        public IReadOnlyDictionary<string, int> HotbarSlotMap => hotbarSlotMap;

        /// <summary>
        /// Только подготовка справочников и контейнеров статов.
        /// Загрузка сейва и регистрация в реестре — исключительно через PlayerInitializer.
        /// </summary>
        private void Awake()
        {
            StatConfigManager.Initialize();
            InitializeLevelTable();
            InitializeStats();
        }

        private void LateUpdate()
        {
            // Кэшируем позицию каждый кадр, пока PlayerController существует
            if (_playerController != null)
            {
                _lastKnownPlayerPosition = _playerController.transform.position;
                _lastKnownPlayerRotation = _playerController.transform.rotation;
                _hasLastKnownPosition = true;
            }
        }

        /// <summary>
        /// Шаг 1 оркестратора: назначает идентичность персонажа.
        /// Для владельца регистрирует прогресс в глобальном реестре.
        /// Для болванчика (isDummy=true) — только временный ID, без реестра и без файлов.
        /// Данные НЕ загружает.
        /// </summary>
        public void AssignIdentity(string playerId, bool isDummy = false)
        {
            if (string.IsNullOrEmpty(playerId))
            {
                Debug.LogError("[PlayerProgress] AssignIdentity: пустой playerId!", this);
                return;
            }

            if (_identityReady && _playerId == playerId) return;

            if (_progressByPlayerId.TryGetValue(_playerId, out var old) && old == this)
                _progressByPlayerId.Remove(_playerId);

            _playerId = playerId;
            _isDummy = isDummy;
            _identityReady = true;
            _isNewPlayer = false;
            _loadedSaveData = null;

            if (!_isDummy) RegisterInRegistry();

            // Синхронизируем идентичность контроллера и статик LocalPlayer.
            var pc = GetComponent<PlayerController>();
            if (pc != null) pc.SetPlayerId(playerId, !_isDummy);
        }

        private void RegisterInRegistry()
        {
            if (_progressByPlayerId.ContainsKey(_playerId))
            {
                Debug.LogError($"[PlayerProgress] Дубликат playerId '{_playerId}'!");
                return;
            }
            _progressByPlayerId[_playerId] = this;
        }

        /// <summary>
        /// Шаг 2 оркестратора: читает сейв с диска или создаёт нового персонажа.
        /// Заполняет контейнеры инвентаря/энграмм и статы прогресса.
        /// НЕ применяет позицию/экипировку и НЕ трогает PlayerSurvivalSystem.
        /// </summary>
        public void LoadData()
        {
            if (!_identityReady || _isDummy) return;

            // === ШАГ 1: контейнеры создаются ОДИН РАЗ, дальше — только очистка ===
            if (hotbarInventoryData == null) hotbarInventoryData = new InventoryData(10);
            else hotbarInventoryData.Clear(10);

            // Debug.Log($"[PlayerProgress.LoadData 1] mainInventoryData.slots.Count={mainInventoryData?.slots?.Count}, hotbarInventoryData.slots.Count={hotbarInventoryData?.slots?.Count}");

            if (mainInventoryData == null) mainInventoryData = new InventoryData(INVENTORY_SIZE);
            else mainInventoryData.Clear(INVENTORY_SIZE);

            if (engramData == null)
            {
                engramData = new EngramData();
                engramData.InitializeFromDatabase(GameAssets.Instance?.RecipeDatabase);
            }
            else
            {
                engramData.Reset();
            }

            string path = Path.Combine(LocalProfile.SaveDirectory, GetSaveFileName());

            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var saveData = JsonConvert.DeserializeObject<PlayerSaveData>(json);
                _loadedSaveData = saveData;

                _level = saveData.level;
                _experience = saveData.experience;
                _engramPoints = saveData.engramPoints;
                _statLevels = saveData.statLevels ?? new Dictionary<StatType, int>();
                InitializeStats();

                var itemDb = GameAssets.Instance?.ItemDatabase;
                var recipeDb = GameAssets.Instance?.RecipeDatabase;

                // ДОБАВЛЕНО (фикс): защита от itemDb/recipeDb == null (GameAssets не готов в Awake болванчика)
                if (itemDb != null)
                {
                    hotbarInventoryData.FromSerializable(saveData.hotbar, itemDb.ItemLookup);
                    mainInventoryData.FromSerializable(saveData.mainInventory, itemDb.ItemLookup);
                }
                else
                {
                    Debug.LogWarning("[PlayerProgress] itemDb == null — инвентарь не загружен (GameAssets не готов).");
                }

                hotbarSlotMap = saveData.hotbarSlotMap ?? new Dictionary<string, int>();

                engramData.FromSerializable(saveData.engrams, recipeDb);

                UpdateEngramAvailability();

                // Debug.Log($"[PlayerProgress.LoadData 2] mainInventoryData.slots.Count={mainInventoryData?.slots?.Count}, hotbarInventoryData.slots.Count={hotbarInventoryData?.slots?.Count}");

            }
            else
            {
                _isNewPlayer = true;
                hotbarSlotMap = new Dictionary<string, int>();

                // СБРОС к дефолту — иначе унаследуем данные от предыдущего LoadData()
                _level = 1;
                _experience = 0f;
                _engramPoints = 0;
                _statLevels = new Dictionary<StatType, int>();

                InitializeStats();
                _engramPoints = 0;
                UpdateEngramAvailability();

                GiveBeginnerItems();

                _pendingFirstSave = true;   // позиции/инвентаря ещё нет — сохраним позже

            }

            // Debug.Log($"[PlayerProgress.LoadData 3] mainInventoryData.slots.Count={mainInventoryData?.slots?.Count}, hotbarInventoryData.slots.Count={hotbarInventoryData?.slots?.Count}");

            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.All);

            // Debug.Log($"[PlayerProgress.LoadData 4] mainInventoryData.slots.Count={mainInventoryData?.slots?.Count}, hotbarInventoryData.slots.Count={hotbarInventoryData?.slots?.Count}");

        }

        /// <summary>
        /// Отложенный первый сейв нового персонажа.
        /// Вызывается оркестратором после шага 5, когда позиция, экипировка и статы уже применены.
        /// Повторные вызовы безопасны.
        /// </summary>
        public void FlushFirstSave()
        {
            if (!_pendingFirstSave) return;
            if (!_identityReady || _isDummy) return;
            if (_playerController == null || _inventoryManager == null) return;

            _pendingFirstSave = false;
            Save("PlayerProgress.FirstSave");
        }

        /// <summary>
        /// Шаг 4 оркестратора: применяет позицию/поворот, восстанавливает экипировку
        /// и конфигурирует статы выживания. Здесь же survival.MarkReady() —
        /// с этого момента Update() выживания получает право обрабатывать смерть.
        /// В конце публикует OnPlayerLoaded и уведомление уровня.
        /// </summary>
        public void ApplyVisualsAndStats()
        {
            if (!_identityReady || _isDummy) return;

            if (_playerController == null)
            {
                Debug.LogError("[PlayerProgress] ApplyVisualsAndStats: _playerController null!", this);
                return;
            }

            if (_isNewPlayer)
            {
                var spawnPos = SpawnPointRegistry.GetNewPlayerSpawnPoint();
                Debug.Log($"[PlayerProgress] Новый игрок — спавн в {spawnPos}");
                _playerController.transform.position = spawnPos;
            }
            else if (_loadedSaveData != null)
            {
                _playerController.transform.position = new Vector3(
                    _loadedSaveData.playerPositionX,
                    _loadedSaveData.playerPositionY,
                    _loadedSaveData.playerPositionZ);

                _playerController.transform.rotation = Quaternion.Euler(
                    _loadedSaveData.playerRotationX,
                    _loadedSaveData.playerRotationY,
                    _loadedSaveData.playerRotationZ);
            }
            else
            {
                Debug.LogError("[PlayerProgress] ApplyVisualsAndStats: _loadedSaveData is null!", this);
            }

            if (_inventoryManager != null && _loadedSaveData != null)
                _inventoryManager.EquipSavedEquippedItem(_loadedSaveData);

            // Статы выживания: Configure + разрешение обработки смерти.
            var survival = _playerController.GetComponent<PlayerSurvivalSystem>();
            if (survival != null)
            {
                survival.Configure(_loadedSaveData);
                survival.MarkReady();
            }
            else
            {
                Debug.LogError("[PlayerProgress] ApplyVisualsAndStats: PlayerSurvivalSystem не найден!", this);
            }

            // === Повторная инициализация энграмм ===
            // Если RecipeDatabase был недоступен в LoadData() (шаг 2), слоты остались пустыми.
            // На шаге 4 GameAssets гарантированно готов — доинициализируем.
            if (engramData != null && engramData.slots != null && engramData.slots.Count == 0)
            {
                var recipeDb = GameAssets.Instance?.RecipeDatabase;
                if (recipeDb != null)
                {
                    engramData.InitializeFromDatabase(recipeDb);
                    UpdateEngramAvailability();
                    InventoryEventsHub.Instance?.Notify(InventoryChangeKind.Engrams);
                }
            }

            ShowLevelUpNote(playSound: false);
            OnPlayerLoaded?.Invoke();
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.All);
        }

        public void ReloadFromFile()
        {
            // Debug.Log("[PlayerProgress] ReloadFromFile вызван");
            _isNewPlayer = false;
            _loadedSaveData = null;
            LoadData();
            ApplyVisualsAndStats();   // позиция, экипировка, Configure + MarkReady
            OnPlayerLoaded?.Invoke();
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.All);
        }

        /// <summary>
        /// Возвращает последние загруженные данные сохранения.
        /// Используется PlayerSurvivalSystem для восстановления статов после загрузки GameWorld.
        /// </summary>
        public PlayerSaveData GetLoadedSaveData() => _loadedSaveData;

        /// <summary>
        /// Шаг 3 оркестратора: привязка контроллера и инвентаря к прогрессу.
        /// Только сохранение ссылок — никаких ApplyData/Save/Equip.
        /// </summary>
        public void BindSystems(PlayerController controller, InventoryManager inventory)
        {
            _playerController = controller;
            _inventoryManager = inventory;
        }

        public static void InitializeLevelTable()
        {
            if (_levelTable != null) return;
            TextAsset json = Resources.Load<TextAsset>("LevelTable");
            if (json == null)
            {
                Debug.LogError("LevelTable.json не найден в Resources!");
                return;
            }
            _levelTable = JsonUtility.FromJson<LevelTableData>(json.text);
        }

        private LevelEntry GetLevelEntry(int level)
        {
            if (level < 1 || level > _levelTable.levels.Length)
                return new LevelEntry { xpToNext = 0, engramPoints = 0 };
            return _levelTable.levels[level - 1];
        }

        public int GetEngramPointsForLevel(int level)
        {
            return GetLevelEntry(level).engramPoints;
        }

        public float GetTotalXPForLevel(int level)
        {
            if (_levelTable == null || _levelTable.levels == null)
            {
                Debug.LogWarning("[PlayerProgress] LevelTable еще не загружена!");
                return 0;
            }

            if (level <= 1) return 0;
            float total = 0;
            for (int i = 0; i < level - 1 && i < _levelTable.levels.Length; i++)
            {
                total += _levelTable.levels[i].xpToNext;
            }
            return total;
        }

        public float GetRates()
        {
            return RATE;
        }

        /// <summary>
        /// Множитель скорости движения от стата MovementSpeed.
        /// Каждое очко = +10% (RATE). lvl=0 → 1.0 (100%), lvl=10 → 2.0 (200%).
        /// </summary>
        public float GetMovementSpeedMultiplier()
        {
            int lvl = GetStatLevel(StatType.MovementSpeed);
            return 1f + lvl * RATE;
        }

        public void ShowLevelUpNote(bool playSound = true)
        {
            if (NotificationManager.Instance == null)
            {
                // Debug.LogWarning("[PlayerProgress] NotificationManager не найден. Уведомление пропущено.");
                return;
            }

            if (StatPointsAvailable > 0)
            {
                NotificationManager.Instance.ShowTopNote(
                    NotificationType.LevelUp,
                    "Доступно повышение уровня! Откройте свой инвентарь.",
                    playSound: playSound
                );
            }
            else
            {
                NotificationManager.Instance.HideTopNote();
            }
        }

        private void GiveBeginnerItems()
        {
            foreach (var addedItem in beginnerItems)
            {
                if (addedItem.item != null)
                {
                    // Debug.Log("addedItem.item: " + addedItem.item.itemName);
                    mainInventoryData.AddItemAnywhere(addedItem.item, addedItem.amount);
                }
            }
        }

        private void InitializeStats()
        {
            foreach (StatType stat in System.Enum.GetValues(typeof(StatType)))
            {
                if (!_statLevels.ContainsKey(stat)) _statLevels[stat] = 0;
            }
        }

        public int GetStatLevel(StatType stat)
        {
            return _statLevels.TryGetValue(stat, out int level) ? level : 0;
        }

        public void AddExperience(int amount)
        {
            if (amount <= 0) return;

            int levelBefore = _level + StatPointsAvailable;   // потенциальный уровень до
            _experience += amount;
            int levelAfter = _level + StatPointsAvailable;    // потенциальный уровень после

            Save("PlayerProgress.AddExperience");

            if (levelAfter > levelBefore)
                ShowLevelUpNote(playSound: true);   // реальное повышение — со звуком
            else
                ShowLevelUpNote(playSound: false);  // просто обновить ноту без звука

            OnProgressChanged?.Invoke();

            // ДОБАВЛЕНО (Шаг 3.3b): если потенциальный уровень вырос — пересчитать доступность
            if (levelAfter > levelBefore)
                UpdateEngramAvailability();

            // уведомить хаб об изменении статов
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.Stats);
        }

        public float GetBaseValue(StatType statType)
        {
            var config = StatConfigManager.Get(statType);
            return config.baseValue;
        }

        public float GetMaxValue(StatType statType)
        {
            var config = StatConfigManager.Get(statType);
            return GetMaxValue(statType, config.baseValue, config.affectsMaxValue);
        }

        public float GetMaxValue(StatType statType, float baseValue, bool affectsMaxValue)
        {
            if (!affectsMaxValue) return baseValue;

            int level = GetStatLevel(statType);
            float rate = RATE;
            float maxValue = 0f;
            if (statType == StatType.Fortitude)
            {
                maxValue = level;
            }
            else
            {
                maxValue = baseValue * (1f + level * rate);
            }
            return maxValue;
        }

        public bool AllocateStatPoint(StatType stat)
        {
            // ИЗМЕНЕНО (Пункт 7): cooldown 0.2 сек — защита от двойного клика
            if (Time.unscaledTime - _lastAllocateTime < AllocateCooldown) return false;
            _lastAllocateTime = Time.unscaledTime;

            if (StatPointsAvailable <= 0) return false;

            _level++;
            _statLevels[stat]++;
            _engramPoints += GetEngramPointsForLevel(_level - 1);

            Save("PlayerProgress.AllocateStatPoint");

            NotificationManager.Instance.ShowTopNote(
                NotificationType.LevelUp,
                $"Улучшен {stat}. Новый уровень: {_level}, Энграмм: {_engramPoints}",
                true,
                10f,
                playSound: false
            );

            OnProgressChanged?.Invoke();

            UpdateEngramAvailability();

            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.Stats);
            return true;
        }

        public bool TrySpendEngramPoints(Recipe recipe)
        {
            // ИЗМЕНЕНО (Пункт 6): cost берётся из recipe, не передаётся снаружи
            if (recipe == null) return false;

            int cost = recipe.engramPointsCost;
            if (cost < 0) return false;

            if (_engramPoints >= cost)
            {
                _engramPoints -= cost;
                OnProgressChanged?.Invoke();
                UpdateEngramAvailability();
                return true;
            }
            return false;
        }

        private void UpdateEngramAvailability()
        {
            if (engramData?.slots == null) return;
            foreach (var slot in engramData.slots)
            {
                if (slot.recipe != null)
                {
                    slot.isAvailableByLevel = Level >= slot.recipe.requiredLevel;
                    slot.isAvailableByPoints = EngramPoints >= slot.recipe.engramPointsCost;
                }
            }
            engramData.NotifyChanged();
            // доступность энграмм изменилась (уровень вырос)
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.Engrams);
        }

        // Возвращает количество реально добавленных предметов (0..amount)
        public int AddItemToPlayerInventory(Item item, int amount = 1, float durability = -2f)
        {
            if (item == null || amount <= 0) return 0;

            float finalDurability = (durability == -2f) ? (item.hasDurability ? item.maxDurability : -1f) : durability;
            int remaining = amount;
            bool addedToHotbar = false;
            bool addedToMain = false;

            if (hotbarSlotMap.TryGetValue(item.Id, out int hotbarSlotIndex) &&
                hotbarSlotIndex >= 0 && hotbarSlotIndex < hotbarInventoryData.slots.Count)
            {
                var slot = hotbarInventoryData.slots[hotbarSlotIndex];
                if (slot.IsEmpty || (slot.item == item && slot.count < item.maxStack))
                {
                    int space = item.maxStack - slot.count;
                    int add = Mathf.Min(space, remaining);
                    if (add > 0)
                    {
                        if (slot.IsEmpty)
                        {
                            slot.item = item;
                            slot.count = add;
                            slot.currentDurability = finalDurability;
                        }
                        else
                        {
                            slot.count += add;
                        }
                        remaining -= add;
                        addedToHotbar = true;               // ДОБАВЛЕНО (Шаг 2.2): флаг
                        hotbarInventoryData.NotifyChanged();
                    }
                }
            }

            if (remaining > 0)
            {
                int addedToMainCount = mainInventoryData.AddItemAnywhere(item, remaining, finalDurability);
                remaining -= addedToMainCount;
                if (addedToMainCount > 0) addedToMain = true;   // ДОБАВЛЕНО (Шаг 2.2): флаг
            }

            int actuallyAdded = amount - remaining;
            if (actuallyAdded > 0)
            {
                OnProgressChanged?.Invoke();
                // ДОБАВЛЕНО (Шаг 2.2): уведомить хаб, куда именно добавилось
                if (addedToMain) InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);
                if (addedToHotbar) InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
            }
            else
            {
                Debug.LogWarning($"[AddItem] Не удалось добавить {item.itemName} x{amount} — инвентарь полон");
            }

            // Debug.Log($"[AddItemToPlayerInventory] item={item.itemName}, count={amount}, mainSlots={mainInventoryData?.slots?.Count}, hotbarSlots={hotbarInventoryData?.slots?.Count}");

            return actuallyAdded;
        }

        public void MarkItemAsHotbarPreferred(Item item, int slotIndex)
        {
            // === СЕТЕВОЙ ПУТЬ: RPC вместо локального Save ===
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                // Оптимистично: применяем локально
                if (slotIndex >= 0 && slotIndex < 10 && item != null)
                    hotbarSlotMap[item.Id] = slotIndex;
                else if (item != null)
                    hotbarSlotMap.Remove(item.Id);

                // Шлём RPC
                var invNetState = GetComponent<PlayerInventoryNetworkState>();
                if (invNetState != null && invNetState.IsSpawned && item != null)
                {
                    invNetState.RequestSetHotbarPreferenceServerRpc(
                        item.Id, slotIndex, remove: slotIndex < 0 || slotIndex >= 10);
                    // === СОХРАНЯЕМ ЛОКАЛЬНО ===
                    Save("PlayerProgress.MarkItemAsHotbarPreferred.Network");
                }

                InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
                return;
            }

            // === СИНГЛПЛЕЕР / ХОСТ: старая логика ===
            if (slotIndex >= 0 && item != null)
            {
                if (slotIndex < 10)
                    hotbarSlotMap[item.Id] = slotIndex;
                else
                    hotbarSlotMap.Remove(item.Id);
                Save("PlayerProgress.MarkItemAsHotbarPreferred");
            }
        }

        public void UnmarkItemAsHotbarPreferred(Item item)
        {
            // === СЕТЕВОЙ ПУТЬ ===
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                if (item != null) hotbarSlotMap.Remove(item.Id);

                var invNetState = GetComponent<PlayerInventoryNetworkState>();
                if (invNetState != null && invNetState.IsSpawned && item != null)
                {
                    invNetState.RequestSetHotbarPreferenceServerRpc(item.Id, -1, remove: true);
                    // === СОХРАНЯЕМ ЛОКАЛЬНО ===
                    Save("PlayerProgress.UnmarkItemAsHotbarPreferred.Network");
                }

                InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
                return;
            }

            // === СИНГЛПЛЕЕР / ХОСТ ===
            if (item != null) hotbarSlotMap.Remove(item.Id);
            Save("PlayerProgress.UnmarkItemAsHotbarPreferred");
        }

        /// <summary>
        /// Тихая замена всей карты предпочтений хотбара (из сети).
        /// НЕ вызывает Save() и НЕ отправляет RPC — только локальная запись + уведомление UI.
        /// </summary>
        internal void ApplyHotbarSlotMapSilent(Dictionary<string, int> map)
        {
            hotbarSlotMap = map ?? new Dictionary<string, int>();
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
        }

        public void UnregisterPlayerController()
        {
            _playerController = null;
        }



        public void Save(string noteFrom = "")
        {
            if (!_identityReady || _isDummy) return;

            // === СЕТЕВОЙ GUARD: чужие болванчики не пишут на диск ===
            // Болванчик (isDummy=true) никогда не должен сохранять — у него нет своего файла.
            // Это уже проверено выше (_isDummy), но оставляем для ясности.

            // Клиент в мультиплеере (не хост) НЕ пишет инвентарь на диск ТОЛЬКО если
            // мы на выделенном сервере. В хост-режиме клиент — отдельный процесс,
            // у него свой SaveDirectory и свой файл — он ДОЛЖЕН писать.
            // Guard нужен только для dedicated server, когда клиент подключается к удалённому серверу.
            // Пока dedicated нет — убираем блокировку полностью.
            // TODO: Для dedicated сервера вернуть guard:
            // if (SessionMode.IsDedicatedClient) return;

            var saveData = new PlayerSaveData
            {
                level = _level,
                experience = _experience,
                engramPoints = _engramPoints,
                statLevels = new Dictionary<StatType, int>(_statLevels),
                hotbar = hotbarInventoryData.ToSerializable(10),
                mainInventory = mainInventoryData.ToSerializable(INVENTORY_SIZE),
                hotbarSlotMap = new Dictionary<string, int>(hotbarSlotMap),
                engrams = engramData.ToSerializable(),

                isDead = _loadedSaveData?.isDead ?? false,
                killerId = _loadedSaveData?.killerId ?? "",

                deathPositionX = _loadedSaveData?.deathPositionX ?? 0f,
                deathPositionY = _loadedSaveData?.deathPositionY ?? 0f,
                deathPositionZ = _loadedSaveData?.deathPositionZ ?? 0f,

            };

            // === ИСПРАВЛЕНИЕ: проверяем _playerController ===
            if (_playerController != null)
            {
                saveData.playerPositionX = _playerController.transform.position.x;
                saveData.playerPositionY = _playerController.transform.position.y;
                saveData.playerPositionZ = _playerController.transform.position.z;

                var euler = _playerController.transform.rotation.eulerAngles;
                saveData.playerRotationX = euler.x;
                saveData.playerRotationY = euler.y;
                saveData.playerRotationZ = euler.z;

                // Debug.Log($"[PlayerProgress] Save: позиция из живого контроллера: {_playerController.transform.position}");
            }
            else if (_hasLastKnownPosition)
            {
                saveData.playerPositionX = _lastKnownPlayerPosition.x;
                saveData.playerPositionY = _lastKnownPlayerPosition.y;
                saveData.playerPositionZ = _lastKnownPlayerPosition.z;

                var euler = _lastKnownPlayerRotation.eulerAngles;
                saveData.playerRotationX = euler.x;
                saveData.playerRotationY = euler.y;
                saveData.playerRotationZ = euler.z;

                // Debug.LogWarning($"[PlayerProgress] Save: _playerController null, используем кэш: {_lastKnownPlayerPosition}");
            }
            else
            {
                Debug.LogWarning("[PlayerProgress] Save: позиция недоступна! Используется дефолтная.");
                // Оставляем дефолтные значения из PlayerSaveData
                var fallback = SpawnPointRegistry.GetNewPlayerSpawnPoint();
                saveData.playerPositionX = fallback.x;
                saveData.playerPositionY = fallback.y;
                saveData.playerPositionZ = fallback.z;

            }

            // сохранение состояния выживания
            // ИЗМЕНЕНО (Шаг 3.2): берём свой _playerController, а не LocalPlayer
            var pc = _playerController;
            if (pc != null)
            {
                var survival = pc.GetComponent<PlayerSurvivalSystem>();
                if (survival != null)
                    survival.SaveTo(saveData);
            }

            // сохранение экипированного предмета
            if (inventoryManager != null)
            {
                inventoryManager.SaveEquippedItem(saveData);
            }
            else
            {
                Debug.LogWarning("[PlayerProgress.Save] inventoryManager is null!");
            }

            string json = JsonConvert.SerializeObject(saveData, Formatting.Indented);

            string path = Path.Combine(LocalProfile.SaveDirectory, GetSaveFileName());

            File.WriteAllText(path, json);

            // Debug.Log($"[PlayerProgress.Save] Сохранено из [{noteFrom}] в {path}");

        }

        private void OnDestroy()
        {
            // снять с реестра
            if (!string.IsNullOrEmpty(_playerId) && _progressByPlayerId.TryGetValue(_playerId, out var p) && p == this)
                _progressByPlayerId.Remove(_playerId);
        }


        /// <summary>
        /// Помечает персонажа как мёртвого во внутреннем состоянии.
        /// Данные запишутся на диск при ближайшем Save().
        /// </summary>
        public void MarkAsDead(string killerId, Vector3 deathPos)
        {
            if (!_identityReady || _isDummy) return;

            // Обновляем loadedSaveData, чтобы следующий Save() подхватил изменения
            if (_loadedSaveData == null)
                _loadedSaveData = new PlayerSaveData();

            _loadedSaveData.isDead = true;
            _loadedSaveData.killerId = killerId ?? "";
            _loadedSaveData.deathPositionX = deathPos.x;
            _loadedSaveData.deathPositionY = deathPos.y;
            _loadedSaveData.deathPositionZ = deathPos.z;
        }

        /// <summary>
        /// Снимает статус смерти во внутреннем состоянии.
        /// Данные запишутся на диск при ближайшем Save().
        /// </summary>
        public void MarkAsAlive()
        {
            if (!_identityReady || _isDummy) return;

            if (_loadedSaveData == null)
                _loadedSaveData = new PlayerSaveData();

            _loadedSaveData.isDead = false;
            _loadedSaveData.killerId = "";
            _loadedSaveData.deathPositionX = 0f;
            _loadedSaveData.deathPositionY = 0f;
            _loadedSaveData.deathPositionZ = 0f;
        }

    }

    // [System.Serializable]
    public class PlayerSaveData
    {
        public int level = 1;
        public float experience = 0f;
        public int engramPoints = 0;
        public Dictionary<StatType, int> statLevels = new();
        public Dictionary<string, int> hotbarSlotMap = new();
        public SerializableInventory hotbar;         // 10 слотов
        public SerializableInventory mainInventory;  // 100 слотов
        public SerializableEngramData engrams = new();
        public Dictionary<StatType, float> survivalStats = new();

        // Для позиции
        public float playerPositionX = 0f;
        public float playerPositionY = 0f;
        public float playerPositionZ = 0f;

        public float playerRotationX = 0f;
        public float playerRotationY = 0f;
        public float playerRotationZ = 0f;

        public int equippedSlotIndex = -1;
        public SlotOwner equippedSlotOwner = SlotOwner.Hotbar;

        [Header("Death State")]
        public bool isDead = false;           // Флаг: был ли сохранён мёртвым
        public string killerId = "";          // GUID или имя убийцы (пусто = природа/баг)

        public float deathPositionX = 0f;
        public float deathPositionY = 0f;
        public float deathPositionZ = 0f;

        public long deathTimestampUtc;        // Время смерти (Unix time)

        // Опционально: ссылка на ID трупа, если он ещё существует в мире
        public string corpseInstanceId = "";

    }

    [System.Serializable]
    public class BeginnerItems
    {
        public Item item;
        public int amount;
    }
}