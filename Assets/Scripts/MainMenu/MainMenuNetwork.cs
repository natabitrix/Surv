using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.MainMenu
{
    /// <summary>
    /// Сетевой слой главного меню. Отвечает только за запуск хоста/клиента
    /// и загрузку игровой сцены через NetworkSceneManager.
    /// Не знает про UI и кнопки.
    /// </summary>
    public class MainMenuNetwork : MonoBehaviour
    {
        [Header("Настройки сети")]
        [Tooltip("Имя сцены, куда мы перейдем после нажатия кнопки.")]
        public string gameSceneName = "GameWorld";

        private bool _isStarting = false;

        /// <summary>Запуск хоста. Защищено от двойного вызова.</summary>
        public bool StartHost()
        {
            if (_isStarting) return false;
            _isStarting = true;

            Debug.Log("Запускаем Хост...");

            if (!NetworkManager.Singleton.StartHost())
            {
                Debug.LogError("[MainMenuNetwork] StartHost() вернул false — хост не запущен.");
                _isStarting = false;
                return false;
            }

            NetworkManager.Singleton.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
            return true;
        }

        /// <summary>Подключение как клиент. Защищено от двойного вызова.</summary>
        public bool StartClient()
        {
            if (_isStarting) return false;
            _isStarting = true;

            Debug.Log("Подключаемся как Клиент...");
            NetworkManager.Singleton.StartClient();
            return true;
        }

        /// <summary>Сброс состояния запуска (если нужно попробовать снова).</summary>
        public void ResetStartingState() => _isStarting = false;

        public bool IsStarting => _isStarting;
    }
}