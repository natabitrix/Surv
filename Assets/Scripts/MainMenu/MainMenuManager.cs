using System;
using Assets.Scripts.Core;
using Assets.Scripts.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Assets.Scripts.MainMenu
{
    /// <summary>
    /// UI-слой главного меню: панели, кнопки, настройки, загрузка сцены для сингла.
    /// Сетевые операции делегирует в MainMenuNetwork.
    /// </summary>
    public class MainMenuManager : MonoBehaviour
    {
        [Header("Панели")]
        [SerializeField] private GameObject mainMenuCanvas;
        [SerializeField] private GameObject mainMenuPanel;
        [SerializeField] private GameObject settingsPanel;

        [Header("Кнопки")]
        [SerializeField] private Button startHostButton;
        [SerializeField] private Button startClientButton;
        [SerializeField] private Button startSingleButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button exitGameButton;

        [Header("Ссылки")]
        [SerializeField] private MainMenuNetwork network;
        [SerializeField] private SettingsPanelController settingsController;
        [SerializeField] private string gameScene = "GameWorld";
        [SerializeField] private float timeScale = 1f;

        private void Awake()
        {
            if (mainMenuCanvas != null) mainMenuCanvas.SetActive(true);
        }

        private void Start()
        {
            // Подписка на кнопки
            if (startHostButton != null)
                startHostButton.onClick.AddListener(OnStartHostClicked);
            if (startClientButton != null)
                startClientButton.onClick.AddListener(OnStartClientClicked);
            if (startSingleButton != null)
                startSingleButton.onClick.AddListener(OnStartSingleClicked);
            if (settingsButton != null)
                settingsButton.onClick.AddListener(OpenSettings);
            if (exitGameButton != null)
                exitGameButton.onClick.AddListener(QuitGame);
        }

        // === СЕТЕВЫЕ КНОПКИ ===

        private void OnStartHostClicked()
        {
            if (network == null) { Debug.LogError("[MainMenuManager] network is null"); return; }
            SetMenuButtonsInteractable(false);
            if (!network.StartHost())
                SetMenuButtonsInteractable(true); // неудача — разблокируем
        }

        private void OnStartClientClicked()
        {
            if (network == null) { Debug.LogError("[MainMenuManager] network is null"); return; }
            SetMenuButtonsInteractable(false);
            if (!network.StartClient())
                SetMenuButtonsInteractable(true);
        }

        private void OnStartSingleClicked()
        {
            SetMenuButtonsInteractable(false);
            LoadGameScene();
        }

        private void SetMenuButtonsInteractable(bool interactable)
        {
            if (startHostButton != null) startHostButton.interactable = interactable;
            if (startClientButton != null) startClientButton.interactable = interactable;
            if (startSingleButton != null) startSingleButton.interactable = interactable;
            if (settingsButton != null) settingsButton.interactable = interactable;
            if (exitGameButton != null) exitGameButton.interactable = interactable;
        }

        // === НАСТРОЙКИ ===

        public void OpenSettings()
        {
            if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(true);
            settingsController?.OnSettingsOpened();
        }

        public void ApplySettings()
        {
            settingsController?.OnSaveButtonClicked();
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            if (settingsPanel != null) settingsPanel.SetActive(false);
        }

        public void CancelSettings()
        {
            settingsController?.OnCancelButtonClicked();
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            if (settingsPanel != null) settingsPanel.SetActive(false);
        }

        // === ЗАГРУЗКА СИНГЛА ===

        public void LoadGameScene()
        {
            SetRealPause(false);
            SetCursorVisible(false);

            if (LoadingScreenManager.Instance != null)
            {
                LoadingScreenManager.Instance.ForceReset();
                LoadingScreenManager.Instance.Show("Загрузка игры...");
            }

            SceneManager.LoadScene(gameScene);
        }

        // === УТИЛИТЫ ===

        public void SetCursorVisible(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }

        public void SetRealPause(bool on)
        {
            Time.timeScale = on ? 0 : timeScale;
        }

        public void QuitGame()
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}