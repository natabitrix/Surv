using Assets.Scripts.Core;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.UI
{
    public class PauseManager : MonoBehaviour
    {
        public static PauseManager Instance { get; private set; }

        [Header("UI")]
        public GameObject PauseCanvas;
        public GameObject PausePanel;
        public GameObject SettingsPanel;

        [Header("Сцены")]
        public string GameScene;
        public string MainMenuScene;

        // [SerializeField] private PlayerInputHandler _input;
        // [SerializeField] private PlayerController _playerController;

        private PlayerInputHandler _input => PlayerController.LocalPlayer != null
            ? PlayerController.LocalPlayer.GetComponent<PlayerInputHandler>()
            : null;

        private PlayerController _playerController => PlayerController.LocalPlayer;

        private PanelsUIController _panelsUIController;

        [SerializeField] private SettingsPanelController _settingsController;

        private bool _isPauseOpened = false;
        public bool IsPauseOpened() => _isPauseOpened;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            // Debug.Log("===ПОРЯДОК ЗАГРУЗКИ===: PauseManager Awake");
        }

        private void Start()
        {
            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogError($"[PauseManager] PanelsUIController is NULL!", this);
        }

        private void Update()
        {
            // Не открываем паузу поверх экрана смерти
            if (DeathScreenManager.Instance != null && DeathScreenManager.Instance.IsDeathScreenOpened())
                return;

            if (_input == null || _panelsUIController == null) return; // ← защита

            if (_input.cancel)
            {
                bool anyPanelsOpened = false;

                if (_panelsUIController != null)
                {
                    if (_panelsUIController.IsRadialMenuOpened())
                    {
                        anyPanelsOpened = true;
                        _panelsUIController.CloseRadialMenu();
                    }
                    if (_panelsUIController.IsInventoryOpened())
                    {
                        anyPanelsOpened = true;
                        _panelsUIController.CloseAllPanels();
                    }
                }

                if (!anyPanelsOpened)
                {
                    if (_isPauseOpened) ResumeFromPause();
                    else SetPause();
                }

                _input.ResetCancel();
            }
        }

        public void SetPause()
        {
            if (_isPauseOpened) return;
            _isPauseOpened = true;

            PauseCanvas.SetActive(true);
            PausePanel.SetActive(true);
            SettingsPanel.SetActive(false);

            LockCamera(true);
            SetRealPause(true);
            SetCursorVisible(true);

            // Debug.Log("SetPause()");
        }


        public void ResumeFromPause()
        {
            if (!_isPauseOpened) return;
            _isPauseOpened = false;

            PauseCanvas.SetActive(false);
            PausePanel.SetActive(false);
            SettingsPanel.SetActive(false);

            SetCursorVisible(false);
            LockCamera(false);
            SetRealPause(false);

            // Debug.Log("ResumeFromPause()");
        }

        // === КНОПКИ ===

        /// <summary>
        /// Кнопка «Умереть» на паузе (для теста).
        /// </summary>
        public void OnDieButtonClick()
        {
            // 1. Скрываем паузу
            ForceHidePause();

            // 2. Снимаем паузу с timeScale, иначе DieManually может «зависнуть»
            SetRealPause(false);

            // 3. Флаг смерти — PlayerSurvivalSystem.Update его поймает
            // Получаем ссылки на системы ТЕКУЩЕГО локального игрока
            var survival = _playerController.GetComponent<PlayerSurvivalSystem>();
            if (survival != null)
                survival.DieManually = true;
        }

        public void ForceHidePause()
        {
            _isPauseOpened = false;
            if (PauseCanvas != null) PauseCanvas.SetActive(false);
            if (PausePanel != null) PausePanel.SetActive(false);
            if (SettingsPanel != null) SettingsPanel.SetActive(false);
        }

        // === НАСТРОЙКИ ===

        public void OpenSettings()
        {
            PausePanel.SetActive(false);
            SettingsPanel.SetActive(true);
            _settingsController?.OnSettingsOpened();
        }

        public void ApplySettings()
        {
            _settingsController?.OnSaveButtonClicked();
            PausePanel.SetActive(true);
            SettingsPanel.SetActive(false);
        }

        public void CancelSettings()
        {
            _settingsController?.OnCancelButtonClicked();
            PausePanel.SetActive(true);
            SettingsPanel.SetActive(false);
        }

        // === ВЫХОД ===

        private void SaveWorld(string SaveString)
        {
            TamingManager.Instance?.SaveAll();

            GameTime.Save();

            var progress = PlayerController.LocalPlayer.GetComponent<PlayerProgress>();
            progress?.Save(SaveString);

            SetRealPause(false);
        }

        /// <summary>
        /// Выход в главное меню: сохраняет мир, останавливает NGO-сессию (если активна),
        /// затем загружает сцену MainMenu. Без Shutdown повторный StartHost невозможен.
        /// </summary>
        public void LoadMainMenuScene()
        {
            SaveWorld("LoadMainMenuScene");

            // Pre-task 0.5: останавливаем сетевую сессию перед сменой сцены.
            // NetworkManager остаётся в состоянии Listening после выгрузки GameWorld,
            // и повторный StartHost/StartClient блокируется внутренней проверкой NGO.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            SceneManager.LoadScene(MainMenuScene);
            ForceHidePause();
        }

        /// <summary>
        /// Выход из игры: сохраняет мир, останавливает NGO-сессию, завершает приложение.
        /// </summary>
        public void QuitGame()
        {
            SaveWorld("QuitGame");

            // Pre-task 0.5: корректное завершение сетевой сессии перед выходом.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // === ВСПОМОГАТЕЛЬНОЕ ===

        private void LockCamera(bool isLock)
        {
            if (_playerController != null)
                _playerController.LockCamera = isLock;
        }

        private void SetCursorVisible(bool visible)
        {
            Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = visible;
        }

        private void SetRealPause(bool on)
        {
            // В мультиплеере пауза НЕ морозит мир.
            if (on && !SessionMode.ShouldPauseTimeScale) return;
            Time.timeScale = on ? SessionMode.SingleplayerPauseTimeScale : 1f;
        }
    }
}