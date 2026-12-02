using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.MainMenu
{
    public class MainMenuNetwork : MonoBehaviour
    {
        // Имя сцены, куда мы перейдем после нажатия кнопки
        public string gameSceneName = "GameWorld";

        public void StartHost()
        {
            Debug.Log("Запускаем Хост...");

            // Пункт 1: если StartHost не удался — сцену не грузим, иначе
            // окажемся в GameWorld без сети и без игрока.
            if (!NetworkManager.Singleton.StartHost())
            {
                Debug.LogError("[MainMenuNetwork] StartHost() вернул false — хост не запущен.");
                return;
            }

            // Пункт 1: сцену грузим ТОЛЬКО через NetworkSceneManager.
            // //удалить // SceneManager.LoadScene(gameSceneName);
            // //удалить // Важно: SceneManager.LoadScene должен вызываться ПОСЛЕ StartHost
            //
            // NetworkSceneManager переносит динамически заспавненные NetworkObject'ы
            // (наш PlayerPrefab) в DontDestroyOnLoad и возвращает их в новую сцену.
            // Обычный SceneManager.LoadScene этого не делает — игрок уничтожается.
            NetworkManager.Singleton.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
        }

        public void StartClient()
        {
            Debug.Log("Подключаемся как Клиент...");

            // Пункт 1: клиент НЕ грузит сцену сам. Он получит SceneEvent от хоста
            // после Approval (EnableSceneManagement = 1 в NetworkConfig).
            // //удалить // SceneManager.LoadScene(gameSceneName); 
            NetworkManager.Singleton.StartClient();
        }
    }
}