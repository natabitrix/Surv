// Assets/Scripts/Player/PlayerNetworkIdentity.cs
using Assets.Scripts.Player.Profile;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Пункт 1: выдаёт игроку уникальный PlayerId на основе OwnerClientId.
    /// OwnerClientId известен только после спавна, поэтому Awake/Start не подходят —
    /// используем OnNetworkSpawn.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerNetworkIdentity : NetworkBehaviour
    {
        // Пункт 1: формат player_001, player_002, ... — хост (0) даёт player_001,
        // чтобы не сломать уже существующие Player_player_001.save.
        private static string FormatPlayerId(ulong ownerClientId) => $"player_{(ownerClientId + 1):D3}";


        public override void OnNetworkSpawn()
        {
            // string playerId = FormatPlayerId(OwnerClientId);
            bool isOwner = IsOwner;

            // ID сессии больше НЕ используется как ID персонажа.
            // Этап 1: локальный владелец берёт id из своего профиля,
            //         чужие болванчики получают временный id до прихода сетевого (этап 2).
            string playerId;
            if (IsOwner)
            {
                playerId = LocalProfile.HasCharacter
                    ? LocalProfile.CharacterId
                    : $"temp_{OwnerClientId}";
            }
            else
            {
                playerId = $"remote_{OwnerClientId}";   // этап 2: заменится на реальный из реестра сервера
            }


            var progress = GetComponent<PlayerProgress>();
            if (progress != null)
                progress.SetPlayerId(playerId);
            else
                Debug.LogError("[PlayerNetworkIdentity] PlayerProgress не найден на игроке!", this);

            var pc = GetComponent<PlayerController>();
            if (pc != null)
                pc.SetPlayerId(playerId, isOwner);
            else
                Debug.LogError("[PlayerNetworkIdentity] PlayerController не найден на игроке!", this);

            // Debug.Log($"[PlayerNetworkIdentity] PlayerId = {playerId} (OwnerClientId={OwnerClientId}, IsOwner={IsOwner})");
        }
    }
}