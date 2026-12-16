// Assets/Scripts/Core/NetworkDisconnectHandler.cs
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Следит за отключением от сервера. При дисконнекте:
    /// 1. Сохраняет прогресс и прирученных
    /// 2. Возвращает в главное меню
    /// Вешается на WorldManagers в GameWorld.
    /// </summary>
    public class NetworkDisconnectHandler : MonoBehaviour
    {
        private bool _isReturningToMenu = false;

        private void OnEnable()
        {
            if (NetworkManager.Singleton != null)
                NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }

        private void OnDisable()
        {
            if (NetworkManager.Singleton != null)
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (_isReturningToMenu) return;

            // Хост тоже получает этот колбэк при StopHost — игнорируем
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost)
                return;

            // Псевдокод для сервера
            NetworkManager.Singleton.OnClientDisconnectCallback += (clientId) =>
            {
                // Найти все существа, где OwnerClientId == clientId
                // Вызвать у них ChangeOwnership(ServerId)
            };

            _isReturningToMenu = true;
            Debug.LogWarning("[NetworkDisconnectHandler] Отключено от сервера. Возврат в главное меню.");

            SaveBeforeExit();
            ReturnToMainMenu();
        }

        private void SaveBeforeExit()
        {
            // Сохраняем прогресс локального игрока
            var lp = PlayerController.LocalPlayer;
            if (lp != null)
            {
                var progress = lp.GetComponent<PlayerProgress>();
                progress?.Save("NetworkDisconnectHandler.SaveBeforeExit");
            }

            // Сохраняем прирученных
            TamingManager.Instance?.SaveAll();
        }

        private void ReturnToMainMenu()
        {
            // Загружаем главное меню
            SceneManager.LoadScene("MainMenu");
        }
    }
}