// Assets/Scripts/Creatures/Components/CreatureWildAI.cs
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Дикий AI существа: Wander, Chase, Attack.
    /// Работает, только если существо не приручено и не в нокауте.
    /// </summary>
    public class CreatureWildAI : MonoBehaviour
    {
        public enum State { Wander, Chase, Attack }

        private Creature _creature;

        private State _state = State.Wander;
        private float _nextWanderTime = 0f;
        private bool _isWandering = false;

        public State CurrentState => _state;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureWildAI] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === TICK ===
        // ==========================================


        public void Tick()
        {
            if (_creature == null) return;
            if (_creature.Agent == null) return;

            var behavior = _creature.BehaviorType;

            // === 1. РЕАКЦИЯ НА АТАКУ (приоритет) ===
            var lastAttacker = _creature.Combat?.LastAttacker;
            if (lastAttacker != null && lastAttacker.IsAlive())
            {
                HandleReactionToAttack(behavior, lastAttacker.transform);
                return;
            }

            // === 1b. РЕАКЦИЯ НА ИГРОКА-АТАКУЮЩЕГО ===
            var lastAttackingPlayer = _creature.Combat?.LastAttackingPlayer;
            if (lastAttackingPlayer != null)
            {
                HandleReactionToAttack(behavior, lastAttackingPlayer.transform);
                return;
            }

            // === 2. СТРАХ (Timid) ===
            if (behavior == CreatureBehaviorType.Timid && _creature.PlayerTransform != null)
            {
                float distToPlayer = Vector3.Distance(transform.position, _creature.PlayerTransform.position);
                if (distToPlayer < _creature.AggressionRadius)
                {
                    _creature.Combat.FleeFrom(_creature.PlayerTransform, _creature.SprintSpeed, 10f);
                    SetState(State.Wander);
                    return;
                }
            }

            // === 3. СТАНДАРТНОЕ ПОВЕДЕНИЕ ===
            if (_creature.PlayerTransform == null)
            {
                SetState(State.Wander);
                HandleWandering();
                return;
            }

            if (_creature.Combat != null && _creature.Combat.IsAttacking)
            {
                /* ждём завершения анимации */
            }
            else if (_creature.Combat != null)
            {
                // Aggressive ищет цель. Остальные — только реагируют на LastAttacker (выше).
                if (behavior == CreatureBehaviorType.Aggressive)
                {
                    var result = _creature.Targeting.FindTarget(
                        CreatureTargeting.TargetFilter.WildAggressive, _creature.AggressionRadius);

                    if (result.HasValue && result.Value.IsValid)
                    {
                        _creature.Combat.SetCurrentTarget(result);

                        float dist = Vector3.Distance(transform.position, result.Value.Transform.position);
                        float attackDistance = _creature.AttackRange + 1.0f;

                        if (dist <= attackDistance &&
                            Time.time >= _creature.Combat.LastAttackTime + _creature.AttackCooldown)
                        {
                            SetState(State.Attack);
                            _creature.Combat.PerformAttack();
                        }
                        else
                        {
                            SetState(State.Chase);
                            _creature.Agent.isStopped = false;
                            _creature.Agent.speed = _creature.SprintSpeed;
                            _creature.Agent.SetDestination(result.Value.Transform.position);
                        }
                        return;
                    }
                }

                _creature.Combat.ClearCurrentTarget();
                SetState(State.Wander);
                HandleWandering();
            }
        }

        /// <summary>
        /// Реакция на конкретную атаку (удар). Принимает Transform, чтобы работать
        /// и для существ (LastAttacker), и для игроков (LastAttackingPlayer).
        /// </summary>
        private void HandleReactionToAttack(CreatureBehaviorType behavior, Transform attacker)
        {
            if (attacker == null) return;

            switch (behavior)
            {
                case CreatureBehaviorType.Aggressive:
                    ChaseAndFight(attacker);
                    break;

                case CreatureBehaviorType.Territorial:
                    // Гонимся, пока дистанция до обидчика не превысит territorialChaseRadius.
                    float dist = Vector3.Distance(transform.position, attacker.position);
                    float chaseRadius = _creature.Data.combatProps.territorialChaseRadius;
                    if (dist > chaseRadius)
                    {
                        _creature.Combat.ClearLastAttacker();
                        _creature.Combat.ClearLastAttackingPlayer();
                        SetState(State.Wander);
                        // TODO: возврат на исходную позицию (для прирученных)
                        return;
                    }
                    ChaseAndFight(attacker);
                    break;

                case CreatureBehaviorType.Skittish:
                case CreatureBehaviorType.Timid:
                    _creature.Combat.FleeFrom(attacker, _creature.SprintSpeed, 10f);
                    SetState(State.Wander);
                    break;
            }
        }

        /// <summary>Вспомогательный метод: бежать к цели и атаковать.</summary>
        private void ChaseAndFight(Transform target)
        {
            if (target == null) return;

            var targetCreature = target.GetComponent<Creature>();
            var targetPlayer = target.GetComponent<PlayerController>();

            _creature.Combat.SetCurrentTarget(new CreatureTargeting.TargetResult
            {
                Transform = target,
                Creature = targetCreature,
                Player = targetPlayer,
                IsPlayer = targetPlayer != null
            });

            float dist = Vector3.Distance(transform.position, target.position);
            float attackDistance = _creature.AttackRange + 1.0f;

            if (dist <= attackDistance &&
                Time.time >= _creature.Combat.LastAttackTime + _creature.AttackCooldown)
            {
                SetState(State.Attack);
                _creature.Combat.PerformAttack();
            }
            else
            {
                SetState(State.Chase);
                _creature.Agent.isStopped = false;
                _creature.Agent.speed = _creature.SprintSpeed;
                _creature.Agent.SetDestination(target.position);
            }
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
        // === STATE ===
        // ==========================================

        public void SetState(State newState)
        {
            if (_state == newState) return;
            _state = newState;

            var agent = _creature.Agent;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                switch (_state)
                {
                    case State.Chase:
                        agent.speed = _creature.SprintSpeed;
                        agent.isStopped = false;
                        break;
                    case State.Wander:
                        agent.isStopped = false;
                        agent.speed = _creature.Speed;
                        agent.autoRepath = true;
                        agent.updateRotation = true;
                        break;
                    case State.Attack:
                        agent.isStopped = true;
                        break;
                }
            }
        }

        // ==========================================
        // === WANDER ===
        // ==========================================

        private void HandleWandering()
        {
            var agent = _creature.Agent;
            if (agent == null) return;
            if (!agent.enabled) return;
            if (!agent.isOnNavMesh) return;

            if (Time.time >= _nextWanderTime)
                StartWandering();

            if (agent.remainingDistance <= agent.stoppingDistance && !agent.pathPending)
            {
                if (agent.velocity.magnitude < 0.1f)
                {
                    var animator = _creature.Animator;
                    if (animator != null)
                        animator.SetBool(_creature.AnimIDIsMoving, false);
                }
            }
        }

        private void StartWandering()
        {
            var agent = _creature.Agent;
            if (agent == null || !agent.isOnNavMesh) return;

            _isWandering = true;

            Vector3 randomDirection = Random.insideUnitSphere * _creature.WanderRange;
            randomDirection += transform.position;

            if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, _creature.WanderRange, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
            }
            else
            {
                Debug.Log($"[StartWandering] что-то не так с agent/NavMesh");
            }

            float delay = Random.Range(_creature.MinWanderDelay, _creature.MaxWanderDelay);
            _nextWanderTime = Time.time + delay;
        }

        public void ResetWanderState()
        {
            _isWandering = false;
            _nextWanderTime = 0f;
        }
        
    }
}