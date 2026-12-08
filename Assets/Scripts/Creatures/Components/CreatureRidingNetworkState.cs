// Assets/Scripts/Creatures/Components/RidingNetworkState.cs
using Unity.Netcode;
using UnityEngine;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Сетевое состояние "кто сидит на этом существе".
    /// Вешается автоматически на корень префаба существа (рядом с NetworkObject).
    ///
    /// RiderClientId:
    ///   NO_RIDER      — свободно
    ///   иначе         — ClientId игрока-всадника
    ///
    /// Владелец существа (сервер при спавне из CreatureSpawner,
    /// клиент при спавне из TamingManager) имеет право менять это значение.
    /// </summary>
    public class CreatureRidingNetworkState : NetworkBehaviour
    {
        public const ulong NO_RIDER = ulong.MaxValue;

        public NetworkVariable<ulong> RiderClientId = new(
            NO_RIDER,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private CreatureRiding _riding;

        public bool HasRider => RiderClientId.Value != NO_RIDER;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            _riding = GetComponent<CreatureRiding>();

            if (_riding == null)
                _riding = gameObject.AddComponent<CreatureRiding>();

            RiderClientId.OnValueChanged += OnRiderChanged;

            // Late-join: если мы подключились, когда кто-то уже верхом.
            ApplyRider(RiderClientId.Value);
        }

        public override void OnNetworkDespawn()
        {
            RiderClientId.OnValueChanged -= OnRiderChanged;
            base.OnNetworkDespawn();
        }

        private void OnRiderChanged(ulong previous, ulong current)
        {
            ApplyRider(current);
        }

        /// <summary>
        /// Приводит локальное состояние CreatureRiding / RidingController
        /// в соответствие с сетевым значением.
        /// </summary>
        private void ApplyRider(ulong clientId)
        {
            if (_riding == null)
                _riding = GetComponent<CreatureRiding>();

            if (_riding == null)
                return;

            // === Свободно ===
            if (clientId == NO_RIDER)
            {
                if (_riding.IsRidden)
                    _riding.Dismount();

                return;
            }

            // === Уже актуально ===
            if (_riding.IsRidden && _riding.Rider != null)
            {
                var currentNetObj = _riding.Rider.GetComponent<NetworkObject>();

                if (currentNetObj != null && currentNetObj.OwnerClientId == clientId)
                    return;
            }

            PlayerController rider = FindPlayerByClientId(clientId);

            if (rider == null)
            {
                // Игрок ещё не появился на этом клиенте — подождём.
                StartCoroutine(WaitForRider(clientId));
                return;
            }

            _riding.Mount(rider);
        }

        private System.Collections.IEnumerator WaitForRider(ulong clientId)
        {
            float timeout = 10f;
            float elapsed = 0f;

            while (elapsed < timeout)
            {
                // Состояние могло измениться, пока ждали.
                if (RiderClientId.Value != clientId)
                    yield break;

                PlayerController rider = FindPlayerByClientId(clientId);

                if (rider != null)
                {
                    if (!_riding.IsRidden)
                        _riding.Mount(rider);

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
                if (player == null)
                    continue;

                var netObj = player.GetComponent<NetworkObject>();

                if (netObj != null && netObj.IsSpawned && netObj.OwnerClientId == clientId)
                    return player;
            }

            return null;
        }

        // === Запрос на изменение состояния (вызывается локальным игроком) ===

        public bool TryRequestMount()
        {
            if (!IsSpawned)
                return false;

            if (HasRider)
                return false;

            if (!IsOwner)
            {
                RequestMountServerRpc();
                return true; // ответ придёт через NetworkVariable
            }

            RiderClientId.Value = NetworkManager.Singleton.LocalClientId;
            return true;
        }

        public void RequestDismount()
        {
            if (!IsSpawned)
                return;

            if (!IsOwner)
            {
                RequestDismountServerRpc();
                return;
            }

            RiderClientId.Value = NO_RIDER;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestMountServerRpc(RpcParams rpcParams = default)
        {
            if (HasRider)
                return;

            var riding = GetComponent<CreatureRiding>();

            if (riding == null || !riding.CanBeMounted())
                return;

            ulong senderId = rpcParams.Receive.SenderClientId;

            // Передаём владение всаднику — он будет двигать существо.
            NetworkObject.ChangeOwnership(senderId);

            RiderClientId.Value = senderId;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestDismountServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;

            if (RiderClientId.Value != senderId)
                return;

            RiderClientId.Value = NO_RIDER;

            // Возвращаем владение серверу.
            NetworkObject.ChangeOwnership(NetworkManager.ServerClientId);
        }

    }
}