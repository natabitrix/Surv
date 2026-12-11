// Assets/Scripts/Creatures/Components/CreatureRidingNetworkState.cs
using Unity.Netcode;
using UnityEngine;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Сетевое состояние "кто сидит на этом существе".
    /// Вешается автоматически на корень префаба существа (рядом с NetworkObject).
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

            // Late-join: если мы подключились, когда кто-то уже верхом
            ApplyRider(RiderClientId.Value);
        }

        public override void OnNetworkDespawn()
        {
            RiderClientId.OnValueChanged -= OnRiderChanged;
            base.OnNetworkDespawn();
        }

        // === NGO v2.x: колбэк при получении прав владения ===
        public override void OnGainedOwnership()
        {
            base.OnGainedOwnership();

            Debug.Log($"[Ownership] OnGainedOwnership: RiderClientId={RiderClientId.Value}, LocalClientId={NetworkManager.Singleton.LocalClientId}");

            // Если NetworkVariable уже указывает на нас как на всадника,
            // но Mount ещё не был применён (пришёл раньше ChangeOwnership),
            // применяем сейчас — теперь NT точно принимает наши изменения.
            if (RiderClientId.Value == NetworkManager.Singleton.LocalClientId && !_riding.IsRidden)
            {
                var rider = FindPlayerByClientId(NetworkManager.Singleton.LocalClientId);
                if (rider != null)
                    _riding.Mount(rider);
            }
        }

        // === NGO v2.x: колбэк при потере прав владения ===
        public override void OnLostOwnership()
        {
            base.OnLostOwnership();

            // Если мы были всадником и потеряли права — принудительно спешиваемся локально.
            // Сервер уже установил RiderClientId = NO_RIDER, но на всякий случай чистим.
            if (_riding != null && _riding.IsRidden)
            {
                var riderNetObj = _riding.Rider?.GetComponent<NetworkObject>();
                if (riderNetObj != null && riderNetObj.OwnerClientId == NetworkManager.Singleton.LocalClientId)
                {
                    _riding.Dismount();
                }
            }
        }

        private void OnRiderChanged(ulong previous, ulong current)
        {
            Debug.Log($"[OnRiderChanged] prev={previous}, cur={current}, IsOwner={IsOwner}, LocalClientId={NetworkManager.Singleton.LocalClientId}");
            ApplyRider(current);
        }

        /// <summary>
        /// Приводит локальное состояние CreatureRiding в соответствие с сетевым значением.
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

            // === Мы будущий всадник, но ещё не Owner ===
            // Не вызываем Mount() здесь — ждём OnGainedOwnership(),
            // чтобы NetworkTransform уже принял новый Authority Mode.
            if (clientId == NetworkManager.Singleton.LocalClientId && !IsOwner)
                return;

            PlayerController rider = FindPlayerByClientId(clientId);

            if (rider == null)
            {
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
                if (RiderClientId.Value != clientId)
                    yield break;

                // Если мы будущий всадник и ещё не Owner — продолжаем ждать OnGainedOwnership
                if (clientId == NetworkManager.Singleton.LocalClientId && !IsOwner)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                    continue;
                }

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
                if (player == null) continue;
                var netObj = player.GetComponent<NetworkObject>();
                if (netObj != null && netObj.IsSpawned && netObj.OwnerClientId == clientId)
                    return player;
            }
            return null;
        }

        // === Запрос от локального игрока ===

        public bool TryRequestMount()
        {
            Debug.Log($"[TryRequestMount] IsSpawned={IsSpawned}, HasRider={HasRider}, IsOwner={IsOwner}, LocalClientId={NetworkManager.Singleton.LocalClientId}, OwnerClientId={NetworkObject.OwnerClientId}");

            if (!IsSpawned) return false;
            if (HasRider) return false;

            if (!IsOwner)
            {
                Debug.Log("[TryRequestMount] Идём по ветке RPC");
                RequestMountServerRpc();
                return true;
            }

            Debug.Log("[TryRequestMount] Идём по ветке Owner (без RPC)");
            RiderClientId.Value = NetworkManager.Singleton.LocalClientId;
            return true;
        }
        public void RequestDismount()
        {
            if (!IsSpawned) return;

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
            if (HasRider) return;

            var riding = GetComponent<CreatureRiding>();
            if (riding == null || !riding.CanBeMounted()) return;

            ulong senderId = rpcParams.Receive.SenderClientId;

            // Сначала передаём владение — клиент станет Owner и NT переключится.
            Debug.Log($"[RPC] RequestMountServerRpc: sender={senderId}, currentOwner={NetworkObject.OwnerClientId}");
            NetworkObject.ChangeOwnership(senderId);
            Debug.Log($"[RPC] After ChangeOwnership: newOwner={NetworkObject.OwnerClientId}");

            // Затем устанавливаем переменную — это триггерит OnRiderChanged на всех клиентах.
            // На клиенте-всаднике ApplyRider увидит IsOwner=false и подождёт OnGainedOwnership.
            RiderClientId.Value = senderId;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestDismountServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (RiderClientId.Value != senderId) return;

            // Сначала очищаем всадника
            RiderClientId.Value = NO_RIDER;

            // Затем возвращаем владение серверу
            NetworkObject.ChangeOwnership(NetworkManager.ServerClientId);
        }
    }
}