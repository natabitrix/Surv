// Assets/Scripts/UI/Tooltip/TooltipManager.cs
namespace Assets.Scripts.UI.Tooltip
{
    using System.Collections;
    using System.Text;
    using UnityEngine;
    using UnityEngine.UI;
    using TMPro;
    using UnityEngine.InputSystem;
    using System.Collections.Generic;
    using Assets.Scripts.Items;
    using Assets.Scripts.Player;
    using Assets.Scripts.InventorySystem;
    using Unity.VisualScripting;

    /// <summary>
    /// A singleton manager that controls the lifecycle of a single tooltip instance.
    /// It handles showing, hiding, positioning, and resizing logic.
    /// </summary>
    public class TooltipManager : MonoBehaviour
    {
        #region Static Instance
        public static TooltipManager Instance { get; private set; }
        #endregion

        #region Fields
        [Header("Core Configuration")]
        [Tooltip("The UI Prefab for the tooltip itself.")]
        [SerializeField] private Tooltip tooltipPrefab;
        [SerializeField] private GameObject rootCanvas;
        [SerializeField] private GameObject RootCanvasGO;

        [Header("Layout Settings")]
        [Tooltip("The maximum width the tooltip can have before its text starts wrapping.")]
        [SerializeField, Min(50f)] private float maxTooltipWidth = 200f;
        [Tooltip("The maximum width the tooltip icon can have before its text starts wrapping.")]
        [SerializeField, Min(0f)] private float tooltipIconWidth = 46f;

        [Header("Animation Settings")]
        [Tooltip("The duration of the fade-in and fade-out animations in seconds.")]
        [SerializeField, Min(0f)] private float fadeDuration = 0.2f;

        [Header("Positioning")]
        [Tooltip("An offset to apply to the tooltip's position relative to the mouse cursor.")]
        [SerializeField] private Vector2 positionOffset = new(0, -20);
        [Tooltip("Отступ от курсора, когда тултип перевёрнут вверх (для нижних слотов).")]
        [SerializeField] private float flippedVerticalGap = 8f;

        // --- Private State ---
        private Tooltip tooltipInstance;
        private RectTransform tooltipRect;
        private CanvasGroup canvasGroup;
        private Coroutine activeCoroutine;
        #endregion

        #region Unity Lifecycle
        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                // DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            // Failsafe to ensure a Canvas exists.
            if (!rootCanvas)
            {
                if (RootCanvasGO.TryGetComponent<InventoryView>(out var view))
                {
                    var localPlayer = PlayerController.LocalPlayer;
                    if (localPlayer == null) return;
                    var inventoryManager = localPlayer.GetComponent<InventoryManager>();
                    if (inventoryManager.View != null)
                        rootCanvas = inventoryManager.View.TooltipRootCanvas;
                }
            }


            if (!rootCanvas)
            {
                Debug.LogError("TooltipManager Error: No Canvas found in scene. Please add a Canvas.");
                return;
            }

            // Instantiate and cache components for efficiency.
            GameObject tooltipObj = Instantiate(tooltipPrefab.gameObject, rootCanvas.transform, false);
            tooltipInstance = tooltipObj.GetComponent<Tooltip>();
            tooltipRect = tooltipObj.GetComponent<RectTransform>();
            canvasGroup = tooltipObj.GetComponent<CanvasGroup>();

            tooltipObj.SetActive(false);
        }
        #endregion

        #region Public API
        /// <summary>
        /// Показывает тултип с указанным содержимым.
        /// </summary>
        /// <param name="content">Основной текст тултипа.</param>
        /// <param name="title">Заголовок (может быть пустым).</param>
        /// <param name="icon">Иконка (может быть null).</param>
        /// <param name="rightPanelList">Список предметов для правой панели (может быть null).</param>
        /// <param name="rightPanelTitle">Заголовок правой панели.</param>
        /// <param name="titleColor">Цвет заголовка.</param>
        /// <param name="iconColor">Цвет иконки.</param>
        /// <param name="delay">Задержка перед показом.</param>
        public void ShowTooltip(
            string content,
            string title,
            Sprite icon,
            List<(int amount, Item item)> rightPanelList,
            string rightPanelTitle,
            Color titleColor,
            Color iconColor,
            float delay)
        {
            if (!tooltipInstance)
            {
                return;
            }

            if (string.IsNullOrEmpty(content) && string.IsNullOrEmpty(title))
            {
                return; // не показываем пустой тултип
            }

            // "Last Command Wins": Stop any previous coroutine.
            if (activeCoroutine != null) StopCoroutine(activeCoroutine);
            activeCoroutine = StartCoroutine(ShowRoutine(
                content, title, icon, rightPanelList, rightPanelTitle,
                titleColor, iconColor, delay));
        }

        public void HideTooltip()
        {
            if (!tooltipInstance) return;
            if (activeCoroutine != null) StopCoroutine(activeCoroutine);
            if (tooltipInstance.gameObject.activeInHierarchy)
                activeCoroutine = StartCoroutine(FadeOut());
        }
        #endregion

        #region Coroutines & Logic
        private IEnumerator ShowRoutine(
            string content,
            string title,
            Sprite icon,
            List<(int amount, Item item)> rightPanelList,
            string rightPanelTitle,
            Color titleColor,
            Color iconColor,
            float delay)
        {
            canvasGroup.alpha = 0;
            yield return new WaitForSeconds(delay);

            yield return ResizeTooltipRoutine(
                content, title, icon, rightPanelList, rightPanelTitle,
                titleColor, iconColor);

            tooltipInstance.gameObject.SetActive(true);
            tooltipInstance.transform.SetAsLastSibling();

            // Ждём, пока лэйаут пересчитается после активации
            yield return new WaitForEndOfFrame();
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipRect);

            PositionTooltip();

            activeCoroutine = StartCoroutine(FadeIn());
        }

        private IEnumerator ResizeTooltipRoutine(
            string content,
            string title,
            Sprite icon,
            List<(int amount, Item item)> rightPanelList,
            string rightPanelTitle,
            Color titleColor,
            Color iconColor)
        {
            tooltipInstance.gameObject.SetActive(false);

            float availableTitleWidth = CalculateAvailableWidthForText(tooltipInstance.titleField);
            float availableContentWidth = CalculateAvailableWidthForText(tooltipInstance.contentField);

            string wrappedTitle = WrapText(title, tooltipInstance.titleField, availableTitleWidth);
            string wrappedContent = WrapText(content, tooltipInstance.contentField, availableContentWidth);
            string wrappedSmallText = WrapText(content, tooltipInstance.smallPanelContentField, availableContentWidth);

            tooltipInstance.SetText(wrappedContent, wrappedTitle, icon, titleColor, iconColor);

            // Передаем заголовок правой панели
            tooltipInstance.SetRightPanel(rightPanelList, rightPanelTitle);

            // The robust "triple cycle" resize method.
            for (int i = 0; i < 3; i++)
            {
                tooltipInstance.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipRect);
                yield return new WaitForEndOfFrame();
                tooltipInstance.gameObject.SetActive(false);
            }
        }

        private IEnumerator FadeIn()
        {
            float start = Time.unscaledTime;
            while (Time.unscaledTime < start + fadeDuration)
            {
                if (canvasGroup == null) yield break;
                canvasGroup.alpha = Mathf.Lerp(0, 1, (Time.unscaledTime - start) / fadeDuration);
                yield return null;
            }
            if (canvasGroup != null) canvasGroup.alpha = 1;
        }

        private IEnumerator FadeOut()
        {
            float start = Time.unscaledTime;
            float startAlpha = canvasGroup.alpha;
            while (Time.unscaledTime < start + fadeDuration)
            {
                if (canvasGroup == null) yield break;
                canvasGroup.alpha = Mathf.Lerp(startAlpha, 0, (Time.unscaledTime - start) / fadeDuration);
                yield return null;
            }
            if (canvasGroup != null) canvasGroup.alpha = 0;
            if (tooltipInstance != null) tooltipInstance.gameObject.SetActive(false);
        }
        #endregion

        #region Helper Methods
        private void PositionTooltip()
        {
            float outlineSize = 0;
            Outline outline = tooltipInstance.GetComponentInChildren<Outline>();
            if (outline != null)
                outlineSize = outline.effectDistance.x;

            Vector2 mousePos = Mouse.current?.position.ReadValue() ?? Vector2.zero;

            float scale = tooltipRect.lossyScale.x;
            float totalWidth = (tooltipRect.rect.width + outlineSize) * scale;
            float totalHeight = (tooltipRect.rect.height + outlineSize) * scale;

            // pivot = (0, 1) => tooltipRect.position — левый-верхний угол тултипа

            // Базовая позиция (курсор + offset)
            float left = mousePos.x + positionOffset.x;
            float top = mousePos.y + positionOffset.y;

            // Проверяем, влезает ли тултип снизу
            float bottom = top - totalHeight;
            if (bottom < 0)
            {
                // Переворачиваем вверх.
                // Нижняя грань тултипа = курсор + небольшой зазор (flippedVerticalGap)
                bottom = mousePos.y + flippedVerticalGap;
                top = bottom + totalHeight;
            }

            // Верхняя граница экрана
            if (top > Screen.height)
                top = Screen.height;

            // Правая граница
            float right = left + totalWidth;
            if (right > Screen.width)
                left = Screen.width - totalWidth;

            // Левая граница
            if (left < 0) left = 0;

            tooltipRect.position = new Vector3(left, top, 0);
        }

        private float CalculateAvailableWidthForText(TMP_Text textElement)
        {
            float availableWidth = maxTooltipWidth - tooltipIconWidth;
            if (textElement == null) return availableWidth;

            Transform current = textElement.transform;
            while (current != null && current != tooltipInstance.transform)
            {
                if (current.TryGetComponent<LayoutGroup>(out var layoutGroup))
                {
                    availableWidth -= (layoutGroup.padding.left + layoutGroup.padding.right);
                    if (layoutGroup is HorizontalLayoutGroup hlg)
                    {
                        availableWidth -= hlg.spacing * (current.parent.childCount - 1);
                    }
                }
                current = current.parent;
            }
            return availableWidth;
        }

        private string WrapText(string text, TMP_Text tmp, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || tmp == null) return text;
            if (tmp.GetPreferredValues(text).x <= maxWidth) return text;

            StringBuilder sb = new StringBuilder();
            string[] words = text.Split(' ');
            string line = "";

            for (int i = 0; i < words.Length; i++)
            {
                string word = words[i];
                string testLine = string.IsNullOrEmpty(line) ? word : $"{line} {word}";
                if (tmp.GetPreferredValues(testLine).x > maxWidth && !string.IsNullOrEmpty(line))
                {
                    sb.AppendLine(line);
                    line = word;
                }
                else
                {
                    line = testLine;
                }
            }
            sb.Append(line);
            return sb.ToString();
        }
        #endregion
    }
}