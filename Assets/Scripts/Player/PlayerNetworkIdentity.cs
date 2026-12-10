// Assets/Scripts/Player/PlayerNetworkIdentity.cs
using Unity.Netcode;
using UnityEngine;
using Assets.Scripts.Player.Profile;
using System;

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
        private static readonly Vector3 DefaultSpawnPoint = new Vector3(140f, 15f, 0f);

        public override void OnNetworkSpawn()
        {
            var progress = GetComponent<PlayerProgress>();
            var controller = GetComponent<PlayerController>();

            if (controller == null)
                Debug.LogError("[PlayerNetworkIdentity] PlayerController не найден!", this);

            // === Чужой игрок: только отключаем ввод/камеру ===
            // Прогресс не инициализируем: иначе на хосте болванчик клиента
            // возьмёт GUID хоста из LocalProfile, влезет в реестр (дубликат)
            // и загрузит/перезапишет чужой сейв.
            if (!IsOwner)
            {
                string remoteId = $"remote_{OwnerClientId}";
                controller?.SetPlayerId(remoteId, false);
                return;
            }

            // === Свой игрок: единый ID = GUID из локального профиля ===
            string playerId = LocalProfile.HasCharacter
                ? LocalProfile.CharacterId
                : Guid.NewGuid().ToString("N");

            if (progress != null)
                progress.SetPlayerId(playerId);
            else
                Debug.LogError("[PlayerNetworkIdentity] PlayerProgress не найден!", this);

            controller?.SetPlayerId(playerId, true);

            // Новый персонаж — фиксированная точка спавна
            if (progress != null && progress.IsNewPlayer)
            {
                transform.position = DefaultSpawnPoint;
                Debug.Log($"[PlayerNetworkIdentity] Новый игрок {playerId} — спавн в {DefaultSpawnPoint}");
            }
        }
    }
}