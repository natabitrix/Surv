// Assets/Scripts/Creatures/Components/CreatureTamedAI.cs
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Прирученный AI существа: Wander, Chase, Attack.
    /// Работает, только если существо приручено и не в нокауте.
    /// </summary>
    public class CreatureTamedAI : MonoBehaviour
    {
        private Creature _creature;

        private float _nextWanderTime = 0f;
        private bool _isWandering = false;

        // === Константы следования ===
        private const float FOLLOW_DIST_LOWEST = 1.5f;
        private const float FOLLOW_DIST_LOW = 2.5f;
        private const float FOLLOW_DIST_MEDIUM = 3.5f;
        private const float FOLLOW_DIST_HIGH = 5f;
        private const float FOLLOW_DIST_HIGHEST = 7f;
        private const float FOLLOW_CHASE_EXTRA = 2f;   // гистерезис между stop и chase

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureTamedAI] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === TICK ===
        // ==========================================

        /// <summary>Вызывается из Creature.Update, когда существо приручено.</summary>
        public void Tick()
        {
            if (_creature == null) return;
            if (_creature.Agent == null) return;

            // Верхом — AI не работает
            if (_creature.Riding != null && _creature.Riding.IsRidden)
            {
                if (_creature.Agent.isOnNavMesh && !_creature.Agent.isStopped)
                    _creature.Agent.isStopped = true;
                return;
            }

            HandleTamedState();
        }

        private void LateUpdate()
        {
            if (_isWandering && _creature != null && _creature.Agent != null &&
                _creature.Agent.isOnNavMesh &&
                _creature.Agent.remainingDistance < _creature.Agent.stoppingDistance)
            {
                _isWandering = false;
            }
        }

        // ==========================================
        // === AI ПРИРУЧЕННОГО ===
        // ==========================================

        private void HandleTamedState()
        {
            var agent = _creature.Agent;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;

            var tamedBehavior = _creature.GetTamedBehavior();

            switch (tamedBehavior)
            {
                case TamedBehavior.Passive:
                    // Ничего не делает, даже если атакуют
                    break;

                case TamedBehavior.Flee:
                    if (HandleFlee()) return;
                    break;

                case TamedBehavior.Neutral:
                    if (HandleNeutral()) return;
                    break;

                case TamedBehavior.AttackOwnerTarget:
                    if (HandleAttackOwnerTarget()) return;
                    break;

                case TamedBehavior.Aggressive:
                    if (HandleAggressive()) return;
                    break;
            }

            // === Follow / Wander / Idle ===
            if (_creature.GetIsFollowing() && ResolveOwnerPlayer() != null)
            {
                FollowOwner();
                return;
            }

            if (_creature.GetIsWandering())
            {
                WanderTamed();
                return;
            }

            IdleTamed();
        }

        // ==========================================
        // === ПОВЕДЕНИЯ ===
        // ==========================================

        /// <summary>
        /// Flee: бежать от обидчика (существа или чужого игрока).
        /// От СВОЕГО хозяина не убегает никогда — хозяин всегда «свой».
        /// </summary>
        private bool HandleFlee()
        {
            var combat = _creature.Combat;
            if (combat == null) return false;

            Transform threatTransform = ResolveThreatTransform(combat, ignoreOwner: true);
            if (threatTransform == null)
            {
                combat.ClearLastAttacker();
                combat.ClearLastAttackingPlayer();
                return false;
            }

            float threatDist = Vector3.Distance(transform.position, threatTransform.position);
            if (threatDist > _creature.TamedFleeMaxThreatDistance)
            {
                combat.ClearLastAttacker();
                combat.ClearLastAttackingPlayer();
                return false;
            }

            combat.FleeFrom(threatTransform, _creature.TamedSprintSpeed, _creature.TamedFleeDistance);
            return true;
        }

        /// <summary>
        /// Neutral: атаковать обидчика (существо или чужого игрока).
        /// На СВОЕГО хозяина не реагирует — хозяин всегда «свой».
        /// </summary>
        private bool HandleNeutral()
        {
            var combat = _creature.Combat;
            if (combat == null) return false;

            var targetResult = ResolveThreatTargetResult(combat, ignoreOwner: true);
            if (!targetResult.HasValue)
            {
                combat.ClearLastAttacker();
                combat.ClearLastAttackingPlayer();
                return false;
            }

            var tr = targetResult.Value;
            float threatDist = Vector3.Distance(transform.position, tr.Transform.position);
            if (threatDist > _creature.TamedNeutralChaseRadius)
            {
                combat.ClearLastAttacker();
                combat.ClearLastAttackingPlayer();
                return false;
            }

            combat.SetCurrentTarget(tr);
            combat.ChaseAndAttack(tr.Transform);
            return true;
        }

        /// <summary>
        /// AttackOwnerTarget: защищать хозяина (атаковать его врагов) и помогать атаковать.
        /// Работает, только если хозяин в радиусе ownerProtectRadius.
        /// </summary>
        private bool HandleAttackOwnerTarget()
        {
            var owner = ResolveOwnerPlayer();
            if (owner == null) return false;

            float playerDist = Vector3.Distance(transform.position, owner.transform.position);
            float ownerRadius = _creature.Data.combatProps.ownerProtectRadius;
            if (playerDist > ownerRadius) return false;

            var combat = _creature.Combat;
            if (combat == null) return false;

            var result = _creature.Targeting.FindTarget(
                CreatureTargeting.TargetFilter.TamedOwnerTarget, ownerRadius);

            if (result.HasValue && result.Value.IsValid)
            {
                combat.SetCurrentTarget(result);
                combat.ChaseAndAttack(result.Value.Transform);
                return true;
            }
            return false;
        }

        /// <summary>Aggressive: атаковать всех чужих в радиусе агрессии.</summary>
        private bool HandleAggressive()
        {
            var combat = _creature.Combat;
            if (combat == null) return false;

            float aggroRadius = _creature.AggressionRadius;
            var result = _creature.Targeting.FindTarget(
                CreatureTargeting.TargetFilter.TamedAggressive, aggroRadius);

            if (result.HasValue && result.Value.IsValid)
            {
                combat.SetCurrentTarget(result);
                combat.ChaseAndAttack(result.Value.Transform);
                return true;
            }

            combat.ClearCurrentTarget();
            return false;
        }

        // ==========================================
        // === FOLLOW / WANDER / IDLE ===
        // ==========================================
        // ==========================================
        // === РЕАКЦИЯ НА ОБИДЧИКА (общая логика) ===
        // ==========================================

        /// <summary>
        /// Определяет Transform обидчика: сначала существо (LastAttacker),
        /// иначе игрок (LastAttackingPlayer). Если ignoreOwner == true — хозяин пропускается.
        /// </summary>
        private Transform ResolveThreatTransform(CreatureCombat combat, bool ignoreOwner)
        {
            // 1. Существо-обидчик
            var threatCreature = combat.LastAttacker;
            if (threatCreature != null && threatCreature.IsAlive())
                return threatCreature.transform;

            // 2. Игрок-обидчик
            var threatPlayer = combat.LastAttackingPlayer;
            if (threatPlayer != null)
            {
                if (ignoreOwner && IsOwnerPlayer(threatPlayer)) return null;
                return threatPlayer.transform;
            }

            return null;
        }

        /// <summary>
        /// То же, но возвращает TargetResult для Combat.SetCurrentTarget.
        /// Если ignoreOwner == true — хозяин пропускается.
        /// </summary>
        private CreatureTargeting.TargetResult? ResolveThreatTargetResult(CreatureCombat combat, bool ignoreOwner)
        {
            // 1. Существо-обидчик
            var threatCreature = combat.LastAttacker;
            if (threatCreature != null && threatCreature.IsAlive())
            {
                return new CreatureTargeting.TargetResult
                {
                    Transform = threatCreature.transform,
                    Creature = threatCreature,
                    Player = null,
                    IsPlayer = false
                };
            }

            // 2. Игрок-обидчик
            var threatPlayer = combat.LastAttackingPlayer;
            if (threatPlayer != null)
            {
                if (ignoreOwner && IsOwnerPlayer(threatPlayer)) return null;

                return new CreatureTargeting.TargetResult
                {
                    Transform = threatPlayer.transform,
                    Creature = null,
                    Player = threatPlayer,
                    IsPlayer = true
                };
            }

            return null;
        }

        /// <summary>True, если игрок — хозяин этого существа (или его трайб).</summary>
        private bool IsOwnerPlayer(PlayerController player)
        {
            if (player == null) return false;
            if (string.IsNullOrEmpty(_creature.ownerPlayerId)) return false;
            return player.PlayerId == _creature.ownerPlayerId;
        }

        private void FollowOwner()
        {
            var owner = ResolveOwnerPlayer();
            if (owner == null) return;

            float stopDist = GetFollowStopDistance();
            float chaseDist = stopDist + FOLLOW_CHASE_EXTRA;
            float dist = Vector3.Distance(transform.position, owner.transform.position);

            var agent = _creature.Agent;
            if (agent == null) return;

            if (dist > chaseDist)
            {
                agent.isStopped = false;
                agent.speed = _creature.Data.baseStats.maxSpeed;
                agent.SetDestination(owner.transform.position);
            }
            else if (dist <= stopDist)
            {
                agent.isStopped = true;
            }
        }

        /// <summary>Находит PlayerController владельца по ownerPlayerId (не ближайшего).</summary>
        private PlayerController ResolveOwnerPlayer()
        {
            if (string.IsNullOrEmpty(_creature.ownerPlayerId)) return null;
            foreach (var p in PlayerController.AllPlayers)
            {
                if (p != null && p.PlayerId == _creature.ownerPlayerId) return p;
            }
            return null;
        }

        private float GetFollowStopDistance()
        {
            switch (_creature.GetFollowDistance())
            {
                case FollowDistance.Lowest: return FOLLOW_DIST_LOWEST;
                case FollowDistance.Low: return FOLLOW_DIST_LOW;
                case FollowDistance.Medium: return FOLLOW_DIST_MEDIUM;
                case FollowDistance.High: return FOLLOW_DIST_HIGH;
                case FollowDistance.Highest: return FOLLOW_DIST_HIGHEST;
                default: return FOLLOW_DIST_MEDIUM;
            }
        }

        private void WanderTamed()
        {
            var agent = _creature.Agent;
            if (agent == null) return;

            agent.isStopped = false;
            agent.speed = _creature.TamedWanderSpeed;

            if (!_isWandering || Time.time >= _nextWanderTime)
                StartTamedWandering();
        }

        private void StartTamedWandering()
        {
            var agent = _creature.Agent;
            if (agent == null || !agent.isOnNavMesh) return;

            _isWandering = true;

            float radius = _creature.Data != null ? _creature.WanderRange : 10f;
            Vector3 randomDirection = Random.insideUnitSphere * radius;
            randomDirection += transform.position;

            if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, radius, NavMesh.AllAreas))
                agent.SetDestination(hit.position);

            float delay = Random.Range(_creature.MinWanderDelay, _creature.MaxWanderDelay);
            _nextWanderTime = Time.time + delay;
        }

        public void ResetWanderState()
        {
            _isWandering = false;
            _nextWanderTime = 0f;
        }

        private void IdleTamed()
        {
            var agent = _creature.Agent;
            if (agent == null || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }
}