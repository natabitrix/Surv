// Assets/Scripts/Creatures/Components/CreatureNetworkState.cs
using Unity.Netcode;
using UnityEngine;
using Unity.Collections;
using Assets.Scripts.Player;
using Assets.Scripts.Core;
using Assets.Scripts.UI.Notifications;
using Assets.Scripts.Creatures.Taming;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Сетевая синхронизация ключевых состояний существа.
    /// Вешается на корень префаба существа рядом с NetworkObject.
    /// 
    /// Заменяет обычные поля Creature (tamed, ownerPlayerId, tamedBehavior и т.д.)
    /// на NetworkVariable, чтобы все клиенты видели актуальное состояние.
    /// </summary>
    [DefaultExecutionOrder(-100)] // Раньше Creature, чтобы OnValueChanged успел примениться до первого Update
    public class CreatureNetworkState : NetworkBehaviour
    {
        // === Синхронизируемые состояния ===

        [Header("Combat State")]
        // Здоровье синхронизируется всегда. WritePermission.Server гарантирует, 
        // что только сервер может менять HP (античит).
        public NetworkVariable<float> Health = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Флаг смерти. Когда true -> все клиенты вызывают локальную логику смерти (ragdoll и т.д.)
        public NetworkVariable<bool> IsDead = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Taming State")]
        public NetworkVariable<bool> IsTamed = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsKnockedOut = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Ownership")]
        public NetworkVariable<FixedString64Bytes> OwnerPlayerId = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<FixedString64Bytes> OwnerTribeId = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Tamed Behavior")]
        public NetworkVariable<int> TamedBehaviorValue = new(
            (int)TamedBehavior.Neutral,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> FollowDistanceValue = new(
            (int)FollowDistance.Medium,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [Header("Tamed Commands")]
        public NetworkVariable<bool> IsFollowing = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsWandering = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsMating = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Torpor = new(
            0f, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> TamingProgress = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Food = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Creature _creature;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            _creature = GetComponent<Creature>();
            if (_creature == null)
            {
                Debug.LogError($"[CreatureNetworkState] Нет Creature на {gameObject.name}!", this);
                return;
            }

            Debug.Log("[OnNetworkSpawn] Заспавнен: " + _creature.name);

            Health.OnValueChanged += OnHealthChanged;
            IsDead.OnValueChanged += OnIsDeadChanged;
            IsTamed.OnValueChanged += OnIsTamedChanged;
            IsKnockedOut.OnValueChanged += OnIsKnockedOutChanged;
            Torpor.OnValueChanged += OnTorporChanged;
            TamingProgress.OnValueChanged += OnTamingProgressChanged;
            Food.OnValueChanged += OnFoodChanged;

            OwnerPlayerId.OnValueChanged += OnOwnerChanged;

            IsFollowing.OnValueChanged += OnIsFollowingChanged;
            IsWandering.OnValueChanged += OnIsWanderingChanged;
            IsMating.OnValueChanged += OnIsMatingChanged;
            TamedBehaviorValue.OnValueChanged += OnTamedBehaviorChanged;
            FollowDistanceValue.OnValueChanged += OnFollowDistanceChanged;


            // Применяем начальные значения (для late-join и загрузки из сейва)
            ApplyAllToCreature();
        }

        public override void OnNetworkDespawn()
        {
            Health.OnValueChanged -= OnHealthChanged;
            IsDead.OnValueChanged -= OnIsDeadChanged;
            IsTamed.OnValueChanged -= OnIsTamedChanged;
            IsKnockedOut.OnValueChanged -= OnIsKnockedOutChanged;
            Torpor.OnValueChanged -= OnTorporChanged;
            TamingProgress.OnValueChanged -= OnTamingProgressChanged;
            Food.OnValueChanged -= OnFoodChanged;

            OwnerPlayerId.OnValueChanged -= OnOwnerChanged;

            IsFollowing.OnValueChanged -= OnIsFollowingChanged;
            IsWandering.OnValueChanged -= OnIsWanderingChanged;
            IsMating.OnValueChanged -= OnIsMatingChanged;
            TamedBehaviorValue.OnValueChanged -= OnTamedBehaviorChanged;
            FollowDistanceValue.OnValueChanged -= OnFollowDistanceChanged;


            base.OnNetworkDespawn();
        }

        // === Колбэки изменений ===
        private void OnHealthChanged(float previous, float current)
        {
            // Debug.Log($"[NetState] OnHealthChanged: {_creature?.name}, curr={current}");
            if (_creature == null) return;
            _creature.SetHealth(current);

        }

        private void OnIsDeadChanged(bool previous, bool current)
        {
            // Debug.Log($"[NetState] OnIsDeadChanged: {_creature?.name}, prev={previous}, curr={current}, IsServer={IsServer}, IsOwner={IsOwner}, IsClient={IsClient}");
            if (_creature == null) return;
            if (!current) return;

            // На сервере визуал уже применён в CreatureDeath.Die() (SetBodyRagdoll).
            // На клиентах — применяем здесь.
            if (IsServer) return;

            _creature.Death?.ApplyDeathVisuals();
        }

        private void OnIsTamedChanged(bool previous, bool current)
        {
            if (_creature == null) return;
            _creature.tamed = current;

            // При приручении сбрасываем дикий AI
            if (current && _creature.WildAI != null)
                _creature.WildAI.SetState(CreatureWildAI.State.Wander);
        }

        private void OnIsKnockedOutChanged(bool previous, bool current)
        {
            if (_creature == null) return;
            _creature.knockedOut = current;
            // На сервере визуал уже применён в CreatureKnockout.KnockOut() / ExitKnockoutState().
            // На клиентах — применяем здесь.
            if (IsServer) return;

            if (current)
                _creature.Knockout?.ApplyKnockoutVisuals();
            else
                _creature.Knockout?.ApplyRecoverVisuals();

            Debug.Log($"[NetState] OnIsKnockedOutChanged: {_creature?.name}, curr={current}, IsServer={IsServer}");
        }

        private void OnTorporChanged(float previous, float current)
        {
            if (_creature == null) return;
            _creature.torpor = current;
        }

        private void OnTamingProgressChanged(float previous, float current)
        {
            if (_creature == null) return;
            _creature.tamingProgress = current;
        }

        private void OnFoodChanged(float previous, float current)
        {
            if (_creature == null) return;
            _creature.food = current;
        }

        private void OnTamedBehaviorChanged(int previous, int current)
        {
            if (_creature == null) return;
            _creature.SetTamedBehavior((TamedBehavior)current);
        }

        private void OnFollowDistanceChanged(int previous, int current)
        {
            if (_creature == null) return;
            _creature.SetFollowDistance((FollowDistance)current);
        }

        private void OnIsFollowingChanged(bool previous, bool current)
        {
            if (_creature == null) return;
            _creature.SetFollowing(current);
        }

        private void OnIsWanderingChanged(bool previous, bool current)
        {
            if (_creature == null) return;
            _creature.SetWandering(current);
        }

        private void OnIsMatingChanged(bool previous, bool current)
        {
            if (_creature == null) return;
            _creature.SetMating(current);
        }

        private void OnOwnerChanged(FixedString64Bytes previous, FixedString64Bytes current)
        {
            // Debug.Log($"[OnOwnerChanged] prev='{previous}', curr='{current}', IsServer={IsServer}");
            if (_creature == null) return;
            _creature.ownerPlayerId = current.ToString();
        }

        // === Публичные API для записи (только Owner/Server) ===

        public void SetHealth(float value)
        {
            if (!IsServer) return;
            Health.Value = value;
        }

        public void SetDead(bool value)
        {
            if (!IsServer) return;
            IsDead.Value = value;
        }

        public void SetTamed(bool value)
        {
            if (!IsOwner && !IsServer) return;
            IsTamed.Value = value;
        }

        public void SetKnockedOut(bool value)
        {
            if (!IsOwner && !IsServer) return;
            IsKnockedOut.Value = value;
        }

        public void SetTorpor(float value)
        {
            if (!IsServer) return;
            Torpor.Value = value;
        }

        public void SetTamingProgress(float value)
        {
            if (!IsServer) return;
            TamingProgress.Value = value;
        }

        public void SetFood(float value)
        {
            if (!IsServer) return;
            Food.Value = value;
        }

        public void SetOwner(string playerId, string tribeId = "")
        {
            // Debug.Log($"[SetOwner] playerId={playerId}, tribeId={tribeId}, IsServer={IsServer}, IsOwner={IsOwner}");
            if (!IsOwner && !IsServer) return;
            OwnerPlayerId.Value = new FixedString64Bytes(playerId);
            OwnerTribeId.Value = new FixedString64Bytes(tribeId);
        }

        public void SetTamedBehavior(TamedBehavior behavior)
        {
            if (!IsOwner && !IsServer) return;
            TamedBehaviorValue.Value = (int)behavior;
        }

        public void SetFollowDistance(FollowDistance distance)
        {
            if (!IsOwner && !IsServer) return;
            FollowDistanceValue.Value = (int)distance;
        }

        public void SetFollowing(bool value)
        {
            if (!IsOwner && !IsServer) return;
            IsFollowing.Value = value;
        }

        public void SetWandering(bool value)
        {
            if (!IsOwner && !IsServer) return;
            IsWandering.Value = value;
        }

        public void SetMating(bool value)
        {
            if (!IsOwner && !IsServer) return;
            IsMating.Value = value;
        }

        /// <summary>
        /// Применяет все текущие значения NetworkVariable к полям Creature.
        /// Вызывается при спавне и late-join.
        /// </summary>
        public void ApplyAllToCreature()
        {
            if (_creature == null) return;
            // Debug.Log($"[ApplyAll] OwnerPlayerId.Value='{OwnerPlayerId.Value}', IsServer={IsServer}, IsOwner={IsOwner}");
            _creature.SetHealth(Health.Value);
            if (IsDead.Value) _creature.SetDead();
            _creature.tamed = IsTamed.Value;
            _creature.knockedOut = IsKnockedOut.Value;
            _creature.torpor = Torpor.Value;
            _creature.tamingProgress = TamingProgress.Value;
            _creature.food = Food.Value;

            _creature.ownerPlayerId = OwnerPlayerId.Value.ToString();
            _creature.ownerTribeId = OwnerTribeId.Value.ToString();

            _creature.SetFollowing(IsFollowing.Value);
            _creature.SetWandering(IsWandering.Value);
            _creature.SetMating(IsMating.Value);
            _creature.SetTamedBehavior((TamedBehavior)TamedBehaviorValue.Value);
            _creature.SetFollowDistance((FollowDistance)FollowDistanceValue.Value);
        }

        /// <summary>
        /// Инициализирует NetworkVariable из локальных полей Creature.
        /// Вызывается на сервере после загрузки из сейва или приручения,
        /// ДО первого Spawn() или сразу после него.
        /// </summary>
        public void InitializeFromCreature()
        {
            if (_creature == null) return;
            if (!IsServer && !IsOwner) return;

            Health.Value = _creature.GetHealth();
            IsDead.Value = _creature.IsDead();
            IsTamed.Value = _creature.tamed;
            IsKnockedOut.Value = _creature.knockedOut;
            Torpor.Value = _creature.torpor;
            TamingProgress.Value = _creature.tamingProgress;
            Food.Value = _creature.food;

            OwnerPlayerId.Value = new FixedString64Bytes(_creature.ownerPlayerId ?? "");
            OwnerTribeId.Value = new FixedString64Bytes(_creature.ownerTribeId ?? "");

            IsFollowing.Value = _creature.GetIsFollowing();
            IsWandering.Value = _creature.GetIsWandering();
            IsMating.Value = _creature.GetIsMating();
            TamedBehaviorValue.Value = (int)_creature.GetTamedBehavior();
            FollowDistanceValue.Value = (int)_creature.GetFollowDistance();
        }

        /// <summary>
        /// RPC-запрос от клиента: «Я хочу нанести урон этому существу».
        /// Сервер проверяет дистанцию и применяет урон через CreatureCombat.TakeDamageServerOnly.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestTakeDamageServerRpc(float damage, float torporAmount, Vector3 hitPoint, RpcParams rpcParams = default)
        {
            // Debug.Log($"[Rpc.TakeDamage] senderClientId={rpcParams.Receive.SenderClientId}, creature={_creature?.name}");

            if (!IsServer) return;
            if (_creature == null || !_creature.IsAlive()) return;

            // Античит: дистанция от игрока-отправителя
            var senderPlayer = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (senderPlayer != null)
            {
                float dist = Vector3.Distance(senderPlayer.transform.position, _creature.transform.position);
                if (dist > 50f)
                {
                    Debug.LogWarning($"[AntiCheat] Player {rpcParams.Receive.SenderClientId} tried to hit from {dist}m away!");
                    return;
                }
            }

            // Применяем урон на сервере
            _creature.Combat?.TakeDamageServerOnly(
                damage, torporAmount, null, hitPoint,
                CombatMember.Player, senderPlayer);
        }

        /// <summary>Находит PlayerController по clientId (для античита и attackerPlayer).</summary>
        private static PlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var p in PlayerController.AllPlayers)
            {
                if (p == null) continue;
                var netObj = p.GetComponent<NetworkObject>();
                Debug.Log($"[FindPlayer] p={p.name}, OwnerClientId={netObj.OwnerClientId}, PlayerId={p.PlayerId}, targetClientId={clientId}");
                if (netObj != null && netObj.OwnerClientId == clientId) return p;
            }
            return null;
        }


        /// <summary>
        /// ВРЕМЕННЫЙ ТРАНСПОРТ (до синхронизации инвентаря через NetworkList).
        /// Клиент кладёт еду в инвентарь нокаутнутого существа → RPC → сервер кладёт
        /// в свой инвентарь и вызывает TryEatFood (еда съедается, прогресс растёт).
        /// Когда появится NetworkList для ChestInventory — этот RPC станет не нужен.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestFeedCreatureServerRpc(string itemId, int count, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            if (_creature == null || !_creature.knockedOut || _creature.tamed) return;
            if (string.IsNullOrEmpty(itemId) || count <= 0) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null || !itemDb.TryGetValue(itemId, out var item))
            {
                Debug.LogWarning($"[Feed] Item '{itemId}' не найден в базе!");
                return;
            }

            var senderPlayer = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (senderPlayer == null) return;

            // PvE-защита (владелец)
            // Debug.Log($"[Rpc.Feed] senderClientId={rpcParams.Receive.SenderClientId}, senderPlayer={senderPlayer?.PlayerId}, creatureOwner={_creature?.ownerPlayerId}");
            if (!_creature.OnTamingFoodOffered(senderPlayer.PlayerId))
            {
                NotificationManager.Instance?.Show("Это существо приручает другой игрок", null);
                return;
            }

            var inv = _creature.Interactable?.GetInventory();
            if (inv?.Data == null) return;

            // ВАЖНО: explicitActorId мог быть установлен на сервере (LocalPlayer = хост).
            // Перезаписываем на реального отправителя (клиент), иначе OnFoodOffered
            // воспримет хоста как «чужого» и перехватит владельца.
            inv.Data.Context.explicitActorId = senderPlayer.PlayerId;

            int added = inv.Data.AddItemAnywhere(item, count);

            if (added <= 0) return;

            // Съесть (если голодное) — прогресс, еда, владелец
            _creature.Taming?.TryEatFood();
        }

        /// <summary>
        /// ВРЕМЕННЫЙ ТРАНСПОРТ (до синхронизации инвентаря через NetworkList).
        /// Клиент жмёт E на наркотике в инвентаре существа → RPC → сервер удаляет 1 шт.
        /// из своего инвентаря и добавляет torpor.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestUseNarcoticServerRpc(string itemId, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            if (_creature == null || _creature.Data == null) return;
            if (string.IsNullOrEmpty(itemId)) return;

            var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
            if (itemDb == null || !itemDb.TryGetValue(itemId, out var item)) return;

            var config = _creature.Config;
            if (config == null || config.narcoticItem == null || item != config.narcoticItem) return;

            // Удалить 1 шт. из серверного инвентаря существа
            var inv = _creature.Interactable?.GetInventory();
            if (inv?.Data == null) return;

            var slot = inv.Data.slots.Find(s => !s.IsEmpty && s.item == item);
            if (slot == null) return;
            inv.Data.RemoveItemFromSlot(inv.Data.slots.IndexOf(slot), 1);

            // Torpor
            _creature.AddTorpor(config.narcoticTorporAmount);

            if (!string.IsNullOrEmpty(_creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(_creature.TamingInstanceId);
        }


        [Rpc(SendTo.Server)]
        public void RequestSetTamedCommandServerRpc(int commandType, int value, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            if (_creature == null || !_creature.tamed) return;

            // Проверка: отправитель — владелец (или трайб)
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null) return;
            if (!string.IsNullOrEmpty(_creature.ownerPlayerId) && sender.PlayerId != _creature.ownerPlayerId) return;

            switch ((TamedCommand)commandType)
            {
                case TamedCommand.SetFollowing: IsFollowing.Value = value != 0; break;
                case TamedCommand.SetWandering: IsWandering.Value = value != 0; break;
                case TamedCommand.SetMating: IsMating.Value = value != 0; break;
                case TamedCommand.SetTamedBehavior: TamedBehaviorValue.Value = value; break;
                case TamedCommand.SetFollowDistance: FollowDistanceValue.Value = value; break;
            }
        }

    }
}