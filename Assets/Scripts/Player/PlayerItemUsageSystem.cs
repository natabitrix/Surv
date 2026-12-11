// Assets/Scripts/Player/PlayerItemUsageSystem.cs
using Assets.Scripts.Core;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Применяет эффекты использования предметов к статам выживания СВОЕГО игрока:
    /// еда → насыщение/здоровье, ресурсы → крафт (точка расширения).
    /// Не управляет инвентарём и экипировкой — этим занимаются
    /// PlayerItemUsageRouter и PlayerEquipment соответственно.
    /// Компонент пассивен: в Awake только кэш, разрешение через Bind()/Activate().
    /// </summary>
    public class PlayerItemUsageSystem : MonoBehaviour
    {
        private PlayerSurvivalSystem _survival;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — система выживания привязана.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — применение эффектов разрешено.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к LocalPlayer или синглтонам.
        /// </summary>
        private void Awake()
        {
            _survival = GetComponent<PlayerSurvivalSystem>();

            if (_survival == null)
                Debug.LogError("[PlayerItemUsageSystem] PlayerSurvivalSystem not found on this player!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка системы выживания своего игрока.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerSurvivalSystem survival)
        {
            _survival = survival != null ? survival : _survival;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает применение эффектов использования.
        /// Вызывать ПОСЛЕ Configure()/MarkReady() выживания, иначе статы нулевые.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _survival == null)
            {
                Debug.LogError("[PlayerItemUsageSystem] Activate вызван до Bind()!", this);
                return;
            }

            _isActive = true;
        }

        /// <summary>
        /// Запрещает применение эффектов. Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
        }

        /// <summary>
        /// Применяет эффект использования предмета к статам выживания своего игрока.
        /// Работает только у активного локального игрока после загрузки данных.
        /// </summary>
        /// <param name="item">Используемый предмет.</param>
        /// <param name="count">Количество использованных единиц.</param>
        public void UseItem(Item item, int count)
        {
            if (item == null || count <= 0) return;
            if (!_isActive || _survival == null) return;

            switch (item.itemType)
            {
                case ItemType.Food:
                    Consume(item, count);
                    break;

                case ItemType.Resource:
                    UseResource(item, count);
                    break;

                // Weapon/Tool/Armor/Placeable обрабатываются в PlayerItemUsageRouter
                // и PlayerEquipment. Здесь — только эффекты на статы.
                default:
                    break;
            }
        }

        /// <summary>
        /// Восстанавливает насыщение и здоровье от еды.
        /// </summary>
        private void Consume(Item item, int count)
        {
            if (item.foodRecoveryAmount > 0)
                _survival.AddFood(item.foodRecoveryAmount * count);

            if (item.healthRecoveryAmount > 0)
                _survival.RecoveryHealth(item.healthRecoveryAmount * count);

            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);
            InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
        }

        /// <summary>
        /// Точка расширения для использования ресурсов (крафт, переработка).
        /// Пока заглушка — логика добавится вместе с системой крафта.
        /// </summary>
        private void UseResource(Item item, int count)
        {
            // Намеренно пусто: точка расширения для будущей системы крафта.
        }

        /// <summary>
        /// Сброс состояния при уничтожении объекта игрока.
        /// </summary>
        private void OnDestroy()
        {
            _isActive = false;
            _isBound = false;
        }
    }
}