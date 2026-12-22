using Assets.Scripts.Creatures.Components;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Player;
using Assets.Scripts.UI.Notifications;
using UnityEngine;

/// <summary>
/// Обработчик перетаскивания (Drop) предметов между слотами инвентаря, сундуков и существ
/// с учётом сетевой роли (Одиночная игра, Хост, Клиент).
/// </summary>
public static class InventoryDropHandler
{
    public static void HandleDrop(InventorySlotUI targetUI)
    {
        if (DragContext.draggedItem == null || DragContext.draggedCount <= 0)
        {
            FinishDrop(targetUI);
            return;
        }

        // 1. Взаимодействие с прирученным/нокаутнутым существом
        if (TryHandleCreatureDrop(targetUI))
        {
            FinishDrop(targetUI);
            return;
        }

        // 2. Ветка ТОЛЬКО для обычного клиента в мультиплеере
        if (NetRole.IsPureClient)
        {
            HandlePureClientDrop(targetUI);
            return;
        }

        // 3. Ветка для Одиночной игры, Хоста и Выделенного сервера
        HandleLocalOrHostDrop(targetUI);
    }

    private static void HandlePureClientDrop(InventorySlotUI targetUI)
    {
        var targetSlot = targetUI.GetSlot();
        var progress = targetUI.Progress;
        var invNetState = progress?.GetComponent<PlayerInventoryNetworkState>();

        if (targetSlot == null || invNetState == null || !invNetState.IsSpawned)
        {
            targetUI.ReturnToOriginalSlot();
            FinishDrop(targetUI);
            return;
        }

        // Сценарий А: Взаимодействие с сундуком
        if (targetUI.IsChestSlot || DragContext.isDragFromChest)
        {
            var activeChestUI = ResolveActiveChestUI(targetUI);
            var chestNetState = activeChestUI?.CurrentChest?.GetComponent<InventoryNetworkState>();

            if (chestNetState != null && targetUI.MoveItemToSlot(targetSlot, DragContext.draggedItem, DragContext.draggedCount))
            {
                if (targetUI.IsChestSlot && !DragContext.isDragFromChest)
                {
                    chestNetState.RequestPutItemFromPlayerServerRpc(
                        DragContext.fromOwner, DragContext.fromSlotIndex,
                        targetUI.index, DragContext.draggedItem.Id,
                        DragContext.draggedCount, DragContext.draggedDurability);

                    progress?.Save("InventoryDropHandler.PutToChest");
                }
                else if (targetUI.IsPlayerSlot && DragContext.isDragFromChest)
                {
                    chestNetState.RequestTakeItemToPlayerServerRpc(
                        DragContext.fromSlotIndex, targetUI.owner, targetUI.index,
                        DragContext.draggedItem.Id, DragContext.draggedCount);

                    progress?.Save("InventoryDropHandler.TakeFromChest");
                }
                else if (targetUI.IsChestSlot && DragContext.isDragFromChest)
                {
                    chestNetState.RequestInventoryActionServerRpc(
                        (int)InventoryAction.MoveItem, DragContext.fromSlotIndex, targetUI.index, "", 0);
                }

                UpdateHotbarPreferences(targetUI);
                FinishDrop(targetUI);
                return;
            }

            targetUI.ReturnToOriginalSlot();
            FinishDrop(targetUI);
            return;
        }

        // Сценарий Б: Перемещение внутри инвентаря клиента
        if (targetUI.IsPlayerSlot && DragContext.fromOwner != SlotOwner.Chest)
        {
            if (targetUI.MoveItemToSlot(targetSlot, DragContext.draggedItem, DragContext.draggedCount))
            {
                invNetState.RequestMoveItemServerRpc(
                    DragContext.fromOwner, DragContext.fromSlotIndex,
                    targetUI.owner, targetUI.index, DragContext.draggedCount);

                UpdateHotbarPreferences(targetUI);
                progress?.Save("InventoryDropHandler.Network");
                FinishDrop(targetUI);
                return;
            }
        }

        targetUI.ReturnToOriginalSlot();
        FinishDrop(targetUI);
    }

    private static void HandleLocalOrHostDrop(InventorySlotUI targetUI)
    {
        var targetSlot = targetUI.GetSlot();
        bool success = false;

        if (targetSlot != null)
        {
            Item item = DragContext.draggedItem;
            int moved = DragContext.draggedCount;

            success = targetUI.MoveItemToSlot(targetSlot, item, moved);

            if (success)
            {
                UpdateHotbarPreferences(targetUI);
                ShowTransferNotification(targetUI, item, moved);
            }
        }

        if (!success)
        {
            targetUI.ReturnToOriginalSlot();
            LogLostItemIfNeeded(targetUI);
        }

        FinishDrop(targetUI);

        if (NetRole.IsLocalOrServer && success)
        {
            targetUI.Progress?.Save("InventoryDropHandler.LocalOrHost");
        }
    }

    #region Вспомогательные методы

    private static bool TryHandleCreatureDrop(InventorySlotUI targetUI)
    {
        if (!targetUI.IsChestSlot || targetUI.chestUI?.SourceInteractable is not CreatureInteractable cInteractable)
            return false;

        var creature = cInteractable.Creature;
        if (creature == null || (!creature.knockedOut && !creature.tamed))
            return false;

        var invNetState = creature.GetComponent<InventoryNetworkState>();
        if (invNetState == null)
            return false;

        if (!DragContext.isDragFromChest)
        {
            invNetState.RequestInventoryActionServerRpc(
                (int)InventoryAction.AddItem, -1, -1,
                DragContext.draggedItem.Id, DragContext.draggedCount);
        }
        else
        {
            invNetState.RequestInventoryActionServerRpc(
                (int)InventoryAction.MoveItem, DragContext.fromSlotIndex, targetUI.index, "", 0);
        }

        return true;
    }

    private static ChestUI ResolveActiveChestUI(InventorySlotUI targetUI)
    {
        if (targetUI.chestUI != null) return targetUI.chestUI;

        var mgr = ChestUIManager.Instance;
        if (mgr != null && mgr.IsOpened)
        {
            return PlayerController.LocalPlayer?
                .GetComponent<PlayerProgress>()?
                .inventoryManager?.View?.ChestUI;
        }

        return null;
    }

    private static void UpdateHotbarPreferences(InventorySlotUI targetUI)
    {
        var progress = targetUI.Progress;
        if (progress == null || DragContext.draggedItem == null) return;

        if (targetUI.IsHotBarSlot)
            progress.MarkItemAsHotbarPreferred(DragContext.draggedItem, targetUI.index);
        else if (DragContext.fromOwner == SlotOwner.Hotbar)
            progress.UnmarkItemAsHotbarPreferred(DragContext.draggedItem);
    }

    private static void ShowTransferNotification(InventorySlotUI targetUI, Item item, int moved)
    {
        if (NotificationManager.Instance == null || item == null) return;

        string action = null;
        if (targetUI.IsChestSlot && !DragContext.isDragFromChest) action = "Перемещено";
        else if (targetUI.IsPlayerSlot && DragContext.isDragFromChest) action = "Добавлено";

        if (action != null)
        {
            NotificationManager.Instance.Show($"{action}: {item.itemName} x{moved}", item.icon);
        }
    }

    private static void LogLostItemIfNeeded(InventorySlotUI targetUI)
    {
        if (targetUI.GetOriginalSlot() == null && DragContext.draggedItem != null && DragContext.draggedCount > 0)
        {
            Debug.LogError($"[InventoryDropHandler] Не удалось вернуть {DragContext.draggedItem.itemName} x{DragContext.draggedCount} — оригинальный слот недоступен (источник закрыт?). Предмет потерян.");
        }
        else if (DragContext.draggedCount > 0)
        {
            Debug.LogError($"[InventoryDropHandler] Не удалось вернуть полностью: {DragContext.draggedItem?.itemName} x{DragContext.draggedCount} — в исходном слоте нет места.");
        }
    }

    // Везде в InventoryDropHandler замените FinishDrop() на FinishDrop(targetUI):
    private static void FinishDrop(InventorySlotUI targetUI)
    {
        targetUI.CleanupDragContext();
        targetUI.RefreshAllUIs(); // или InventorySlotUI.RefreshAllUIs(), если он static
    }


    #endregion
}
