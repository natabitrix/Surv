// Assets/Scripts/Player/PlayerNetworkState.cs
using System;
using Assets.Scripts.Player.Profile;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Сетевой слой игрока: PlayerId, Health, IsAlive, базовые статы.
    /// Server-authoritative (Health/IsAlive пишет сервер).
    /// Клиент один раз при Configure шлёт RPC RequestInitialStatsServerRpc —
    /// сервер применяет начальные значения (из сейва клиента) и реплицирует.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerNetworkState : NetworkBehaviour
    {
        // === Синхронизируемые состояния ===

        public NetworkVariable<bool> IsAlive = new(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Health = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> MaxHealth = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Stamina = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Food = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Water = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Oxygen = new(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> Torpor = new(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<FixedString64Bytes> DisplayName = new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> Level = new(
            1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);


        /// <summary>
        /// Событие «сервер применил смерть» — только на сервере.
        /// Подписывается PlayerSurvivalSystem, чтобы запустить OnPlayerDeathRoutine.
        /// </summary>
        public event Action OnServerDeathApplied;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            var initializer = GetComponent<PlayerInitializer>();
            if (initializer == null)
            {
                Debug.LogError("[PlayerNetworkState] PlayerInitializer не найден!", this);
                return;
            }

            initializer.InitializeForNetwork(IsOwner, OwnerClientId);

            // Только клиент (не хост) сообщает серверу свой characterId.
            if (IsOwner && !IsServer)
            {
                string characterId = LocalProfile.HasCharacter ? LocalProfile.CharacterId : "";
                if (!string.IsNullOrEmpty(characterId))
                    RegisterCharacterIdServerRpc(characterId);
            }

            // Клиент: подписка на изменения (для применения к своему PlayerSurvivalSystem / UI).
            if (!IsServer)
            {
                Health.OnValueChanged += OnHealthChanged;
                IsAlive.OnValueChanged += OnIsAliveChanged;
                // DisplayName/Level — позже (nameplate).
            }
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer)
            {
                Health.OnValueChanged -= OnHealthChanged;
                IsAlive.OnValueChanged -= OnIsAliveChanged;
            }
            base.OnNetworkDespawn();
        }

        // === Колбэки (клиент) ===

        private void OnHealthChanged(float previous, float current)
        {
            if (IsServer) return; // на сервере уже применено
            var survival = GetComponent<PlayerSurvivalSystem>();
            survival?.SetHealthFromNetwork(current);
        }

        private void OnIsAliveChanged(bool previous, bool current)
        {
            // Позже — UI/nameplate. Сейчас — ничего (PlayerSurvivalSystem сам ловит смерть через Health = 0).
            // На клиенте: пришла смерть с сервера → только UI/визуал.
            // Труп уже создан сервером и реплицирован.
            if (current) return;

            // Только для локального игрока — чужой болванчик не должен показывать UI.
            var localPc = PlayerController.LocalPlayer;
            if (localPc == null || localPc.gameObject != gameObject) return;

            var survival = GetComponent<PlayerSurvivalSystem>();
            survival?.ApplyNetworkDeathToClient();
        }

        // === Сеттеры (только сервер) ===

        public void SetAlive(bool alive)
        {
            if (!IsServer) return;
            if (IsAlive.Value == alive) return;
            IsAlive.Value = alive;
        }

        public void SetHealth(float value)
        {
            if (!IsServer) return;
            value = Mathf.Clamp(value, 0f, MaxHealth.Value);
            if (Mathf.Approximately(Health.Value, value)) return;

            Debug.Log($"[PlayerNetworkState.SetHealth] {name}: {Health.Value} → {value}, IsAlive={IsAlive.Value}, OwnerClientId={OwnerClientId}");


            Health.Value = value;
            bool alive = value > 0f;
            if (IsAlive.Value != alive)
                IsAlive.Value = alive;

            if (!alive)
            {
                Debug.Log($"[PlayerNetworkState.SetHealth] raising OnServerDeathApplied for {name}, subscribers={(OnServerDeathApplied != null ? OnServerDeathApplied.GetInvocationList().Length : 0)}");
                OnServerDeathApplied?.Invoke();
            }
        }

        public void SetMaxHealth(float value)
        {
            if (!IsServer) return;
            if (Mathf.Approximately(MaxHealth.Value, value)) return;
            MaxHealth.Value = value;
        }

        public void SetStamina(float value) { if (IsServer) Stamina.Value = value; }
        public void SetFood(float value) { if (IsServer) Food.Value = value; }
        public void SetWater(float value) { if (IsServer) Water.Value = value; }
        public void SetOxygen(float value) { if (IsServer) Oxygen.Value = value; }
        public void SetTorpor(float value) { if (IsServer) Torpor.Value = value; }
        public void SetDisplayName(string value) { if (IsServer) DisplayName.Value = new FixedString64Bytes(value ?? ""); }
        public void SetLevel(int value) { if (IsServer) Level.Value = value; }

        // === RPC: клиент → сервер ===

        /// <summary>
        /// Клиент сообщает серверу свой characterId (заменяет remote_N).
        /// Сервер сохраняет в PlayerProgress болванчика (isDummy: true).
        /// </summary>
        [Rpc(SendTo.Server)]
        private void RegisterCharacterIdServerRpc(string characterId, RpcParams rpcParams = default)
        {
            if (string.IsNullOrEmpty(characterId)) return;
            if (IsServer && IsOwner) return; // хост — не перезаписываем

            var progress = GetComponent<PlayerProgress>();
            if (progress == null) return;
            progress.AssignIdentity(characterId, isDummy: true);
        }

        /// <summary>
        /// Клиент при Configure (загрузка сейва) сообщает серверу начальные статы.
        /// Сервер применяет их в NetworkVariable (Health/IsAlive/etc.) → репликация.
        /// Вызывать только на клиенте (владельце) — при старте/респавне.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestInitialStatsServerRpc(
            float health, float maxHealth,
            float stamina, float food, float water, float oxygen, float torpor,
            FixedString64Bytes displayName, int level,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            // Проверка: отправитель — владелец этого игрока.
            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;

            MaxHealth.Value = maxHealth;
            Health.Value = Mathf.Clamp(health, 0f, maxHealth);
            Stamina.Value = stamina;
            Food.Value = food;
            Water.Value = water;
            Oxygen.Value = oxygen;
            Torpor.Value = torpor;
            DisplayName.Value = displayName;
            Level.Value = level;
            IsAlive.Value = health > 0f;
        }


        /// <summary>
        /// Клиент запрашивает урон. Сервер применяет и, если Health <= 0, инициирует смерть.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestDamageServerRpc(float damage, RpcParams rpcParams = default)
        {
            if (!IsServer || damage <= 0f) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;
            if (!IsAlive.Value) return;

            SetHealth(Health.Value - damage);
        }

        /// <summary>
        /// Клиент/хост-игрок принудительно запрашивает смерть (DieManually, кнопка «Die»).
        /// Сервер авторитетно применяет смерть.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestManualDeathServerRpc(RpcParams rpcParams = default)
        {
            if (!IsServer) return;

            var sender = FindPlayerByClientId(rpcParams.Receive.SenderClientId);
            if (sender == null || sender.gameObject != gameObject) return;
            if (!IsAlive.Value) return;

            SetHealth(0f);
        }



        private static PlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var p in PlayerController.AllPlayers)
            {
                if (p == null) continue;
                var netObj = p.GetComponent<NetworkObject>();
                if (netObj != null && netObj.OwnerClientId == clientId) return p;
            }
            return null;
        }
    }
}