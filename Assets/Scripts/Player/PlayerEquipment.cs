// Assets/Scripts/Player/PlayerEquipment.cs
using System;
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.UI;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Управляет визуальной моделью экипированного предмета в руках игрока,
    /// точкой спавна стрел для лука и событиями смены экипировки.
    /// Компонент пассивен: в Awake только кэш ссылок, логика запускается
    /// оркестратором PlayerInitializer через Bind()/Activate()/Deactivate().
    /// </summary>
    public class PlayerEquipment : MonoBehaviour
    {
        [Header("References")]
        public Transform toolAttachPoint;
        public Transform toolAttachPointLeft;
        public Transform corpseDragAnchor;

        private PanelsUIController _panelsUIController;
        private PlayerProgress _progress;
        private PlayerRangedCombat _rangedCombat;

        private GameObject _currentModel;
        private Item _currentItem;

        private bool _isBound;
        private bool _isActive;

        /// <summary>Событие после успешной экипировки предмета (модель уже создана).</summary>
        public event Action OnEquipped;

        /// <summary>Событие после снятия предмета (модель уже уничтожена).</summary>
        public event Action OnUnequipped;

        /// <summary>True, если в руках есть предмет.</summary>
        public bool IsEquipped => _currentItem != null;

        /// <summary>Глобальный индекс слота экипированного предмета. -1 — ничего не экипировано.</summary>
        public int EquippedSlotIndex { get; private set; } = -1;

        /// <summary>True после Bind() — прогресс привязан, Equip() разрешён.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — компонент обслуживает локального игрока.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов своего объекта. Никаких резолвов сценовых менеджеров
        /// и никаких ранних return: иначе при NGO-спавне раньше GameAssets
        /// компонент навсегда остался бы без PanelsUIController.
        /// </summary>
        private void Awake()
        {
            _rangedCombat = GetComponent<PlayerRangedCombat>();
            _progress     = GetComponent<PlayerProgress>();

            if (_rangedCombat == null)
                Debug.LogError($"[PlayerEquipment] PlayerRangedCombat is missing on {gameObject.name}!", this);
            if (_progress == null)
                Debug.LogError($"[PlayerEquipment] PlayerProgress is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка прогресса игрока. Только сохранение ссылки.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerProgress progress)
        {
            _progress = progress != null ? progress : _progress;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает экипировку и резолвит UI-менеджер.
        /// Вызывать ПОСЛЕ ApplyVisualsAndStats(), чтобы восстановление сейва
        /// (EquipSavedEquippedItem) уже прошло, а UI был готов к событиям OnEquipped.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _progress == null)
            {
                Debug.LogError("[PlayerEquipment] Activate вызван до Bind()!", this);
                return;
            }

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogWarning("[PlayerEquipment] PanelsUIController.Instance == null на момент Activate.", this);

            _isActive = true;
        }

        /// <summary>
        /// Запрещает экипировку и снимает текущий предмет с рук.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            ClearCurrentModel();
            _currentItem = null;
            EquippedSlotIndex = -1;
            if (_rangedCombat != null) _rangedCombat.SetArrowSpawnPoint(null);
        }

        /// <summary>
        /// Экипирует предмет в руки игрока. Если уже экипирован другой — снимает старый.
        /// Разрешена с момента Bind(): восстановление сейва идёт на шаге 4, до Activate().
        /// Болванчик не привязан — для него метод всегда no-op.
        /// </summary>
        /// <param name="item">Предмет для экипировки. null — снять текущий.</param>
        /// <param name="slotIndex">Глобальный индекс слота. -1 — снятие.</param>
        public void Equip(Item item, int slotIndex)
        {
            // Экипировка разрешена с момента Bind(): восстановление сейва идёт на шаге 4,
            // до Activate(). Болванчик не привязан — для него метод всегда no-op.
            if (!_isBound) return;

            // Валидация slotIndex ↔ item (только при экипировке, не при снятии).
            if (slotIndex >= 0)
            {
                var progress = _progress;
                if (progress == null)
                {
                    Debug.LogError("[PlayerEquipment.Equip] PlayerProgress not bound — нельзя валидировать slotIndex!", this);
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

            // Если экипируем тот же предмет — ничего не делаем.
            if (_currentItem == item) return;

            // Убираем старую модель.
            ClearCurrentModel();

            _currentItem = item;
            EquippedSlotIndex = slotIndex;

            if (item != null && item.model != null)
            {
                Transform toolParent = item.isLeftHand ? toolAttachPointLeft : toolAttachPoint;
                _currentModel = Instantiate(item.model, toolParent);
                _currentModel.transform.localPosition = Vector3.zero;
                _currentModel.name = $"{item.model.name}_equipped";

                Destroy(_currentModel.GetComponent<Pickable>());

                // Ищем ArrowSpawnPoint на модели лука.
                if (item.isRanged && _rangedCombat != null)
                {
                    Transform spawnPoint = FindDeepChild(_currentModel.transform, "ArrowSpawnPoint");
                    _rangedCombat.SetArrowSpawnPoint(spawnPoint);

                    if (spawnPoint == null)
                        Debug.LogWarning($"[PlayerEquipment] У модели '{item.itemName}' нет ArrowSpawnPoint!");
                }
            }

            // Оповещаем подписчиков.
            if (item != null)
                OnEquipped?.Invoke();
            else
                OnUnequipped?.Invoke();
        }

        /// <summary>
        /// Снимает текущий предмет: убирает модель, сбрасывает точку спавна стрел
        /// и индекс экипированного слота.
        /// </summary>
        public void Unequip()
        {
            if (_rangedCombat != null) _rangedCombat.SetArrowSpawnPoint(null);
            Equip(null, -1);

            // Страховка: если Equip вышел по guard'у, индекс всё равно должен сброситься.
            _currentItem = null;
            EquippedSlotIndex = -1;
            ClearCurrentModel();
        }

        /// <summary>
        /// Заглушка под будущую логику использования инструмента (звук/эффекты).
        /// Вызывается из PlayerController.Attack(); анимация играется там же.
        /// </summary>
        public void UseCurrentTool()
        {
            // Намеренно пусто: точка расширения.
        }

        /// <summary>
        /// Возвращает слот, в котором лежит экипированный предмет.
        /// Индексы 0–9 — хотбар, 10+ — основной инвентарь. null — если ничего не экипировано
        /// или контейнеры ещё не загружены.
        /// </summary>
        public InventorySlot GetCurrentEquippedSlot()
        {
            if (EquippedSlotIndex < 0) return null;

            var progress = _progress;
            if (progress == null) return null;

            if (EquippedSlotIndex < 10)
            {
                var hotbar = progress.hotbarInventoryData;
                if (hotbar?.slots == null || EquippedSlotIndex >= hotbar.slots.Count) return null;
                return hotbar.slots[EquippedSlotIndex];
            }

            int mainIndex = EquippedSlotIndex - 10;
            var main = progress.mainInventoryData;
            if (main?.slots == null || mainIndex >= main.slots.Count) return null;
            return main.slots[mainIndex];
        }

        /// <summary>Возвращает экипированный предмет или null.</summary>
        public Item GetCurrentItem() => _currentItem;

        /// <summary>
        /// Уничтожает визуальную модель предмета в руке.
        /// Immediate-режим нужен, когда открыт инвентарь (модель видна в превью).
        /// </summary>
        private void ClearCurrentModel()
        {
            if (_currentModel == null) return;

            bool isInventoryOpened = _panelsUIController?.IsInventoryOpened() == true;
            if (isInventoryOpened) DestroyImmediate(_currentModel);
            else Destroy(_currentModel);

            _currentModel = null;
        }

        /// <summary>
        /// Рекурсивный поиск дочернего трансформа по имени.
        /// Используется для поиска ArrowSpawnPoint внутри модели оружия.
        /// </summary>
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

        /// <summary>
        /// Уборка при уничтожении объекта: снимаем модель и оповещаем подписчиков.
        /// Ссылки берём из кэша Awake — соседние компоненты могут быть уже уничтожены.
        /// </summary>
        private void OnDestroy()
        {
            ClearCurrentModel();
            _currentItem = null;
            EquippedSlotIndex = -1;
            _isActive = false;
            _isBound = false;
        }
    }
}