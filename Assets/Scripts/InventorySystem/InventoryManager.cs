// Assets/Scripts/InventorySystem/InventoryManager.cs
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Crafting;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Interactables;
using Assets.Scripts.Items;
using Assets.Scripts.Loot;
using Assets.Scripts.Player;
using Assets.Scripts.UI.Notifications;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.InventorySystem
{
    /// <summary>
    /// Компонент игрока, управляющий логикой инвентаря: выбор слотов, использование,
    /// выбрасывание, перемещение, ремонт, сохранение экипировки.
    /// UI-отображение вынесено в InventoryView (префаб): менеджер создаёт его
    /// для локального игрока и общается с ним через свойство View.
    /// </summary>
    public class InventoryManager : MonoBehaviour
    {
        // === Ссылки на компоненты СВОЕГО объекта игрока ===
        // Кэш заполняется в Awake через GetComponent. Никаких обращений к
        // PlayerController.LocalPlayer: на хосте живут болванчики клиентов,
        // и через LocalPlayer они получили бы инвентарь и сейв хоста.

        private PlayerController _playerController;
        private PlayerInputHandler _inputHandler;
        private PlayerProgress _progress;
        private PlayerSurvivalSystem _survival;
        private PlayerEquipment _equipment;
        private PlayerBuildMode _buildMode;
        private PlayerItemUsageSystem _itemUsage;
        private PlayerItemUsageRouter _itemUsageRouter;

        /// <summary>Контроллер этого же объекта игрока.</summary>
        public PlayerController PlayerController => _playerController;

        /// <summary>Обработчик ввода этого же объекта игрока.</summary>
        public PlayerInputHandler InputHandler => _inputHandler;

        /// <summary>Прогресс этого игрока. Назначается оркестратором через Bind().</summary>
        public PlayerProgress Progress => _progress;

        /// <summary>Система выживания этого же объекта игрока.</summary>
        public PlayerSurvivalSystem Survival => _survival;

        /// <summary>Экипировка этого же объекта игрока.</summary>
        public PlayerEquipment Equipment => _equipment;

        /// <summary>Режим строительства этого же объекта игрока.</summary>
        public PlayerBuildMode BuildMode => _buildMode;

        /// <summary>Система использования предметов этого же объекта игрока.</summary>
        public PlayerItemUsageSystem ItemUsage => _itemUsage;

        /// <summary>Маршрутизатор использования предметов этого же объекта игрока.</summary>
        public PlayerItemUsageRouter ItemUsageRouter => _itemUsageRouter;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — прогресс привязан оркестратором.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — UI создан, подписки оформлены, операции разрешены.</summary>
        public bool IsActive => _isActive;

        // === UI-представление (префаб, создаётся для локального игрока) ===
        [Header("UI")]
        [Tooltip("Префаб UI инвентаря. Создаётся только для локального игрока.")]
        [SerializeField] private InventoryView inventoryViewPrefab;

        [SerializeField] private InventoryView _view;

        /// <summary>
        /// Экземпляр UI инвентаря этого игрока. null — если это не локальный игрок
        /// или view ещё не создан. Используется PanelsUIController и ChestUIManager.
        /// </summary>
        public InventoryView View => _view;

        private int _selectedSlotIndex = -1;
        private SlotOwner _selectedSlotOwner = SlotOwner.Inventory;
        private InventorySlotUI _selectedSlotUI = null;

        /// <summary>
        /// Только кэш компонентов своего объекта. Никакой логики, подписок и UI:
        /// порядок запуска задаёт PlayerInitializer.
        /// </summary>
        private void Awake()
        {
            _playerController = GetComponent<PlayerController>();
            _inputHandler = GetComponent<PlayerInputHandler>();
            _progress = GetComponent<PlayerProgress>();
            _survival = GetComponent<PlayerSurvivalSystem>();
            _equipment = GetComponent<PlayerEquipment>();
            _buildMode = GetComponent<PlayerBuildMode>();
            _itemUsage = GetComponent<PlayerItemUsageSystem>();
            _itemUsageRouter = GetComponent<PlayerItemUsageRouter>();

            if (_playerController == null)
                Debug.LogError("[InventoryManager] PlayerController not found on this object!", this);
            if (_progress == null)
                Debug.LogError("[InventoryManager] PlayerProgress not found on this object!", this);
            if (_itemUsageRouter == null)
                Debug.LogError("[InventoryManager] ItemUsageRouter not found on this object!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка инвентаря к прогрессу игрока.
        /// Только сохранение ссылки — экипировка применяется в ApplyVisualsAndStats.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerProgress progress)
        {
            _progress = progress != null ? progress : _progress;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: активация инвентаря локального игрока.
        /// Создаёт UI и оформляет подписки. Вызывать СТРОГО после ApplyVisualsAndStats(),
        /// чтобы view получил уже заполненные статы выживания. Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _progress == null)
            {
                Debug.LogError("[InventoryManager] Activate вызван до Bind()!", this);
                return;
            }

            CreateView();

            if (_equipment != null)
            {
                _equipment.OnEquipped += RefreshAllUIs;
                _equipment.OnUnequipped += RefreshAllUIs;
            }

            if (_buildMode != null)
            {
                _buildMode.OnBuildActive += RefreshAllUIs;
                _buildMode.OnBuildExit += RefreshAllUIs;
                // _buildMode.OnStructurePlaced += HandleStructurePlaced;
            }

            _isActive = true;
        }

        /// <summary>
        /// Деактивация инвентаря: снимает подписки и уничтожает UI.
        /// Используется при смерти/деспавне, если объект игрока переиспользуется.
        /// </summary>
        public void Deactivate()
        {
            if (!_isActive) return;

            UnsubscribeEvents();
            DestroyView();
            _isActive = false;
        }

        /// <summary>
        /// Снимает подписки с систем игрока. Безопасно вызывать повторно.
        /// </summary>
        private void UnsubscribeEvents()
        {
            if (_equipment != null)
            {
                _equipment.OnEquipped -= RefreshAllUIs;
                _equipment.OnUnequipped -= RefreshAllUIs;
            }

            if (_buildMode != null)
            {
                _buildMode.OnBuildActive -= RefreshAllUIs;
                _buildMode.OnBuildExit -= RefreshAllUIs;
                // _buildMode.OnStructurePlaced -= HandleStructurePlaced;
            }
        }

        /// <summary>
        /// Уничтожает экземпляр UI инвентаря (а не просто обнуляет ссылку).
        /// </summary>
        private void DestroyView()
        {
            if (_view != null) Destroy(_view.gameObject);
            _view = null;
        }

        /// <summary>
        /// Создаёт экземпляр InventoryView-префаба для локального игрока
        /// и инициализирует его системами игрока. Если view уже создан — переинициализирует
        /// (например, при смене/респавне игрока).
        /// </summary>
        private void CreateView()
        {
            if (inventoryViewPrefab == null)
            {
                Debug.LogError("[InventoryManager] inventoryViewPrefab is not assigned!", this);
                return;
            }

            if (_view == null)
            {
                _view = Instantiate(inventoryViewPrefab);
                // DontDestroyOnLoad(_view.gameObject); // переживёт смену сцены
            }

            if (_view == null)
            {
                Debug.LogError("[InventoryManager] _view is not assigned!", this);
                return;
            }

            _view.InitializeInventoryView(this, Progress, Survival);
        }


        /// <summary>
        /// Просит view обновить тексты уровня/опыта/очков.
        /// Вызывается из PanelsUIController при открытии инвентаря.
        /// </summary>
        public void RefreshPlayerStatsDisplay()
        {
            _view?.RefreshPlayerStatsDisplay();
        }

        // === STATS ===

        // === USAGE ===
        public void SelectSlot(int slotIndex, SlotOwner owner, InventorySlotUI slotUI = null)
        {
            _selectedSlotIndex = slotIndex;
            _selectedSlotOwner = owner;
            _selectedSlotUI = slotUI;
        }

        public InventorySlot GetSlotByIndex(int index)
        {
            if (index < 0) return null;

            InventorySlot slot = null;

            // Получаем слот из правильного контейнера
            if (_selectedSlotOwner == SlotOwner.Hotbar)
            {
                if (index < Progress.hotbarInventoryData.slots.Count)
                {
                    slot = Progress.hotbarInventoryData.slots[index];
                }
            }
            else if (_selectedSlotOwner == SlotOwner.Inventory)
            {
                if (index < Progress.mainInventoryData.slots.Count)
                {
                    slot = Progress.mainInventoryData.slots[index];
                }
            }
            else if (_selectedSlotOwner == SlotOwner.Chest)
            {
                var chestUI = ChestUI.Instance;
                if (chestUI != null)
                    slot = chestUI.GetSlot(index);
            }

            return slot;
        }

        public int GetGlobalSlotIndex(int index)
        {
            if (Progress == null) return -1;

            int globalSlotIndex = -1;

            if (_selectedSlotOwner == SlotOwner.Hotbar)
            {
                if (index < Progress.hotbarInventoryData.slots.Count)
                {
                    globalSlotIndex = index; // 0-9
                }
            }
            else if (_selectedSlotOwner == SlotOwner.Inventory)
            {
                if (index < Progress.mainInventoryData.slots.Count)
                {
                    globalSlotIndex = index + 10; // 10-109
                }
            }

            return globalSlotIndex;
        }

        public int GetLocalSlotIndex(int globalSlotIndex, SlotOwner owner)
        {
            int localSlotIndex = -1;

            if (owner == SlotOwner.Hotbar)
            {
                localSlotIndex = globalSlotIndex; // 0-9
            }
            else if (owner == SlotOwner.Inventory)
            {
                localSlotIndex = globalSlotIndex - 10; // 10-109
            }

            return localSlotIndex;
        }

        public void UseSelectedSlot()
        {
            if (_selectedSlotIndex < 0) return;
            if (_selectedSlotUI == null) return;

            var slot = GetSlotByIndex(_selectedSlotIndex);
            if (slot == null || slot.IsEmpty) return;

            if (ItemUsageRouter == null)
            {
                Debug.LogError("[InventoryManager] ItemUsageRouter is null!");
                return;
            }
            ItemUsageRouter.UseItem(slot, _selectedSlotOwner, _selectedSlotIndex, _selectedSlotUI);
        }

        // private void HandleStructurePlaced()
        // {
        //     if (!_isActive) return;
        //     if (_selectedSlotIndex < 0 || _selectedSlotUI == null) return;
        //     if (Progress == null) return;

        //     // Удаляем ОДНУ штуку из правильного контейнера
        //     if (_selectedSlotOwner == SlotOwner.Hotbar)
        //     {
        //         Progress.hotbarInventoryData.RemoveItemFromSlot(_selectedSlotIndex, 1);
        //         Progress.hotbarInventoryData.NotifyChanged();
        //         InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
        //     }
        //     else if (_selectedSlotOwner == SlotOwner.Inventory)
        //     {
        //         Progress.mainInventoryData.RemoveItemFromSlot(_selectedSlotIndex, 1);
        //         Progress.mainInventoryData.NotifyChanged();
        //         InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);
        //     }

        //     Progress.Save("InventoryManager.HandleStructurePlaced");
        // }

        // === DROP ===
        public void DropItemFromSlot(int localSlotIndex, SlotOwner owner)
        {
            if (!_isActive || Progress == null) return;

            InventorySlot slot = null;
            InventoryData sourceData = null;
            bool fromHotbar = false;

            if (owner == SlotOwner.Hotbar && localSlotIndex < Progress.hotbarInventoryData.slots.Count)
            {
                slot = Progress.hotbarInventoryData.slots[localSlotIndex];
                sourceData = Progress.hotbarInventoryData;
                fromHotbar = true;
            }
            else if (owner == SlotOwner.Inventory && localSlotIndex < Progress.mainInventoryData.slots.Count)
            {
                slot = Progress.mainInventoryData.slots[localSlotIndex];
                sourceData = Progress.mainInventoryData;
            }

            if (slot?.IsEmpty != false || slot.item == null) return;

            // === ВАЖНО: СОХРАНЯЕМ ДАННЫЕ ДО УДАЛЕНИЯ ===
            Item itemToDrop = slot.item;
            int countToDrop = slot.count;
            float durabilityToDrop = slot.currentDurability;
            ItemType itemType = itemToDrop.itemType;

            // === СЕТЕВОЙ ПУТЬ: выброс через RPC ===
            // if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            // {
            //     var invNetState = Progress.GetComponent<PlayerInventoryNetworkState>();
            //     if (invNetState != null && invNetState.IsSpawned)
            //     {
            //         // Оптимистично: удаляем локально
            //         sourceData.RemoveItemFromSlot(localSlotIndex);
            //         sourceData.NotifyChanged();

            //         // Шлём RPC
            //         invNetState.RequestRemoveItemServerRpc(owner, localSlotIndex, countToDrop);

            //         // === СОХРАНЯЕМ ЛОКАЛЬНО ===
            //         Progress.Save("InventoryManager.DropItemFromSlot.Network");

            //         // Создаём сумку локально (визуал)
            //         var itemsToDropNet = new List<(Item item, int count, float durability)>
            //         {
            //             (itemToDrop, countToDrop, durabilityToDrop)
            //         };

            //         Vector3 dropPosNet = Vector3.zero;
            //         var pcNet = Progress.playerController;
            //         if (pcNet != null)
            //         {
            //             dropPosNet = pcNet.transform.position + pcNet.transform.forward * 2f + pcNet.transform.up * 0.5f;
            //             if (Physics.Raycast(dropPosNet + Vector3.up * 5f, Vector3.down, out RaycastHit hitNet, 10f))
            //                 dropPosNet = hitNet.point + Vector3.up * 0.1f;
            //         }

            //         LootBagManager.Instance?.CreateLootBagFromItems(itemsToDropNet, dropPosNet, Progress.PlayerId);

            //         // Снимаем экипировку
            //         if ((itemType == ItemType.Tool || itemType == ItemType.Weapon) &&
            //             Equipment != null && Equipment.IsEquipped && Equipment.GetCurrentItem() == itemToDrop)
            //         {
            //             Equipment.Unequip();
            //         }

            //         if (fromHotbar) InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
            //         else InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);

            //         NotificationManager.Instance?.Show($"Выброшено: {itemToDrop.itemName} x{countToDrop} в сумку", itemToDrop.icon);
            //         return;
            //     }
            // }

            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                var invNetState = Progress.GetComponent<PlayerInventoryNetworkState>();
                if (invNetState != null && invNetState.IsSpawned)
                {
                    // Вычисляем позицию
                    Vector3 dropPosNet = Vector3.zero;
                    var pcNet = Progress.playerController;
                    if (pcNet != null)
                    {
                        dropPosNet = pcNet.transform.position + pcNet.transform.forward * 2f + pcNet.transform.up * 0.5f;
                        if (Physics.Raycast(dropPosNet + Vector3.up * 5f, Vector3.down, out RaycastHit hitNet, 10f))
                            dropPosNet = hitNet.point + Vector3.up * 0.1f;
                    }

                    // Оптимистично удаляем локально
                    sourceData.RemoveItemFromSlot(localSlotIndex);
                    sourceData.NotifyChanged();

                    // RPC: сервер создаст сумку и удалит из болванчика
                    invNetState.RequestDropSlotToBagServerRpc(owner, localSlotIndex, countToDrop, dropPosNet);

                    // Снимаем экипировку
                    if ((itemType == ItemType.Tool || itemType == ItemType.Weapon) &&
                        Equipment != null && Equipment.IsEquipped && Equipment.GetCurrentItem() == itemToDrop)
                    {
                        Equipment.Unequip();
                    }

                    if (fromHotbar) InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
                    else InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);

                    NotificationManager.Instance?.Show($"Выброшено: {itemToDrop.itemName} x{countToDrop} в сумку", itemToDrop.icon);
                    return;
                }
            }


            // === Создаём список для LootBagManager ===
            var itemsToDrop = new List<(Item item, int count, float durability)>
            {
                (itemToDrop, countToDrop, durabilityToDrop)
            };

            // === Вычисляем позицию для сумки ===
            Vector3 dropPosition = Vector3.zero;
            var playerController = Progress.playerController;
            if (playerController != null)
            {
                dropPosition = playerController.transform.position
                             + playerController.transform.forward * 2f
                             + playerController.transform.up * 0.5f;

                if (Physics.Raycast(dropPosition + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 10f))
                {
                    dropPosition = hit.point + Vector3.up * 0.1f;
                }
            }
            else
            {
                Debug.LogError("[InventoryManager] PlayerController не найден!");
                return;
            }

            // === Создаём сумку ===
            if (LootBagManager.Instance == null)
            {
                Debug.LogError("[InventoryManager] LootBagManager не найден!");
                return;
            }

            LootBagManager.Instance.CreateLootBagFromItems(itemsToDrop, dropPosition, Progress.PlayerId);

            // === Снимаем экипировку ДО удаления из слота (если предмет был в руках) ===
            if ((itemType == ItemType.Tool || itemType == ItemType.Weapon) &&
                Equipment != null && Equipment.IsEquipped && Equipment.GetCurrentItem() == itemToDrop)
            {
                Equipment.Unequip();
            }

            // === Удаляем из слота (теперь безопасно) ===
            if (sourceData != null)
            {
                sourceData.RemoveItemFromSlot(localSlotIndex);
                sourceData.NotifyChanged();
            }

            Progress.Save("InventoryManager.DropItemFromSlot");

            if (fromHotbar) InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
            else InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);

            if (NotificationManager.Instance != null)
            {
                NotificationManager.Instance.Show($"Выброшено: {itemToDrop.itemName} x{countToDrop} в сумку", itemToDrop.icon);
            }
        }

        /// <summary>
        /// Вызывается по кнопке PlayerInventoryDropButton "Выбросить всё".
        /// </summary>
        public void DropItemsFromInventory()
        {
            if (!_isActive) return;

            var progress = Progress;
            if (progress?.mainInventoryData == null)
            {
                Debug.LogError("[InventoryManager] mainInventoryData недоступен!");
                return;
            }

            DropAllItemsToBag(
                sourceData: progress.mainInventoryData,
                ownerPlayerId: progress.PlayerId,
                unequipIfFromMainInventory: true
            );
        }

        /// <summary>
        /// Вызывается по кнопке OtherInventoryDropButton "Выбросить всё".
        /// </summary>
        public void DropItemsFromChest()
        {
            var chestUI = ChestUI.Instance;
            if (chestUI == null || ChestUIManager.Instance == null || !ChestUIManager.Instance.IsOpened)
            {
                Debug.LogError("[InventoryManager] Нет открытого чужого инвентаря!");
                return;
            }

            // Сундук — запрещено
            if (ChestUIManager.Instance.CurrentSource is ChestController)
            {
                NotificationManager.Instance?.Show("Нельзя выбросить всё из сундука.", null);
                return;
            }

            if (chestUI.Data == null)
            {
                Debug.LogError("[InventoryManager] Данные чужого инвентаря недоступны!");
                return;
            }

            if (ChestUIManager.Instance.CurrentSource is LootBag lootBag)
            {
                // Выбросить всё из сумки = удалить предметы (сумка опустеет и исчезнет)
                // Не создаём новую сумку.
                if (NetRole.IsPureClient)
                {
                    // Клиент: RPC на сервер
                    var invNetState = Progress.GetComponent<PlayerInventoryNetworkState>();
                    if (invNetState != null && invNetState.IsSpawned)
                    {
                        invNetState.RequestClearContainerServerRpc(
                            new NetworkObjectReference(lootBag.GetComponent<NetworkObject>()));
                        return;
                    }
                }
                else
                {
                    // Хост/сервер: очистить локально
                    ClearInventoryData(chestUI.Data);
                    return;
                }
            }

            DropAllItemsToBag(
                sourceData: chestUI.Data,
                ownerPlayerId: Progress.PlayerId,
                unequipIfFromMainInventory: false
            );

            // Если источник — нокаутнутое существо, обновляем его сейв,
            // чтобы при перезагрузке пустой инвентарь не вернулся.
            if (ChestUIManager.Instance.CurrentSource is Creature creature
                && !string.IsNullOrEmpty(creature.TamingInstanceId))
            {
                TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);
            }
        }

        /// <summary>
        /// Выбрасывает все предметы из указанного InventoryData в сумку перед игроком.
        /// Общая логика для «выбросить всё» из инвентаря игрока и из чужого инвентаря.
        /// </summary>
        public void DropAllItemsToBag(
            InventoryData sourceData,
            string ownerPlayerId,
            bool unequipIfFromMainInventory)
        {
            if (sourceData?.slots == null)
            {
                Debug.LogError("[InventoryManager] DropAllItemsToBag: sourceData == null!");
                return;
            }

            if (PlayerController == null)
            {
                Debug.LogError("[InventoryManager] PlayerController не найден!");
                return;
            }

            if (LootBagManager.Instance == null)
            {
                Debug.LogError("[InventoryManager] LootBagManager не найден!");
                return;
            }

            // === Собираем предметы ===
            var itemsToDrop = new List<(Item item, int count, float durability)>();
            for (int i = 0; i < sourceData.slots.Count; i++)
            {
                var slot = sourceData.slots[i];
                if (slot?.IsEmpty == false && slot.item != null && slot.count > 0)
                {
                    itemsToDrop.Add((slot.item, slot.count, slot.currentDurability));
                }
            }

            if (itemsToDrop.Count == 0)
            {
                NotificationManager.Instance?.Show("Нечего выбрасывать.", null);
                return;
            }

            // === Снимаем экипировку, если предмет из mainInventory ===
            if (unequipIfFromMainInventory && Equipment != null && Equipment.IsEquipped)
            {
                int equippedGlobalIndex = Equipment.EquippedSlotIndex;
                // Индексы 10+ принадлежат mainInventory
                if (equippedGlobalIndex >= 10)
                {
                    Equipment.Unequip();
                }
            }

            // === Позиция перед игроком ===
            Vector3 dropPosition = PlayerController.transform.position
                                 + PlayerController.transform.forward * 2f
                                 + PlayerController.transform.up * 0.5f;

            if (Physics.Raycast(dropPosition + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 10f))
            {
                dropPosition = hit.point + Vector3.up * 0.1f;
            }

            // === Создаём сумку ===
            LootBagManager.Instance.CreateLootBagFromItems(itemsToDrop, dropPosition, ownerPlayerId);

            // === Очищаем слоты ===
            for (int i = 0; i < sourceData.slots.Count; i++)
            {
                var slot = sourceData.slots[i];
                if (slot?.IsEmpty == false)
                {
                    slot.item = null;
                    slot.count = 0;
                    slot.currentDurability = -1f;
                }
            }

            sourceData.NotifyChanged();

            if (ReferenceEquals(sourceData, Progress.hotbarInventoryData))
                InventoryEventsHub.Instance?.Notify(InventoryChangeKind.HotbarInventory);
            else if (ReferenceEquals(sourceData, Progress.mainInventoryData))
                InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);


            // === СЕТЕВОЙ ПУТЬ (клиент, свой инвентарь) ===
            if (NetRole.IsPureClient)
            {
                var invNetState = Progress.GetComponent<PlayerInventoryNetworkState>();
                if (invNetState != null && invNetState.IsSpawned)
                {
                    SlotOwner owner = ReferenceEquals(sourceData, Progress.hotbarInventoryData)
                        ? SlotOwner.Hotbar
                        : SlotOwner.Inventory;

                    // Вычисляем позицию
                    Vector3 dropPosNet = PlayerController.transform.position
                                       + PlayerController.transform.forward * 2f
                                       + PlayerController.transform.up * 0.5f;
                    if (Physics.Raycast(dropPosNet + Vector3.up * 5f, Vector3.down, out RaycastHit hitNet, 10f))
                        dropPosNet = hitNet.point + Vector3.up * 0.1f;

                    // Оптимистично очистить локально
                    for (int i = 0; i < sourceData.slots.Count; i++)
                    {
                        var slot = sourceData.slots[i];
                        if (slot?.IsEmpty == false)
                        {
                            slot.item = null;
                            slot.count = 0;
                            slot.currentDurability = -1f;
                        }
                    }
                    sourceData.NotifyChanged();

                    // RPC
                    invNetState.RequestDropAllToBagServerRpc(owner, dropPosNet);
                    InventoryEventsHub.Instance?.Notify(owner == SlotOwner.Hotbar
                        ? InventoryChangeKind.HotbarInventory
                        : InventoryChangeKind.MainInventory);
                    return;
                }
            }

            NotificationManager.Instance?.Show($"Выброшено в сумку: {itemsToDrop.Count} стаков", null);
        }

        /// <summary>
        /// Вызывается по клавише InputHandler.drop "Выбросить".
        /// </summary>
        public void DropItemFromSlotByDropKey()
        {
            if (InputHandler != null && InputHandler.drop && _selectedSlotIndex > -1)
            {
                DropItemFromSlot(_selectedSlotIndex, _selectedSlotOwner);
                _selectedSlotUI?.HighLightHoverSlot(false);
                _selectedSlotIndex = -1;
                _selectedSlotOwner = SlotOwner.Inventory;
                _selectedSlotUI = null;
                InputHandler.ResetDrop();
            }
        }

        // === MOVE ===
        public void MoveAllToChest()
        {
            if (!_isActive) return;
            var chestUI = ChestUI.Instance;
            if (chestUI == null || !ChestUIManager.Instance.IsOpened)
            {
                Debug.LogError("Нет открытого сундука!");
                return;
            }
            var progress = Progress;
            if (progress == null) return;
            var playerData = progress.mainInventoryData;
            if (playerData == null)
            {
                Debug.LogError("Инвентарь игрока недоступен!");
                return;
            }
            var chestData = chestUI.Data;
            if (chestData == null)
            {
                Debug.LogError("Данные сундука недоступны!");
                return;
            }

            // === СЕТЕВОЙ ПУТЬ ===
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                var invNetState = progress.GetComponent<PlayerInventoryNetworkState>();
                var otherInvNetState = chestUI.CurrentChest?.GetComponent<InventoryNetworkState>();

                Debug.Log($"[MoveAllToChest] invNetState={(invNetState != null)}, IsSpawned={invNetState?.IsSpawned}, CurrentChest={(chestUI.CurrentChest != null)}, otherInvNetState={(otherInvNetState != null)}");

                if (invNetState != null && invNetState.IsSpawned && otherInvNetState != null)
                {
                    bool anyMoved = false;
                    for (int i = playerData.slots.Count - 1; i >= 0; i--)
                    {
                        var slot = playerData.slots[i];
                        if (slot.IsEmpty || slot.item == null || slot.count <= 0) continue;

                        // 1. СОХРАНИТЬ до удаления
                        Item item = slot.item;
                        int count = slot.count;
                        float durability = slot.currentDurability;

                        // 2. Оптимистично удалить локально
                        playerData.RemoveItemFromSlot(i);
                        playerData.NotifyChanged();

                        // 3. RPC — с СОХРАНЁННЫМИ значениями
                        invNetState.RequestRemoveItemServerRpc(SlotOwner.Inventory, i, count);

                        otherInvNetState.RequestInventoryActionServerRpc(
                            (int)InventoryAction.AddItem, -1, -1,
                            item.Id, count);

                        NotificationManager.Instance?.Show(
                            $"Перемещено: {item.itemName} x{count}", item.icon);
                        anyMoved = true;
                    }

                    if (anyMoved)
                    {
                        progress.Save("InventoryManager.MoveAllToChest.Network");
                    }
                    return;
                }
            }

            // === СИНГЛПЛЕЕР / ХОСТ ===
            var movedItems = playerData.TransferAllTo(chestData);
            foreach (var kvp in movedItems)
            {
                NotificationManager.Instance?.Show(
                    $"Перемещено: {kvp.Key.itemName} x{kvp.Value}",
                    kvp.Key.icon
                );
            }

        }

        public void MoveAllToPlayer()
        {
            if (!_isActive) return;

            var chestUI = ChestUI.Instance;
            if (chestUI == null || ChestUIManager.Instance == null || !ChestUIManager.Instance.IsOpened)
            {
                Debug.LogError("[InventoryManager] Нет открытого сундука!");
                return;
            }

            var progress = Progress;
            if (progress == null) return;

            var chestData = chestUI.Data;
            if (chestData == null)
            {
                Debug.LogError("[InventoryManager] Данные сундука недоступны!");
                return;
            }

            // === СЕТЕВОЙ ПУТЬ (клиент) ===
            // На клиенте нельзя менять контейнер и инвентарь локально — сервер источник истины.
            // Используем готовый атомарный RPC RequestMoveAllFromContainerServerRpc.
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                var invNetState = progress.GetComponent<PlayerInventoryNetworkState>();
                var containerNetObj = chestUI.CurrentChest != null
                    ? chestUI.CurrentChest.GetComponent<NetworkObject>()
                    : null;

                Debug.Log($"[MoveAll][Client] invNetState={(invNetState != null)}, spawned={invNetState?.IsSpawned}, " +
                          $"CurrentChest={(chestUI.CurrentChest != null)}, containerNetObj={(containerNetObj != null)}, " +
                          $"chestDataSlots={chestData.slots.Count}");

                if (invNetState != null && invNetState.IsSpawned && containerNetObj != null)
                {
                    invNetState.RequestMoveAllFromContainerServerRpc(new NetworkObjectReference(containerNetObj));
                    // NotificationManager.Instance?.Show("Забираю всё из контейнера...", null);
                    return;
                }
            }

            // === СИНГЛПЛЕЕР / ХОСТ ===
            var movedItems = chestUI.MoveAllToPlayer();
            foreach (var kvp in movedItems)
            {
                NotificationManager.Instance?.Show(
                    $"Добавлено: {kvp.Key.itemName} x{kvp.Value}",
                    kvp.Key.icon
                );
            }
        }


        // === Экипирует сохраненный инструмент при загрузке ===
        public void EquipSavedEquippedItem(PlayerSaveData saveData)
        {
            if (saveData == null) return;
            if (Equipment == null) return;

            int savedIndex = saveData.equippedSlotIndex;
            if (savedIndex <= -1) return;

            SlotOwner owner = saveData.equippedSlotOwner;
            int localSlotIndex = GetLocalSlotIndex(savedIndex, owner);
            if (localSlotIndex < 0) return;

            SelectSlot(localSlotIndex, owner);

            InventorySlot slot = GetSlotByIndex(localSlotIndex);
            if (slot != null && !slot.IsEmpty && slot.item != null)
            {
                Equipment.Equip(slot.item, savedIndex);
            }
        }

        public void SaveEquippedItem(PlayerSaveData saveData)
        {
            if (Equipment != null && Equipment.IsEquipped)
            {
                int globalIdx = Equipment.EquippedSlotIndex;
                saveData.equippedSlotIndex = globalIdx;

                // Владелец определяется по глобальному индексу, а не по _selectedSlotOwner
                saveData.equippedSlotOwner = (globalIdx >= 0 && globalIdx < 10)
                    ? SlotOwner.Hotbar
                    : SlotOwner.Inventory;
            }
            else
            {
                // Ничего не экипировано — сбрасываем
                saveData.equippedSlotIndex = -1;
                saveData.equippedSlotOwner = SlotOwner.Hotbar;
            }
        }

        // === Ремонт предмета ===
        public void TryRepairItem(int slotIndex, SlotOwner owner)
        {
            if (!_isActive) return;

            InventorySlot slot = GetSlotByIndex(slotIndex);
            if (slot == null || slot.IsEmpty || slot.currentDurability < 0) return;
            if (slot.currentDurability >= slot.item.maxDurability)
            {
                NotificationManager.Instance.Show("Предмет не требует ремонта.", null);
                return;
            }

            // 1. Находим рецепт
            var recipeDb = GameAssets.Instance?.RecipeDatabase;
            if (recipeDb == null)
            {
                Debug.LogError("[InventoryManager] RecipeDatabase недоступна!");
                return;
            }
            Recipe recipe = recipeDb.GetRecipeForItem(slot.item);

            if (recipe == null)
            {
                NotificationManager.Instance.Show("Этот предмет нельзя починить.", null);
                return;
            }

            // 2. Проверяем ресурсы (умножаем стоимость крафта на 0.5f)
            var invData = Progress.mainInventoryData;
            float repairMultiplier = invData.GetRepairMultiplier(slot.item.maxDurability, slot.currentDurability);

            if (invData.HasIngredientsForRepair(recipe, repairMultiplier))
            {
                // 3. Расходуем ресурсы
                invData.ConsumeRepairIngredients(recipe, repairMultiplier);

                // 4. Чиним
                slot.currentDurability = slot.item.maxDurability;

                NotificationManager.Instance.Show($"{slot.item.itemName} починен!", slot.item.icon);

                var removed = new List<(int amount, Item item)>();
                foreach (var ing in recipe.ingredients)
                {
                    if (ing.item == null || ing.amount <= 0) continue;

                    int actual = invData.GetRepairAmount(ing.amount, repairMultiplier);
                    if (actual <= 0) continue;

                    removed.Add((actual, ing.item));
                }
                foreach (var ing in removed)
                {
                    NotificationManager.Instance?.Show($"Удалено: {ing.amount}x {ing.item.itemName}", ing.item.icon);
                }

                // 5. Обновляем UI
                RefreshAllUIs();
                Progress.Save("InventoryManager.Repair");
                InventoryEventsHub.Instance?.Notify(InventoryChangeKind.MainInventory);
            }
            else
            {
                NotificationManager.Instance.Show("Недостаточно ресурсов для ремонта!", null);
            }
        }

        private void ClearInventoryData(InventoryData data)
        {
            if (data?.slots == null) return;
            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                slot.item = null;
                slot.count = 0;
                slot.currentDurability = -1f;
            }
            data.NotifyChanged();
        }

        /// <summary>
        /// Снимает подписки и убирает UI. Ссылки берём из кэша Awake —
        /// во время OnDestroy соседние компоненты могут быть уже уничтожены.
        /// </summary>
        private void OnDestroy()
        {
            UnsubscribeEvents();
            DestroyView();
            _isActive = false;
            _isBound = false;
        }

        // Обновление UI при смене экипировки/строительства.
        // InventoryUI/HotbarUI/CraftingUI/EngramUI сами подписаны на InventoryEventsHub,
        // поэтому здесь достаточно обновить строки статов через view.
        public void RefreshAllUIs()
        {
            _view?.RefreshPlayerStatsDisplay();
        }
    }
}