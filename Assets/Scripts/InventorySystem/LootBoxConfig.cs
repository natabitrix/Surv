// Assets/Scripts/InventorySystem/LootBoxConfig.cs
using System;
using UnityEngine;
using Assets.Scripts.Items;

namespace Assets.Scripts.InventorySystem
{
    /// <summary>
    /// Конфигурация статического лутбокса.
    /// Используется вместо save-файла для контейнеров с фиксированным содержимым.
    /// </summary>
    [CreateAssetMenu(fileName = "NewLootBoxConfig", menuName = "Inventory/LootBox Config")]
    public class LootBoxConfig : ScriptableObject
    {
        [Serializable]
        public class LootEntry
        {
            [Tooltip("Предмет из ItemDatabase (перетаскивается из Project)")]
            public Item item;

            [Min(1)]
            public int count = 1;

            [Tooltip("Оставь -1 для максимальной прочности предмета. Укажи конкретное значение только если нужно нестандартное состояние.")]
            public float durabilityOverride = -1f;

            /// <summary>
            /// Возвращает эффективную прочность с учётом override и настроек предмета.
            /// </summary>
            public float GetEffectiveDurability()
            {
                if (item == null) return -1f;

                // Предмет не имеет прочности → всегда -1
                if (!item.hasDurability) return -1f;

                // Override задан явно → используем его (с клампом)
                if (durabilityOverride >= 0f)
                    return Mathf.Clamp(durabilityOverride, 0f, item.maxDurability);

                // По умолчанию → максимальная прочность
                return item.maxDurability;
            }
        }

        [Header("Содержимое лутбокса")]
        [Tooltip("Порядок соответствует слотам инвентаря. Пустые записи = пустой слот.")]
        public LootEntry[] slots;

        [Header("Настройки")]
        [Tooltip("Размер инвентаря. Если меньше количества записей — лишние игнорируются. Если больше — остальные слоты пустые.")]
        public int inventorySize = 20;

        [Tooltip("Если true, содержимое сбрасывается к эталону при каждом открытии/спавне.")]
        public bool resetOnOpen = false;

#if UNITY_EDITOR
        /// <summary>
        /// Валидация в редакторе: подсвечивает проблемы без запуска игры.
        /// </summary>
        private void OnValidate()
        {
            if (slots == null) return;

            for (int i = 0; i < slots.Length; i++)
            {
                var entry = slots[i];
                if (entry == null) continue;

                // Предупреждение: предмет не назначен
                if (entry.item == null)
                {
                    Debug.LogWarning($"[LootBoxConfig '{name}'] Слот {i}: предмет не назначен!", this);
                    continue;
                }

                // Предупреждение: count > maxStack
                if (entry.count > entry.item.maxStack)
                {
                    Debug.LogWarning(
                        $"[LootBoxConfig '{name}'] Слот {i} ({entry.item.itemName}): " +
                        $"count {entry.count} превышает maxStack {entry.item.maxStack}. " +
                        $"При загрузке будет обрезано.", this);
                }

                // Предупреждение: durabilityOverride задан для предмета без прочности
                // if (entry.durabilityOverride >= 0f && !entry.item.hasDurability)
                // {
                //     Debug.LogWarning(
                //         $"[LootBoxConfig '{name}'] Слот {i} ({entry.item.itemName}): " +
                //         $"durabilityOverride задан, но предмет не имеет прочности. Значение будет проигнорировано.", this);
                // }
            }
        }
#endif
    }
}