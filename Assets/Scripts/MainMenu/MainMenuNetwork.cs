// Assets/Scripts/MainMenu/MainMenuNetwork.cs
using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Assets.Scripts.Player.Profile;

namespace Assets.Scripts.MainMenu
{
    public class MainMenuNetwork : MonoBehaviour
    {
        [Header("Настройки сети")]
        public string gameSceneName = "GameWorld";
        [Tooltip("Таймаут ожидания подключения клиента (сек)")]
        public float clientConnectTimeout = 5f;

        private bool _isStarting = false;
        private float _connectTimer = 0f;
        private bool _waitingForConnection = false;
        private Action _onConnectFailed;

        /// <summary>Запуск хоста.</summary>
        public bool StartHost()
        {
            if (_isStarting) return false;
            _isStarting = true;
            Debug.Log("[MainMenuNetwork.StartHost]: Запускаем Хост...");

            if (!NetworkManager.Singleton.StartHost())
            {
                Debug.LogError("[MainMenuNetwork] StartHost() вернул false.");
                _isStarting = false;
                return false;
            }

            NetworkManager.Singleton.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
            return true;
        }

        /// <summary>
        /// Подключение как клиент с таймаутом.
        /// onFailed вызывается при ошибке подключения.
        /// </summary>
        public bool StartClient(Action onFailed)
        {
            if (_isStarting) return false;
            _isStarting = true;
            _onConnectFailed = onFailed;
            _waitingForConnection = true;
            _connectTimer = 0f;

            Debug.Log("[MainMenuNetwork.StartClient]: Подключаемся как Клиент...");

            // Подписываемся на события NGO
            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

            NetworkManager.Singleton.StartClient();
            return true;
        }

        private void Update()
        {
            if (!_waitingForConnection) return;

            _connectTimer += Time.unscaledDeltaTime;
            if (_connectTimer >= clientConnectTimeout)
            {
                Debug.LogWarning($"[MainMenuNetwork] Таймаут подключения ({clientConnectTimeout} сек). Хост не найден.");
                CleanupClient();
                _onConnectFailed?.Invoke();
            }
        }

        private void OnClientConnected(ulong clientId)
        {
            Debug.Log($"[MainMenuNetwork] Подключено к серверу (clientId={clientId})");
            _waitingForConnection = false;
            _isStarting = false;

            // Отписываемся — дальше работает обычная логика игры
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        private void OnClientDisconnected(ulong clientId)
        {
            Debug.LogWarning("[MainMenuNetwork] Отключено от сервера во время попытки подключения.");
            if (_waitingForConnection)
            {
                CleanupClient();
                _onConnectFailed?.Invoke();
            }
        }

        private void CleanupClient()
        {
            _waitingForConnection = false;
            _isStarting = false;
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
            NetworkManager.Singleton.Shutdown();
        }

        public void ResetStartingState() => _isStarting = false;
        public bool IsStarting => _isStarting;
    }
}