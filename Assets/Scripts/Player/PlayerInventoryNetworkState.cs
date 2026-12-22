// Assets/Scripts/Player/PlayerInventoryNetworkState.cs
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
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

            // Проверка владельца
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            // Применяем main
            MainSlots.Clear();
            foreach (var s in mainSlots) MainSlots.Add(s);

            // Применяем hotbar
            HotbarSlots.Clear();
            foreach (var s in hotbarSlots) HotbarSlots.Add(s);

            HotbarSlotMapJson.Value = hotbarMapJson;
            EquippedSlotIndex.Value = equippedIndex;
            EquippedSlotOwner.Value = equippedOwner;

            // Также применяем в локальный InventoryData сервера (для хоста/сохранения)
            if (_progress != null)
            {
                if (_progress.mainInventoryData == null)
                    _progress.mainInventoryData = new InventoryData(PlayerProgress.INVENTORY_SIZE);
                if (_progress.hotbarInventoryData == null)
                    _progress.hotbarInventoryData = new InventoryData(10);
                ApplyNetworkListToDataLocal(MainSlots, _progress.mainInventoryData);
                ApplyNetworkListToDataLocal(HotbarSlots, _progress.hotbarInventoryData);
            }

            Debug.Log($"[PlayerInvNetState] Initial inventory received from {sender.PlayerId}");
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
            Debug.Log($"[MoveAll][Server] RPC received. IsServer={IsServer}, _progress={(_progress != null)}, senderClientId={rpcParams.Receive.SenderClientId}");

            if (!IsServer || _progress == null)
            {
                Debug.LogWarning("[MoveAll][Server] Early exit: !IsServer or _progress==null");
                return;
            }

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject)
            {
                Debug.LogWarning($"[MoveAll][Server] Sender invalid. sender={(sender != null)}, sameObj={(sender != null && sender.gameObject == gameObject)}, myClientId={OwnerClientId}");
                return;
            }

            if (!containerNetObjRef.TryGet(out NetworkObject containerNetObj))
            {
                Debug.LogWarning("[MoveAll][Server] containerNetObjRef не резолвится!");
                return;
            }

            Debug.Log($"[MoveAll][Server] containerNetObj={containerNetObj.name}, netId={containerNetObj.NetworkObjectId}");

            var chestInv = containerNetObj.GetComponent<ChestInventory>();
            if (chestInv?.Data == null)
            {
                Debug.LogWarning($"[MoveAll][Server] ChestInventory не найден на {containerNetObj.name} или Data==null. " +
                                 $"Components: {string.Join(",", containerNetObj.GetComponents<Component>().Length)}");
                return;
            }

            float dist = Vector3.Distance(sender.transform.position, containerNetObj.transform.position);
            Debug.Log($"[MoveAll][Server] dist={dist}");
            if (dist > 10f)
            {
                Debug.LogWarning($"[MoveAll][Server] AntiCheat: dist={dist}");
                return;
            }

            var sourceData = chestInv.Data;
            bool anyMoved = false;
            int totalSlots = sourceData.slots.Count;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            Debug.Log($"[MoveAll][Server] itemDb={(itemDb != null)}, sourceSlots={totalSlots}");

            for (int i = sourceData.slots.Count - 1; i >= 0; i--)
            {
                var slot = sourceData.slots[i];
                if (slot.IsEmpty || slot.item == null || slot.count <= 0) continue;

                int added = _progress.AddItemToPlayerInventory(slot.item, slot.count, slot.currentDurability);
                Debug.Log($"[MoveAll][Server] slot {i}: {slot.item.itemName} x{slot.count} → added={added}");
                if (added > 0)
                {
                    sourceData.RemoveItemFromSlot(i, added);
                    anyMoved = true;
                }
            }

            Debug.Log($"[MoveAll][Server] anyMoved={anyMoved}");

            if (anyMoved)
            {
                sourceData.NotifyChanged();
                chestInv.SaveToDisk(); 
                _progress.Save("PlayerInvNet.MoveAllFromContainer");

                var creature = containerNetObj.GetComponent<Creature>();
                if (creature != null && !string.IsNullOrEmpty(creature.TamingInstanceId))
                    TamingManager.Instance?.UpdateSave(creature.TamingInstanceId);
            }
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

            // === ФИКС: Для инвентаря игрока размер ВСЕГДА фиксирован ===
            // Если NetworkList пустой (клиент ещё не загрузил сейв) — пропускаем,
            // но НЕ очищаем локальные данные сервера.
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
            // НЕ вызываем NotifyChanged здесь — это инициализация от клиента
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