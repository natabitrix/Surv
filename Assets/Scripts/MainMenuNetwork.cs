using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuNetwork : MonoBehaviour
{
    // Имя сцены, куда мы перейдем после нажатия кнопки
    public string gameSceneName = "GameWorld";

    public void StartHost()
    {
        Debug.Log("Запускаем Хост...");
        NetworkManager.Singleton.StartHost();
        
        // Загружаем игровую сцену. 
        // Важно: SceneManager.LoadScene должен вызываться ПОСЛЕ StartHost
        SceneManager.LoadScene(gameSceneName);
    }

    public void StartClient()
    {
        Debug.Log("Подключаемся как Клиент...");
        NetworkManager.Singleton.StartClient();
        
        // Клиент обычно ждет, пока хост загрузит сцену, 
        // но можно вызвать загрузку и здесь, если включен Scene Management в NGO
        // SceneManager.LoadScene(gameSceneName); 
    }
}