// Assets/Scripts/InventorySystem/InventoryView.cs
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Assets.Scripts.Core;
using Assets.Scripts.Crafting;
using Assets.Scripts.Player;
using Assets.Scripts.UI;
using Assets.Scripts.UI.Tooltip;
using Unity.VisualScripting;

namespace Assets.Scripts.InventorySystem
{
    /// <summary>
    /// Представление UI инвентаря и экрана прокачки.
    /// Живёт на корне префаба InventoryView. Содержит:
    /// - хотбар (всегда видимый, вне InventoryPanel);
    /// - панель InventoryPanel (левая колонка слотов/крафта, центральная инфа игрока, правая превью или чужой инвентарь);
    /// - панель EngramsPanel (отдельная от InventoryPanel);
    /// - верхние кнопки TopButtons (видны и в инвентаре, и в энграммах).
    /// Не решает, когда открываться — это делает PanelsUIController.
    /// Владеет кнопками и панелями инвентаря, вызывает методы InventoryManager по кликам.
    /// </summary>
    public class InventoryView : MonoBehaviour
    {
        [Tooltip("Корневой объект инвентаря. Используется для спавна тултипа.")]
        public GameObject TooltipRootCanvas;

        [Header("Хотбар (всегда видимый)")]
        [Tooltip("Компонент хотбара внутри этого префаба (на объекте UIScripts).")]
        [SerializeField] private HotbarUI hotbarUI;

        [Tooltip("Корневой объект хотбара (Hotbar). Используется для показа/скрытия при смерти.")]
        [SerializeField] private GameObject hotbarRoot;

        [Header("Основные части инвентаря")]
        [Tooltip("Корневой объект панели инвентаря (InventoryPanel). Содержит левую, центральную и правую колонки.")]
        [SerializeField] private GameObject inventoryPanel;

        [Tooltip("Корневой объект верхних кнопок (TopButtons). Находится вне InventoryPanel, виден и в инвентаре, и в энграммах.")]
        [SerializeField] private GameObject topButtons;

        [Tooltip("Панель энграмм (EngramsPanel). Открывается кнопкой «Энграммы» и заменяет InventoryPanel.")]
        [SerializeField] private GameObject engramsPanel;

        [Header("Левая колонка — слоты / крафт")]
        [Tooltip("ScrollView со слотами инвентаря игрока (внутри Left/PlayerLeftPanel).")]
        [SerializeField] private GameObject inventorySlots;

        [Tooltip("ScrollView с рецептами крафта (внутри Left/PlayerLeftPanel).")]
        [SerializeField] private GameObject craftingSlots;

        [Tooltip("Кнопка переключения на вкладку инвентаря.")]
        [SerializeField] private Button inventorySlotsButton;

        [Tooltip("Кнопка переключения на вкладку крафта.")]
        [SerializeField] private Button craftingSlotsButton;

        [Header("Центральная колонка — инфа игрока / чужой инвентарь")]
        [Tooltip("Центральная панель своего инвентаря: имя, броня, уровень, строки статов (Center/PlayerCenterPanel).")]
        [SerializeField] private GameObject playerCenterPanel;

        [Tooltip("Центральная панель чужого инвентаря (Center/OtherCenterPanel).")]
        [SerializeField] private GameObject otherCenterPanel;

        [Tooltip("Кнопка переключения на вкладку своей центр. панели")]
        [SerializeField] private Button playerCenterPanelButton;

        [Tooltip("Кнопка переключения на вкладку чужой центр. панели")]
        [SerializeField] private Button otherCenterPanelButton;

        [Header("Правая колонка — превью / чужой инвентарь")]
        [Tooltip("Правая панель с превью 3D-модели (Right/PlayerRightPanel).")]
        [SerializeField] private GameObject playerRightPanel;

        [Tooltip("Правая панель с чужими слотами (Right/OtherRightPanel).")]
        [SerializeField] private GameObject otherRightPanel;

        [Tooltip("Менеджер превью 3D-модели (на объекте UIScripts).")]
        [SerializeField] private CharacterPreviewManager previewManager;

        [Tooltip("Компонент ChestUI внутри префаба (на объекте UIScripts). Используется ChestUIManager через InventoryView.ChestUI.")]
        [SerializeField] private ChestUI chestUI;

        [Header("Кнопки")]
        [Tooltip("Кнопка открытия панели энграмм.")]
        [SerializeField] private Button engramsPanelButton;

        [Tooltip("Кнопка открытия панели инвентаря.")]
        [SerializeField] private Button inventoryPanelButton;

        [Tooltip("Кнопка закрытия всех панелей.")]
        [SerializeField] private Button closeAllButton;

        [Tooltip("Выбросить всё из своего инвентаря.")]
        [SerializeField] private Button playerInventoryDropButton;

        [Tooltip("Переложить всё в чужой инвентарь (сундук).")]
        [SerializeField] private Button playerInventoryMoveButton;

        [Tooltip("Выбросить всё из чужого инвентаря (труп/сумка; для сундука заблокировано).")]
        [SerializeField] private Button otherInventoryDropButton;

        [Tooltip("Забрать всё из чужого инвентаря.")]
        [SerializeField] private Button otherInventoryMoveButton;

        // === Данные игрока ===
        [Header("Данные игрока")]

        [Tooltip("Текст имени игрока")]
        [SerializeField] private TMP_Text playerNameText;

        [Tooltip("Текст уровня игрока.")]
        [SerializeField] private TMP_Text playerLevelText;

        [Tooltip("Текст племени игрока")]
        [SerializeField] private TMP_Text playerTribeText;

        [Tooltip("Текст информации для центр. панели игрока")]
        [SerializeField] private TMP_Text playerCenterInfo;

        [Tooltip("Текст опыта игрока.")]
        [SerializeField] private TMP_Text playerXPText;

        [Tooltip("Текст доступных очков статов.")]
        [SerializeField] private TMP_Text playerStatPointsAvailableText;

        [Tooltip("Текст очков энграмм. Публичный доступ — через SetEngramPoints, чтобы не лезть в UI напрямую.")]
        [SerializeField] private TMP_Text engramPointsText;

        [Tooltip("Полоса заполнения опыта до следующего уровня.")]
        [SerializeField] private Image valueBarFill;

        [Tooltip("Контейнер строк статов.")]
        [SerializeField] private GameObject statRowsContainer;

        [Tooltip("Префаб строки стата (компонент StatUI).")]
        [SerializeField] private StatUI statRowPrefab;

        // === Данные существа / структуры ===
        [Header("Данные существа / структуры")]

        [Tooltip("Текст имени существа / структуры")]
        [SerializeField] private TMP_Text otherNameText;

        [Tooltip("Текст уровня существа.")]
        [SerializeField] private TMP_Text creatureLevelText;

        [Tooltip("Текст владелец существа / структуры")]
        [SerializeField] private TMP_Text otherOwnerText;

        [Tooltip("Текст информации для центр. панели существа / структуры")]
        [SerializeField] private TMP_Text otherCenterInfo;

        [Tooltip("Текст опыта существа.")]
        [SerializeField] private TMP_Text creatureXPText;

        [Tooltip("Текст доступных очков статов существа.")]
        [SerializeField] private TMP_Text creatureStatPointsAvailableText;

        [Tooltip("Полоса заполнения опыта до следующего уровня существа.")]
        [SerializeField] private Image creatureXPValueBarFill;

        [Tooltip("Контейнер строк статов существа / структуры")]
        [SerializeField] private GameObject otherStatRowsContainer;

        // === Ссылки на менеджеры ===
        private InventoryManager _inventoryManager;
        private PlayerProgress _progress;
        private PlayerSurvivalSystem _survival;

        private readonly List<StatUI> _statRows = new();

        /// <summary>
        /// Публичный доступ к ChestUI для ChestUIManager на сцене.
        /// </summary>
        public ChestUI ChestUI => chestUI;

        /// <summary>
        /// Инициализация view системами конкретного игрока и менеджером инвентаря.
        /// Создаёт строки статов, подписывается на события прогресса,
        /// подписывает кнопки на обработчики, инициализирует превью.
        /// </summary>
        public void InitializeInventoryView(InventoryManager inventoryManager, PlayerProgress progress, PlayerSurvivalSystem survival)
        {
            Unsubscribe();

            _inventoryManager = inventoryManager;
            _progress = progress;
            _survival = survival;

            // Скрываем панели инвентаря по умолчанию; хотбар остаётся видимым
            SetPanelsVisible(false);
            SetHotbarVisible(true);

            WireButtons();
            RebuildStatRows();
            Subscribe();
            RefreshPlayerStatsDisplay();

            // Превью инициализируется, но не открывается — откроется в ShowPlayerInventory
            if (previewManager != null)
            {
                previewManager.Initialize();
                previewManager.ClosePreview();
            }

            if (chestUI != null)
                chestUI.InitializeChestUI(inventoryManager);
        }

        // === Показ/скрытие ===

        /// <summary>
        /// Показывает панели своего инвентаря: InventoryPanel (левая + центральная + правая с превью) и TopButtons.
        /// Вызывается из PanelsUIController при открытии инвентаря игрока.
        /// </summary>
        public void ShowPlayerInventory()
        {
            SetActive(topButtons, true);
            SetActive(inventoryPanel, true);
            SetActive(engramsPanel, false);

            // Левая колонка: слоты инвентаря
            SetActive(inventorySlots, true);
            SetActive(craftingSlots, false);
            SetActiveButton(inventorySlotsButton, craftingSlotsButton);

            // Центральная: свой игрок
            ShowPlayerCenter();

            if (otherCenterPanelButton != null)
            {
                GameObject parentBtnObj = otherCenterPanelButton.transform.parent.gameObject;
                parentBtnObj.SetActive(false);
            }

            // Правая: превью
            SetActive(playerRightPanel, true);
            SetActive(otherRightPanel, false);

            // Кнопки действий
            if (playerInventoryDropButton != null) playerInventoryDropButton.interactable = true;
            if (playerInventoryMoveButton != null) playerInventoryMoveButton.interactable = true;

            previewManager?.OpenPreview();
        }

        /// <summary>
        /// Показывает панели чужого инвентаря: InventoryPanel (свой инвентарь слева, чужой справа) и TopButtons.
        /// Вызывается из PanelsUIController при открытии сундука/трупа/сумки.
        /// </summary>
        public void ShowOtherInventory()
        {
            SetActive(topButtons, true);
            SetActive(inventoryPanel, true);
            SetActive(engramsPanel, false);

            // Левая колонка: свой инвентарь (чтобы можно было перетаскивать между своим и чужим)
            SetActive(inventorySlots, true);
            SetActive(craftingSlots, false);
            SetActiveButton(inventorySlotsButton, craftingSlotsButton);

            // Центральная: чужой центр 
            ShowOtherCenter();

            if (otherCenterPanelButton != null)
            {
                GameObject parentBtnObj = otherCenterPanelButton.transform.parent.gameObject;
                parentBtnObj.SetActive(true);
            }

            // Правая: чужой инвентарь, превью скрыто
            SetActive(playerRightPanel, false);
            SetActive(otherRightPanel, true);

            previewManager?.ClosePreview();

            // Кнопка "выбросить всё" из чужого инвентаря недоступна для сундука
            var source = ChestUIManager.Instance?.CurrentSource;
            bool isChest = source is Interactables.ChestController;
            if (otherInventoryDropButton != null)
                otherInventoryDropButton.interactable = !isChest;
            if (playerInventoryMoveButton != null)
                playerInventoryMoveButton.interactable = true;
        }


        /// <summary>
        /// Показывает панель своего центра
        /// Вызывается из PanelsUIController при открытии центра игрока.
        /// </summary>
        public void ShowPlayerCenter()
        {
            // Центральная: свой игрок
            SetActive(playerCenterPanel, true);
            SetActive(otherCenterPanel, false);
            SetActiveButton(playerCenterPanelButton, otherCenterPanelButton);
        }

        /// <summary>
        /// Показывает панели чужого центра
        /// Вызывается из PanelsUIController при открытии сундука/трупа/сумки.
        /// </summary>
        public void ShowOtherCenter()
        {
            // Центральная: чужой центр 
            SetActive(playerCenterPanel, false);
            SetActive(otherCenterPanel, true);
            SetActiveButton(otherCenterPanelButton, playerCenterPanelButton);
        }

        /// <summary>
        /// Скрывает все панели инвентаря (InventoryPanel, EngramsPanel, TopButtons), оставляя хотбар видимым.
        /// Также закрывает превью.
        /// </summary>
        public void HideAllPanels()
        {
            previewManager?.ClosePreview();
            SetPanelsVisible(false);
        }

        /// <summary>
        /// Показывает/скрывает хотбар. Используется UIManager при смерти/респавне.
        /// </summary>
        public void SetHotbarVisible(bool visible)
        {
            if (hotbarRoot != null)
                hotbarRoot.SetActive(visible);
        }

        /// <summary>
        /// Переключает вкладку на слоты инвентаря (внутри InventoryPanel).
        /// </summary>
        public void ShowInventorySlots()
        {
            SetActive(inventorySlots, true);
            SetActive(craftingSlots, false);
            SetActiveButton(inventorySlotsButton, craftingSlotsButton);

            if (playerInventoryDropButton != null) playerInventoryDropButton.interactable = true;
            if (playerInventoryMoveButton != null) playerInventoryMoveButton.interactable = true;
        }

        /// <summary>
        /// Переключает вкладку на крафт (внутри InventoryPanel).
        /// </summary>
        public void ShowCraftingSlots()
        {
            SetActive(inventorySlots, false);
            SetActive(craftingSlots, true);
            SetActiveButton(craftingSlotsButton, inventorySlotsButton);

            if (playerInventoryDropButton != null) playerInventoryDropButton.interactable = false;
            if (playerInventoryMoveButton != null) playerInventoryMoveButton.interactable = false;
        }

        /// <summary>
        /// Показывает панель энграмм (отдельную от InventoryPanel) и скрывает InventoryPanel.
        /// TopButtons остаются видимыми.
        /// </summary>
        public void ShowEngramsPanel()
        {
            SetActive(topButtons, true);
            SetActive(engramsPanel, true);
            SetActive(inventoryPanel, false);

            previewManager?.ClosePreview();
        }

        /// <summary>
        /// Показывает InventoryPanel (свой инвентарь) и скрывает EngramsPanel.
        /// TopButtons остаются видимыми.
        /// </summary>
        public void ShowInventoryPanel()
        {
            SetActive(topButtons, true);
            SetActive(inventoryPanel, true);
            SetActive(engramsPanel, false);

            // Возвращаемся на вкладку слотов
            ShowInventorySlots();
        }

        // === Обновление ===

        /// <summary>
        /// Обновляет тексты уровня, опыта, очков и полосу XP.
        /// Вызывается по событию OnProgressChanged и вручную из Initialize.
        /// </summary>
        public void RefreshPlayerStatsDisplay()
        {
            if (_progress == null) return;

            int currentLevel = _progress.Level;
            float currentExp = _progress.Experience;
            int engramPoints = _progress.EngramPoints;
            float totalXPForNextLevel = _progress.GetTotalXPForLevel(_progress.Level + 1);

            if (playerLevelText != null)
                playerLevelText.text = $"Уровень: {currentLevel}";

            if (playerXPText != null)
                playerXPText.text = $"Опыт: {currentExp} / {totalXPForNextLevel}";

            if (engramPointsText != null && engramPoints > 0)
                SetEngramPoints(engramPoints);

            if (playerStatPointsAvailableText != null)
            {
                playerStatPointsAvailableText.text = _progress.StatPointsAvailable > 0
                    ? $"Очков доступно: {_progress.StatPointsAvailable}"
                    : " ";
            }

            if (valueBarFill != null)
            {
                float fill = totalXPForNextLevel > 0
                    ? Mathf.Clamp01(currentExp / totalXPForNextLevel)
                    : 0f;
                valueBarFill.fillAmount = fill;
            }

            bool canLevelUp = _progress.StatPointsAvailable > 0;
            foreach (var row in _statRows)
                row.SetPlusButtonInteractable(canLevelUp);
        }

        /// <summary>
        /// Обновляет текст очков энграмм. Используется внешними скриптами (EngramUI),
        /// чтобы не лезть в поле engramPointsText напрямую.
        /// </summary>
        public void SetEngramPoints(int points)
        {
            if (engramPointsText != null)
                engramPointsText.text = $"{points}";
        }

        /// <summary>
        /// Обновляет превью 3D-модели (например, после смены экипировки).
        /// Вызывается из PanelsUIController.RefreshPreview.
        /// </summary>
        public void RefreshPreview()
        {
            previewManager?.RefreshPreview();
        }

        // === Внутреннее ===

        private void WireButtons()
        {
            if (inventoryPanelButton != null)
            {
                inventoryPanelButton.onClick.RemoveAllListeners();
                inventoryPanelButton.onClick.AddListener(ShowInventoryPanel);
                TooltipTrigger.AddTooltip(inventoryPanelButton.gameObject, "Инвентарь");
                if (inventoryPanelButton.GetComponent<ButtonScaleEffect>() == null)
                    inventoryPanelButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            if (engramsPanelButton != null)
            {
                engramsPanelButton.onClick.RemoveAllListeners();
                engramsPanelButton.onClick.AddListener(ShowEngramsPanel);
                TooltipTrigger.AddTooltip(engramsPanelButton.gameObject, "Энграммы");
                if (engramsPanelButton.GetComponent<ButtonScaleEffect>() == null)
                    engramsPanelButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            if (closeAllButton != null)
            {
                closeAllButton.onClick.RemoveAllListeners();
                closeAllButton.onClick.AddListener(() => PanelsUIController.Instance?.CloseAllPanels());
                if (closeAllButton.GetComponent<ButtonScaleEffect>() == null)
                    closeAllButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            // Кнопки переключения левой панели
            if (inventorySlotsButton != null)
            {
                inventorySlotsButton.onClick.RemoveAllListeners();
                inventorySlotsButton.onClick.AddListener(ShowInventorySlots);
                TooltipTrigger.AddTooltip(inventorySlotsButton.gameObject, "Инвентарь");
            }

            if (craftingSlotsButton != null)
            {
                craftingSlotsButton.onClick.RemoveAllListeners();
                craftingSlotsButton.onClick.AddListener(ShowCraftingSlots);
                TooltipTrigger.AddTooltip(craftingSlotsButton.gameObject, "Ремесло");
            }

            // Кнопки переключения центра
            if (playerCenterPanelButton != null)
            {
                playerCenterPanelButton.onClick.RemoveAllListeners();
                playerCenterPanelButton.onClick.AddListener(ShowPlayerCenter);
                TooltipTrigger.AddTooltip(playerCenterPanelButton.gameObject, "Моя информация");
            }

            if (otherCenterPanelButton != null)
            {
                otherCenterPanelButton.onClick.RemoveAllListeners();
                otherCenterPanelButton.onClick.AddListener(ShowOtherCenter);
                TooltipTrigger.AddTooltip(otherCenterPanelButton.gameObject, "Информация цели");
            }

            // Кнопки выброса
            if (playerInventoryDropButton != null)
            {
                playerInventoryDropButton.onClick.RemoveAllListeners();
                playerInventoryDropButton.onClick.AddListener(() => _inventoryManager?.DropItemsFromInventory());
                TooltipTrigger.AddTooltip(playerInventoryDropButton.gameObject, "Выбросить всё");
                if (playerInventoryDropButton.GetComponent<ButtonScaleEffect>() == null)
                    playerInventoryDropButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            if (playerInventoryMoveButton != null)
            {
                playerInventoryMoveButton.onClick.RemoveAllListeners();
                playerInventoryMoveButton.onClick.AddListener(() => _inventoryManager?.MoveAllToChest());
                TooltipTrigger.AddTooltip(playerInventoryMoveButton.gameObject, "Переложить всё");
                if (playerInventoryMoveButton.GetComponent<ButtonScaleEffect>() == null)
                    playerInventoryMoveButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            if (otherInventoryDropButton != null)
            {
                otherInventoryDropButton.onClick.RemoveAllListeners();
                otherInventoryDropButton.onClick.AddListener(() => _inventoryManager?.DropItemsFromChest());
                TooltipTrigger.AddTooltip(otherInventoryDropButton.gameObject, "Выбросить всё");
                if (otherInventoryDropButton.GetComponent<ButtonScaleEffect>() == null)
                    otherInventoryDropButton.gameObject.AddComponent<ButtonScaleEffect>();
            }

            if (otherInventoryMoveButton != null)
            {
                otherInventoryMoveButton.onClick.RemoveAllListeners();
                otherInventoryMoveButton.onClick.AddListener(() => _inventoryManager?.MoveAllToPlayer());
                TooltipTrigger.AddTooltip(otherInventoryMoveButton.gameObject, "Забрать всё");
                if (otherInventoryMoveButton.GetComponent<ButtonScaleEffect>() == null)
                    otherInventoryMoveButton.gameObject.AddComponent<ButtonScaleEffect>();
            }
        }

        private void RebuildStatRows()
        {
            if (statRowPrefab == null || statRowsContainer == null)
            {
                Debug.LogError("[InventoryView] statRowPrefab or statRowsContainer is not assigned!", this);
                return;
            }

            foreach (Transform child in statRowsContainer.transform)
                Destroy(child.gameObject);
            _statRows.Clear();

            var stats = (StatType[])System.Enum.GetValues(typeof(StatType));
            foreach (var stat in stats)
            {
                if (stat == StatType.XP) continue;

                var rowObj = Instantiate(statRowPrefab, statRowsContainer.transform);
                rowObj.gameObject.SetActive(false);

                if (rowObj.TryGetComponent<StatUI>(out var row))
                {
                    row.statType = stat;
                    row.Initialize(_progress, _survival);

                    if (row.plusButton != null)
                        row.plusButton.onClick.AddListener(row.OnPlusClicked);

                    _statRows.Add(row);
                }

                rowObj.gameObject.SetActive(true);
            }
        }

        private void Subscribe()
        {
            if (_progress != null)
            {
                _progress.OnProgressChanged -= RefreshPlayerStatsDisplay;
                _progress.OnProgressChanged += RefreshPlayerStatsDisplay;
            }
        }

        private void Unsubscribe()
        {
            if (_progress != null)
                _progress.OnProgressChanged -= RefreshPlayerStatsDisplay;
        }

        /// <summary>
        /// Скрывает/показывает все панели инвентаря, кроме хотбара.
        /// При visible=false скрывает InventoryPanel, EngramsPanel и TopButtons.
        /// </summary>
        private void SetPanelsVisible(bool visible)
        {
            SetActive(inventoryPanel, visible);
            SetActive(engramsPanel, false);
            SetActive(topButtons, visible);

            // Сбрасываем колонки в исходное состояние
            SetActive(playerCenterPanel, false);
            SetActive(otherCenterPanel, false);
            SetActive(playerRightPanel, false);
            SetActive(otherRightPanel, false);
            SetActive(inventorySlots, visible);
            SetActive(craftingSlots, false);
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
            {
                go.SetActive(active);
            }
        }

        private static void SetActiveButton(Button on, Button off)
        {
            if (on != null)
            {
                var onText = on.GetComponentInChildren<TextMeshProUGUI>();
                if (onText != null)
                {
                    var c = onText.color;
                    c.a = 1f;
                    onText.color = c;
                }
                on.interactable = false;
            }

            if (off != null)
            {
                var offText = off.GetComponentInChildren<TextMeshProUGUI>();
                if (offText != null)
                {
                    var c = offText.color;
                    c.a = 0.5f;
                    offText.color = c;
                }
                off.interactable = true;
            }
        }

        /// <summary>Устанавливает заголовок чужого инвентаря (имя существа/структуры).</summary>
        public void SetOtherInventoryTitle(string title)
        {
            if (otherNameText != null)
                otherNameText.text = title;
        }

        /// <summary>Устанавливает текст владельца чужого инвентаря.</summary>
        public void SetOtherOwnerText(string ownerDisplayName)
        {
            if (otherOwnerText != null)
                otherOwnerText.text = ownerDisplayName;
        }

        /// <summary>Устанавливает имя игрока в своей центральной панели.</summary>
        public void SetPlayerInventoryTitle(string playerName, string playerId)
        {
            if (playerNameText != null) playerNameText.text = playerName;
            if (playerCenterInfo != null) playerCenterInfo.text = playerId; // временно
        }

        private void OnDestroy()
        {
            Unsubscribe();
            _statRows.Clear();
        }
    }
}