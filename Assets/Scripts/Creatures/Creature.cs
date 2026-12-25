using UnityEngine;
using UnityEngine.AI;
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.UI;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Creatures.Components;
using Assets.Scripts.Player;
using Assets.Scripts.Corpses;
using System.Collections;
using Unity.Netcode;
using Assets.Scripts.InventorySystem;
using Unity.Netcode.Components;

// === СБОРКА ПРЕФАБА СУЩЕСТВА ==
// - Импортировать модель с анимациями и материалами, создать Humanoid или Generic аватар из модели
// - Перетащить модель на сцену, распаковать префаб модели
// - На корень повесить компоненты Animator, NavMeshAgent, Creature
// - Дочерние объекты: Меш, Скелет
// - Создать материал с шейдером DamageRobotTexture (создать дамаженные текстуры, создать нормали из текстур)
// - Скопировать клипы в папку префаба, в Idle, Walk-Run клипах установить LoopTime
// - Скопировать AnimationController из другого существа, поменять клипы
// - В Animator назначить AnimationController и созданный аватар
// - В анимациях установить события:
//   - на атаку: DealDamageToTarget(), SoundOnAttack()
//   - на урон: SoundOnTakeDamage()
//   - на смерть: SoundOnDeath()
//   - на бег, ходьбу: SoundOnFootstep()
// - Создать RagDoll на костях GameObject -> 3D Object -> Ragdoll... (Rigidbody, Collider, CharacterJoint)
// - Создать кость DragRigidbody (повесить Rigidbody и CharacterJoint)
// - Заполнить в Creature поля:
//   - CreatureId - такой же как в CreatureDatа
//   - CorpseDragRigidbody - часть тела за которую тащить труп (нога, рука)
//   - InteractionCollider - рекомендуется Body или создать дочерний
//   - CreatureRidingRiderAttachPoint - точка оседлания, дочерний трансформ к шее, спине
//   - RagdollParts - кости на которых есть Rigidbody
// - Запаковать префаб, перетащить в папку
// - Создать ассет CreatureDatа, заполнить данные, CreatureId - такой же как в Creatur, ссылку на префаб
// - Добавить ассет CreatureDatа в ассет _CreatureDatabase
// - Добавить компонент на корень префаба NetworkObject
// - Добавить компонент на корень префаба NetworkTransform: Authority Mode: Owner
// - Добавить компонент на корень префаба CreatureNetworkState
// - Добавить компонент на корень префаба CreatureRidingNetworkState
// - Добавить компонент на корень префаба NetworkAnimator
// - Добавить компонент на корень префаба InventoryNetworkState
// - Добавить префаб в список существ в CreatureSpawner
// - Добавить префаб в список префабов в ассет Network/CreaturePrefabs


namespace Assets.Scripts.Creatures
{
    public class Creature : MonoBehaviour
    {
        private CreatureDatabase _creatureDatabase;

        [Tooltip("ID существа в базе (например, 'Robot_Mike')")]
        public string creatureId;

        [SerializeField] private CreatureData _dataFileForQwickSearchInRedatcorOnly;

        [Header("Ownership")]
        [Tooltip("В нокауте — кто ведёт приручение. У прирученного — владелец. Пусто = ничей.")]
        public string ownerPlayerId = "";

        [Tooltip("Трайб владельца. Пока всегда пусто — задел на систему трайбов.")]
        public string ownerTribeId = "";

        [Header("Taming Stats")]
        public float torpor = 0f;
        public float maxTorpor = 100f;

        [Header("Food")]
        public float food = 100f;
        public float maxFood = 100f;

        public bool Tamable => _data != null && _data.tamable;
        public bool TamableKO => _data != null && _data.tamableKO;
        public bool TamablePassive => _data != null && _data.tamablePassive;

        public bool tamed = false;
        public bool knockedOut = false;

        public float tamingProgress = 0f;
        public string TamingInstanceId { get; set; } = "";

        [Header("Corpse Drag Target")]
        public Rigidbody CorpseDragRigidbody;

        [Header("Corpse/CreatureInteractable Interaction")]
        public Collider InteractionCollider;

        [Header("CreatureRiding Riding Points")]
        public Transform CreatureRidingRiderAttachPoint;
        public Vector3 CreatureRidingDismountOffset = new Vector3(2f, 0f, 0f);

        [Header("RagdollController Ragdoll Settings")]
        public RagdollSettings RagdollControllerRagdollSettings;

        // Кэшированная ссылка на данные
        private CreatureData _data;
        public CreatureData Data => _data;

        // Ленивая загрузка конфига
        private CreatureGlobalConfig _config;
        public CreatureGlobalConfig Config
        {
            get
            {
                if (_config == null && GameAssets.Instance != null)
                {
                    _config = GameAssets.Instance.CreatureGlobalConfig;
                }
                return _config;
            }
        }

        public float health; // Временно public чтобы увидеть в инспекторе
        protected float maxHealth;
        protected float stamina;
        protected float maxStamina;
        public bool _isDead = false; // Временно public чтобы увидеть в инспекторе

        protected bool isFollowing;
        protected bool isWandering;
        protected bool isMating;
        protected TamedBehavior tamedBehavior;
        protected FollowDistance followDistance;

        protected PlayerController playerController;

        // ИЗМЕНЕНО (Шаг 3.5b): ленивые ссылки — Creature.Awake не должен зависеть от LocalPlayer
        private PlayerProgress _playerProgress;
        protected PlayerProgress playerProgress
        {
            get
            {
                if (_playerProgress == null)
                {
                    var lp = PlayerController.LocalPlayer;
                    if (lp != null) _playerProgress = lp.GetComponent<PlayerProgress>();
                }
                return _playerProgress;
            }
        }

        private PlayerSurvivalSystem _survivalSystem;
        protected PlayerSurvivalSystem survivalSystem
        {
            get
            {
                if (_survivalSystem == null)
                {
                    var lp = PlayerController.LocalPlayer;
                    if (lp != null) _survivalSystem = lp.GetComponent<PlayerSurvivalSystem>();
                }
                return _survivalSystem;
            }
        }

        // Аниматор (если он был в базе)
        protected Animator animator;
        protected int animIDIsMoving;
        protected int animIDSpeed;
        protected int animIDAttack;
        protected int animIDTakeDamage;
        protected int animIDDeath;

        [Header("ParticleSystem for Damage Effect")]
        public ParticleSystem DamageEffect => _data?.damageEffect;

        public System.Action<Creature> OnDeath;
        public System.Action<Creature> OnTamed;

        public bool IsDead() => _isDead;
        public float GetHealth() => health;
        public float GetMaxHealth() => maxHealth;
        public float GetStamina() => stamina;
        public float GetMaxStamina() => maxStamina;
        public float GetFood() => food;
        public float GetMaxFood() => maxFood;
        public bool IsAlive() => !_isDead && health > 0;
        public bool GetIsFollowing() => isFollowing;
        public bool GetIsWandering() => isWandering;
        public bool GetIsMating() => isMating;
        public TamedBehavior GetTamedBehavior() => tamedBehavior;
        public FollowDistance GetFollowDistance() => followDistance;

        public void SetHealth(float value) => health = Mathf.Clamp(value, 0f, maxHealth);
        public void SetFood(float value) => food = Mathf.Clamp(value, 0f, maxFood);
        public void SetStamina(float value) => stamina = Mathf.Clamp(value, 0f, maxStamina);
        public void ReduceHealth(float amount) => health -= amount;
        public void SetFollowing(bool value) => isFollowing = value;
        public void SetWandering(bool value) => isWandering = value;
        public void SetMating(bool value) => isMating = value;
        public void SetTamedBehavior(TamedBehavior value) => tamedBehavior = value;
        public void SetFollowDistance(FollowDistance value) => followDistance = value;
        public void SetDead() { _isDead = true; knockedOut = false; health = 0; }
        public void Heal(float amount) => health = Mathf.Clamp(health + amount, 0, maxHealth);

        private CreatureCombat _combat;
        private CreatureDeath _death;
        private CreatureKnockout _knockout;
        private CreatureTaming _taming;
        private CreatureCommands _commands;
        private CreatureAudio _audio;
        private CreatureWildAI _wildAI;
        private CreatureTamedAI _tamedAI;
        private CreatureRiding _riding;
        private CreatureInteractable _interactable;
        private CreatureTargeting _targeting;
        private CreatureNetworkState _netState;

        // === Статы (берутся из _data через свойства) ===
        public int Level => _data?.baseStats.level ?? 1;

        public float WanderRange => Config.wanderRange;
        public float MinWanderDelay => Config.minWanderDelay;
        public float MaxWanderDelay => Config.maxWanderDelay;

        public float TamedFleeDistance => Config.tamedFleeDistance;
        public float TamedFleeMaxThreatDistance => Config.tamedFleeMaxThreatDistance;
        public float TamedNeutralChaseRadius => Config.tamedNeutralChaseRadius;
        public float TamedAttackOwnerRadius => Config.tamedAttackOwnerRadius;

        public float Speed => _data.baseStats.maxSpeed;
        public float SprintSpeed => _data.baseStats.maxSpeed * 2f;

        public float TamedSpeed => _data.baseStats.maxSpeed * 2f; //пока так для тестов, потом будет прокачка статов
        public float TamedSprintSpeed => _data.baseStats.maxSpeed * 4f; //пока так для тестов, потом будет прокачка статов
        public float TamedWanderSpeed => _data.baseStats.maxSpeed * 0.5f; //пока так для тестов, потом будет прокачка статов

        public float RideSpeed => _data.baseStats.maxSpeed * 3f; //пока так для тестов, потом будет прокачка статов
        public float RideSprintSpeed => _data.baseStats.maxSpeed * 5f; //пока так для тестов, потом будет прокачка статов

        public float AggressionRadius => _data.combatProps.aggressionRadius;
        public float AttackRange => _data.combatProps.attackRange;

        public float AttackDamage => _data.baseStats.maxDamage;
        public float TamedAttackDamage => _data.baseStats.maxDamage * 10f; //пока так для тестов, потом будет прокачка статов

        public float AttackCooldown => _data.combatProps.attackCooldown;
        public float RideAttackCooldown => _data.riddenProps.rideAttackCooldown;

        private NavMeshAgent _agent;
        private Transform _playerTransform;

        public bool DieManually = false;

        // === Геттеры ===
        public CreatureCombat Combat => _combat;
        public CreatureDeath Death => _death;
        public CreatureKnockout Knockout => _knockout;
        public CreatureTaming Taming => _taming;
        public CreatureCommands Commands => _commands;
        public CreatureAudio Audio => _audio;
        public CreatureWildAI WildAI => _wildAI;
        public CreatureTamedAI TamedAI => _tamedAI;
        public CreatureRiding Riding => _riding;
        public CreatureInteractable Interactable => _interactable;
        public CreatureTargeting Targeting => _targeting;
        public CreatureNetworkState NetState => _netState;
        public NavMeshAgent Agent => _agent;
        public Transform PlayerTransform => _playerTransform;
        public CreatureBehaviorType BehaviorType => _data.behaviorType;
        public Animator Animator => animator;
        public int AnimIDAttack => animIDAttack;
        public int AnimIDTakeDamage => animIDTakeDamage;
        public int AnimIDIsMoving => animIDIsMoving;
        public int AnimIDSpeed => animIDSpeed;
        public int AnimIDDeath => animIDDeath;
        public float Health { get => health; set => health = value; }

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (animator != null)
            {
                animIDIsMoving = Animator.StringToHash("IsMoving");
                animIDSpeed = Animator.StringToHash("Speed");
                animIDAttack = Animator.StringToHash("Attack");
                animIDTakeDamage = Animator.StringToHash("TakeDamage");
                animIDDeath = Animator.StringToHash("Death");
            }

            _agent = GetComponent<NavMeshAgent>();

            // ПРАВКА (Пункт 11c-1): ищем ТОЛЬКО LocalPlayer, а не первый попавшийся тег.
            // Иначе существа привязываются к болванчику (player_002), если он загружается первым.
            var localPlayer = PlayerController.LocalPlayer;
            if (localPlayer != null)
            {
                _playerTransform = localPlayer.transform;
            }
            else
            {
                Debug.LogWarning($"[Creature.Awake] LocalPlayer ещё не назначен для {gameObject.name}. Будет использован fallback при первом Update.");
                // Не ищем по тегу! Ждём, пока LocalPlayer появится.
            }

            // подсистемы создаём в Awake — TamingManager.SpawnFromData
            // использует creature.Interactable сразу после Instantiate (до Start).
            // Данные (_data) грузятся в Start, когда GameAssets готов.
            _combat = gameObject.AddComponent<CreatureCombat>();
            _death = gameObject.AddComponent<CreatureDeath>();
            _knockout = gameObject.AddComponent<CreatureKnockout>();
            _taming = gameObject.AddComponent<CreatureTaming>();
            _commands = gameObject.AddComponent<CreatureCommands>();
            _audio = gameObject.AddComponent<CreatureAudio>();
            _wildAI = gameObject.AddComponent<CreatureWildAI>();
            _tamedAI = gameObject.AddComponent<CreatureTamedAI>();
            _riding = gameObject.AddComponent<CreatureRiding>();
            _interactable = gameObject.AddComponent<CreatureInteractable>();
            _targeting = gameObject.AddComponent<CreatureTargeting>();

            gameObject.AddComponent<RagdollController>();
            gameObject.AddComponent<HealthMaterialBlender>();

            var corpse = gameObject.AddComponent<Corpse>();
            corpse.enabled = false;

            var menu = gameObject.AddComponent<RadialMenu>();
            menu.enabled = false;

            // В конце Awake(), после добавления Corpse/RadialMenu:
            EnsureSubsystemsInitialized();

            // Если нет сети — отключаем сетевые компоненты
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                var netTransform = GetComponent<NetworkTransform>();
                if (netTransform != null) Destroy(netTransform);

                var netObj = GetComponent<NetworkObject>();
                if (netObj != null) Destroy(netObj);

                var netState = GetComponent<CreatureNetworkState>();
                if (netState != null) Destroy(netState);

                var ridingNetState = GetComponent<CreatureRidingNetworkState>();
                if (ridingNetState != null) Destroy(ridingNetState);

                var invNetState = GetComponent<InventoryNetworkState>();
                if (invNetState != null) Destroy(invNetState);
            }
        }

        private IEnumerator Start()
        {
            float waitTimer = 0f;
            while (!EnsureDataInitialized())
            {
                waitTimer += Time.unscaledDeltaTime;
                if (waitTimer > 5f)
                {
                    Debug.LogError($"[Creature] Не удалось инициализировать {gameObject.name} за 5 секунд!");
                    yield break;
                }
                yield return null;
            }

            // Проверить срабатывает ли этот код ведь если труп у него Creature неактивен
            // Если существо уже мертво (клиент, late-join, ApplyDeathVisuals вызван до Start) —
            // дозаполнить harvest-данные (harvestDrops, inventoryLootTable, maxHarvestHits).
            if (IsDead())
            {
                var corpse = GetComponent<Corpse>();
                if (corpse != null && corpse.enabled)
                {
                    _death?.ApplyHarvestDataToCorpse(corpse);   // нужен public/internal метод
                }
            }
        }

        void Update()
        {
            if (_data == null || _taming == null) return;

            // Обновляем цель (ближайший живой игрок)
            UpdatePlayerTarget();

            if (!IsAlive()) return;
            if (IsLocalLoadingScreenBlocking()) return;
            if (DieManually) Die();

            // Torpor уменьшается ТОЛЬКО на сервере (авторитетно).
            // Клиент получает обновления через NetworkVariable (OnTorporChanged).
            if (NetRole.IsServer && torpor > 0f)
            {
                torpor = Mathf.Max(0f, torpor - Data.torporRecoveryRate * Time.deltaTime);
                _netState?.SetTorpor(torpor);
            }

            // Food + Taming save — через CreatureTaming
            _taming.Tick();

            // === Нокаут: проверяем выход ===
            // Вход происходит в TakeDamage(), здесь только выход.
            if (knockedOut)
            {
                // Просыпается, если torpor 0 и не приручен
                if (torpor <= 0f && !tamed)
                {
                    RecoverFromKnockout();
                    // Сбрасываем прогресс, если не приручен
                    tamingProgress = 0f;
                }

                return; // пока в нокауте — AI не работает
            }

            // === Прирученное существо ===
            if (tamed)
            {
                if (_riding != null && _riding.IsRidden)
                {
                    // Ввод читает ТОЛЬКО владелец (тот, кто сидит в седле).
                    // Так как мы передали владение клиенту при посадке, IsLocallyRidden == IsOwner.
                    if (_riding.IsLocallyRidden)
                    {
                        var pc = _riding.Rider;
                        bool blocked = pc.LockCamera;
                        Vector2 move = blocked ? Vector2.zero : pc.MoveInput;
                        Vector2 look = blocked ? Vector2.zero : pc.LookInput;
                        bool sprint = blocked ? false : pc.SprintInput;

                        // ПРЯМОЙ ВЫЗОВ. Никаких RPC.
                        // Мы Owner, мы двигаем объект, NT синхронизирует.
                        _riding.TickRidden(move, look, sprint, false);
                    }

                    UpdateAnimation();
                    return;
                }

                // AI работает только если мы Owner (сервер или приручивший, но не всадник)
                if (_tamedAI != null)
                {
                    var netObj = GetComponent<NetworkObject>();
                    bool isOwner = netObj == null || netObj.IsOwner;

                    if (isOwner)
                        _tamedAI.Tick();
                }

                UpdateAnimation();
                return;
            }

            // === Дикий AI — через CreatureWildAI ===
            if (_wildAI != null)
            {
                var netObj = GetComponent<NetworkObject>();
                bool isOwner = netObj == null || netObj.IsOwner;

                if (isOwner)
                    _wildAI.Tick();
            }
            UpdateAnimation();
        }

        /// <summary>Ключ «своей группы»: трайб, а при его отсутствии — сам игрок.</summary>
        public string OwnerGroupKey =>
            !string.IsNullOrEmpty(ownerTribeId) ? ownerTribeId : ownerPlayerId;

        public bool HasOwner => !string.IsNullOrEmpty(ownerPlayerId);

        /// <summary>Принадлежит ли локальному игроку (для UI и команд).</summary>
        public bool IsOwnedByLocalPlayer()
        {
            var lp = PlayerController.LocalPlayer;
            return lp != null && HasOwner && ownerPlayerId == lp.PlayerId;
        }

        private bool _dataInitialized = false;

        /// <summary>
        /// Загружает данные существа и выставляет базовые статы.
        /// Идемпотентно. Вызывается из Start() и из TamingManager.SpawnFromData(),
        /// чтобы восстановление сейва не затиралось инициализацией на следующем кадре.
        /// </summary>
        public bool EnsureDataInitialized()
        {
            if (_dataInitialized) return true;

            EnsureSubsystemsInitialized();

            var assets = GameAssets.Instance;
            if (assets == null) return false;

            _creatureDatabase = assets.CreatureDatabase;
            if (_creatureDatabase == null)
            {
                Debug.LogError($"[Creature] _creatureDatabase не назначена на {gameObject.name}!");
                return false;
            }

            if (string.IsNullOrEmpty(creatureId))
            {
                Debug.LogError($"[Creature] creatureId не задан на {gameObject.name}!");
                return false;
            }

            _config = assets.CreatureGlobalConfig;
            _data = _creatureDatabase.GetCreature(creatureId);
            if (_data == null)
            {
                Debug.LogError($"[Creature] Существо '{creatureId}' не найдено в базе!");
                return false;
            }

            _audio.Initialize(_data);

            maxHealth = _data.baseStats.maxHealth;
            health = maxHealth;
            maxStamina = _data.baseStats.maxStamina;
            stamina = maxStamina;
            maxFood = _data.baseStats.maxFood;
            food = maxFood;

            // maxTorpor из базы, если ещё не задан извне (сейв перезапишет после)
            if (maxTorpor <= 0f) maxTorpor = _data.baseStats.maxTorpor;

            _dataInitialized = true;
            return true;
        }

        private bool _subsystemsInitialized = false;

        /// <summary>
        /// Гарантирует, что все подсистемы знают своё существо.
        /// Нужно потому, что AddComponent НЕ вызывает Awake сразу на объекте,
        /// который ещё не активирован (Instantiate из TamingManager).
        /// Идемпотентно: повторный Awake子系统 ничего не сломает.
        /// </summary>
        public void EnsureSubsystemsInitialized()
        {
            if (_subsystemsInitialized) return;
            _subsystemsInitialized = true;

            _audio.Initialize(this);
            _combat?.Initialize(this);
            _death?.Initialize(this);
            _knockout?.Initialize(this);
            _taming?.Initialize(this);
            _commands?.Initialize(this);
            _wildAI?.Initialize(this);
            _tamedAI?.Initialize(this);
            _riding?.Initialize(this);
            _interactable?.Initialize(this);
            _targeting?.Initialize(this);

            // Сетевое состояние: создаём или находим существующий компонент
            if (_netState == null)
            {
                _netState = GetComponent<CreatureNetworkState>();
                if (_netState == null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    _netState = gameObject.AddComponent<CreatureNetworkState>();
                }
            }
        }


        private void UpdatePlayerTarget()
        {
            Transform closest = null;
            float minDist = float.MaxValue;

            // Ищем среди ВСЕХ игроков (и LocalPlayer, и болванчики)
            foreach (var player in PlayerController.AllPlayers)
            {
                if (player == null || !player.IsAliveSynced()) continue; // Пропускаем мертвых

                float dist = Vector3.Distance(transform.position, player.transform.position);
                if (dist < minDist)
                {
                    minDist = dist;
                    closest = player.transform;
                }
            }

            _playerTransform = closest;
        }

        public void SetTarget(Transform target)
        {
            _playerTransform = target;
        }

        public string GetDisplayName()
        {
            if (Data != null && !string.IsNullOrEmpty(Data.displayName))
                return Data.displayName;
            return !string.IsNullOrEmpty(creatureId) ? creatureId : gameObject.name;
        }

        public float GetDamageMultiplier(Collider hitCollider)
        {
            if (hitCollider == null) return 1f;

            var zone = hitCollider.GetComponent<CreatureHitZone>();
            if (zone != null)
                return zone.damageMultiplier;

            return 1f;
        }

        /// <summary>
        /// Мир стоит на загрузочном экране только там, где есть локальный игрок.
        /// Выделенный сервер грузится/симулируется непрерывно.
        /// </summary>
        private bool IsLocalLoadingScreenBlocking()
        {
            return PlayerController.LocalPlayer != null
                && LoadingScreenManager.Instance != null
                && LoadingScreenManager.Instance.IsLoading;
        }

        // ==========================================
        // === УРОН ===
        // ==========================================

        // public void TakeDamage(float damage, float torporAmount, PlayerInteraction pi, Collider hit,
        //                        Vector3? point, CombatMember attacker, PlayerController attackerPlayer = null)
        // {
        //     if (_combat == null) return;
        //     // TakeDamageServerOnly сам проверит, что мы сервер (или сингл).
        //     _combat.TakeDamageServerOnly(damage, torporAmount, hit, point, attacker, attackerPlayer);
        // }

        /// <summary>
        /// Точка входа урона. На сервере (и в сингле) — применяет урон локально.
        /// На клиенте — отправляет RPC на сервер, локально НЕ применяет
        /// (сервер вернёт обновлённый HP через NetworkVariable).
        /// </summary>
        public void TakeDamage(float damage, float torporAmount, PlayerInteraction pi, Collider hit,
                               Vector3? point, CombatMember attacker, PlayerController attackerPlayer = null)
        {
            if (_combat == null) return;

            // Сеть: клиент не наносит урон — отправляет RPC.
            // В синглплеере NetworkManager.Singleton == null -> идём локально.
            bool isClientOnly = NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer;
            if (isClientOnly)
            {
                Vector3 hitPoint = point ?? transform.position;
                NetState.RequestTakeDamageServerRpc(damage, torporAmount, hitPoint);
                return;
            }

            // Сервер / синглплеер
            _combat.TakeDamageServerOnly(damage, torporAmount, hit, point, attacker, attackerPlayer);
        }

        // ==========================================
        // === СМЕРТЬ ===
        // ==========================================

        public void RequestDeath() => Die();

        public void Die()
        {
            if (_death == null) return;
            _death.Die();   // вся логика — в CreatureDeath, он сам проверит сервер
        }


        // ==========================================
        // === НОКАУТ ===
        // ==========================================

        public void KnockOut()
        {
            if (_knockout != null) _knockout.KnockOut();
        }

        public void KnockOutFromLoad()
        {
            if (_knockout != null) _knockout.KnockOutFromLoad();

            // Синхронизируем загруженное состояние по сети
            if (_netState != null && _netState.IsSpawned)
                _netState.InitializeFromCreature();
        }

        public void RecoverFromKnockout()
        {
            if (_knockout != null) _knockout.RecoverFromKnockout();
        }

        public void SetCreatureLayer()
        {
            int creatureLayer = LayerMask.NameToLayer("Creature");
            if (creatureLayer != -1) SetLayerRecursively(gameObject, creatureLayer);
            else Debug.LogWarning("[Creature] Слой 'Creature' не найден!");
        }

        protected void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        public void TamedFromLoad()
        {
            tamed = true;
            knockedOut = false;
            SetCreatureLayer();
            if (TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            // Синхронизируем загруженное состояние по сети
            if (_netState != null && _netState.IsSpawned)
                _netState.InitializeFromCreature();
        }


        // ==========================================
        // === ПРИРУЧЕНИЕ ===
        // ==========================================
        public bool OnTamingFoodOffered(string playerId) => _taming != null && _taming.OnFoodOffered(playerId);
        public bool AddTamingProgress(float amount) => _taming != null && _taming.AddTamingProgress(amount);
        public void AddTorpor(float amount) => _taming?.AddTorpor(amount);
        public void AddFood(float amount) => _taming?.AddFood(amount);
        public bool ConsumeFood(float amount) => _taming != null && _taming.ConsumeFood(amount);
        public void Unclaim() => _taming?.Unclaim();

        // ==========================================
        // === КОМАНДЫ ===
        // ==========================================

        public void ExecuteRadialAction(string actionId) => _commands?.ExecuteRadialAction(actionId);
        public string GetRadialRadioValue(string radioGroupId) => _commands?.GetRadialRadioValue(radioGroupId);
        public void SetRadialRadioValue(string radioGroupId, string radioValue) => _commands?.SetRadialRadioValue(radioGroupId, radioValue);
        public string GetRadialDynamicLabel(string actionId) => _commands?.GetRadialDynamicLabel(actionId);
        public string GetBehaviorText() => _commands != null ? _commands.TamedBehaviorToText() : "Wild";

        // ==========================================
        // === СОБЫТИЯ АНИМАЦИИ ===
        // Методы здесь и вызываемые из подсистем не должны иметь одинаковое название, иначе двойные события по анимации
        // т.к. подсистемы висят на том же объекте что и Creature
        // ==========================================

        public void DealDamageToTarget() => _combat?.CombatDealDamageToTarget();
        public void SoundOnAttack(AnimationEvent animEv) => _audio?.AudioOnAttack(animEv);
        public void SoundOnTakeDamage(AnimationEvent animEv) => _audio?.AudoOnTakeDamage(animEv);
        public void SoundOnDeath(AnimationEvent animEv) => _audio?.AudioOnDeath(animEv);
        public void SoundOnFootstep(AnimationEvent animEv) => _audio?.SoundOnFootstep(animEv);

        // private float _nextLog = 0f;
        private void UpdateAnimation()
        {
            if (animator == null) return;
            if (_combat != null && _combat.IsAttacking) return;
            if (_agent == null) return;

            var netObj = GetComponent<NetworkObject>();
            bool isOwner = netObj == null || netObj.IsOwner;

            float currentSpeed = _agent.velocity.magnitude;
            if (isOwner)
            {
                // Владелец: читаем скорость из локального агента (он авторитетен)
                currentSpeed = _agent.velocity.magnitude;
            }
            else
            {
                // Клиент: НЕ читаем agent.velocity — он мусорный.
                // NetworkAnimator синхронизирует параметры аниматора напрямую.
                // Здесь ничего не делаем — анимация уже приходит по сети.
                return;
            }

            // ДОБАВЛЕНО: мёртвая зона для предотвращения ложной анимации
            // при микро-дрейфе NavMeshAgent на клиенте
            if (currentSpeed < 0.05f) currentSpeed = 0f;

            animator.SetFloat(animIDSpeed, currentSpeed);
            animator.SetBool(animIDIsMoving, currentSpeed > 0.1f);


            // if (Time.time >= _nextLog)
            // {
            //     _nextLog = Time.time + 5f;
            //     Debug.Log($"[UpdateAnimation] name={gameObject.name}, isOwner={netObj?.IsOwner}, " +
            //               $"agentVel={currentSpeed:F3}, isMoving={animator.GetBool(animIDIsMoving)}, " +
            //               $"isRidden={_riding?.IsRidden}, agentEnabled={_agent?.enabled}, " +
            //               $"agentStopped={_agent?.isStopped}");
            // }

        }




    }

}