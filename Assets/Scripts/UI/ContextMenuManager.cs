using Assets.Scripts.Crafting;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Assets.Scripts.UI
{
    /// <summary>
    /// Управляет показом и скрытием контекстного меню.
    /// Требует ручного создания Canvas в редакторе.
    /// </summary>
    public class ContextMenuManager : MonoBehaviour
    {
        public static ContextMenuManager Instance { get; private set; }

        // === НАЗНАЧАТЬ В ИНСПЕКТОРЕ ===
        [Header("Ссылки на UI (создаются вручную в редакторе)")]
        [SerializeField] private Canvas _contextMenuCanvas;     // Основной Canvas меню
        [SerializeField] private Image _overlay;
        [SerializeField] private RectTransform _panel; // Панель фона (_panel)
        [SerializeField] private RectTransform _contentPanel;    // Контейнер для кнопок (обычно пустой GameObject внутри _panel)
        public GameObject ContextMenuContentPanel => _contentPanel.gameObject;    // Контейнер для кнопок (обычно пустой GameObject внутри _panel)

        [Header("Префабы")]
        public GameObject menuItemButtonPrefab; // Префаб кнопки из папки Prefabs

        private Item _currentItem;
        private Recipe _currentRecipie;
        private System.Action _onUseCallback;
        private System.Action _onDropCallback;
        private System.Action _onRepairCallback;
        private System.Action _onCraftCallback;

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
            }

            if (_overlay != null)
            {
                if(_overlay.GetComponent<CloseOnOutsideClick>() == null)
                {
                    _overlay.gameObject.AddComponent<CloseOnOutsideClick>();
                }
            }
        }

        // Предметы
        public static void Show(
            Item item,
            System.Action onUse,
            System.Action onDrop,
            System.Action onRepair,
            Vector2 position
        )
        {
            if (Instance == null) return;
            Instance._currentItem = item;
            Instance._onUseCallback = onUse;
            Instance._onDropCallback = onDrop;
            Instance._onRepairCallback = onRepair;
            Instance._menuPosition = position;
            Instance.BuildAndShow();
        }

        // Крафт
        public static void Show(
            Recipe recipe,
            System.Action onCraft,
            Vector2 position
        )
        {
            if (Instance == null) return;
            Instance._currentRecipie = recipe;
            Instance._onCraftCallback = onCraft;
            Instance._menuPosition = position;
            Instance.BuildAndShow();
        }

        public void Hide()
        {
            _overlay.gameObject.SetActive(false);
        }

        private Vector2 _menuPosition = Vector2.zero;

        void BuildAndShow()
        {
            // Активируем Canvas, если он неактивен
            if (!_overlay.gameObject.activeSelf)
            {
                _overlay.gameObject.SetActive(true);
            }

            // Очистка
            for (int i = _contentPanel.childCount - 1; i >= 0; i--)
            {
                Destroy(_contentPanel.GetChild(i).gameObject);
            }

            // Добавление кнопок
            if (_currentItem != null)
            {
                string useButton = (_currentItem.itemType == ItemType.Placeable) ? "Разместить" : "Использовать";
                AddButton(useButton, OnUseClicked);
                AddButton("Выбросить", OnDropClicked);
                if (_currentItem.hasDurability) AddButton("Ремонтировать", OnRepairClicked);
            }

            if (_currentRecipie != null)
            {
                AddButton("Создать", OnCraftClicked);
            }

            // Пересчитываем размер _panel по содержимому
            Canvas.ForceUpdateCanvases();

            // Позиционирование
            PositionMenu();
        }

        void AddButton(string text, System.Action onClick)
        {
            if (menuItemButtonPrefab == null)
            {
                Debug.LogError("menuItemButtonPrefab is not assigned!");
                return;
            }

            var buttonObj = Instantiate(menuItemButtonPrefab, _contentPanel);
            var buttonComp = buttonObj.GetComponent<ContextMenuItemButton>();
            if (buttonComp != null)
            {
                buttonComp.Initialize(text, onClick);
            }
            else
            {
                Debug.LogWarning("ContextMenuItemButton component not found on prefab!");
            }
        }

        void PositionMenu()
        {
            if (_panel == null || _contextMenuCanvas == null) return;

            Camera cam = _contextMenuCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _contextMenuCanvas.worldCamera;
            Vector2 localPoint;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _contextMenuCanvas.transform as RectTransform,
                _menuPosition,
                cam,
                out localPoint))
            {
                // Смещение: вниз и вправо от курсора
                // localPoint += new Vector2(10, -_panel.sizeDelta.y - 10);
                localPoint += new Vector2(100, 0);

                // Получаем размеры Canvas и _panel
                RectTransform canvasRect = _contextMenuCanvas.transform as RectTransform;
                float canvasWidth = canvasRect.rect.width;
                float canvasHeight = canvasRect.rect.height;
                float panelWidth = _panel.rect.width;
                float panelHeight = _panel.rect.height;

                // Проверка: выходит ли меню за правый край
                if (localPoint.x + panelWidth / 2 > canvasWidth / 2)
                {
                    localPoint.x = canvasWidth / 2 - panelWidth / 2 - 10;
                }

                // Проверка: выходит ли меню за нижний край
                // (поднимаем меню выше, если кликнули в нижней части экрана)
                if (localPoint.y - panelHeight / 2 < -canvasHeight / 2)
                {
                    localPoint.y = -canvasHeight / 2 + panelHeight / 2 + 10;
                }

                _panel.anchoredPosition = localPoint;
            }
        }

        void OnUseClicked()
        {
            // Debug.Log("Use clicked");
            _onUseCallback?.Invoke();
            Hide();
        }

        void OnDropClicked()
        {
            // Debug.Log("Drop clicked");
            _onDropCallback?.Invoke();
            Hide();
        }

        void OnRepairClicked()
        {
            // Debug.Log("OnRepairClicked");
            _onRepairCallback?.Invoke();
            Hide();
        }

        void OnCraftClicked()
        {
            // Debug.Log("OnCraftClicked");
            _onCraftCallback?.Invoke();
            Hide();
        }


    }
}