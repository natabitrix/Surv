// Assets/Scripts/Player/PlayerInventoryNetworkState.cs
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Loot;
using Assets.Scripts.UI.Notifications;
using Newtonsoft.Json;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Сетевой слой инвентаря игрока (main + hotbar + экипировка).
    /// Server-authoritative: все мутации через RPC.
    /// Клиент при Configure шлёт RequestInitialInventoryServerRpc.
    /// Оптимистичный UI: клиент применяет изменения локально сразу,
    /// серверная репликация через OnListChanged корректирует при рассинхроне.
    /// </summary>
    // [RequireComponent(typeof(NetworkObject))]
    public class PlayerInventoryNetworkState : NetworkBehaviour
    {
        // === Константы размеров (единое место изменения) ===
        private const int HOTBAR_SIZE = 10;
        // MainInventorySize берётся из PlayerProgress.INVENTORY_SIZE при инициализации

        // === Сетевые переменные ===
        [Header("Main Inventory")]
        public NetworkList<InventoryNetworkState.SlotData> MainSlots = new(
            null,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Hotbar")]
        public NetworkList<InventoryNetworkState.SlotData> HotbarSlots = new(
            null,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Hotbar Preferences")]
        public NetworkVariable<FixedString512Bytes> HotbarSlotMapJson = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Equipment")]
        public NetworkVariable<int> EquippedSlotIndex = new(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<SlotOwner> EquippedSlotOwner = new(
            SlotOwner.Hotbar,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Структура для передачи результата
        public struct MovedItemInfo : INetworkSerializable, System.IEquatable<MovedItemInfo>
        {
            public FixedString64Bytes ItemId;
            public int Count;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref ItemId);
                serializer.SerializeValue(ref Count);
            }

            public bool Equals(MovedItemInfo other) => ItemId.Equals(other.ItemId) && Count == other.Count;
            public override bool Equals(object obj) => obj is MovedItemInfo other && Equals(other);
            public override int GetHashCode() => System.HashCode.Combine(ItemId.GetHashCode(), Count);
        }

        // === Локальные ссылки ===
        private PlayerProgress _progress;
        private bool _isInitialized;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            _progress = GetComponent<PlayerProgress>();
            if (_progress == null)
            {
                Debug.LogError("[PlayerInvNetState] PlayerProgress not found!", this);
                return;
            }

            if (IsServer)
            {
                // Сервер: подписываемся на локальные изменения InventoryData
                // чтобы синхронизировать их в NetworkList (для хоста/синглплеера)
                // Для клиентов сервер получает данные только через RPC
                SubscribeToLocalChanges();
            }
            else
            {
                // Клиент: подписываемся на сетевые изменения
                MainSlots.OnListChanged += OnMainSlotsChanged;
                HotbarSlots.OnListChanged += OnHotbarSlotsChanged;
                HotbarSlotMapJson.OnValueChanged += OnHotbarMapChanged;
                EquippedSlotIndex.OnValueChanged += OnEquipmentChanged;
                EquippedSlotOwner.OnValueChanged += OnEquipmentChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer)
            {
                MainSlots.OnListChanged -= OnMainSlotsChanged;
                HotbarSlots.OnListChanged -= OnHotbarSlotsChanged;
                HotbarSlotMapJson.OnValueChanged -= OnHotbarMapChanged;
                EquippedSlotIndex.OnValueChanged -= OnEquipmentChanged;
                EquippedSlotOwner.OnValueChanged -= OnEquipmentChanged;
            }
            else
            {
                UnsubscribeFromLocalChanges();
            }

            base.OnNetworkDespawn();
        }

        // ==========================================
        // === КЛИЕНТ: Проекция NetworkList → InventoryData ===
        // ==========================================

        private void OnMainSlotsChanged(NetworkListEvent<InventoryNetworkState.SlotData> changeEvent)
        {
            if (IsServer) return;
            ApplyNetworkListToData(MainSlots, _progress?.mainInventoryData);
        }

        private void OnHotbarSlotsChanged(NetworkListEvent<InventoryNetworkState.SlotData> changeEvent)
        {
            if (IsServer) return;
            ApplyNetworkListToData(HotbarSlots, _progress?.hotbarInventoryData);
        }

        private void OnHotbarMapChanged(FixedString512Bytes previous, FixedString512Bytes current)
        {
            if (IsServer || _progress == null) return;
            var map = DeserializeHotbarMap(current.ToString());

            // Тихая запись: не триггерит Save/RPC, только обновляет локальные данные + UI
            _progress.ApplyHotbarSlotMapSilent(map);
        }

        private void OnEquipmentChanged(int prevIdx, int newIdx)
        {
            // Оборудование пока только синхронизируется.
            // Визуал будет в этапе Equipment.
            // Здесь можно обновить UI, если нужно показать "что у болванчика в руках".
        }

        private void OnEquipmentChanged(SlotOwner prev, SlotOwner next) => OnEquipmentChanged(-1, -1);

        private void ApplyNetworkListToData(NetworkList<InventoryNetworkState.SlotData> netList, InventoryData data)
        {
            if (data == null || netList == null) return;

            // === ФИКС: Для инвентаря игрока размер ВСЕГДА фиксирован ===
            // NetworkList может прийти пустым (до первой репликации) или с другим размером.
            // Мы НИКОГДА не меняем размер InventoryData игрока — только обновляем содержимое.
            // Это предотвращает ArgumentOutOfRangeException в ToSerializable() при Save().
            int expectedSize = ReferenceEquals(data, _progress?.mainInventoryData)
                ? PlayerProgress.INVENTORY_SIZE
                : 10; // hotbar

            // Если NetworkList пустой (ещё не реплицирован) — пропускаем обновление,
            // но НЕ очищаем локальные данные.
            if (netList.Count == 0) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null) return;

            // Обновляем только существующие слоты, не меняя размер
            int count = Mathf.Min(netList.Count, data.slots.Count);
            for (int i = 0; i < count; i++)
            {
                var netSlot = netList[i];
                var localSlot = data.slots[i];
                string itemId = netSlot.ItemId.ToString();
                if (netSlot.Count <= 0 || string.IsNullOrEmpty(itemId))
                {
                    localSlot.item = null;
                    localSlot.count = 0;
                    localSlot.currentDurability = -1f;
                }
                else
                {
                    itemDb.TryGetValue(itemId, out var item);
                    localSlot.item = item;
                    localSlot.count = netSlot.Count;
                    localSlot.currentDurability = netSlot.Durability;
                }
            }

            data.NotifyChanged();

            // === УВЕДОМИТЬ UI ===
            bool isHotbar = ReferenceEquals(data, _progress?.hotbarInventoryData);
            InventoryEventsHub.Instance?.Notify(isHotbar ? InventoryChangeKind.HotbarInventory : InventoryChangeKind.MainInventory);
        }

        // ==========================================
        // === СЕРВЕР: InventoryData → NetworkList ===
        // ==========================================

        private void SubscribeToLocalChanges()
        {
            if (_progress == null) return;
            if (_progress.mainInventoryData != null)
                _progress.mainInventoryData.OnInventoryChanged += SyncMainToNetwork;
            if (_progress.hotbarInventoryData != null)
                _progress.hotbarInventoryData.OnInventoryChanged += SyncHotbarToNetwork;
        }

        private void UnsubscribeFromLocalChanges()
        {
            if (_progress == null) return;
            if (_progress.mainInventoryData != null)
                _progress.mainInventoryData.OnInventoryChanged -= SyncMainToNetwork;
            if (_progress.hotbarInventoryData != null)
                _progress.hotbarInventoryData.OnInventoryChanged -= SyncHotbarToNetwork;
        }

        private void SyncMainToNetwork() => SyncDataToNetworkList(_progress?.mainInventoryData, MainSlots);
        private void SyncHotbarToNetwork() => SyncDataToNetworkList(_progress?.hotbarInventoryData, HotbarSlots);

        private void SyncDataToNetworkList(InventoryData data, NetworkList<InventoryNetworkState.SlotData> netList)
        {
            if (!IsServer || data == null || netList == null) return;

            if (netList.Count != data.slots.Count)
            {
                netList.Clear();
                for (int i = 0; i < data.slots.Count; i++)
                    netList.Add(ToSlotData(data.slots[i]));
            }
            else
            {
                for (int i = 0; i < data.slots.Count; i++)
                {
                    var newData = ToSlotData(data.slots[i]);
                    if (!netList[i].Equals(newData))
                        netList[i] = newData;
                }
            }
        }

        private static InventoryNetworkState.SlotData ToSlotData(InventorySlot slot)
        {
            if (slot == null || slot.IsEmpty)
                return new InventoryNetworkState.SlotData { ItemId = default, Count = 0, Durability = -1f };

            return new InventoryNetworkState.SlotData
            {
                ItemId = new FixedString64Bytes(slot.item?.Id ?? ""),
                Count = slot.count,
                Durability = slot.currentDurability
            };
        }

        // ==========================================
        // === RPC: Инициализация ===
        // ==========================================

        /// <summary>
        /// Клиент при Configure шлёт полное состояние инвентаря на сервер.
        /// Сервер применяет → репликация на всех.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestInitialInventoryServerRpc(
            InventoryNetworkState.SlotData[] mainSlots,
            InventoryNetworkState.SlotData[] hotbarSlots,
            FixedString512Bytes hotbarMapJson,
            int equippedIndex,
            SlotOwner equippedOwner,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            MainSlots.Clear();
            foreach (var s in mainSlots) MainSlots.Add(s);

            HotbarSlots.Clear();
            foreach (var s in hotbarSlots) HotbarSlots.Add(s);

            HotbarSlotMapJson.Value = hotbarMapJson;
            EquippedSlotIndex.Value = equippedIndex;
            EquippedSlotOwner.Value = equippedOwner;

            if (_progress != null)
            {
                // 1. Отписаться от старых InventoryData (если они есть)
                UnsubscribeFromLocalChanges();

                // 2. Пересоздать / очистить с правильным размером
                if (_progress.mainInventoryData == null
                    || _progress.mainInventoryData.slots == null
                    || _progress.mainInventoryData.slots.Count != PlayerProgress.INVENTORY_SIZE)
                {
                    _progress.mainInventoryData = new InventoryData(PlayerProgress.INVENTORY_SIZE);
                }

                if (_progress.hotbarInventoryData == null
                    || _progress.hotbarInventoryData.slots == null
                    || _progress.hotbarInventoryData.slots.Count != 10)
                {
                    _progress.hotbarInventoryData = new InventoryData(10);
                }

                // 3. Подписаться на новые
                SubscribeToLocalChanges();

                // 4. Применить данные клиента
                ApplyNetworkListToDataLocal(MainSlots, _progress.mainInventoryData);
                ApplyNetworkListToDataLocal(HotbarSlots, _progress.hotbarInventoryData);

                // 5. Синхронизировать NetworkList с mainInventoryData (данными клиента)
                // ApplyNetworkListToDataLocal не вызывает NotifyChanged, поэтому явно.
                SyncMainToNetwork();
                SyncHotbarToNetwork();
            }

            // Debug.Log($"[PlayerInvNetState] Initial inventory received from {sender.PlayerId}");
        }

        // ==========================================
        // === RPC: МУТАЦИИ ИНВЕНТАРЯ ИГРОКА ===
        // ==========================================

        /// <summary>
        /// Добавить предмет в инвентарь игрока (подбор из мира / получение из чужого инвентаря).
        /// Клиент применяет оптимистично ДО отправки RPC.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestAddItemServerRpc(
            string itemId, int count, float durability,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null || !itemDb.TryGetValue(itemId, out var item)) return;

            int added = _progress.AddItemToPlayerInventory(item, count, durability);
            if (added > 0)
            {
                // SyncToNetworkList вызывается автоматически через подписку OnInventoryChanged
                Debug.Log($"[PlayerInvNet] AddItem: {itemId} x{added} for {sender.PlayerId}");
            }
        }

        /// <summary>
        /// Удалить предмет из слота (выброс / использование / крафт).
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestRemoveItemServerRpc(
            SlotOwner owner, int slotIndex, int count,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            var data = owner == SlotOwner.Hotbar
                ? _progress.hotbarInventoryData
                : _progress.mainInventoryData;

            if (data == null || slotIndex < 0 || slotIndex >= data.slots.Count) return;
            if (count <= 0) return;

            data.RemoveItemFromSlot(slotIndex, count);
            // OnInventoryChanged → SyncToNetworkList (автоматически)
        }

        /// <summary>
        /// Переместить предмет между слотами (main ↔ hotbar, swap, stack).
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestMoveItemServerRpc(
            SlotOwner fromOwner, int fromIndex,
            SlotOwner toOwner, int toIndex,
            int count,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            var fromData = fromOwner == SlotOwner.Hotbar
                ? _progress.hotbarInventoryData
                : _progress.mainInventoryData;
            var toData = toOwner == SlotOwner.Hotbar
                ? _progress.hotbarInventoryData
                : _progress.mainInventoryData;

            if (fromData == null || toData == null) return;
            if (fromIndex < 0 || fromIndex >= fromData.slots.Count) return;
            if (toIndex < 0 || toIndex >= toData.slots.Count) return;
            if (count <= 0) return;

            var fromSlot = fromData.slots[fromIndex];
            var toSlot = toData.slots[toIndex];

            if (fromSlot.IsEmpty || fromSlot.item == null) return;

            // Пустой целевой — перенос
            if (toSlot.IsEmpty)
            {
                int moveCount = Mathf.Min(count, fromSlot.count);
                toSlot.item = fromSlot.item;
                toSlot.count = moveCount;
                toSlot.currentDurability = fromSlot.currentDurability;
                fromSlot.count -= moveCount;
                if (fromSlot.count <= 0)
                {
                    fromSlot.item = null;
                    fromSlot.count = 0;
                    fromSlot.currentDurability = -1f;
                }
            }
            // Тот же предмет — стакаем
            else if (toSlot.item == fromSlot.item && toSlot.item.maxStack > 1)
            {
                int space = toSlot.item.maxStack - toSlot.count;
                int add = Mathf.Min(space, Mathf.Min(count, fromSlot.count));
                toSlot.count += add;
                fromSlot.count -= add;
                if (fromSlot.count <= 0)
                {
                    fromSlot.item = null;
                    fromSlot.count = 0;
                    fromSlot.currentDurability = -1f;
                }
            }
            // Swap
            else
            {
                var tempItem = toSlot.item;
                var tempCount = toSlot.count;
                var tempDur = toSlot.currentDurability;

                toSlot.item = fromSlot.item;
                toSlot.count = fromSlot.count;
                toSlot.currentDurability = fromSlot.currentDurability;

                fromSlot.item = tempItem;
                fromSlot.count = tempCount;
                fromSlot.currentDurability = tempDur;
            }

            fromData.NotifyChanged();
            if (!ReferenceEquals(fromData, toData))
                toData.NotifyChanged();
        }

        /// <summary>
        /// Назначить/снять предпочтение хотбара для предмета.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestSetHotbarPreferenceServerRpc(
            string itemId, int slotIndex, bool remove,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null) return;

            if (remove)
            {
                if (itemDb.TryGetValue(itemId, out var item))
                    _progress.UnmarkItemAsHotbarPreferred(item);
            }
            else
            {
                if (itemDb.TryGetValue(itemId, out var item))
                    _progress.MarkItemAsHotbarPreferred(item, slotIndex);
            }

            // Синхронизируем карту хотбара
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(
                _progress.HotbarSlotMap ?? new System.Collections.Generic.Dictionary<string, int>());
            HotbarSlotMapJson.Value = new FixedString512Bytes(json);
        }

        /// <summary>
        /// Атомарный перенос всех предметов из внешнего контейнера в инвентарь игрока.
        /// Сервер сам решает, что поместилось, и реплицирует корректное состояние.
        /// Клиент НЕ делает оптимистичных изменений сундука — ждёт репликацию.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestMoveAllFromContainerServerRpc(
            NetworkObjectReference containerNetObjRef,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            if (!containerNetObjRef.TryGet(out NetworkObject containerNetObj)) return;

            var chestInv = containerNetObj.GetComponent<ChestInventory>();
            if (chestInv?.Data == null) return;

            float dist = Vector3.Distance(sender.transform.position, containerNetObj.transform.position);
            if (dist > 10f) return;

            var sourceData = chestInv.Data;
            bool anyMoved = false;

            // === Собираем список перемещённого ===
            var movedItems = new List<(Item item, int count)>();
            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;

            for (int i = sourceData.slots.Count - 1; i >= 0; i--)
            {
                var slot = sourceData.slots[i];
                if (slot.IsEmpty || slot.item == null || slot.count <= 0) continue;

                int added = _progress.AddItemToPlayerInventory(slot.item, slot.count, slot.currentDurability);
                if (added > 0)
                {
                    // Найти или добавить в список
                    int idx = movedItems.FindIndex(x => x.item == slot.item);
                    if (idx >= 0)
                        movedItems[idx] = (movedItems[idx].item, movedItems[idx].count + added);
                    else
                        movedItems.Add((slot.item, added));

                    sourceData.RemoveItemFromSlot(i, added);
                    anyMoved = true;
                }
            }

            if (anyMoved)
            {
                sourceData.NotifyChanged();
                chestInv.SaveToDisk();
                _progress.Save("PlayerInvNet.MoveAllFromContainer");

                var creature = containerNetObj.GetComponent<Creature>();
                if (creature != null && !string.IsNullOrEmpty(creature.TamingInstanceId))
                    TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);

                // === Отправить список клиенту (владельцу) ===
                var netList = new MovedItemInfo[movedItems.Count];
                for (int i = 0; i < movedItems.Count; i++)
                {
                    netList[i] = new MovedItemInfo
                    {
                        ItemId = new FixedString64Bytes(movedItems[i].item.Id),
                        Count = movedItems[i].count
                    };
                }

                // SendTo.Owner — только владельцу этого PlayerInventoryNetworkState
                MoveAllFromContainerResultClientRpc(netList);
            }
        }

        /// <summary>
        /// Клиентский RPC: сервер сообщает владельцу, какие предметы были перемещены
        /// из контейнера в инвентарь игрока (результат RequestMoveAllFromContainerServerRpc).
        /// Вызывается только для владельца (SendTo.Owner) после успешного переноса.
        /// Клиент показывает уведомления по каждому типу предмета (иконка + название + количество).
        /// </summary>
        [Rpc(SendTo.Owner)]
        private void MoveAllFromContainerResultClientRpc(MovedItemInfo[] movedItems)
        {
            if (movedItems == null || movedItems.Length == 0) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null) return;

            foreach (var info in movedItems)
            {
                if (itemDb.TryGetValue(info.ItemId.ToString(), out var item) && item != null)
                {
                    NotificationManager.Instance?.Show(
                        $"Добавлено: {item.itemName} x{info.Count}", item.icon);
                }
            }
        }

        /// <summary>
        /// Выбросить ОДИН слот (часть или весь стак) из инвентаря игрока в сумку.
        /// Вызывается из InventoryManager.DropItemFromSlot (кнопка «Выбросить» / клавиша O).
        /// Параметры: owner (Hotbar/Inventory), slotIndex, count (сколько из слота), dropPosition.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestDropSlotToBagServerRpc(
            SlotOwner owner, int slotIndex, int count,
            Vector3 dropPosition,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            // Получить предмет из инвентаря болванчика
            var data = owner == SlotOwner.Hotbar ? _progress.hotbarInventoryData : _progress.mainInventoryData;
            if (data == null || slotIndex < 0 || slotIndex >= data.slots.Count) return;

            var slot = data.slots[slotIndex];
            if (slot.IsEmpty || slot.item == null) return;

            int dropCount = Mathf.Min(count, slot.count);
            if (dropCount <= 0) return;

            // Создать сумку
            var items = new List<(Item item, int count, float durability)>
            {
                (slot.item, dropCount, slot.currentDurability)
            };

            LootBagManager.Instance?.CreateLootBagFromItems(items, dropPosition, sender.PlayerId);

            // Удалить из инвентаря болванчика
            data.RemoveItemFromSlot(slotIndex, dropCount);

            _progress.Save("PlayerInvNet.DropItemToBag");
        }

        /// <summary>
        /// Очистить контейнер (сумку/сундук/труп/существо) — удалить всё содержимое
        /// без создания новой сумки. Используется для «Выбросить всё» из сумки
        /// (предметы исчезают окончательно, сумка опустевает и деспавнится).
        /// Сервер очищает InventoryData → NotifyChanged → LootBag сам вызывает ForceDespawn.
        /// Валидация: отправитель — владелец, дистанция до контейнера ≤ 10 м.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestClearContainerServerRpc(
            NetworkObjectReference containerNetObjRef,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            if (!containerNetObjRef.TryGet(out NetworkObject containerNetObj)) return;

            var chestInv = containerNetObj.GetComponent<ChestInventory>();
            if (chestInv?.Data == null) return;

            float dist = Vector3.Distance(sender.transform.position, containerNetObj.transform.position);
            if (dist > 10f) return;

            // Очистить все слоты
            for (int i = 0; i < chestInv.Data.slots.Count; i++)
            {
                var slot = chestInv.Data.slots[i];
                slot.item = null;
                slot.count = 0;
                slot.currentDurability = -1f;
            }
            chestInv.Data.NotifyChanged();

            // LootBag сам вызовет ForceDespawn (сумка пуста → OnInventoryChanged → ForceDespawn)
        }

        /// <summary>
        /// Выбросить ВСЁ содержимое инвентаря игрока (main или hotbar) в одну сумку.
        /// Вызывается из InventoryManager.DropAllItemsToBag (кнопка «Выбросить всё»).
        /// Параметры: owner (Hotbar/Inventory), dropPosition.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestDropAllToBagServerRpc(
            SlotOwner owner,
            Vector3 dropPosition,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _progress == null) return;
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            // Античит: dropPosition близко к игроку
            float dist = Vector3.Distance(sender.transform.position, dropPosition);
            if (dist > 10f) return;

            var data = owner == SlotOwner.Hotbar ? _progress.hotbarInventoryData : _progress.mainInventoryData;
            if (data == null) return;

            var items = new List<(Item item, int count, float durability)>();
            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                if (slot.IsEmpty || slot.item == null || slot.count <= 0) continue;
                items.Add((slot.item, slot.count, slot.currentDurability));
            }

            if (items.Count == 0) return;

            LootBagManager.Instance?.CreateLootBagFromItems(items, dropPosition, sender.PlayerId);

            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                if (!slot.IsEmpty)
                {
                    slot.item = null;
                    slot.count = 0;
                    slot.currentDurability = -1f;
                }
            }
            data.NotifyChanged();

            _progress.Save("PlayerInvNet.DropAllToBag");
        }


        [Rpc(SendTo.Owner)]
        public void ShowPickupNotificationClientRpc(
            FixedString64Bytes itemId, int count,
            RpcParams rpcParams = default)
        {
            if (IsServer) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null) return;
            if (!itemDb.TryGetValue(itemId.ToString(), out var item) || item == null) return;

            NotificationManager.Instance?.Show(
                $"Добавлено: {count}x {item.itemName}", item.icon);
        }

        // ==========================================
        // === Утилиты ===
        // ==========================================

        private Dictionary<string, int> DeserializeHotbarMap(string json)
        {
            if (string.IsNullOrEmpty(json)) return new Dictionary<string, int>();
            try { return JsonConvert.DeserializeObject<Dictionary<string, int>>(json); }
            catch { return new Dictionary<string, int>(); }
        }

        /// <summary>
        /// Применяет NetworkList к локальному InventoryData на сервере
        /// БЕЗ вызова NotifyChanged (чтобы не зациклить подписку).
        /// НИКОГДА не меняет размер InventoryData игрока — только обновляет содержимое.
        /// </summary>
        private void ApplyNetworkListToDataLocal(NetworkList<InventoryNetworkState.SlotData> netList, InventoryData data)
        {
            if (data == null || netList == null) return;
            if (netList.Count == 0) return;

            if (data.slots == null || data.slots.Count == 0)
            {
                Debug.LogError($"[ApplyNetworkListToDataLocal] data.slots.Count == 0, а netList.Count == {netList.Count}. " +
                               $"InventoryData не инициализирован с правильным размером!");
                return;
            }

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null) return;

            // Обновляем только существующие слоты, не меняя размер
            int count = Mathf.Min(netList.Count, data.slots.Count);
            for (int i = 0; i < count; i++)
            {
                var netSlot = netList[i];
                var localSlot = data.slots[i];
                string itemId = netSlot.ItemId.ToString();
                if (netSlot.Count <= 0 || string.IsNullOrEmpty(itemId))
                {
                    localSlot.item = null;
                    localSlot.count = 0;
                    localSlot.currentDurability = -1f;
                }
                else
                {
                    itemDb.TryGetValue(itemId, out var item);
                    localSlot.item = item;
                    localSlot.count = netSlot.Count;
                    localSlot.currentDurability = netSlot.Durability;
                }
            }
            // Debug.Log($"[ApplyNetworkListToDataLocal] netList.Count={netList.Count}, data.slots.Count={data.slots.Count}");
        }

        private static PlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var p in PlayerController.AllPlayers)
            {
                if (p == null) continue;
                var netObj = p.GetComponent<NetworkObject>();
                if (netObj != null && netObj.OwnerClientId == clientId) return p;
            }
            return null;
        }
    }
}