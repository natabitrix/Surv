// Assets/Scripts/InventorySystem/InventoryNetworkState.cs
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Assets.Scripts.Items;
using Assets.Scripts.Core;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;
using Assets.Scripts.UI.Notifications;

namespace Assets.Scripts.InventorySystem
{
    /// <summary>
    /// Сетевая репликация содержимого инвентаря (ChestInventory).
    /// 
    /// Сервер — источник истины (InventoryData). При изменении InventoryData
    /// сервер обновляет NetworkList&lt;SlotData&gt; → репликация на клиентов.
    /// Клиент читает NetworkList → обновляет свою проекцию InventoryData.
    /// 
    /// Мутации (положить / забрать / переместить) — только на сервере (через RPC).
    /// В синглплеере NetworkManager == null → NetworkList не активен,
    /// InventoryData работает локально (как раньше).
    /// </summary>
    public class InventoryNetworkState : NetworkBehaviour
    {
        /// <summary>Слот инвентаря — сериализуемая структура для NetworkList.</summary>
        public struct SlotData : INetworkSerializable, System.IEquatable<SlotData>
        {
            public FixedString64Bytes ItemId;
            public int Count;
            public float Durability;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref ItemId);
                serializer.SerializeValue(ref Count);
                serializer.SerializeValue(ref Durability);
            }

            public bool Equals(SlotData other)
            {
                return ItemId.Equals(other.ItemId)
                    && Count == other.Count
                    && Mathf.Approximately(Durability, other.Durability);
            }

            public override bool Equals(object obj) => obj is SlotData other && Equals(other);

            public override int GetHashCode()
            {
                return System.HashCode.Combine(ItemId.GetHashCode(), Count, Durability);
            }
        }

        /// <summary>Размер инвентаря (число слотов).</summary>
        public NetworkVariable<int> Size = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Ключ сохранения (ChestInventory.saveKey).</summary>
        public NetworkVariable<FixedString64Bytes> SaveKey = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Содержимое инвентаря (реплицируется).</summary>
        public NetworkList<SlotData> Slots = new(
            null,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private ChestInventory _inventory;
        private InventoryData _boundData;
        private bool _bound;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            _inventory = GetComponent<ChestInventory>();

            if (IsServer)
            {
                // Если ChestInventory уже есть на момент спавна (например, с префаба) — bind.
                TryBindServer();
            }
            else
            {
                // Клиент: слушаем изменения NetworkList → обновляем проекцию InventoryData.
                Slots.OnListChanged += OnSlotsChanged;
                ApplyNetworkListToInventoryData();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer)
                Slots.OnListChanged -= OnSlotsChanged;

            UnbindFromInventoryData();
            _inventory = null;
            _bound = false;

            base.OnNetworkDespawn();
        }

        /// <summary>
        /// Вызывается ChestInventory.Initialize (на сервере), когда инвентарь готов.
        /// Явная точка привязки: сервер получает InventoryData → подписывается → sync.
        /// </summary>
        public void OnInventoryReady()
        {
            if (IsServer)
                TryBindServer();
            else
                ApplyNetworkListToInventoryData();
        }
        
        private void TryBindServer()
        {

            if (!IsServer) return;
            if (_bound) { Debug.Log($"[InventoryNetworkState.TryBindServer] _bound = true"); return; }
            if (_inventory == null) _inventory = GetComponent<ChestInventory>();
            if (_inventory == null) { Debug.Log($"[InventoryNetworkState.TryBindServer] _inventory = null"); return; }
            if (_inventory.Data == null) { Debug.Log($"[InventoryNetworkState.TryBindServer] _inventory.Data = null"); return; }

            BindToInventoryData();
            SyncInventoryToNetworkList();
            _bound = true;
        }

        // ==========================================
        // === СЕРВЕР: InventoryData → NetworkList ===
        // ==========================================

        private void BindToInventoryData()
        {
            if (_inventory == null) { Debug.Log($"[InventoryNetworkState.BindToInventoryData] _inventory = null"); return; }
            if (_inventory.Data == null) { Debug.Log($"[InventoryNetworkState.BindToInventoryData] _inventory.Data = null"); return; }

            var data = _inventory.Data;

            _boundData = data;
            _boundData.OnInventoryChanged += OnServerInventoryChanged;

            Size.Value = data.size;
            SaveKey.Value = new FixedString64Bytes(_inventory.saveKey ?? "");
        }

        private void UnbindFromInventoryData()
        {
            if (_boundData != null)
            {
                _boundData.OnInventoryChanged -= OnServerInventoryChanged;
                _boundData = null;
            }
        }

        /// <summary>InventoryData изменился на сервере → обновляем NetworkList.</summary>
        private void OnServerInventoryChanged()
        {
            if (!IsServer) return;

            // Debug.Log($"OnServerInventoryChanged");

            if (_inventory == null) { Debug.Log($"[InventoryNetworkState.OnServerInventoryChanged] _inventory = null"); return; }
            if (_inventory.Data == null) { Debug.Log($"[InventoryNetworkState.OnServerInventoryChanged] _inventory.Data = null"); return; }

            SyncInventoryToNetworkList();

            // Сохраняем при изменении инвентаря (надёжнее, чем раз в 10 с).
            // InventoryData меняется редко (мутации через RPC) — нагрузка минимальна.

            // === СОХРАНЕНИЕ СУНДУКА ===
            // Сохраняем на диск при любом изменении (мутации редки — нагрузка минимальна).
            _inventory.SaveToDisk();

            var creature = GetComponent<Creature>();
            if (creature != null && !string.IsNullOrEmpty(creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);
        }

        /// <summary>Полная перезапись NetworkList из InventoryData (сервер).</summary>
        private void SyncInventoryToNetworkList()
        {
            if (!IsServer) return;

            if (_inventory == null) { Debug.Log($"[InventoryNetworkState.SyncInventoryToNetworkList] _inventory = null"); return; }
            if (_inventory.Data == null) { Debug.Log($"[InventoryNetworkState.SyncInventoryToNetworkList] _inventory.Data = null"); return; }

            var data = _inventory.Data;
            Size.Value = data.size;

            // Простая стратегия: полная перезапись.
            // Инвентарь существа — маленький (100 слотов), дёшево.
            // Оптимизация (дифф) — позже, если будет нужно.
            if (Slots.Count != data.slots.Count)
            {
                Slots.Clear();
                for (int i = 0; i < data.slots.Count; i++)
                    Slots.Add(ToSlotData(data.slots[i]));
            }
            else
            {
                for (int i = 0; i < data.slots.Count; i++)
                {
                    var newSlot = ToSlotData(data.slots[i]);
                    if (!Slots[i].Equals(newSlot))
                        Slots[i] = newSlot;
                }
            }
        }

        private static SlotData ToSlotData(InventorySlot slot)
        {
            if (slot == null || slot.IsEmpty)
            {
                return new SlotData
                {
                    ItemId = default,
                    Count = 0,
                    Durability = -1f
                };
            }

            return new SlotData
            {
                ItemId = new FixedString64Bytes(slot.item != null ? slot.item.Id : ""),
                Count = slot.count,
                Durability = slot.currentDurability
            };
        }

        // ==========================================
        // === КЛИЕНТ: NetworkList → InventoryData (проекция) ===
        // ==========================================

        private void OnSlotsChanged(NetworkListEvent<SlotData> changeEvent)
        {
            if (IsServer) return;
            ApplyNetworkListToInventoryData();
        }

        /// <summary>Применяет NetworkList к проекции InventoryData на клиенте.</summary>
        private void ApplyNetworkListToInventoryData()
        {
            if (_inventory == null) _inventory = GetComponent<ChestInventory>();

            if (_inventory == null) { Debug.Log($"[SyncInventoryToNetworkList] _inventory = null"); return; }
            if (_inventory.Data == null) { Debug.Log($"[SyncInventoryToNetworkList] _inventory.Data = null"); return; }

            var data = _inventory.Data;
            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;

            int networkSize = Slots.Count;
            if (networkSize > 0 && data.slots.Count != networkSize)
                data.Clear(networkSize); // Clear не рвёт подписки UI

            int count = Mathf.Min(Slots.Count, data.slots.Count);
            for (int i = 0; i < count; i++)
            {
                var netSlot = Slots[i];
                var localSlot = data.slots[i];

                string itemId = netSlot.ItemId.ToString();
                if (netSlot.Count <= 0 || string.IsNullOrEmpty(itemId))
                {
                    localSlot.item = null;
                    localSlot.count = 0;
                    localSlot.currentDurability = -1f;
                    continue;
                }

                Item item = null;
                if (itemDb != null)
                    itemDb.TryGetValue(itemId, out item);

                localSlot.item = item;
                localSlot.count = netSlot.Count;
                localSlot.currentDurability = netSlot.Durability;
            }

            data.NotifyChanged();
        }


        // ==========================================
        // === ИНВЕНТАРЬ: RPC ДЛЯ МУТАЦИЙ ===
        // ==========================================

        /// <summary>
        /// Общий RPC для мутаций инвентаря (AddItem / RemoveItem / MoveItem / UseFood / UseNarcotic).
        /// Работает для любого объекта с InventoryNetworkState (существо, труп, сумка, сундук).
        /// Клиент не меняет локально — только RPC. Сервер валидирует → меняет InventoryData
        /// → NotifyChanged → SyncInventoryToNetworkList → репликация.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestInventoryActionServerRpc(
            int actionType,
            int slotIndex,
            int targetSlotIndex,
            string itemId,
            int count,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null) return;

            // Античит: дистанция.
            float dist = Vector3.Distance(sender.transform.position, transform.position);
            if (dist > 10f)
            {
                Debug.LogWarning($"[AntiCheat] Player {sender.PlayerId} tried inventory action from {dist}m away!");
                return;
            }

            var inv = GetComponent<ChestInventory>();
            if (inv?.Data == null) return;

            if (!CanMutateInventory(sender)) return;

            var data = inv.Data;

            switch ((InventoryAction)actionType)
            {
                case InventoryAction.AddItem:
                    HandleAddItem(sender, data, itemId, count);
                    break;

                case InventoryAction.RemoveItem:
                    HandleRemoveItem(data, slotIndex, count);
                    break;

                case InventoryAction.MoveItem:
                    HandleMoveItem(data, slotIndex, targetSlotIndex);
                    break;

                case InventoryAction.UseFood:
                    HandleUseFood(data, slotIndex);
                    break;

                case InventoryAction.UseNarcotic:
                    HandleUseNarcotic(data, slotIndex);
                    break;
            }
        }

        [Rpc(SendTo.Server)]
        public void RequestPutItemFromPlayerServerRpc(
            SlotOwner fromOwner, int fromSlotIndex,
            int toChestSlotIndex,
            string itemId, int count, float durability,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null) return;

            float dist = Vector3.Distance(sender.transform.position, transform.position);
            if (dist > 10f) return;

            var inv = GetComponent<ChestInventory>();
            if (inv?.Data == null) return;

            var senderProgress = sender.GetComponent<PlayerProgress>();
            if (senderProgress == null) return;

            var fromData = fromOwner == SlotOwner.Hotbar
                ? senderProgress.hotbarInventoryData
                : senderProgress.mainInventoryData;
            if (fromData == null || fromSlotIndex < 0 || fromSlotIndex >= fromData.slots.Count) return;

            var fromSlot = fromData.slots[fromSlotIndex];
            if (fromSlot.IsEmpty || fromSlot.item == null || fromSlot.item.Id != itemId) return;

            int moveCount = Mathf.Min(count, fromSlot.count);
            if (moveCount <= 0) return;

            // Добавляем в контейнер
            int added;
            if (toChestSlotIndex >= 0 && toChestSlotIndex < inv.Data.slots.Count
                && inv.Data.slots[toChestSlotIndex].IsEmpty)
            {
                var toSlot = inv.Data.slots[toChestSlotIndex];
                toSlot.item = fromSlot.item;
                toSlot.count = moveCount;
                toSlot.currentDurability = durability;
                added = moveCount;
                inv.Data.NotifyChanged();
            }
            else
            {
                added = inv.Data.AddItemAnywhere(fromSlot.item, moveCount, durability);
            }

            if (added <= 0) return;

            // Удаляем из инвентаря игрока
            fromData.RemoveItemFromSlot(fromSlotIndex, added);

            var creature = GetComponent<Creature>();
            if (creature != null && !string.IsNullOrEmpty(creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);

            senderProgress.Save("InventoryNetworkState.PutItem");
        }

        [Rpc(SendTo.Server)]
        public void RequestTakeItemToPlayerServerRpc(
            int fromChestSlotIndex,
            SlotOwner toOwner, int toSlotIndex,
            string itemId, int count,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null) return;

            float dist = Vector3.Distance(sender.transform.position, transform.position);
            if (dist > 10f) return;

            var inv = GetComponent<ChestInventory>();
            if (inv?.Data == null) return;

            var senderProgress = sender.GetComponent<PlayerProgress>();
            if (senderProgress == null) return;

            if (fromChestSlotIndex < 0 || fromChestSlotIndex >= inv.Data.slots.Count) return;
            var fromSlot = inv.Data.slots[fromChestSlotIndex];
            if (fromSlot.IsEmpty || fromSlot.item == null || fromSlot.item.Id != itemId) return;

            int moveCount = Mathf.Min(count, fromSlot.count);
            if (moveCount <= 0) return;

            var toData = toOwner == SlotOwner.Hotbar
                ? senderProgress.hotbarInventoryData
                : senderProgress.mainInventoryData;
            if (toData == null) return;

            // Пытаемся положить в указанный слот
            int added = 0;
            if (toSlotIndex >= 0 && toSlotIndex < toData.slots.Count)
            {
                var toSlot = toData.slots[toSlotIndex];
                if (toSlot.IsEmpty)
                {
                    toSlot.item = fromSlot.item;
                    toSlot.count = moveCount;
                    toSlot.currentDurability = fromSlot.currentDurability;
                    added = moveCount;
                }
                else if (toSlot.item == fromSlot.item && toSlot.item.maxStack > 1)
                {
                    int space = toSlot.item.maxStack - toSlot.count;
                    added = Mathf.Min(space, moveCount);
                    toSlot.count += added;
                }
            }

            // Если не влезло в указанный слот — в любое место
            if (added < moveCount)
            {
                int remaining = moveCount - added;
                int more = senderProgress.AddItemToPlayerInventory(
                    fromSlot.item, remaining, fromSlot.currentDurability);
                added += more;
            }

            if (added <= 0) return;

            inv.Data.RemoveItemFromSlot(fromChestSlotIndex, added);

            var creature = GetComponent<Creature>();
            if (creature != null && !string.IsNullOrEmpty(creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);

            senderProgress.Save("InventoryNetworkState.TakeItem");
        }

        /// <summary>
        /// Проверка права на мутацию инвентаря.
        /// - Существо: прирученное — владелец; нокаутнутое — любой (PvE-защита для еды — в HandleAddItem).
        /// - Труп / сумка / сундук — пока все могут (позже — владелец / трайб для сундука).
        /// </summary>
        private bool CanMutateInventory(PlayerController sender)
        {
            var creature = GetComponent<Creature>();
            if (creature != null)
            {
                if (creature.tamed)
                    return !string.IsNullOrEmpty(creature.ownerPlayerId)
                        && sender.PlayerId == creature.ownerPlayerId;

                if (creature.knockedOut) return true;

                return false; // живое дикое — без инвентаря
            }

            // Труп / сумка / сундук — все могут (пока).
            return true;
        }

        private void HandleAddItem(PlayerController sender, InventoryData data, string itemId, int count)
        {
            if (string.IsNullOrEmpty(itemId) || count <= 0) return;
            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null || !itemDb.TryGetValue(itemId, out var item)) return;

            var creature = GetComponent<Creature>();
            if (creature != null)
            {
                // Нокаутнутое + еда для приручения → PvE-защита (OnFoodOffered).
                if (creature.knockedOut && !creature.tamed && IsTamingFoodForCreature(creature, item))
                {
                    if (!creature.OnTamingFoodOffered(sender.PlayerId))
                    {
                        NotificationManager.Instance?.Show("Это существо приручает другой игрок", null);
                        return;
                    }
                }
            }

            // Инициализировать Context, если null (для сундуков/трупов)
            if (data.Context == null)
                data.Context = new InventoryData.InventoryContext();
            data.Context.explicitActorId = sender.PlayerId;

            int added = data.AddItemAnywhere(item, count);
            if (added <= 0) return;

            // Существо + еда → TryEatFood (если голодное — съест).
            if (creature != null && IsTamingFoodForCreature(creature, item))
            {
                creature.Taming?.TryEatFood();
            }
        }

        private void HandleRemoveItem(InventoryData data, int slotIndex, int count)
        {
            if (slotIndex < 0 || slotIndex >= data.slots.Count) return;
            if (count <= 0) return;
            data.RemoveItemFromSlot(slotIndex, count);
        }

        private void HandleMoveItem(InventoryData data, int fromSlot, int toSlot)
        {
            if (fromSlot < 0 || toSlot < 0) return;
            if (fromSlot >= data.slots.Count || toSlot >= data.slots.Count) return;
            if (fromSlot == toSlot) return;

            var from = data.slots[fromSlot];
            var to = data.slots[toSlot];
            if (from.IsEmpty) return;

            // Пустой целевой — перенос.
            if (to.IsEmpty)
            {
                to.item = from.item;
                to.count = from.count;
                to.currentDurability = from.currentDurability;

                from.item = null;
                from.count = 0;
                from.currentDurability = -1f;
                data.NotifyChanged();
                return;
            }

            // Тот же предмет — стакаем.
            if (to.item == from.item && to.item.maxStack > 1)
            {
                int space = to.item.maxStack - to.count;
                int add = Mathf.Min(space, from.count);
                to.count += add;
                from.count -= add;
                if (from.count <= 0)
                {
                    from.item = null;
                    from.count = 0;
                    from.currentDurability = -1f;
                }
                data.NotifyChanged();
                return;
            }

            // Swap.
            var tempItem = to.item;
            var tempCount = to.count;
            var tempDur = to.currentDurability;

            to.item = from.item;
            to.count = from.count;
            to.currentDurability = from.currentDurability;

            from.item = tempItem;
            from.count = tempCount;
            from.currentDurability = tempDur;

            data.NotifyChanged();
        }

        private void HandleUseFood(InventoryData data, int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= data.slots.Count) return;
            var slot = data.slots[slotIndex];
            if (slot.IsEmpty || slot.item == null) return;

            var creature = GetComponent<Creature>();
            if (creature == null) return; // еда используется только на существе

            if (creature.knockedOut && !creature.tamed)
            {
                // Нокаутнутое — кормление (приручение). TryEatFood сам найдёт еду.
                creature.Taming?.TryEatFood();
                return;
            }

            if (creature.tamed)
            {
                // Прирученное — AddFood (отхиливание). Удалить 1 шт.
                var item = slot.item;
                data.RemoveItemFromSlot(slotIndex, 1);
                float recovery = item.foodRecoveryAmount > 0f ? item.foodRecoveryAmount : 10f;
                creature.AddFood(recovery);
            }
        }

        private void HandleUseNarcotic(InventoryData data, int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= data.slots.Count) return;
            var slot = data.slots[slotIndex];
            if (slot.IsEmpty || slot.item == null) return;

            var creature = GetComponent<Creature>();
            if (creature == null) return;

            var config = creature.Config;
            if (config == null || config.narcoticItem == null || slot.item != config.narcoticItem) return;

            data.RemoveItemFromSlot(slotIndex, 1);
            creature.AddTorpor(config.narcoticTorporAmount);

            if (!string.IsNullOrEmpty(creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);
        }

        /// <summary>Является ли предмет предпочтительной едой для приручения этого существа.</summary>
        private static bool IsTamingFoodForCreature(Creature creature, Item item)
        {
            var prefs = creature?.Data?.tamingFoodPreferences;
            if (prefs == null || item == null) return false;

            for (int i = 0; i < prefs.Length; i++)
                if (prefs[i].food == item) return true;

            return false;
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