// Assets/Scripts/Player/PlayerSurvivalSystem.cs

using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Corpses;
using Assets.Scripts.Creatures;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Player;
using Assets.Scripts.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    public class PlayerSurvivalSystem : MonoBehaviour
    {
        private PlayerProgress _progress;
        private PlayerNetworkState _netState;
        private bool _statsDirty = false;

        // === Текущие значения ===
        private float _health;
        private float _stamina;
        private float _oxygen;
        private float _food;
        private float _water;
        private float _weight;
        private float _torpor;

        [Header("Consumption Rates")]
        private float _foodLossPerSecond = 0.01f;
        private float _waterLossPerSecond = 0.02f;
        private float _staminaLossPerSecondAtMaxSpeed = 2f;
        private float _oxygenLossPerSecondUnderwater = 3f;
        private float _healthLossPerSecondWhenCritical = 1f;

        [Header("Recovery")]
        private float _staminaRecoveryPerSecond = 20f;
        private float _oxygenRecoveryPerSecond = 20f;
        private float _healthRecoveryPerSecond = 1f;

        [Header("Death Timing")]
        [Tooltip("Задержка перед показом экрана смерти (сек). " +
                 "Даёт ragdoll упасть. Не зависит от Time.timeScale.")]
        private float _deathScreenDelay = 2.5f;

        // === Состояния ===
        public bool IsUnderwater { get; set; } = false;
        public float CurrentMovementSpeed { get; set; } = 0f;
        public float MaxMovementSpeed { get; set; } = 6f;

        // === Геттеры ===
        public float Health => _health;
        public float Stamina => _stamina;
        public float Oxygen => _oxygen;
        public float Food => _food;
        public float Water => _water;
        public float Weight => _weight;
        public float Torpor => _torpor;

        public float MaxHealth => _progress?.GetMaxValue(StatType.Health) ?? 100f;
        public float MaxStamina => _progress?.GetMaxValue(StatType.Stamina) ?? 100f;
        public float MaxOxygen => _progress?.GetMaxValue(StatType.Oxygen) ?? 100f;
        public float MaxFood => _progress?.GetMaxValue(StatType.Food) ?? 100f;
        public float MaxWater => _progress?.GetMaxValue(StatType.Water) ?? 100f;
        public float MaxWeight => _progress?.GetMaxValue(StatType.Weight) ?? 100f;
        public float MaxTorpor => _progress?.GetMaxValue(StatType.Torpor) ?? 100f;

        public bool IsAlive() => !_isDead && _health > 0;
        public bool DieManually = false;

        private bool _isDead = false;
        private bool _isConfigured = false;   // статы заполнены из сейва/дефолтов
        private bool _isReady = false;        // разрешена обработка смерти в Update
        private Coroutine _consumptionRoutine;

        public bool IsConfigured() => _isConfigured;

        // === СОБЫТИЯ ===
        public event Action OnSurvivalStatsChanged;
        public event Action<float> OnPlayerDamaged;
        public event Action OnPlayerDied;
        public event Action OnPlayerRespawned;

        private void Awake()
        {
            _progress = GetComponent<PlayerProgress>();
            _netState = GetComponent<PlayerNetworkState>();
            if (_progress == null)
                Debug.LogError("[PlayerSurvivalSystem] PlayerProgress not found on this player!", this);

            // Debug.Log("===ЗАГРУЗКА===: PlayerSurvivalSystem Awake");
        }

        private void OnEnable()
        {
            if (_netState != null)
            {
                _netState.OnServerDeathApplied -= HandleServerDeathApplied;
                _netState.OnServerDeathApplied += HandleServerDeathApplied;
            }
        }

        private void OnDisable()
        {
            if (_netState != null)
                _netState.OnServerDeathApplied -= HandleServerDeathApplied;
        }

        private void SubscribeServerDeath()
        {
            if (_netState == null) return;
            _netState.OnServerDeathApplied -= HandleServerDeathApplied;
            _netState.OnServerDeathApplied += HandleServerDeathApplied;
        }

        /// <summary>
        /// Шаг 4 оркестратора: заполняет текущие значения статов из сейва либо дефолтами.
        /// Не запускает потребление и НЕ разрешает обработку смерти.
        /// </summary>
        /// <param name="data">Загруженный сейв; null — новый персонаж.</param>
        public void Configure(PlayerSaveData data)
        {
            if (data != null)
            {
                LoadFrom(data);

                // === ПРОВЕРКА СТАТУСА СМЕРТИ ПРИ ЗАГРУЗКЕ ===
                if (data.isDead)
                {
                    Debug.Log($"[PlayerSurvivalSystem] Персонаж загружен мёртвым. Вызываем Soft Kill.", this);

                    // Ставим флаги, чтобы MarkReady() не ругался, 
                    // хотя сам процесс инициализации прерывается.
                    _isConfigured = true;
                    _isDead = true;

                    // Не запускаем рутину создания трупа!
                    // Труп уже существует в мире (загружен CorpseManager).
                    // Просто отключаем игрока и готовим UI.
                    KillWithoutCorpse();

                    // ВАЖНО: выходим из Configure, чтобы не идти дальше по обычной логике
                    // MarkReady() здесь не нужен, так как Update() будет выходить по _isDead
                    return;
                }
            }
            else
            {
                ResetToDefaults();
                if (_progress != null && _progress.IsIdentityReady && !_progress.IsNewPlayer)
                    Debug.LogWarning($"[PlayerSurvivalSystem] Сейв не найден для {_progress.PlayerId}, используем дефолт.", this);
            }

            _isConfigured = true;
            _isDead = false;
            _statsDirty = true;


            SyncToNetwork();

            // Debug.Log($"[Configure client] _health={_health}, MaxHealth={MaxHealth}, _progress={_progress != null}, statLevels={(_progress != null ? _progress.GetStatLevel(StatType.Health) : -1)}");

            // Клиент: сообщить серверу начальные статы из сейва (Health/Stamina/Food/etc.).
            // Хост — он сам сервер, SyncToNetwork уже применил; RPC не нужен.
            if (_netState != null && _netState.IsSpawned && !_netState.IsServer)
            {
                string name = _progress != null && _progress.IsIdentityReady ? LocalProfileDisplayNameSafe() : "";
                _netState.RequestInitialStatsServerRpc(
                    _health, MaxHealth, _stamina, _food, _water, _oxygen, _torpor,
                    new Unity.Collections.FixedString64Bytes(name),
                    _progress != null ? _progress.Level : 1);

                // === СЕТЕВОЙ ИНВЕНТАРЬ: клиент шлёт начальное состояние на сервер ===
                if (_netState != null && _netState.IsSpawned && !_netState.IsServer)
                {
                    var invNetState = GetComponent<PlayerInventoryNetworkState>();
                    if (invNetState != null && _progress != null && _progress.IsIdentityReady)
                    {
                        // Сериализуем main + hotbar + карту хотбара + экипировку
                        var mainSlots = SerializeInventoryData(_progress.mainInventoryData);
                        var hotbarSlots = SerializeInventoryData(_progress.hotbarInventoryData);
                        string hotbarMapJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                            GetHotbarSlotMap(_progress));
                        int equippedIndex = -1;
                        SlotOwner equippedOwner = SlotOwner.Hotbar;

                        var equipment = GetComponent<PlayerEquipment>();
                        if (equipment != null && equipment.IsEquipped)
                        {
                            equippedIndex = equipment.EquippedSlotIndex;
                            equippedOwner = equippedIndex < 10 ? SlotOwner.Hotbar : SlotOwner.Inventory;
                        }

                        invNetState.RequestInitialInventoryServerRpc(
                            mainSlots,
                            hotbarSlots,
                            new Unity.Collections.FixedString512Bytes(hotbarMapJson),
                            equippedIndex,
                            equippedOwner);
                    }
                }
            }

            SubscribeServerDeath();
        }

        private static string LocalProfileDisplayNameSafe()
        {
            return Profile.LocalProfile.HasCharacter
                ? Profile.LocalProfile.DisplayName : "";
        }

        private IEnumerator DelayedShowDeathScreen()
        {
            // Ждём, пока WorldBootstrap закончит загрузку чанков и труб.
            // Иначе карта ещё не готова, и значок трупа будет негде поставить.
            yield return new WaitUntil(() =>
                WorldBootstrap.Instance != null &&
                !WorldBootstrap.Instance.IsLoadingInProgress());

            ShowDeathUI();
            OnPlayerDied?.Invoke(); // Уведомляем подписчиков (DeathScreenManager)
        }

        /// <summary>
        /// Разрешает Update() обрабатывать смерть. Вызывается строго после Configure().
        /// До этого момента нулевые поля не могут привести к мгновенной смерти.
        /// </summary>
        public void MarkReady()
        {
            if (!_isConfigured)
            {
                Debug.LogError("[PlayerSurvivalSystem] MarkReady вызван до Configure!", this);
                return;
            }
            _isReady = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: запускает корутину потребления статов (идемпотентно).
        /// </summary>
        public void StartConsumption()
        {
            if (!_isReady)
            {
                Debug.LogError("[PlayerSurvivalSystem] StartConsumption вызван до MarkReady!", this);
                return;
            }
            if (_consumptionRoutine != null) return;
            _consumptionRoutine = StartCoroutine(UpdateSurvivalStats());
        }

        /// <summary>
        /// Останавливает потребление статов (смерть / деактивация игрока).
        /// </summary>
        public void StopConsumption()
        {
            if (_consumptionRoutine == null) return;
            StopCoroutine(_consumptionRoutine);
            _consumptionRoutine = null;
        }

        private void ResetToDefaults()
        {
            _health = MaxHealth;
            _stamina = MaxStamina;
            _food = MaxFood;
            _water = MaxWater;
            _oxygen = MaxOxygen;
            _weight = 0f;
            _torpor = 0f;

            _statsDirty = true;
        }

        /// <summary>
        /// Единая точка синхронизации статов на сервер.
        /// Пишет Health/IsAlive/Stamina/Food/Water/Oxygen/Torpor/MaxHealth.
        /// Вызывать: при изменениях (флаг _statsDirty) + раз в 0.1 с в UpdateSurvivalStats.
        /// </summary>
        private void SyncToNetwork()
        {
            if (_netState == null) return;
            if (!_netState.IsServer) return;
            if (!_statsDirty) return;

            _netState.SetMaxHealth(MaxHealth);
            _netState.SetHealth(_health);
            _netState.SetStamina(_stamina);
            _netState.SetFood(_food);
            _netState.SetWater(_water);
            _netState.SetOxygen(_oxygen);
            _netState.SetTorpor(_torpor);
            // IsAlive синхронно с Health (внутри SetHealth).

            _statsDirty = false;
        }

        // ==========================================
        // === ИНВЕНТАРЬ ===
        // ==========================================
        private static InventoryNetworkState.SlotData[] SerializeInventoryData(InventoryData data)
        {
            if (data?.slots == null) return System.Array.Empty<InventoryNetworkState.SlotData>();
            var result = new InventoryNetworkState.SlotData[data.slots.Count];
            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                if (slot == null || slot.IsEmpty)
                {
                    result[i] = new InventoryNetworkState.SlotData
                    { ItemId = default, Count = 0, Durability = -1f };
                }
                else
                {
                    result[i] = new InventoryNetworkState.SlotData
                    {
                        ItemId = new Unity.Collections.FixedString64Bytes(slot.item?.Id ?? ""),
                        Count = slot.count,
                        Durability = slot.currentDurability
                    };
                }
            }
            return result;
        }

        private static Dictionary<string, int> GetHotbarSlotMap(PlayerProgress progress)
        {
            // hotbarSlotMap приватный — используем reflection или добавляем геттер.
            // Для простоты: возвращаем пустой словарь, если нет доступа.
            var field = typeof(PlayerProgress).GetField("hotbarSlotMap",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field?.GetValue(progress) is Dictionary<string, int> map)
                return map;
            return new Dictionary<string, int>();
        }

        /// <summary>
        /// Проверка условия смерти. Работает только после полной готовности игрока.
        /// </summary>
        private void Update()
        {
            if (!_isReady || !_isConfigured) return;
            if (_isDead) return;

            // --- Ручная смерть (DieManually / кнопка Die) ---
            if (DieManually)
            {
                DieManually = false;

                if (NetRole.IsServer || NetRole.IsSinglePlayer)
                    ApplyDeathOnServer();
                else if (_netState != null && _netState.IsSpawned)
                    _netState.RequestManualDeathServerRpc();
                return;
            }

            // --- Смерть от статов: решает ТОЛЬКО сервер/сингл ---
            if (_health <= 0f && (NetRole.IsServer || NetRole.IsSinglePlayer))
                ApplyDeathOnServer();
        }

        /// <summary>
        /// Вызывается на клиенте из PlayerNetworkState.OnIsAliveChanged(false).
        /// Труп уже создан сервером и реплицирован. Клиент только показывает UI.
        /// </summary>
        public void ApplyNetworkDeathToClient()
        {
            if (_isDead) return;
            if (NetRole.IsServer) return; // хост обрабатывает смерть через HandleServerDeathApplied

            _isDead = true;
            _health = 0f;
            StopConsumption();

            // === КЛИЕНТ: сохраняем статус смерти и очищаем инвентарь ===
            // Сервер (dummy) не сохраняет — это делает клиент у себя.
            if (_progress != null && !_progress.IsDummy)
            {
                ClearInventoryData(_progress.mainInventoryData);
                ClearInventoryData(_progress.hotbarInventoryData);
                _progress.MarkAsDead(killerId: "Unknown", deathPos: transform.position);
                _progress.Save("PlayerDeath.ClientSide");
            }

            var pc = _progress != null ? _progress.playerController : null;
            if (pc != null)
            {
                pc?.RidingController?.CurrentMount?.ForceDismount();

                if (pc.Equipment != null && pc.Equipment.IsEquipped)
                    pc.Equipment.Unequip();

                if (pc.BuildMode != null && pc.BuildMode.IsActive())
                    pc.BuildMode.ExitBuildMode();

                TogglePlayerActive(pc, false);
                pc.ClearCurrentCombatTarget();
            }

            StartCoroutine(ClientDeathUIDelay());
        }

        private IEnumerator ClientDeathUIDelay()
        {
            yield return new WaitForSecondsRealtime(_deathScreenDelay);
            ShowDeathUI();
            OnPlayerDied?.Invoke();
        }

        /// <summary>
        /// Запрос смерти на сервере/в сингле. НЕ применяет смерть сама —
        /// только приводит PlayerNetworkState к Health=0/IsAlive=false.
        /// Это поднимает OnServerDeathApplied → HandleServerDeathApplied,
        /// который и делает всю работу. В сингле/без NetworkState —
        /// вызываем HandleServerDeathApplied напрямую.
        /// </summary>
        private void ApplyDeathOnServer()
        {
            if (!NetRole.IsServer && !NetRole.IsSinglePlayer) return;
            if (_isDead) return;

            if (_netState != null && _netState.IsServer)
            {
                // SetHealth(0) → IsAlive=false → OnServerDeathApplied → HandleServerDeathApplied.
                // Если Health уже 0 (например, умер от статов и SyncToNetwork уже записал 0),
                // SetHealth вернётся раньше и событие НЕ поднимется — поэтому:
                if (_netState.Health.Value <= 0f)
                    HandleServerDeathApplied();
                else
                    _netState.SetHealth(0f);
                return;
            }

            // Синглплеер без NetworkState (или NetworkState не сервер — не должно быть)
            HandleServerDeathApplied();
        }

        /// <summary>
        /// Единственная точка фактического применения смерти на сервере/в сингле.
        /// Вызывается:
        ///   - из OnServerDeathApplied (когда PlayerNetworkState.SetHealth довёл Health до 0,
        ///     например CreatureCombat бьёт игрока напрямую через netState.SetHealth);
        ///   - из ApplyDeathOnServer (когда сеть не поднята / Health уже 0).
        /// Идемпотентно.
        /// </summary>
        private void HandleServerDeathApplied()
        {
            Debug.Log($"[PlayerSurvivalSystem.HandleServerDeathApplied] IsServer={NetRole.IsServer}, IsSingle={NetRole.IsSinglePlayer}, _isDead={_isDead}");
            if (!NetRole.IsServer && !NetRole.IsSinglePlayer) return;
            if (_isDead) return;

            _isDead = true;
            _health = 0f;
            _statsDirty = true;
            StopConsumption();

            StartCoroutine(OnPlayerDeathRoutine());
        }


        private IEnumerator OnPlayerDeathRoutine()
        {
            if (!NetRole.IsServer && !NetRole.IsSinglePlayer) yield break;

            Debug.Log($"OnPlayerDeathRoutine 0");

            var pc = GetComponent<PlayerController>();
            if (pc == null && _progress != null)
                pc = _progress.playerController;
            if (pc == null)
            {
                Debug.LogError("[PlayerSurvivalSystem] OnPlayerDeathRoutine: pc == null, труп не создан!", this);
                yield break;
            }

            // var pc = _progress != null ? _progress.playerController : null;
            // if (pc == null) yield break;

            pc?.RidingController?.CurrentMount?.ForceDismount();

            if (pc.Equipment != null && pc.Equipment.IsEquipped)
                pc.Equipment.Unequip();

            if (pc.BuildMode != null && pc.BuildMode.IsActive())
                pc.BuildMode.ExitBuildMode();

            TogglePlayerActive(pc, false);
            pc.ClearCurrentCombatTarget();

            Debug.Log($"OnPlayerDeathRoutine 1");

            // === СЕРВЕРНАЯ ЧАСТЬ: труп, сейв, инвентарь ===
            if (NetRole.IsServer || NetRole.IsSinglePlayer)
            {
                if (CorpseManager.Instance == null)
                {
                    Debug.LogWarning("[PlayerSurvivalSystem] CorpseManager ещё не готов — ожидание перед созданием трупа.", this);
                    float t = 0f;
                    while (CorpseManager.Instance == null && t < 10f)
                    {
                        t += Time.unscaledDeltaTime;
                        yield return null;
                    }
                    if (CorpseManager.Instance == null)
                    {
                        Debug.LogError("[PlayerSurvivalSystem] CorpseManager так и не появился. Труп не создан.", this);
                    }
                }

                Debug.Log($"OnPlayerDeathRoutine 2");

                if (CorpseManager.Instance != null)
                {

                    Debug.Log($"OnPlayerDeathRoutine 3");


                    GameObject corpseBodyPrefab = CorpseManager.Instance.CorpseBodyPrefab;
                    GameObject playerCorpseGO = Instantiate(corpseBodyPrefab, pc.transform.position, Quaternion.identity);

                    if (playerCorpseGO.TryGetComponent<Corpse>(out var corpse))
                    {
                        corpse.enabled = true;
                        corpse.ActivateRagdoll();
                        corpse.StartCoroutine(corpse.StopMovingRagdoll());
                        corpse.InitializeCorpse();

                        corpse.CreateCorpseInventory("PlayerCorpse");
                        corpse.CopyPlayerItemsToCorpse(_progress.mainInventoryData, _progress.hotbarInventoryData);

                        if (corpse.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;
                    }

                    string playerId = _progress != null ? _progress.PlayerId : "unknown";
                    CorpseManager.Instance.RegisterCorpse(playerCorpseGO, playerId);

                    // === СЕТЕВОЙ СПАВН ===
                    if (NetRole.IsServer && NetRole.IsMultiplayer)
                    {
                        var netObj = playerCorpseGO.GetComponent<NetworkObject>();
                        if (netObj != null)
                            netObj.Spawn();
                        else
                            Debug.LogWarning("[PlayerSurvivalSystem] На префабе трупа игрока нет NetworkObject — труп не будет реплицироваться.");
                    }

                }

                ClearInventoryData(_progress.mainInventoryData);
                ClearInventoryData(_progress.hotbarInventoryData);
                _progress.Save("PlayerDeath.ClearedInventory");

                // === СОХРАНЯЕМ СТАТУС СМЕРТИ ===
                _progress.MarkAsDead(killerId: "Unknown", deathPos: pc.transform.position);
                _progress.Save("PlayerDeath.MarkedDead");
            }

            // Серверный хост-игрок тоже должен увидеть экран смерти.
            // У чистого клиента UI показывает ApplyNetworkDeathToClient.
            if (NetRole.IsServer && NetRole.IsClient)
            {
                // yield return new WaitForSecondsRealtime(_deathScreenDelay);
                // ShowDeathUI();
                // OnPlayerDied?.Invoke();

                var localPc = PlayerController.LocalPlayer;
                bool isLocalHostPlayer = localPc != null && localPc == pc;

                if (isLocalHostPlayer)
                {
                    yield return new WaitForSecondsRealtime(_deathScreenDelay);
                    Debug.Log($"ShowDeathUI: ");
                    ShowDeathUI();
                    OnPlayerDied?.Invoke();
                }
            }
        }


        /// <summary>
        /// Имитация смерти для загруженного мёртвого персонажа.
        /// Отключает ввод, физику, визуал игрока, но НЕ создаёт труп 
        /// (он уже есть в мире) и НЕ чистит инвентарь (он пуст в сейве).
        /// Показывает экран смерти после загрузки мира.
        /// </summary>
        public void KillWithoutCorpse()
        {
            var pc = _progress != null ? _progress.playerController : null;
            if (pc == null) return;

            Debug.Log($"KillWithoutCorpse");

            // 1. Отключаем все системы игрока (как в OnPlayerDeathRoutine)
            TogglePlayerActive(pc, false);
            pc.ClearCurrentCombatTarget();

            // 2. Ставим флаг смерти, чтобы Update() не пытался убить снова
            _isDead = true;
            _health = 0f;
            StopConsumption();
            _statsDirty = true;
            SyncToNetwork();

            // 3. Ждём окончания загрузки мира, затем показываем UI
            StartCoroutine(DelayedShowDeathScreenForPreLoaded());
        }

        private IEnumerator DelayedShowDeathScreenForPreLoaded()
        {
            // Ждём, пока WorldBootstrap закончит загрузку чанков/трупов
            yield return new WaitUntil(() =>
                WorldBootstrap.Instance == null ||
                !WorldBootstrap.Instance.IsLoadingInProgress());

            ShowDeathUI();
            OnPlayerDied?.Invoke();
        }

        /// <summary>
        /// Возрождение игрока после смерти.
        /// Позволяет выбрать точку спавна (регион или дефолт).
        /// Сбрасывает статус смерти, восстанавливает статы и активирует системы.
        /// </summary>
        /// <param name="regionId">ID региона для респавна. null — использовать первый регион (как для нового игрока).</param>
        public void Respawn(string regionId = null)
        {
            if (_progress == null)
            {
                Debug.LogError("[PlayerSurvivalSystem] Respawn: PlayerProgress == null!", this);
                return;
            }

            _isReady = false;
            _isConfigured = false;
            StopConsumption();

            // 1. Снимаем статус смерти во внутреннем объекте прогресса
            _progress.MarkAsAlive();

            // 2. Сохраняем изменение статуса "жив" на ДИСК немедленно.
            // Иначе следующий шаг ReloadFromFile прочитает старый файл с isDead=true.
            _progress.Save("PlayerSurvivalSystem.Respawn.PreReload");

            // 3. Перечитываем данные персонажа (уровень, энграммы, инвентарь).
            // Внутри LoadData() увидит isDead=false и пройдет по обычной ветке.
            _progress.ReloadFromFile();

            // 4. Рассчитываем целевую позицию возрождения.
            // Если regionId не передан — используем дефолтный путь (первый регион).
            var request = !string.IsNullOrEmpty(regionId)
                ? RespawnRequest.ForRegion(regionId)
                : RespawnRequest.ForNewPlayer();

            Vector3 respawnPos = SpawnPointRegistry.Resolve(request);

            // 5. Применяем позицию к контроллеру.
            var pc = _progress.playerController;
            if (pc != null)
            {
                pc.transform.position = respawnPos;
                // Сбрасываем вертикальную скорость и поворот, чтобы игрок стоял ровно
                pc.transform.rotation = Quaternion.identity;
            }

            // 6. Гарантированный сброс статов выживания на максимумы (как в ARK после респавна).
            ResetToDefaults();

            // 7. Активируем компоненты игрока.
            if (pc != null) TogglePlayerActive(pc, true);

            DieManually = false;
            _isDead = false;

            StartConsumption();
            HideDeathUI();

            // 8. Финальное сохранение свежего состояния (позиция спавна + полные статы).
            _progress.Save("PlayerSurvivalSystem.Respawn.PostReset");

            OnPlayerRespawned?.Invoke();

            _statsDirty = true;
            SyncToNetwork();

            if (_netState != null && _netState.IsSpawned && !_netState.IsServer)
            {
                _netState.RequestInitialStatsServerRpc(
                    _health, MaxHealth, _stamina, _food, _water, _oxygen, _torpor,
                    new Unity.Collections.FixedString64Bytes(LocalProfileDisplayNameSafe()),
                    _progress != null ? _progress.Level : 1);
            }
        }

        private void ShowDeathUI()
        {
            if (DeathScreenManager.Instance != null)
                DeathScreenManager.Instance.Show();
        }

        private void HideDeathUI()
        {
            if (DeathScreenManager.Instance != null)
                DeathScreenManager.Instance.Hide();
        }

        private void ClearInventoryData(InventoryData data)
        {
            if (data?.slots == null) return;
            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                slot.item = null;
                slot.count = 0;
                slot.currentDurability = -1f;
            }
            data.NotifyChanged();
        }

        // ==========================================
        // === ПОТРЕБЛЕНИЕ СТАТОВ ===
        // ==========================================

        private IEnumerator UpdateSurvivalStats()
        {
            const float updateInterval = 0.1f;

            while (true)
            {
                yield return new WaitForSeconds(updateInterval);

                if (_isDead) yield break;

                _food = Mathf.Max(0f, _food - _foodLossPerSecond * updateInterval);
                _water = Mathf.Max(0f, _water - _waterLossPerSecond * updateInterval);

                float normalizedSpeed = Mathf.Clamp01(CurrentMovementSpeed / MaxMovementSpeed);
                float staminaLoss = _staminaLossPerSecondAtMaxSpeed * normalizedSpeed * updateInterval;
                if (staminaLoss > 0)
                    _stamina = Mathf.Max(0f, _stamina - staminaLoss);
                else
                    _stamina = Mathf.Min(MaxStamina, _stamina + _staminaRecoveryPerSecond * updateInterval);

                if (IsUnderwater)
                    _oxygen = Mathf.Max(0f, _oxygen - _oxygenLossPerSecondUnderwater * updateInterval);
                else
                    _oxygen = Mathf.Min(MaxOxygen, _oxygen + _oxygenRecoveryPerSecond * updateInterval);

                bool isCritical = (_oxygen <= 0f) || (_food <= 0f) || (_water <= 0f)
                               || (_stamina <= 0f) || (_torpor >= MaxTorpor);
                if (isCritical)
                    _health = Mathf.Max(0f, _health - _healthLossPerSecondWhenCritical * updateInterval);
                else
                    _health = Mathf.Min(MaxHealth, _health + _healthRecoveryPerSecond * updateInterval);

                OnSurvivalStatsChanged?.Invoke();
                _statsDirty = true;
                SyncToNetwork();
            }
        }

        // ==========================================
        // === ЗАГРУЗКА / СОХРАНЕНИЕ ===
        // ==========================================

        public void SaveTo(PlayerSaveData saveData)
        {
            saveData.survivalStats = new Dictionary<StatType, float>
            {
                { StatType.Health, _health },
                { StatType.Stamina, _stamina },
                { StatType.Oxygen, _oxygen },
                { StatType.Food, _food },
                { StatType.Water, _water },
                { StatType.Weight, _weight },
                { StatType.Torpor, _torpor }
            };
        }

        public void LoadFrom(PlayerSaveData saveData)
        {
            var src = saveData.survivalStats ?? new Dictionary<StatType, float>();

            _health = Get(src, StatType.Health, MaxHealth);
            _stamina = Get(src, StatType.Stamina, MaxStamina);
            _oxygen = Get(src, StatType.Oxygen, MaxOxygen);
            _food = Get(src, StatType.Food, MaxFood);
            _water = Get(src, StatType.Water, MaxWater);
            _weight = Get(src, StatType.Weight, 0f);
            _torpor = Get(src, StatType.Torpor, 0f);

            OnSurvivalStatsChanged?.Invoke();
        }

        private float Get(Dictionary<StatType, float> dict, StatType key, float defaultValue)
        {
            return dict.TryGetValue(key, out float v) ? v : defaultValue;
        }

        // ==========================================
        // === ПУБЛИЧНЫЕ МЕТОДЫ ===
        // ==========================================

        public void RecoveryHealth(float amount)
        {
            _health = Mathf.Min(MaxHealth, _health + amount);
            OnSurvivalStatsChanged?.Invoke();
            _statsDirty = true;
            SyncToNetwork();
        }

        /// <summary>
        /// Применить здоровье с сервера (клиент — OnHealthChanged).
        /// НЕ вызывает SyncToNetwork.
        /// </summary>
        public void SetHealthFromNetwork(float value)
        {
            _health = Mathf.Clamp(value, 0f, MaxHealth);
            OnSurvivalStatsChanged?.Invoke();
        }

        public void AddFood(float amount)
        {
            _food = Mathf.Min(MaxFood, _food + amount);
            OnSurvivalStatsChanged?.Invoke();
        }

        public void AddWater()
        {
            _water = MaxWater;
            OnSurvivalStatsChanged?.Invoke();
        }

        public void AddStamina(float amount)
        {
            _stamina = Mathf.Min(MaxStamina, _stamina + amount);
            OnSurvivalStatsChanged?.Invoke();
        }

        /// <summary>
        /// Наносит урон игроку. attackerCreature (опционально) запоминается
        /// в PlayerController для питомцев AttackOwnerTarget.
        /// </summary>
        public void TakeDamage(float damage, Creature attackerCreature = null)
        {
            if (damage <= 0f) return;

            // Локальный визуал/фидбэк (не влияет на авторитетное здоровье)
            if (damage > 0f)
                OnPlayerDamaged?.Invoke(damage);

            if (NetRole.IsServer || NetRole.IsSinglePlayer)
            {
                // Сервер/сингл: применяем напрямую
                _health = Mathf.Max(0f, _health - damage);
                OnSurvivalStatsChanged?.Invoke();
                _statsDirty = true;
                SyncToNetwork(); // → SetHealth → при 0 → OnServerDeathApplied

                if (attackerCreature != null)
                {
                    var pc = GetComponent<PlayerController>();
                    pc?.NotifyAttackedBy(attackerCreature);
                }
            }
            else if (_netState != null && _netState.IsSpawned)
            {
                // Чистый клиент: просим сервер применить урон
                _netState.RequestDamageServerRpc(damage);

                if (attackerCreature != null)
                {
                    var pc = GetComponent<PlayerController>();
                    pc?.NotifyAttackedBy(attackerCreature);
                }
            }
        }

        public void AddTorpor(float amount)
        {
            _torpor = Mathf.Min(MaxTorpor, _torpor + amount);
            OnSurvivalStatsChanged?.Invoke();
        }

        public void SetWeight(float weight)
        {
            _weight = weight;
            OnSurvivalStatsChanged?.Invoke();
        }

        private void TogglePlayerActive(PlayerController pc = null, bool active = true)
        {
            if (pc == null) return;
            pc.enabled = active;
            if (pc.TryGetComponent<PlayerInteraction>(out var interact)) interact.enabled = active;
            if (pc.TryGetComponent<PlayerEquipment>(out var equipment)) equipment.enabled = active;
            if (pc.TryGetComponent<PlayerBuildMode>(out var buildMode)) buildMode.enabled = active;
            if (pc.TryGetComponent<PlayerItemUsageSystem>(out var usage)) usage.enabled = active;
            if (pc.TryGetComponent<PlayerItemHandler>(out var handler)) handler.enabled = active;

            pc.EnableInput(active);

            if (pc.TryGetComponent<PlayerAimingSystem>(out var aimingSyste)) aimingSyste.enabled = active;
            if (pc.TryGetComponent<PlayerRidingController>(out var ridingController)) ridingController.enabled = active;

            if (pc.TryGetComponent<CharacterController>(out var cc)) cc.enabled = active;

            if (pc.VisualCharacter != null)
                pc.VisualCharacter.SetActive(active);
        }
    }
}