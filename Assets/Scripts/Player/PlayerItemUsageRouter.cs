// Assets/Scripts/Player/PlayerItemUsageRouter.cs
using Assets.Scripts.Core;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Components;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.UI;
using Assets.Scripts.UI.Notifications;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Единая точка входа «использовать предмет из слота» от лица СВОЕГО игрока.
    /// Роутит запрос в зависимости от типа предмета и контекста:
    /// экипировка → PlayerEquipment, еда → PlayerItemUsageSystem,
    /// постройка → PlayerBuildMode, существо → прямое взаимодействие.
    /// Компонент пассивен: в Awake только кэш, запуск через Bind()/Activate().
    /// </summary>
    public class PlayerItemUsageRouter : MonoBehaviour
    {
        private PlayerEquipment _equipment;
        private PlayerBuildMode _buildMode;
        private PlayerItemUsageSystem _itemUsage;
        private PlayerProgress _progress;
        private PanelsUIController _panelsUIController;

        private int _accumulatedFoodCount;
        private Item _currentFoodItem;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — ссылки на системы своего игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — роутинг разрешён.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к LocalPlayer или синглтонам в Awake.
        /// </summary>
        private void Awake()
        {
            _equipment = GetComponent<PlayerEquipment>();
            _buildMode = GetComponent<PlayerBuildMode>();
            _itemUsage = GetComponent<PlayerItemUsageSystem>();
            _progress = GetComponent<PlayerProgress>();

            if (_equipment == null)
                Debug.LogError($"[PlayerItemUsageRouter] PlayerEquipment is missing on {gameObject.name}!", this);
            if (_buildMode == null)
                Debug.LogError($"[PlayerItemUsageRouter] PlayerBuildMode is missing on {gameObject.name}!", this);
            if (_itemUsage == null)
                Debug.LogError($"[PlayerItemUsageRouter] PlayerItemUsageSystem is missing on {gameObject.name}!", this);
            if (_progress == null)
                Debug.LogError($"[PlayerItemUsageRouter] PlayerProgress is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем своего игрока. Только сохранение ссылок.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerEquipment equipment, PlayerBuildMode buildMode,
                         PlayerItemUsageSystem itemUsage, PlayerProgress progress)
        {
            _equipment = equipment != null ? equipment : _equipment;
            _buildMode = buildMode != null ? buildMode : _buildMode;
            _itemUsage = itemUsage != null ? itemUsage : _itemUsage;
            _progress = progress != null ? progress : _progress;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает роутинг использования предметов.
        /// Резолвит UI-менеджер (к этому моменту он уже создан). Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _progress == null)
            {
                Debug.LogError("[PlayerItemUsageRouter] Activate вызван до Bind()!", this);
                return;
            }

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogWarning("[PlayerItemUsageRouter] PanelsUIController.Instance == null на момент Activate.", this);

            _isActive = true;
        }

        /// <summary>
        /// Запрещает роутинг и сбрасывает накопленные уведомления.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            _accumulatedFoodCount = 0;
            _currentFoodItem = null;
        }

        /// <summary>
        /// Использовать предмет из слота. Точка входа для UI и контекстного меню.
        /// Работает только у активного локального игрока.
        /// </summary>
        public void UseItem(InventorySlot slot, SlotOwner owner, int localIndex, InventorySlotUI ui = null)
        {
            if (!_isActive) return;
            if (slot == null || slot.IsEmpty || slot.item == null) return;

            switch (owner)
            {
                case SlotOwner.Hotbar:
                case SlotOwner.Inventory:
                    UseFromPlayerInventory(slot, owner, localIndex, ui);
                    break;

                case SlotOwner.Chest:
                    UseFromOtherInventory(slot, localIndex);
                    break;
            }
        }

        /// <summary>
        /// Вызывается, когда игрок отпустил E. Показывает накопленное уведомление об еде.
        /// </summary>
        public void OnUseItemFinished()
        {
            if (!_isActive) return;

            if (_accumulatedFoodCount > 0 && _currentFoodItem != null)
            {
                NotificationManager.Instance?.Show(
                    $"Использовано: {_currentFoodItem.itemName} x{_accumulatedFoodCount}",
                    _currentFoodItem.icon);
            }

            _accumulatedFoodCount = 0;
            _currentFoodItem = null;
        }

        // === Игрок: экип / еда / постройка ===
        private void UseFromPlayerInventory(InventorySlot slot, SlotOwner owner, int localIndex, InventorySlotUI ui)
        {
            if (_progress == null || _equipment == null) return;

            var item = slot.item;
            int globalIndex = owner == SlotOwner.Hotbar ? localIndex : localIndex + 10;

            // Снятие уже экипированного
            if (item.itemType == ItemType.Tool || item.itemType == ItemType.Weapon)
            {
                if (_equipment.IsEquipped && item == _equipment.GetCurrentItem())
                {
                    _equipment.Unequip();
                    if (globalIndex == _equipment.EquippedSlotIndex) return;
                }
            }
            else if (item.itemType == ItemType.Placeable)
            {
                if (_buildMode != null && _buildMode.IsActive() && item == _buildMode.GetCurrentItem())
                {
                    _buildMode.ExitBuildMode();
                    if (globalIndex == _buildMode.ActiveBuildSlotIndex) return;
                }
            }

            switch (item.itemType)
            {
                case ItemType.Tool:
                case ItemType.Weapon:
                    _buildMode?.ExitBuildMode();
                    if (slot.currentDurability > 0)
                        _equipment.Equip(item, globalIndex);
                    break;

                case ItemType.Food:
                    // Эффект применяем локально (оптимистично)
                    _itemUsage?.UseItem(item, 1);

                    // Списание предмета: сеть → RPC, сингл → локально
                    if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
                    {
                        var invNetState = _progress?.GetComponent<PlayerInventoryNetworkState>();
                        if (invNetState != null && invNetState.IsSpawned)
                        {
                            invNetState.RequestRemoveItemServerRpc(owner, localIndex, 1);
                        }
                        else
                        {
                            RemoveOneFromPlayerSlot(owner, localIndex);
                        }
                    }
                    else
                    {
                        RemoveOneFromPlayerSlot(owner, localIndex);
                    }

                    ui?.SetVisualState(true, false, true);
                    // Накопление для уведомления
                    if (_currentFoodItem == null) _currentFoodItem = item;
                    else if (_currentFoodItem != item) { _accumulatedFoodCount = 0; _currentFoodItem = item; }
                    _accumulatedFoodCount++;
                    break;

                case ItemType.Placeable:
                    _equipment.Unequip();
                    _buildMode?.ExitBuildMode();
                    _buildMode?.StartBuildMode(item, globalIndex);
                    _panelsUIController?.CloseAllPanels();
                    break;
            }

        }

        // === Чужой инвентарь: пока только существа ===
        private void UseFromOtherInventory(InventorySlot slot, int localIndex)
        {
            var chestUI = ChestUI.Instance;
            if (chestUI == null) return;

            if (chestUI.SourceInteractable is not CreatureInteractable cInteractable) return;

            cInteractable.TryGetComponent<Creature>(out var creature);
            if (creature == null || creature.Data == null) return;

            var usedItem = slot.item;
            var usedIcon = slot.item.icon;
            var config = creature.Config;

            var invNetState = creature.GetComponent<InventoryNetworkState>();

            // Наркотик → torpor
            if (config != null && config.narcoticItem != null && slot.item == config.narcoticItem)
            {
                invNetState?.RequestInventoryActionServerRpc(
                    (int)InventoryAction.UseNarcotic,
                    localIndex, -1, slot.item.Id, 1);

                NotificationManager.Instance?.Show(
                    $"Наркотик: {usedItem.itemName}. Torpor: {creature.torpor:F0}/{creature.maxTorpor:F0}",
                    usedIcon);
                return;
            }

            // Еда → отхиливание существа
            foreach (var pref in creature.Data.tamingFoodPreferences)
            {
                if (pref.food == slot.item)
                {
                    // chestUI.Data.RemoveItemFromSlot(localIndex, 1);
                    // creature.AddFood(1);
                    invNetState?.RequestInventoryActionServerRpc(
                        (int)InventoryAction.UseFood, localIndex, -1, "", 0);
                    return;
                }
            }
        }

        private void RemoveOneFromPlayerSlot(SlotOwner owner, int localIndex)
        {
            if (_progress == null) return;

            if (owner == SlotOwner.Hotbar)
                _progress.hotbarInventoryData.RemoveItemFromSlot(localIndex, 1);
            else
                _progress.mainInventoryData.RemoveItemFromSlot(localIndex, 1);
        }

        /// <summary>
        /// Сброс состояния при уничтожении объекта игрока.
        /// </summary>
        private void OnDestroy()
        {
            _isActive = false;
            _isBound = false;
            _accumulatedFoodCount = 0;
            _currentFoodItem = null;
        }
    }
}