using System;
using Assets.Scripts.Core;
using Assets.Scripts.Player.Profile;
using Assets.Scripts.UI;
using Assets.Scripts.UI.Notifications;
using TMPro;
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
        [SerializeField] private string GameScene = "GameWorld";
        [SerializeField] private float timeScale = 1f;

        // --- новые поля ---
        [Header("Персонаж")]
        [SerializeField] private Button deleteCharacterButton;
        [SerializeField] private TMP_Text characterInfoText;      // "Наташа · ур. 12"
        [SerializeField] private CharacterCreatePanel createPanel;
        [SerializeField] private GameObject characterCreatePanelRoot;
        [SerializeField] private GameObject deleteConfirmPanel;   // простая модалка
        [SerializeField] private TMP_Text deleteConfirmText;
        [SerializeField] private Button deleteConfirmYes;
        [SerializeField] private Button deleteConfirmNo;

        private Action _pendingPlayAction;   // что запустить после создания персонажа

        private void Awake()
        {
            if (mainMenuCanvas != null) mainMenuCanvas.SetActive(true);
            PauseManager.Instance?.ForceHidePause();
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
            if (deleteCharacterButton != null)
                deleteCharacterButton.onClick.AddListener(OnDeleteCharacterClicked);
            if (deleteConfirmYes != null)
                deleteConfirmYes.onClick.AddListener(OnDeleteConfirmed);
            if (deleteConfirmNo != null)
                deleteConfirmNo.onClick.AddListener(OnDeleteCanceled);

            RefreshCharacterUI();
        }

        /// <summary>Показывает имя персонажа и доступность кнопки удаления.</summary>
        private void RefreshCharacterUI()
        {
            bool has = LocalProfile.HasCharacter;
            if (deleteCharacterButton != null) deleteCharacterButton.interactable = has;
            if (characterInfoText != null)
                characterInfoText.text = has ? $"Выбранный персонаж: {LocalProfile.DisplayName}" : "Персонаж не создан";
        }

        /// <summary>
        /// Гейт перед входом в игру. Активностью панелей управляет МЕНЕДЖЕР,
        /// т.к. скрипт на выключенном объекте не получает Awake.
        /// </summary>
        private void RequireCharacter(Action playAction)
        {
            if (LocalProfile.HasCharacter)
            {
                LocalProfile.Touch();
                playAction?.Invoke();
                return;
            }

            if (characterCreatePanelRoot == null || createPanel == null)
            {
                Debug.LogError("[MainMenu] Не назначен characterCreatePanelRoot / createPanel!");
                return;
            }

            _pendingPlayAction = playAction;

            SetMenuButtonsInteractable(false);
            if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);

            // 1. СНАЧАЛА включаем объект — теперь его Awake/OnEnable отработают
            characterCreatePanelRoot.SetActive(true);

            // 2. ПОТОМ готовим поля и колбэки
            createPanel.Show(OnCharacterCreated, OnCharacterCreateCancelled);
        }

        private void OnCharacterCreated()
        {
            characterCreatePanelRoot.SetActive(false);
            RefreshCharacterUI();

            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            SetMenuButtonsInteractable(true);

            var action = _pendingPlayAction;
            _pendingPlayAction = null;

            LocalProfile.Touch();
            action?.Invoke();
        }

        private void OnCharacterCreateCancelled()
        {
            characterCreatePanelRoot.SetActive(false);
            _pendingPlayAction = null;

            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            SetMenuButtonsInteractable(true);
        }

        // === ОБЁРТКИ КНОПОК ===
        private void OnStartHostClicked() => RequireCharacter(StartHostInternal);

        private void OnStartClientClicked()
        {
            RequireCharacter(StartClientInternal);
        }

        private void OnStartSingleClicked() => RequireCharacter(StartSingleInternal);


        private void StartHostInternal()
        {
            if (network == null) { Debug.LogError("[MainMenuManager] network is null"); return; }

            // ВАЖНО: Ставим флаг МУЛЬТИПЛЕЕРА
            if (GameAssets.Instance != null && GameAssets.Instance.GameSettings != null)
            {
                GameAssets.Instance.GameSettings.isMultiplayer = true;
                // Debug.Log("[MainMenu] Режим: Мультиплеер (isMultiplayer = true)");
            }

            PlayerPrefs.SetInt("GameMode", 1);
            SetMenuButtonsInteractable(false);

            if (!network.StartHost())
                SetMenuButtonsInteractable(true);
        }

        private void StartClientInternal()
        {
            if (network == null) { Debug.LogError("[MainMenuManager] network is null"); return; }

            if (GameAssets.Instance != null && GameAssets.Instance.GameSettings != null)
            {
                GameAssets.Instance.GameSettings.isMultiplayer = true;
                // Debug.Log("[MainMenu] Режим: Мультиплеер (isMultiplayer = true)");
            }

            PlayerPrefs.SetInt("GameMode", 1);
            SetMenuButtonsInteractable(false);

            // === НОВОЕ: передаём колбэк ошибки ===
            if (!network.StartClient(OnClientConnectFailed))
                SetMenuButtonsInteractable(true);
        }

        /// <summary>Вызывается при таймауте или отказе подключения.</summary>
        private void OnClientConnectFailed()
        {
            Debug.LogError("[MainMenu] Не удалось подключиться: хост не запущен или недоступен.");

            // Возвращаем кнопки
            SetMenuButtonsInteractable(true);

            // Показываем уведомление
            if (NotificationManager.Instance != null)
            {
                NotificationManager.Instance.ShowTopNote(
                    NotificationType.Warning,
                    "Хост не запущен. Запустите сервер перед подключением.",
                    playSound: true);
            }
        }

        private void StartSingleInternal()
        {
            // 1. Устанавливаем флаг СИНГЛПЛЕЕРА в настройках
            // GameAssets.Instance уже существует (он в сцене MainMenu и DontDestroyOnLoad)
            if (GameAssets.Instance != null && GameAssets.Instance.GameSettings != null)
            {
                GameAssets.Instance.GameSettings.isMultiplayer = false;
                Debug.Log("[MainMenu] Режим: Синглплеер (isMultiplayer = false)");
            }
            else
            {
                Debug.LogError("[MainMenu] GameAssets или GameSettings не найдены! Флаг не установлен.");
            }

            // 2. Сохраняем в PlayerPrefs (на всякий случай, если где-то используется)
            PlayerPrefs.SetInt("GameMode", 0);

            // 3. Блокируем кнопки и грузим сцену
            SetMenuButtonsInteractable(false);
            LoadGameScene();
        }

        private void OnDeleteCharacterClicked()
        {
            if (!LocalProfile.HasCharacter) return;

            string id = LocalProfile.CharacterId;
            int creatures = CharacterService.CountOwnedCreatures(id);

            if (deleteConfirmText != null)
                deleteConfirmText.text =
                    $"Удалить персонажа «{LocalProfile.DisplayName}»?\n" +
                    $"Будут безвозвратно удалены: уровень, инвентарь, энграммы" +
                    (creatures > 0 ? $" и прирученные существа ({creatures} шт.)." : ".") +
                    "\nОтменить это будет невозможно.";

            if (deleteConfirmPanel != null)
            {
                deleteConfirmPanel.SetActive(true);
                if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
                if (settingsPanel != null) settingsPanel.SetActive(false);
            }
            else OnDeleteConfirmed(); // если модалку ещё не сделал — хотя бы не молча
        }

        private void OnDeleteConfirmed()
        {
            if (deleteConfirmPanel != null) deleteConfirmPanel.SetActive(false);
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
            CharacterService.DeleteCharacter(LocalProfile.CharacterId);
            RefreshCharacterUI();
        }

        private void OnDeleteCanceled()
        {
            if (deleteConfirmPanel != null) deleteConfirmPanel.SetActive(false);
            if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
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
            if (createPanel != null) createPanel.gameObject.SetActive(false);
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
            if (createPanel != null) createPanel.gameObject.SetActive(false);
        }

        // === ЗАГРУЗКА СИНГЛА ===

        public void LoadGameScene()
        {
            SetRealPause(false);
            SetCursorVisible(false);

            // // Перечитываем файл перед загрузкой сцены
            // if(PlayerController.LocalPlayer == null)
            // {
            //     Debug.LogError("[MainMenuManager] PlayerController.LocalPlayer is null!", this);
            //     return;
            // }

            // var playerProgress = PlayerController.LocalPlayer.GetComponent<PlayerProgress>();
            // if (playerProgress != null)
            // {
            //     playerProgress.ReloadFromFile();
            // }
            // else
            // {
            //     Debug.LogError("[MainMenuManager] PlayerProgress not found!", this);
            // }


            // ✅ Показываем загрузочный экран
            if (LoadingScreenManager.Instance != null)
            {
                LoadingScreenManager.Instance.ForceReset();
                LoadingScreenManager.Instance.Show("Загрузка игры...");
            }

            SceneManager.LoadScene(GameScene);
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