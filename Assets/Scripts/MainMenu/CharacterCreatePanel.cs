// Assets/Scripts/MainMenu/CharacterCreatePanel.cs
using System;
using Assets.Scripts.Player.Profile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.MainMenu
{
    /// <summary>
    /// Экран создания персонажа. Пока: имя + автосгенерированный GUID.
    /// ВАЖНО: скрипт НЕ управляет активностью своего GameObject —
    /// этим владеет MainMenuManager. Иначе Awake не вызовется на выключенном объекте.
    /// </summary>
    public class CharacterCreatePanel : MonoBehaviour
    {
        [Tooltip("Внутренняя карточка. Можно оставить пустым — тогда используется сам объект.")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_InputField nameInput;
        [SerializeField] private Button createButton;
        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text errorText;
        [SerializeField] private TMP_Text idPreviewText;
        [SerializeField] private int minNameLength = 2;
        [SerializeField] private int maxNameLength = 20;

        private Action _onCreated;
        private Action _onCancelled;
        private bool _initialized;

        // Больше НЕТ Hide() в Awake — активность отдаём наружу.
        private void Awake() => EnsureInitialized();

        private void OnEnable()
        {
            // На случай, если объект включили раньше, чем отработал Awake.
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            if (createButton != null) createButton.onClick.AddListener(OnCreateClicked);
            if (backButton != null) backButton.onClick.AddListener(OnBackClicked);

            if (nameInput != null)
            {
                nameInput.characterLimit = maxNameLength;
                nameInput.onValueChanged.AddListener(_ => Validate());
                nameInput.onSubmit.AddListener(_ =>
                {
                    if (createButton != null && createButton.interactable) OnCreateClicked();
                });
            }
        }

        /// <summary>Только подготовка полей и колбэков. Активность включает вызывающий.</summary>
        public void Show(Action onCreated, Action onCancelled = null)
        {
            EnsureInitialized();

            _onCreated = onCreated;
            _onCancelled = onCancelled;

            if (panelRoot != null) panelRoot.SetActive(true);
            if (errorText != null) errorText.text = "";
            if (idPreviewText != null) idPreviewText.text = "ID будет назначен автоматически";

            if (nameInput != null)
            {
                nameInput.text = "";
                nameInput.Select();
                nameInput.ActivateInputField();
            }

            Validate();
        }

        /// <summary>Сброс состояния. Активность выключает вызывающий.</summary>
        public void Hide()
        {
            if (nameInput != null) nameInput.text = "";
            if (errorText != null) errorText.text = "";
            _onCreated = null;
            _onCancelled = null;
        }

        private void Validate()
        {
            string name = nameInput != null ? nameInput.text.Trim() : "";
            bool ok = name.Length >= minNameLength && name.Length <= maxNameLength;
            if (createButton != null) createButton.interactable = ok;
            if (errorText != null)
                errorText.text = ok || name.Length == 0 ? "" : $"Имя: от {minNameLength} до {maxNameLength} символов";
        }

        private void OnCreateClicked()
        {
            string name = nameInput != null ? nameInput.text.Trim() : "";
            if (name.Length < minNameLength) return;

            LocalProfile.Create(name);

            var cb = _onCreated;   // копируем ДО Hide(), т.к. Hide обнуляет колбэки
            Hide();
            cb?.Invoke();
        }

        private void OnBackClicked()
        {
            var cb = _onCancelled;
            Hide();
            cb?.Invoke();
        }
    }
}