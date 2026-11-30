// Assets/Scripts/InventorySystem/PlayerPanelsUIController.cs
using Assets.Scripts.Core;
using Assets.Scripts.Corpses;
using Assets.Scripts.Creatures;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Player;
using Assets.Scripts.UI;
using Assets.Scripts.UI.RadialMenuUI;
using Assets.Scripts.UI.Tooltip;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.UI
{
    public class PanelsUIController : MonoBehaviour
    {
        // [SerializeField] private PlayerInputHandler _input;
        // [SerializeField] private PlayerController _playerController;

        private PlayerInputHandler _input => PlayerController.LocalPlayer != null
            ? PlayerController.LocalPlayer.GetComponent<PlayerInputHandler>()
            : null;
            
        [Header("Panels")]
        public GameObject TopButtons;
        public GameObject EngramsPanel;
        public GameObject InventoryPanel;
        public GameObject RadialMenuPanel;

        [Header("Panels Switch Buttons")]
        public Button EngramsPanelButton;
        public Button InventoryPanelButton;
        public Button CloseAllButton;
        public Button CloseRadialMenuButton;

        [Header("Slots Switch Buttons")]
        public Button InventorySlotsButton;
        public Button CraftingSlotsButton;

        [Header("Inventory Action Buttons")]
        public Button PlayerInventoryDropButton;
        public Button PlayerInventoryMoveButton;
        public Button OtherInventoryDropButton;
        public Button OtherInventoryMoveButton;

        [Header("Slots for switch")]
        public GameObject InventorySlots;
        public GameObject CraftingSlots;

        [Header("Panels for switch")]
        public GameObject PlayerCenterPanel;
        public GameObject PlayerRightPanel;
        public GameObject OtherCenterPanel;
        public GameObject OtherRightPanel;

        [Header("Radial Menu")]
        public TMP_Text RadialMenuTargetName;
        public Button RadialMenuPickupButton;
        public Button RadialMenuDestroyButton;
        public Button RadialMenuRepairButton;
        public Button RadialMenuDragCorpseButton;

        [Header("Other Managers")]
        // удалено: private InventoryManager _inventoryManager;

        // === ИЗМЕНЕНО: ленивое свойство вместо поля ===
        // Поле могло остаться null навсегда, если Start() выполнился раньше появления игрока.
        // Ленивое свойство всегда достаёт актуальный InventoryManager у LocalPlayer.
        private InventoryManager _inventoryManagerCached;
        private InventoryManager _inventoryManager
        {
            get
            {
                if (_inventoryManagerCached == null && PlayerController.LocalPlayer != null)
                    _inventoryManagerCached = PlayerController.LocalPlayer.GetComponent<InventoryManager>();
                return _inventoryManagerCached;
            }
        }

        [SerializeField] private CharacterPreviewManager _previewManager;
        [SerializeField] private TooltipManager _tooltipManager;
        [SerializeField] private ItemUsageRouter _itemUsageRouter;

        private bool _isInventoryOpened = false;
        private bool _isRadialMenuOpened = false;
        // private bool _isDeathScreenShow = false;

        public Item RadialMenuCurrentTarget = null;
        public GameObject RadialMenuCurrentTargetGO = null;

        public static PanelsUIController Instance { get; private set; }

        private void Start()
        {
            // удалено: var localPlayer = PlayerController.LocalPlayer;
            // удалено: if (localPlayer != null)
            // удалено: {
            // удалено:     _inventoryManager = localPlayer.GetComponent<InventoryManager>();
            // удалено: }
            // === ИЗМЕНЕНО: ручное присваивание _inventoryManager убрано ===
            // Ленивое свойство сделает это при первом обращении.
            // Обращаемся один раз, чтобы закэшировать заранее (если игрок уже есть).
            _ = _inventoryManager;

            // Top Buttons
            EngramsPanelButton.onClick.AddListener(() => ShowEngramsPanel());
            TooltipTrigger.AddTooltip(EngramsPanelButton.gameObject, "Энграммы");
            EngramsPanelButton.AddComponent<ButtonScaleEffect>();

            InventoryPanelButton.onClick.AddListener(() => ShowInventoryPanel());
            TooltipTrigger.AddTooltip(InventoryPanelButton.gameObject, "Инвентарь");
            InventoryPanelButton.AddComponent<ButtonScaleEffect>();

            CloseAllButton.onClick.AddListener(() => CloseAllPanels());
            TooltipTrigger.AddTooltip(CloseAllButton.gameObject, "Закрыть");
            CloseAllButton.AddComponent<ButtonScaleEffect>();

            CloseRadialMenuButton.onClick.AddListener(() => CloseRadialMenu());
            TooltipTrigger.AddTooltip(CloseRadialMenuButton.gameObject, "Закрыть");
            CloseRadialMenuButton.AddComponent<ButtonScaleEffect>();

            // Left Header Buttons
            InventorySlotsButton.onClick.AddListener(() => ShowInventorySlots());
            TooltipTrigger.AddTooltip(InventorySlotsButton.gameObject, "Инвентарь");

            CraftingSlotsButton.onClick.AddListener(() => ShowCraftingSlots());
            TooltipTrigger.AddTooltip(CraftingSlotsButton.gameObject, "Ремесло");

            // Left Action Buttons
            PlayerInventoryDropButton.onClick.AddListener(() => _inventoryManager?.DropItemsFromInventory());
            TooltipTrigger.AddTooltip(PlayerInventoryDropButton.gameObject, "Выбросить всё");
            PlayerInventoryDropButton.AddComponent<ButtonScaleEffect>();

            PlayerInventoryMoveButton.onClick.AddListener(() => _inventoryManager?.MoveAllToChest());
            TooltipTrigger.AddTooltip(PlayerInventoryMoveButton.gameObject, "Переложить всё");
            PlayerInventoryMoveButton.AddComponent<ButtonScaleEffect>();

            // Right Action Buttons
            OtherInventoryDropButton.onClick.AddListener(() => _inventoryManager?.DropItemsFromChest());
            TooltipTrigger.AddTooltip(OtherInventoryDropButton.gameObject, "Выбросить всё");
            OtherInventoryDropButton.AddComponent<ButtonScaleEffect>();

            OtherInventoryMoveButton.onClick.AddListener(() => _inventoryManager?.MoveAllToPlayer());
            TooltipTrigger.AddTooltip(OtherInventoryMoveButton.gameObject, "Забрать всё");
            OtherInventoryMoveButton.AddComponent<ButtonScaleEffect>();

        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (_inventoryManager == null) return; // ← защита
            ToggleInventory();
            _inventoryManager.DropItemFromSlotByDropKey();
        }

        // === TOGGLE PANELS ===
        private void PanelMode(bool on = false)
        {
            // ПРАВКА (Пункт 11b-7): _isInventoryOpened убран — PanelMode зовётся
            // и из OpenRadialMenu/CloseRadialMenu, где инвентарь не открыт.
            // Флаг выставляют OpenOtherInventory / CloseInventoryPanel.
            //удалить: _isInventoryOpened = on;

            if (PlayerController.LocalPlayer != null)
                PlayerController.LocalPlayer.LockCamera = on;

            _input?.SetCursorVisible(on);
        }

        public bool IsInventoryOpened() => _isInventoryOpened;
        public bool IsRadialMenuOpened() => _isRadialMenuOpened;
        public bool IsPanelOpened() => _isInventoryOpened || _isRadialMenuOpened;

        // Открытие инвентаря игрока
        public void OpenPlayerInventory()
        {
            // === ДОБАВЛЕНО: не открываем панель, пока нет InventoryManager ===
            // Иначе StatUI-виджеты в сцене включились бы до того, как
            // InitializeStatRows() успеет создать строки с валидными ссылками.
            if (_inventoryManager == null)
            {
                Debug.LogWarning("[PanelsUIController] OpenPlayerInventory: InventoryManager ещё не готов — пропускаем открытие.");
                return;
            }

            TopButtons.SetActive(true);
            InventoryPanel.SetActive(true);
            PlayerCenterPanel.SetActive(true);
            PlayerRightPanel.SetActive(true);
            OtherCenterPanel.SetActive(false);
            OtherRightPanel.SetActive(false);
            ShowInventorySlots();

            if (_previewManager != null) _previewManager.OpenPreview();
            if (_inventoryManager != null) _inventoryManager.RefreshPlayerStatsDisplay();

            if (_inventoryManager.Equipment != null)
            {
                _inventoryManager.Equipment.OnEquipped -= RefreshPreview;
                _inventoryManager.Equipment.OnUnequipped -= RefreshPreview;

                _inventoryManager.Equipment.OnEquipped += RefreshPreview;
                _inventoryManager.Equipment.OnUnequipped += RefreshPreview;
            }

            if (_input != null && _inventoryManager != null)
            {
                _input.OnInteractTriggered -= _inventoryManager.UseSelectedSlot;
                _input.OnInteractTriggered += _inventoryManager.UseSelectedSlot;
            }

            if (_input != null && _itemUsageRouter != null)
            {
                _input.OnInteractStopPressed -= _itemUsageRouter.OnUseItemFinished;
                _input.OnInteractStopPressed += _itemUsageRouter.OnUseItemFinished;
            }

            // ПРАВКА (Пункт 11b-7): OpenPlayerInventory сам выставляет флаг.
            // PanelMode больше НЕ меняет _isInventoryOpened, потому что используется
            // и для радиального меню.
            _isInventoryOpened = true;
            PanelMode(true);


        }

        // Открытие чужого инвентаря (сундука)
        public void OpenOtherInventory()
        {
            // === ДОБАВЛЕНО: защита, аналогично OpenPlayerInventory ===
            // Без InventoryManager UI всё равно не заполнится, а StatUI начнёт ругаться.
            if (_inventoryManager == null)
            {
                Debug.LogWarning("[PanelsUIController] OpenOtherInventory: InventoryManager ещё не готов — пропускаем открытие.");
                return;
            }

            TopButtons.SetActive(true);
            InventoryPanel.SetActive(true);
            OtherCenterPanel.SetActive(true);
            OtherRightPanel.SetActive(true);
            PlayerCenterPanel.SetActive(false);
            PlayerRightPanel.SetActive(false);

            PlayerInventoryMoveButton.interactable = true;

            // === Определяем тип источника: сундук vs существо/труп/сумка ===
            var source = ChestUIManager.Instance?.CurrentSource;
            bool isChest = source is ChestController;

            // Сундук — нельзя «выбросить всё» (нельзя выбросить предметы из сундука)
            // Существо / труп / сумка — можно
            OtherInventoryDropButton.interactable = !isChest;

            if (_previewManager != null) _previewManager.ClosePreview();

            _isInventoryOpened = true;
            PanelMode(true);

            _input.OnInteractTriggered += _inventoryManager.UseSelectedSlot;
            _input.OnInteractStopPressed += _itemUsageRouter.OnUseItemFinished;
        }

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

            RadialMenuCurrentTargetGO = targetGO;

            // Открываем через RadialMenuController
            var controller = RadialMenuController.Instance;
            if (controller == null)
            {
                Debug.LogError("[PanelsUIController] RadialMenuController.Instance == null!");
                return;
            }

            controller.Open(ctx);

            _isRadialMenuOpened = true;
            PanelMode(true);
            // SyncPanelMode(); 
        }

        // public void CloseRadialMenu(bool setPanelMode = false)
        public void CloseRadialMenu()
        {
            RadialMenuController.Instance?.Close();

            if (!_isRadialMenuOpened) return;

            RadialMenuCurrentTarget = null;
            RadialMenuCurrentTargetGO = null;

            _isRadialMenuOpened = false;
            PanelMode(false);
            // SyncPanelMode();

            if (_tooltipManager != null) _tooltipManager.HideTooltip();

            // Сбрасываем зажатие E, если меню закрылось
            _input?.ForceResetInteract();

        }


        // Закрытие панелей инвентаря
        public void CloseInventoryPanel()
        {
            TopButtons.SetActive(false);
            InventoryPanel.SetActive(false);
            OtherCenterPanel.SetActive(false);
            OtherRightPanel.SetActive(false);
            PlayerCenterPanel.SetActive(false);
            PlayerRightPanel.SetActive(false);

            if (_previewManager != null) _previewManager.ClosePreview();
            if (_tooltipManager != null) _tooltipManager.HideTooltip();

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
            // SetInventoryOpened(false);
            // SyncPanelMode();
        }

        // Закрытие панели энграмм
        public void CloseEngramsPanel()
        {
            EngramsPanel.SetActive(false);
        }

        // Закрытие сундука
        public void CloseChestPanel()
        {
            // ПРАВКА (Пункт 11b): только запрос менеджеру.
            // Отписки OnInteractTriggered/OnInteractStopPressed делает CloseInventoryPanel,
            // который вызывается из CloseInternal → CloseAllPanels. Дубль убран.
            ChestUIManager.Instance?.Close();

            //удалить: _input.OnInteractTriggered -= _inventoryManager.UseSelectedSlot;
            //удалить: _input.OnInteractStopPressed -= _itemUsageRouter.OnUseItemFinished;
        }

        // Закрытие всех панелей
        // ДОБАВЛЕНО (Пункт 11b-7): защита от рекурсии
        // CloseAllPanels → ChestUIManager.Close → CloseInternal → CloseAllPanels
        private bool _isClosingAllPanels = false;

        public void CloseAllPanels()
        {
            if (_isClosingAllPanels) return;
            _isClosingAllPanels = true;
            try
            {
                // ПРАВКА (Пункт 11b-7): возвращаем вызов менеджера.
                // Без него кнопка "Закрыть" скрывала UI, но CurrentSource оставался,
                // OnInventoryClosed не вызывался (анимация сундука не играла),
                // слоты не сбрасывались -> следующее открытие пустое.
                ChestUIManager.Instance?.Close();

                CloseInventoryPanel();
                CloseEngramsPanel();
                PanelMode(false);
            }
            finally
            {
                _isClosingAllPanels = false;
            }
        }

        // Переключение инвентаря по клавише
        public void ToggleInventory()
        {
            if (_input != null && _input.openInventory)
            {
                if (!_isInventoryOpened)
                {
                    OpenPlayerInventory();
                    // PanelMode(true);
                }
                else
                {
                    // ПРАВКА (Пункт 11b-7): единая точка закрытия всех панелей.
                    // CloseAllPanels сам закрывает ChestUIManager, если открыт чужой инвентарь.
                    CloseAllPanels();

                    //удалить: if (ChestUIManager.Instance != null && ChestUIManager.Instance.IsOpened)
                    //удалить: {
                    //удалить:     ChestUIManager.Instance.Close();
                    //удалить: }
                    //удалить: else
                    //удалить: {
                    //удалить:     CloseInventoryPanel();
                    //удалить:     CloseEngramsPanel();
                    //удалить:     PanelMode(false);
                    //удалить: }
                }
                _input.ResetOpenInventory();
            }
        }

        // Переключение между вкладками инвентаря и крафта
        public void ShowInventorySlots()
        {
            SetActive(InventorySlots, CraftingSlots);
            SetActiveButton(InventorySlotsButton, CraftingSlotsButton);
            PlayerInventoryDropButton.interactable = true;
            PlayerInventoryMoveButton.interactable = true;
        }

        public void ShowCraftingSlots()
        {
            SetActive(CraftingSlots, InventorySlots);
            SetActiveButton(CraftingSlotsButton, InventorySlotsButton);
            PlayerInventoryDropButton.interactable = false;
            PlayerInventoryMoveButton.interactable = false;
        }

        public void ShowEngramsPanel() => SetActive(EngramsPanel, InventoryPanel);
        public void ShowInventoryPanel() => SetActive(InventoryPanel, EngramsPanel);

        void SetActive(GameObject on, GameObject off)
        {
            on.SetActive(true);
            off.SetActive(false);
        }

        void SetActiveButton(Button on, Button off)
        {
            TextMeshProUGUI onText = on.GetComponentInChildren<TextMeshProUGUI>();
            TextMeshProUGUI offText = off.GetComponentInChildren<TextMeshProUGUI>();
            Color buttonOnTextColor = onText.color;
            Color buttonOffTextColor = buttonOnTextColor;
            buttonOnTextColor.a = 1f;
            buttonOffTextColor.a = 0.5f;
            onText.color = buttonOnTextColor;
            offText.color = buttonOffTextColor;

            on.interactable = false;
            off.interactable = true;
        }


        // === Подписки на события ===

        private void RefreshPreview()
        {
            if (_previewManager != null) _previewManager.RefreshPreview();
        }
    }
}