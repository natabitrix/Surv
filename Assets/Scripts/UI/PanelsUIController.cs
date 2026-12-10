// Assets/Scripts/UI/PanelsUIController.cs
using Assets.Scripts.Core;
using Assets.Scripts.Corpses;
using Assets.Scripts.Creatures;
using Assets.Scripts.Creatures.Components;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Player;
using Assets.Scripts.Player.Profile;
using Assets.Scripts.UI.RadialMenuUI;
using Assets.Scripts.UI.Tooltip;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.UI
{
    /// <summary>
    /// Глобальный координатор экранов UI: открытие/закрытие инвентаря,
    /// радиальное меню, камера/курсор, подписки на ввод.
    /// Не хранит ссылок на внутренности инвентаря — они в InventoryView (префаб).
    /// CharacterPreviewManager теперь внутри InventoryView, ItemUsageRouter — на игроке.
    /// PanelsUIController получает их через InventoryManager.View и LocalPlayer.
    /// </summary>
    public class PanelsUIController : MonoBehaviour
    {
        private PlayerInputHandler _input => PlayerController.LocalPlayer != null
            ? PlayerController.LocalPlayer.GetComponent<PlayerInputHandler>()
            : null;

        private InventoryManager _inventoryManagerCached;
        private InventoryManager _inventoryManager
        {
            get
            {
                if (_inventoryManagerCached == null && PlayerController.LocalPlayer != null)
                {
                    // _inventoryManagerCached = PlayerController.LocalPlayer.GetComponent<InventoryManager>();
                    var progress = PlayerController.LocalPlayer.GetComponent<PlayerProgress>();
                    _inventoryManagerCached = progress.inventoryManager;
                }

                return _inventoryManagerCached;
            }
        }

        private ItemUsageRouter _itemUsageRouterCached;
        private ItemUsageRouter _itemUsageRouter
        {
            get
            {
                if (_itemUsageRouterCached == null && PlayerController.LocalPlayer != null)
                    _itemUsageRouterCached = PlayerController.LocalPlayer.GetComponent<ItemUsageRouter>();
                return _itemUsageRouterCached;
            }
        }

        [Header("Радиальное меню")]
        [Tooltip("Кнопка закрытия радиального меню. Если она внутри RadialMenuController._menuRoot — " +
                 "уберите это поле и подписку, пусть RadialMenuController сам подписывает.")]
        [SerializeField] private Button closeRadialMenuButton;

        // [Header("Другие менеджеры (сцена)")]
        // [Tooltip("Менеджер тултипов. Обычно на сцене, не на игроке.")]
        // private TooltipManager _tooltipManager;
        // private ContextMenuManager _contextMenuManager;

        // === Состояние ===
        private bool _isInventoryOpened = false;
        private bool _isRadialMenuOpened = false;

        public GameObject RadialMenuCurrentTargetGO { get; private set; }
        public Item RadialMenuCurrentTarget { get; private set; }

        public static PanelsUIController Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            // Debug.Log("===ПОРЯДОК ЗАГРУЗКИ===: PanelsUIController Awake");
        }

        private void Start()
        {
            _ = _inventoryManager;

            WireRadialMenuButtons();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _inventoryManagerCached = null;
            _itemUsageRouterCached = null;
        }

        private void Update()
        {
            if (_inventoryManager == null) return;

            ToggleInventory();
            _inventoryManager.DropItemFromSlotByDropKey();
        }

        // === TOGGLE PANELS ===

        private void PanelMode(bool on = false)
        {
            if (PlayerController.LocalPlayer != null)
                PlayerController.LocalPlayer.LockCamera = on;

            _input?.SetCursorVisible(on);
        }

        public bool IsInventoryOpened() => _isInventoryOpened;
        public bool IsRadialMenuOpened() => _isRadialMenuOpened;
        public bool IsPanelOpened() => _isInventoryOpened || _isRadialMenuOpened;

        /// <summary>
        /// Открытие своего инвентаря (левая + центральная + правая с превью).
        /// Делегирует показ панелей и превью в InventoryView.
        /// </summary>
        public void OpenPlayerInventory()
        {
            if (_inventoryManager == null || _inventoryManager.View == null)
            {
                Debug.LogWarning("[PanelsUIController] OpenPlayerInventory: InventoryManager или View ещё не готовы — пропускаем открытие.");
                return;
            }

            // === НОВОЕ: имя персонажа в своей панели ===
            string playerName = LocalProfile.HasCharacter
                ? LocalProfile.DisplayName
                : "Выживший";
            _inventoryManager.View.SetPlayerInventoryTitle(playerName);

            _inventoryManager.View.ShowPlayerInventory();
            _inventoryManager.RefreshPlayerStatsDisplay();

            if (_inventoryManager.Equipment != null)
            {
                _inventoryManager.Equipment.OnEquipped -= RefreshPreview;
                _inventoryManager.Equipment.OnUnequipped -= RefreshPreview;
                _inventoryManager.Equipment.OnEquipped += RefreshPreview;
                _inventoryManager.Equipment.OnUnequipped += RefreshPreview;
            }

            if (_input != null)
            {
                _input.OnInteractTriggered -= _inventoryManager.UseSelectedSlot;
                _input.OnInteractTriggered += _inventoryManager.UseSelectedSlot;
            }

            if (_input != null && _itemUsageRouter != null)
            {
                _input.OnInteractStopPressed -= _itemUsageRouter.OnUseItemFinished;
                _input.OnInteractStopPressed += _itemUsageRouter.OnUseItemFinished;
            }

            _isInventoryOpened = true;
            PanelMode(true);
        }

        /// <summary>
        /// Открытие чужого инвентаря (сундук/труп/сумка). Делегирует показ панелей в InventoryView.
        /// </summary>
        public void OpenOtherInventory()
        {
            if (_inventoryManager == null || _inventoryManager.View == null)
            {
                Debug.LogWarning("[PanelsUIController] OpenOtherInventory: InventoryManager или View ещё не готовы — пропускаем открытие.");
                return;
            }

            _inventoryManager.View.ShowOtherInventory();

            UpdateOtherInventoryDisplay();

            _isInventoryOpened = true;
            PanelMode(true);

            if (_input != null)
            {
                _input.OnInteractTriggered -= _inventoryManager.UseSelectedSlot;
                _input.OnInteractTriggered += _inventoryManager.UseSelectedSlot;
            }

            if (_input != null && _itemUsageRouter != null)
            {
                _input.OnInteractStopPressed -= _itemUsageRouter.OnUseItemFinished;
                _input.OnInteractStopPressed += _itemUsageRouter.OnUseItemFinished;
            }
        }

        /// <summary>Обновляет заголовок и владельца чужого инвентаря.</summary>
        private void UpdateOtherInventoryDisplay()
        {
            if (ChestUIManager.Instance == null) return;
            var source = ChestUIManager.Instance.CurrentSource;

            string title = GetSourceDisplayName(source);
            string ownerDisplay = GetSourceOwnerDisplay(source);

            _inventoryManager?.View?.SetOtherInventoryTitle(title);
            _inventoryManager?.View?.SetOtherOwnerText(ownerDisplay);
        }

        /// <summary>Формирует отображаемое имя источника.</summary>
        private string GetSourceDisplayName(IInventorySource source)
        {
            if (source is CreatureInteractable ci && ci.Creature != null)
                return ci.Creature.GetDisplayName();

            if (source is Corpses.Corpse)
                return "Труп";

            if (source is Loot.LootBag)
                return "Сумка";

            return "Хранилище";
        }

        /// <summary>Формирует строку владельца для отображения.</summary>
        private string GetSourceOwnerDisplay(IInventorySource source)
        {
            // Существо
            if (source is CreatureInteractable ci && ci.Creature != null)
            {
                var creature = ci.Creature;

                if (!string.IsNullOrEmpty(creature.ownerPlayerId))
                {
                    string ownerName = ResolveOwnerDisplayName(creature.ownerPlayerId);
                    return $"Владелец: {ownerName}";
                }

                if (creature.knockedOut && !creature.tamed)
                    return "Ничей";

                return "";
            }

            // Труп / сумка / сундук — пока без владельца
            return "";
        }

        /// <summary>Превращает playerId в читаемое имя.</summary>
        private string ResolveOwnerDisplayName(string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return "Неизвестно";

            // Локальный игрок — берём имя из профиля
            if (playerId == PlayerController.LocalPlayer?.PlayerId)
            {
                if (LocalProfile.HasCharacter)
                    return LocalProfile.DisplayName;
            }

            // Другие игроки: ищем их прогресс → displayName (когда появится система имён)
            var progress = PlayerProgress.GetPlayerProgress(playerId);
            if (progress != null)
            {
                // TODO: когда будет система имён/трайбов, брать оттуда
            }

            // Фолбэк: сокращённый GUID
            return playerId.Length > 8 ? playerId.Substring(0, 8) + "…" : playerId;
        }

        /// <summary>
        /// Закрытие панелей инвентаря. Скрывает панели и превью через InventoryView.
        /// </summary>
        public void CloseInventoryPanel()
        {
            _inventoryManager?.View?.HideAllPanels();


            // _contextMenuManager = ContextMenuManager.Instance;
            // if (ContextMenuManager.Instance == null)
            // {
            //     Debug.LogWarning("[PanelsUIController] ContextMenuManager ещё не готов.");
            // }


            if (TooltipManager.Instance != null) TooltipManager.Instance.HideTooltip();
            if (ContextMenuManager.Instance != null) ContextMenuManager.Instance.Hide();

            if (_inventoryManager != null && _inventoryManager.Equipment != null)
            {
                _inventoryManager.Equipment.OnEquipped -= RefreshPreview;
                _inventoryManager.Equipment.OnUnequipped -= RefreshPreview;
            }

            if (_input != null && _inventoryManager != null)
                _input.OnInteractTriggered -= _inventoryManager.UseSelectedSlot;
            if (_input != null && _itemUsageRouter != null)
                _input.OnInteractStopPressed -= _itemUsageRouter.OnUseItemFinished;

            _isInventoryOpened = false;
            PanelMode(false);
        }

        /// <summary>
        /// Возвращает вкладку на инвентарь (скрывает энграммы). Энграммы — часть InventoryView.
        /// </summary>
        public void CloseEngramsPanel()
        {
            _inventoryManager?.View?.ShowInventoryPanel();
        }

        /// <summary>
        /// Запрос на закрытие сундука. Закрытие панелей делает CloseAllPanels.
        /// </summary>
        public void CloseChestPanel()
        {
            ChestUIManager.Instance?.Close();
        }

        // === RADIAL MENU ===
        // Панель, кнопки и заголовок управляются RadialMenuController.
        // PanelsUIController хранит только состояние "какая цель открыта" (для PlayerInteraction)
        // и переключает PanelMode.

        public void OpenRadialMenu(GameObject targetGO)
        {
            if (_isRadialMenuOpened) return;

            if (targetGO == null)
            {
                Debug.LogError("[PanelsUIController] Target GameObject не найден!");
                return;
            }

            var ctx = targetGO.GetComponent<IRadialMenuContext>();
            if (ctx == null)
            {
                Debug.LogError($"[PanelsUIController] На {targetGO.name} нет IRadialMenuContext!");
                return;
            }

            var config = ctx.GetMenuConfig();
            if (config == null)
            {
                Debug.LogWarning($"[PanelsUIController] Пустой RadialMenuConfig для {ctx.GetMenuTitle()}");
                return;
            }

            var controller = RadialMenuController.Instance;
            if (controller == null)
            {
                Debug.LogError("[PanelsUIController] RadialMenuController.Instance == null!");
                return;
            }

            RadialMenuCurrentTargetGO = targetGO;
            RadialMenuCurrentTarget = null;

            controller.Open(ctx);

            _isRadialMenuOpened = true;
            PanelMode(true);

        }

        public void CloseRadialMenu()
        {
            RadialMenuController.Instance?.Close();

            RadialMenuCurrentTarget = null;
            RadialMenuCurrentTargetGO = null;

            if (!_isRadialMenuOpened) return;

            _isRadialMenuOpened = false;
            PanelMode(false);

            // if (_tooltipManager != null) _tooltipManager.HideTooltip();
            if (TooltipManager.Instance != null) TooltipManager.Instance.HideTooltip();
            if (ContextMenuManager.Instance != null) ContextMenuManager.Instance.Hide();

            _input?.ForceResetInteract();
        }

        // === CLOSE ALL ===

        private bool _isClosingAllPanels = false;

        public void CloseAllPanels()
        {
            if (_isClosingAllPanels) return;
            _isClosingAllPanels = true;
            try
            {
                ChestUIManager.Instance?.Close();
                CloseInventoryPanel();
                // CloseEngramsPanel();
                PanelMode(false);
            }
            finally
            {
                _isClosingAllPanels = false;
            }
        }

        // === TOGGLE INVENTORY BY KEY ===

        public void ToggleInventory()
        {
            if (_input != null && _input.openInventory)
            {
                if (!_isInventoryOpened)
                    OpenPlayerInventory();
                else
                    CloseAllPanels();

                _input.ResetOpenInventory();
            }
        }

        // === ВСПОМОГАТЕЛЬНОЕ ===

        private void WireRadialMenuButtons()
        {
            if (closeRadialMenuButton != null)
            {
                closeRadialMenuButton.onClick.RemoveAllListeners();
                closeRadialMenuButton.onClick.AddListener(CloseRadialMenu);
                TooltipTrigger.AddTooltip(closeRadialMenuButton.gameObject, "Закрыть");
                if (closeRadialMenuButton.GetComponent<ButtonScaleEffect>() == null)
                    closeRadialMenuButton.gameObject.AddComponent<ButtonScaleEffect>();
            }
        }

        /// <summary>
        /// Обновляет превью персонажа. Вызывается по событиям экипировки.
        /// Превью теперь внутри InventoryView, поэтому делегируем туда.
        /// </summary>
        private void RefreshPreview()
        {
            _inventoryManager?.View?.RefreshPreview();
        }
    }
}