// Assets/Scripts/InventorySystem/ChestUIManager.cs
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.Player;
using Assets.Scripts.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.InventorySystem
{
    /// <summary>
    /// Единая точка входа для открытия/закрытия инвентарей (сундуки, трупы, существа).
    /// Владеет состоянием "какой инвентарь сейчас открыт".
    /// Устраняет рассинхрон _currentChest / _isOpen между ChestUI, Corpse, BaseLivingEntity.
    /// Живёт на сцене (один на клиента).
    /// ChestUI теперь внутри префаба InventoryView, поэтому менеджер получает его
    /// через LocalPlayer.InventoryManager.View.ChestUI, а не хранит прямую ссылку.
    /// </summary>
    public class ChestUIManager : MonoBehaviour
    {
        public static ChestUIManager Instance { get; private set; }

        /// <summary>
        /// Текущий открытый источник инвентаря. null — ничего не открыто.
        /// ИНВАРИАНТ: это состояние ЛОКАЛЬНОГО игрока ("что открыто у меня").
        /// Один экземпляр менеджера на процесс = один клиент, поэтому реестр по игрокам не нужен.
        /// </summary>
        public IInventorySource CurrentSource { get; private set; }

        /// <summary>
        /// Учитываем Unity-уничтоженный источник: после Destroy сундука
        /// интерфейс сравнивается через object.==, поэтому проверяем через UnityEngine.Object.
        /// </summary>
        public bool IsOpened => IsSourceAlive(CurrentSource);

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(gameObject);
                Debug.LogWarning($"ChestUIManager Destroyed!");
                return;
            }
            Instance = this;
        }

        /// <summary>
        /// Возвращает ChestUI локального игрока через InventoryView.
        /// null — если LocalPlayer нет, InventoryManager не найден или view ещё не создан.
        /// </summary>
        private static ChestUI GetChestUI()
        {
            var localPlayer = PlayerController.LocalPlayer;
            if (localPlayer == null)
            {
                Debug.LogError("[ChestUIManager] Не удалось получить PlayerController!");
                return null;
            }

            var progress = localPlayer.GetComponent<PlayerProgress>();
            if (progress == null)
            {
                Debug.LogError("[ChestUIManager] Не удалось получить PlayerProgress!");
                return null;
            }

            // var inventoryManager = localPlayer.GetComponent<InventoryManager>();
            var inventoryManager = progress.inventoryManager;
            if (inventoryManager == null)
            {
                Debug.LogError("[ChestUIManager] Не удалось получить InventoryManager!");
                return null;
            }

            return inventoryManager?.View?.ChestUI;
        }

        /// <summary>
        /// Открыть инвентарь источника для ЛОКАЛЬНОГО игрока.
        /// Если уже открыт другой — закрывает его. Toggle — отдельный метод Toggle().
        /// </summary>
        public void Open(IInventorySource source)
        {
            Debug.Log($"[ChestUIManager.Open] source={source}, hasInv={(source as IInventorySource)?.HasInventory()}, chestUI={GetChestUI() != null}");

            if (!CanLocalPlayerOperate()) return;

            if (!IsSourceAlive(source) || !source.HasInventory())
            {
                Debug.LogWarning("[ChestUIManager] Попытка открыть источник без инвентаря.");
                return;
            }

            var chestUI = GetChestUI();
            if (chestUI == null)
            {
                Debug.LogError("[ChestUIManager] ChestUI == null! InventoryView ещё не создан или не назначен.");
                return;
            }

            // Повторное открытие того же источника — no-op, toggle живёт в Toggle().
            if (IsSameSource(CurrentSource, source)) return;

            // Закрываем предыдущий, если есть
            if (IsSourceAlive(CurrentSource))
            {
                CloseInternal();
            }
            else
            {
                CurrentSource = null; // страховка: источник уничтожен без ForceClose
            }

            // Открываем новый
            chestUI.OpenWith(source.GetInventory(), source);
            CurrentSource = source;
            source.OnInventoryOpened();

            if (PanelsUIController.Instance != null)
            {
                PanelsUIController.Instance.OpenOtherInventory();
            }
        }

        /// <summary>
        /// Закрыть текущий инвентарь ЛОКАЛЬНОГО игрока (Esc, клавиша, дистанция).
        /// НЕ использовать при уничтожении источника — для этого CloseForDestroyedSource().
        /// </summary>
        public void Close()
        {
            if (!CanLocalPlayerOperate()) return;

            if (CurrentSource == null) return;
            CloseInternal();
        }

        /// <summary>
        /// Toggle: если открыт этот источник — закрыть, иначе открыть.
        /// </summary>
        public void Toggle(IInventorySource source)
        {
            if (IsSameSource(CurrentSource, source) && IsSourceAlive(source))
                Close();
            else
                Open(source);
        }

        /// <summary>
        /// Принудительно закрыть, даже если CurrentSource рассинхронизирован.
        /// Используется в OnDestroy источников.
        /// Оставлено как обёртка для совместимости со старыми вызовами.
        /// </summary>
        public void ForceCloseIfSource(IInventorySource source)
        {
            CloseForDestroyedSource(source);
        }

        /// <summary>
        /// Источник исчез из мира (OnDestroy/Die/ForceDespawn).
        /// Закрываем окно у локального игрока.
        /// ОТЛИЧИЕ от Close(): здесь НЕ проверяем CanLocalPlayerOperate(),
        /// т.к. объект мира умирает независимо от того, кто им владеет,
        /// и окно обязано закрыться, даже если LocalPlayer временно null (смерть/респавн).
        /// </summary>
        public void CloseForDestroyedSource(IInventorySource source)
        {
            if (source == null) return;
            if (!IsSameSource(CurrentSource, source)) return;

            CloseInternal();
        }

        private void CloseInternal()
        {
            // Сбрасываем состояние ДО вызовов наружу.
            // PanelsUIController.CloseAllPanels() зовёт ChestUIManager.Close() обратно —
            // рекурсию гасит CurrentSource == null.
            var source = CurrentSource;
            CurrentSource = null;

            // 1. Сообщаем источнику, что он закрыт (сбрасываем его _isOpen)
            if (IsSourceAlive(source))
                source.OnInventoryClosed();

            // 2. Закрываем UI (ChestUI внутри InventoryView локального игрока)
            GetChestUI()?.Close();

            // 3. Закрываем панели (Canvas, курсор, PanelMode)
            if (PanelsUIController.Instance != null)
            {
                PanelsUIController.Instance.CloseAllPanels();
            }
        }

        /// <summary>
        /// Жив ли источник с точки зрения Unity.
        /// IInventorySource — интерфейс, поэтому == разрешается в object.== (reference equality)
        /// и НЕ ловит уничтоженные MonoBehaviour. Приводим к UnityEngine.Object явно.
        /// </summary>
        private static bool IsSourceAlive(IInventorySource source)
        {
            if (source == null) return false;
            var asUnityObject = source as Object;
            return asUnityObject != null;
        }

        /// <summary>
        /// Сравнение двух источников по ссылке (без Unity-null магии).
        /// ReferenceEquals корректен: saveKey у сумок может совпадать ("LootBox"),
        /// сравнивать по ключу нельзя.
        /// </summary>
        private static bool IsSameSource(IInventorySource a, IInventorySource b)
            => ReferenceEquals(a, b);

        /// <summary>
        /// Открывать/закрывать своё окно может только локальный игрок.
        /// В синглплеере LocalPlayer один, но публичные Open()/Close() у источников
        /// может дёрнуть любой код (в т.ч. от лица болванчика) — тогда перезапишется моё окно.
        /// </summary>
        private static bool CanLocalPlayerOperate()
        {
            if (PlayerController.LocalPlayer != null) return true;
            Debug.LogWarning("[ChestUIManager] LocalPlayer == null — операция с инвентарём пропущена.");
            return false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}