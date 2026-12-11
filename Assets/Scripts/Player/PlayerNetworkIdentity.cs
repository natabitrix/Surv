// Assets/Scripts/Player/PlayerNetworkIdentity.cs
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Выдаёт PlayerId после сетевого спавна (OwnerClientId известен только здесь).
    /// Свой игрок (IsOwner) получает GUID из LocalProfile и грузит свой сейв.
    /// Чужой болванчик получает временный remote-id и НЕ трогает прогресс/файлы.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerNetworkIdentity : NetworkBehaviour
    {
        /// <summary>
        /// Тонкий адаптер NGO: передаёт факт владения оркестратору PlayerInitializer.
        /// Сам никакой логики прогресса/сейвов не выполняет.
        /// </summary>
        public override void OnNetworkSpawn()
        {
            var initializer = GetComponent<PlayerInitializer>();
            if (initializer == null)
            {
                Debug.LogError("[PlayerNetworkIdentity] PlayerInitializer не найден на префабе игрока!", this);
                return;
            }

            initializer.InitializeForNetwork(IsOwner, OwnerClientId);
        }
    }
}