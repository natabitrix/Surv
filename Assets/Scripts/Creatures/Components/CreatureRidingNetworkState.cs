// Assets/Scripts/Creatures/Components/CreatureRidingNetworkState.cs
using Unity.Netcode;
using UnityEngine;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Сетевое состояние верховой езды.
    /// Архитектура: Client-Authoritative для движения.
    /// При посадке владение передается клиенту, при спешивании — возвращается серверу.
    /// </summary>
    public class CreatureRidingNetworkState : NetworkBehaviour
    {
        public const ulong NO_RIDER = ulong.MaxValue;

        // Server пишет, кто сидит. Это нужно для синхронизации состояния "занято/свободно".
        public NetworkVariable<ulong> RiderClientId = new(
            NO_RIDER,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private CreatureRiding _riding;

        public bool HasRider => RiderClientId.Value != NO_RIDER;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _riding = GetComponent<CreatureRiding>();
            if (_riding == null)
                _riding = gameObject.AddComponent<CreatureRiding>();

            RiderClientId.OnValueChanged += OnRiderChanged;

            // Если мы подключились поздно, применяем состояние
            ApplyRider(RiderClientId.Value);
        }

        public override void OnNetworkDespawn()
        {
            RiderClientId.OnValueChanged -= OnRiderChanged;
            base.OnNetworkDespawn();
        }

        // === Колбэк изменения всадника ===
        private void OnRiderChanged(ulong previous, ulong current)
        {
            ApplyRider(current);
        }

        private void ApplyRider(ulong clientId)
        {
            if (_riding == null) _riding = GetComponent<CreatureRiding>();
            if (_riding == null) return;

            // 1. Никого нет -> спешиваемся локально, если были верхом
            if (clientId == NO_RIDER)
            {
                if (_riding.IsRidden) _riding.Dismount();
                return;
            }

            // 2. Кто-то сел -> ищем этого игрока и сажаем
            PlayerController rider = FindPlayerByClientId(clientId);
            if (rider == null)
            {
                StartCoroutine(WaitForRider(clientId));
                return;
            }

            if (!_riding.IsRidden)
                _riding.Mount(rider);
        }

        private System.Collections.IEnumerator WaitForRider(ulong clientId)
        {
            float timeout = 5f;
            float elapsed = 0f;
            while (elapsed < timeout)
            {
                if (RiderClientId.Value != clientId) yield break;
                PlayerController rider = FindPlayerByClientId(clientId);
                if (rider != null)
                {
                    if (!_riding.IsRidden) _riding.Mount(rider);
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        public static PlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var player in Player.PlayerController.AllPlayers)
            {
                if (player == null) continue;
                var netObj = player.GetComponent<NetworkObject>();
                if (netObj != null && netObj.IsSpawned && netObj.OwnerClientId == clientId)
                    return player;
            }
            return null;
        }

        // === ЗАПРОС ПОСАДКИ (Клиент -> Сервер) ===
        public bool TryRequestMount()
        {
            if (!IsSpawned || HasRider) return false;
            RequestMountServerRpc();
            return true;
        }

        [Rpc(SendTo.Server)]
        private void RequestMountServerRpc(RpcParams rpcParams = default)
        {
            if (HasRider) return;
            var riding = GetComponent<CreatureRiding>();
            if (riding == null || !riding.CanBeMounted()) return;

            ulong senderId = rpcParams.Receive.SenderClientId;

            var creature = riding.RidingCreature;

            if (riding.RidingCreature != null && !string.IsNullOrEmpty(creature.ownerPlayerId))
            {
                var rider = FindPlayerByClientId(senderId);
                bool isOwner = rider != null && rider.PlayerId == creature.ownerPlayerId;
                bool isTribe = false;   // TODO: трайбы
                if (!isOwner && !isTribe)
                {
                    Debug.Log($"[MountDenied] Игрок {senderId} попытался сесть на чужое существо {creature.ownerPlayerId}");
                    return;
                }
            }

            // 1. ПЕРЕДАЧА ВЛАДЕНИЯ КЛИЕНТУ (Best Practice для отзывчивости)
            // Теперь клиент становится Owner. Его NetworkTransform будет слушать его движение.
            NetworkObject.ChangeOwnership(senderId);

            // 2. ОБНОВЛЕНИЕ СОСТОЯНИЯ
            RiderClientId.Value = senderId;
        }

        // === ЗАПРОС СПЕШИВАНИЯ (Клиент -> Сервер) ===
        public void RequestDismount()
        {
            if (!IsSpawned) return;
            RequestDismountServerRpc();
        }

        [Rpc(SendTo.Server)]
        private void RequestDismountServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (RiderClientId.Value != senderId) return;

            // 1. ВОЗВРАТ ВЛАДЕНИЯ СЕРВЕРУ
            // Существо снова становится "мировым объектом", управляемым AI/Сервером.
            NetworkObject.ChangeOwnership(NetworkManager.ServerClientId);

            // 2. ОБНОВЛЕНИЕ СОСТОЯНИЯ
            RiderClientId.Value = NO_RIDER;
        }

        // === ЗАЩИТА ОТ ДИСКОННЕКТА ===
        public void ForceReturnOwnershipToServer()
        {
            if (IsServer && HasRider)
            {
                NetworkObject.ChangeOwnership(NetworkManager.ServerClientId);
                RiderClientId.Value = NO_RIDER;
            }
        }
    }
}