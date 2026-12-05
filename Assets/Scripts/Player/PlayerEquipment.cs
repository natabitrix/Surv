// Assets/Scripts/Player/PlayerEquipment.cs
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.UI;
using UnityEngine;

namespace Assets.Scripts.Player
{
    public class PlayerEquipment : MonoBehaviour
    {
        // public static PlayerEquipment Instance { get; private set; }

        [Header("References")]
        public Transform toolAttachPoint;
        public Transform toolAttachPointLeft;
        public Transform corpseDragAnchor;
        private PanelsUIController _panelsUIController;

        private GameObject _currentModel;
        private Item _currentItem;

        public event System.Action OnEquipped;
        public event System.Action OnUnequipped;

        public bool IsEquipped => _currentItem != null;
        public int EquippedSlotIndex { get; private set; } = -1;

        private PlayerRangedCombat _rangedCombat;

        private void Awake()
        {
            _rangedCombat = GetComponent<PlayerRangedCombat>();
            if (_rangedCombat == null)
                Debug.LogError($"PlayerRangedCombat is missing on {gameObject.name}!", this);

            if (GameAssets.Instance == null)
            {
                Debug.LogWarning($"[PlayerEquipment] GameAssets is null in Awake for {gameObject.name}. Skipping initialization.", this);
                return;
            }
            // _panelsUIController = GameAssets.Instance.PanelsUIController;
            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogError($"[PlayerEquipment] PanelsUIController is NULL!", this);

        }

        public void Equip(Item item, int slotIndex)
        {
            // Если уже экипирован — снимаем
            // Если навели и нажал Е на другой снимаем этот и экипируем другой 

            // ДОБАВЛЕНО (Пункт 5): валидация slotIndex ↔ item.
            // slotIndex == -1 — снятие (Unequip), валидация не нужна.
            // slotIndex >= 0 — предмет ДОЛЖЕН быть в этом слоте.
            if (slotIndex >= 0)
            {
                var progress = GetComponent<PlayerProgress>();
                if (progress == null)
                {
                    Debug.LogError("[PlayerEquipment.Equip] PlayerProgress not found — нельзя валидировать slotIndex!", this);
                    return;
                }

                InventorySlot slot = null;
                if (slotIndex < 10)
                {
                    if (progress.hotbarInventoryData != null && slotIndex < progress.hotbarInventoryData.slots.Count)
                        slot = progress.hotbarInventoryData.slots[slotIndex];
                }
                else
                {
                    int mainIndex = slotIndex - 10;
                    if (progress.mainInventoryData != null && mainIndex < progress.mainInventoryData.slots.Count)
                        slot = progress.mainInventoryData.slots[mainIndex];
                }

                if (slot == null || slot.IsEmpty || slot.item != item)
                {
                    Debug.LogWarning($"[PlayerEquipment.Equip] slotIndex={slotIndex} не содержит '{item?.itemName}' — экипировка отменена.");
                    return;
                }
            }

            // Если экипируем тот же предмет — ничего не делаем
            if (_currentItem == item) return;

            // Убираем старое
            if (_currentModel != null)
            {
                bool isInventoryOpened = _panelsUIController?.IsInventoryOpened() == true;
                if (isInventoryOpened)
                {
                    DestroyImmediate(_currentModel); // чтобы удалялся и из превью в инвентаре
                }
                else
                {
                    Destroy(_currentModel);
                }
                _currentModel = null;
            }

            _currentItem = item;
            EquippedSlotIndex = slotIndex;

            if (item != null && item.model != null)
            {
                Transform toolParent = item.isLeftHand ? toolAttachPointLeft : toolAttachPoint;
                _currentModel = Instantiate(item.model, toolParent);
                _currentModel.transform.localPosition = Vector3.zero;
                Vector3 modelScale = _currentModel.transform.localScale;
                // _currentModel.transform.localScale = modelScale * 1.6f;
                // _currentModel.transform.localRotation = Quaternion.identity;
                _currentModel.name = $"{item.model.name}_equipped";

                Destroy(_currentModel.GetComponent<Pickable>());
                // Destroy(_currentModel.GetComponent<Collider>());

                // Ищем ArrowSpawnPoint на модели лука
                if (item.isRanged && _rangedCombat != null)
                {
                    Transform spawnPoint = FindDeepChild(_currentModel.transform, "ArrowSpawnPoint");
                    _rangedCombat.SetArrowSpawnPoint(spawnPoint);

                    if (spawnPoint == null)
                        Debug.LogWarning($"[PlayerEquipment] У модели '{item.itemName}' нет ArrowSpawnPoint!");
                }
            }

            // Вызываем событие
            if (item != null)
                OnEquipped?.Invoke();
            else
                OnUnequipped?.Invoke();
        }

        public void Unequip()
        {
            // Debug.Log($"[PlayerEquipment.Unequip] Вызван. Stack trace:\n{System.Environment.StackTrace}");
            if (_rangedCombat != null) _rangedCombat.SetArrowSpawnPoint(null);
            Equip(null, -1);

        }

        public void UseCurrentTool()
        {
            if (_currentItem != null && _currentItem.itemType is ItemType.Tool or ItemType.Weapon)
            {
                // Логика использования (анимация и т.д.)
            }
        }

        public InventorySlot GetCurrentEquippedSlot()
        {
            if (EquippedSlotIndex < 0) return null;

            var progress = GetComponent<PlayerProgress>();
            if (progress == null) return null;
            if (progress == null)
            {
                Debug.LogError("[PlayerEquipment] PlayerProgress not found!", this);
                return null;
            }
            // Индексы 0-9 — это хотбар, 10 и выше — основной инвентарь
            if (EquippedSlotIndex < 10)
            {
                return progress.hotbarInventoryData.slots[EquippedSlotIndex];
            }
            else
            {
                int mainIndex = EquippedSlotIndex - 10;
                if (mainIndex < progress.mainInventoryData.slots.Count)
                    return progress.mainInventoryData.slots[mainIndex];
            }
            return null;
        }

        public Item GetCurrentItem() => _currentItem;

        private Transform FindDeepChild(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name) return child;
                var result = FindDeepChild(child, name);
                if (result != null) return result;
            }
            return null;
        }

    }
}