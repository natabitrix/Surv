// Assets/Scripts/Player/PlayerNetworkIdentity.cs
using Assets.Scripts.Player.Profile;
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

            // Только клиент (не хост) сообщает серверу свой characterId.
            // Хост — это сервер, у него уже правильный PlayerId (он владелец).
            if (IsOwner && !IsServer)
            {
                string characterId = LocalProfile.HasCharacter ? LocalProfile.CharacterId : "";
                if (!string.IsNullOrEmpty(characterId))
                {
                    RegisterCharacterIdServerRpc(characterId);
                }
            }
        }

        /// <summary>
        /// Клиент сообщает серверу свой реальный characterId.
        /// Сервер сохраняет его в PlayerProgress болванчика (заменяет remote_N).
        /// </summary>
        [Rpc(SendTo.Server)]
        private void RegisterCharacterIdServerRpc(string characterId, RpcParams rpcParams = default)
        {
            if (string.IsNullOrEmpty(characterId)) return;

            // Страховка: хост — не перезаписываем (он владелец, у него правильный PlayerId).
            if (IsServer && IsOwner) return;

            var progress = GetComponent<PlayerProgress>();
            if (progress == null) return;

            // Перезаписываем remote_N на characterId.
            // isDummy: true — сервер не грузит сейв клиента, только запоминает ID.
            progress.AssignIdentity(characterId, isDummy: true);
        }
    }
}