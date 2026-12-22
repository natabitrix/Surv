// Assets/Scripts/InventorySystem/ChestInventory.cs
using System;
using System.Collections;
using System.IO;
using Assets.Scripts.Core;
using Assets.Scripts.Items;
using Assets.Scripts.Player.Profile;
using Newtonsoft.Json;
using UnityEngine;

namespace Assets.Scripts.InventorySystem
{
    public class ChestInventory : MonoBehaviour
    {
        [SerializeField] public string saveKey = "Chest_001"; // дефолтный ID сундука
        [SerializeField] public int size = 12;

        // === LOOTBOX: Статическая конфигурация (если задана, save-файл игнорируется) ===
        [SerializeField] private LootBoxConfig lootBoxConfig;
        public bool IsStaticLootBox => lootBoxConfig != null;

        public InventoryData Data { get; private set; }

        private string _saveDirectory;

        private void Awake()
        {
            // === LOOTBOX: Размер берём из конфига, если он есть ===
            if (lootBoxConfig != null)
                size = Mathf.Max(lootBoxConfig.inventorySize, lootBoxConfig.slots?.Length ?? 0);
            // =====================================================

            Data = new InventoryData(size);

            _saveDirectory = Path.Combine(LocalProfile.SaveDirectory, "Chests");

            if (!Directory.Exists(_saveDirectory))
                Directory.CreateDirectory(_saveDirectory);
        }

        private IEnumerator Start()
        {
            // Для трупов не загружаем данные из отдельного файла.
            // Инвентарь трупа создаётся в момент смерти через Initialize() + AddItemAnywhere().
            if (IsCorpseInventory()) yield break;

            // === LOOTBOX: Статический лутбокс загружается из конфига, не из файла ===
            if (IsStaticLootBox)
            {
                while (GameAssets.Instance == null) yield return null;
                LoadFromConfig();
                yield break;
            }

            // Ждем GameAssets
            while (GameAssets.Instance == null) yield return null;

            Load();
        }

        /// <summary>
        /// метод для создания инвентаря трупа (без загрузки сохранения)
        /// ПРАВКА: Data не пересоздаётся (Clear вместо new) — иначе рвутся подписки
        /// ChestUI.RefreshUI на OnInventoryChanged и открытое окно "замерзает".
        /// </summary>
        public void Initialize(int newSize, string newSaveKey = null)
        {
            // === LOOTBOX: Статические лутбоксы не переинициализируются как трупы ===
            if (IsStaticLootBox)
            {
                Debug.LogWarning($"[ChestInventory.Initialize] Попытка переинициализировать статический лутбокс '{saveKey}'. Игнорируем.", this);
                return;
            }

            size = newSize;
            if (!string.IsNullOrEmpty(newSaveKey))
            {
                saveKey = newSaveKey;
            }

            Debug.Log($"[ChestInventory.Initialize] saveKey: {saveKey}; size: {size}");


            // Пересоздаём Data с новым размером
            if (Data == null)
                Data = new InventoryData(size);   // страховка, если Awake ещё не отработал
            else
                Data.Clear(size);                 // подписки UI сохраняются

            // Сеть: уведомить InventoryNetworkState, что инвентарь готов (только на сервере).
            // InventoryNetworkState.OnInventoryReady сам проверит IsServer.
            if (TryGetComponent<InventoryNetworkState>(out var netState))
                netState.OnInventoryReady();
        }

        private string GetSavePath(string saveKey)
            => Path.Combine(_saveDirectory, $"chest_{saveKey}.save");

        /// <summary>
        /// Сохраняет инвентарь на диск.
        /// Для трупов — не сохраняет (инвентарь создается один раз и удаляется при уничтожении).
        /// </summary>
        public void SaveToDisk()
        {
            DebugDumpState("SaveToDisk start");
            if (NetRole.IsPureClient) return;
            if (IsCorpseInventory()) return;
            if (IsStaticLootBox) return;

            Debug.Log($"[ChestInventory.SaveToDisk]");
            try
            {
                SerializableInventory data = Data.ToSerializable(size);
                string path = GetSavePath(saveKey);
                string json = JsonConvert.SerializeObject(data, Formatting.Indented);
                File.WriteAllText(path, json);
                Debug.Log($"[ChestInventory.SaveToDisk] сохранено в {path}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[ChestInventory] Ошибка сохранения: {e.Message}");
            }
            DebugDumpState("SaveToDisk end");
        }


        /// <summary>
        /// Загружает инвентарь с диска.
        /// Для трупов — не загружает (инвентарь создается в рантайме).
        /// </summary>
        public void Load()
        {

            DebugDumpState("Load start");

            if (IsCorpseInventory()) return;

            // === LOOTBOX: Статические лутбоксы загружаются через LoadFromConfig ===
            if (IsStaticLootBox)
            {
                LoadFromConfig();
                return;
            }

            // На клиенте не загружаем из файла — данные приходят по сети
            if (NetRole.IsPureClient)
            {
                Debug.Log($"[ChestInventory.Load] Пропуск на клиенте для {saveKey}");
                return;
            }

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            string path = GetSavePath(saveKey);

            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var serializable = JsonConvert.DeserializeObject<SerializableInventory>(json);
                Data.FromSerializable(serializable, itemDb);
                Data.NotifyChanged();   // чтобы NetworkList синхронизировался
                Debug.Log($"[ChestInventory.Load] path: {path}");
            }
            else
            {
                Debug.LogWarning($"[ChestInventory.Load] ФАЙЛ НЕ НАЙДЕН: {path}");
            }

            DebugDumpState("Load end");
        }

        // === LOOTBOX: Загрузка из ScriptableObject ===
        // В ChestInventory.cs — замени метод LoadFromConfig на этот:

        /// <summary>
        /// Заполняет инвентарь из статического конфига.
        /// Вызывается вместо Load() для лутбоксов.
        /// </summary>
        public void LoadFromConfig()
        {
            if (lootBoxConfig == null || lootBoxConfig.slots == null) return;

            // Очищаем текущее состояние (сохраняя подписки UI)
            Data.Clear(size);

            int count = Mathf.Min(lootBoxConfig.slots.Length, Data.slots.Count);
            for (int i = 0; i < count; i++)
            {
                var entry = lootBoxConfig.slots[i];
                if (entry == null || entry.item == null) continue;

                float effectiveDurability = entry.GetEffectiveDurability();
                int effectiveCount = Mathf.Max(1, Mathf.Min(entry.count, entry.item.maxStack));

                Data.slots[i].item = entry.item;
                Data.slots[i].count = effectiveCount;
                Data.slots[i].currentDurability = effectiveDurability;
            }

            Data.NotifyChanged();
            Debug.Log($"[ChestInventory.LoadFromConfig] Загружен статический лутбокс '{name}' ({count} записей)", this);
        }

        /// <summary>
        /// Проверяет, принадлежит ли этот инвентарь трупу (или сумке).
        /// Трупы и сумки не сохраняются в отдельные файлы:
        /// их данные хранятся в corpse_{guid}.save.
        /// </summary>
        private bool IsCorpseInventory()
        {
            if (string.IsNullOrEmpty(saveKey)) return false;

            return saveKey.StartsWith("Corpse_") ||
                   saveKey.StartsWith("PlayerCorpse_") ||
                   saveKey.StartsWith("CreatureCorpse_") ||
                   saveKey.StartsWith("TamingCorpse_") ||
                   saveKey.StartsWith("LootBag_");
        }

        public void DebugDumpState(string tag)
        {
            Debug.Log($"[ChestInventory:{tag}] saveKey={saveKey}, size={size}, Data.slots={Data?.slots?.Count}, " +
                      $"nonEmpty={Data?.slots?.FindAll(s => !s.IsEmpty).Count}, " +
                      $"fileExists={File.Exists(GetSavePath(saveKey))}, path={GetSavePath(saveKey)}");
        }

        private void OnDestroy()
        {
            // Статические лутбоксы не сохраняются при уничтожении
            if (!IsStaticLootBox)
            {
                // Раскомментируй если нужно сохранение при уничтожении обычных сундуков
                // SaveToDisk();
            }
        }
    }
}