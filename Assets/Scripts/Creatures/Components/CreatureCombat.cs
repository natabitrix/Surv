// Assets/Scripts/Creatures/Components/CreatureCombat.cs
using UnityEngine;
using UnityEngine.AI;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;
using Assets.Scripts.Core;
using Assets.Scripts.UI;
using Unity.Netcode;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Боевка существа: получение урона, память об атакующем, атака цели.
    /// Поиск целей вынесен в CreatureTargeting.
    /// </summary>
    public enum CombatMember
    {
        Player,
        Wild,
        Tamed,
        Mounted,
        OtherPlayer,
        OtherTamed
    }

    public class CreatureCombat : MonoBehaviour
    {
        private Creature _creature;
        private CreatureNetworkState _netState;
        private static bool IsServer => NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer;

        // === Цель атаки ===
        private CreatureTargeting.TargetResult? _currentTarget;
        private bool _isAttackingPlayer = false;

        // === Атака ===
        private float _lastAttackTime = -10f;
        private bool _isAttacking = false;

        // === Память об атакующем ===
        private Creature _lastAttacker;
        private PlayerController _lastAttackingPlayer;
        private float _lastAttackedTime = -999f;
        private float _lastPlayerAttackTime = -999f;
        private const float ATTACKER_MEMORY_DURATION = 15f;

        // ==========================================
        // === СВОЙСТВА ===
        // ==========================================

        /// <summary>Последний, кто атаковал (с таймаутом памяти).</summary>
        public Creature LastAttacker
        {
            get
            {
                if (_lastAttacker == null) return null;
                if (Time.time - _lastAttackedTime > ATTACKER_MEMORY_DURATION) return null;
                return _lastAttacker;
            }
        }

        /// <summary>Последний игрок, нанёсший урон/торпор (с таймаутом памяти).</summary>
        public PlayerController LastAttackingPlayer
        {
            get
            {
                if (_lastAttackingPlayer == null) return null;
                if (Time.time - _lastPlayerAttackTime > ATTACKER_MEMORY_DURATION) return null;
                return _lastAttackingPlayer;
            }
        }

        public bool IsAttackingPlayer => _isAttackingPlayer;
        public float LastAttackTime => _lastAttackTime;
        public bool IsAttacking => _isAttacking;
        public CreatureTargeting.TargetResult? CurrentTarget => _currentTarget;

        // ==========================================
        // === ИНИЦИАЛИЗАЦИЯ ===
        // ==========================================

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureCombat] Нет Creature на {gameObject.name}!");

            _netState = _creature.GetComponent<CreatureNetworkState>();
        }

        // ==========================================
        // === ЦЕЛЬ ===
        // ==========================================

        /// <summary>Устанавливает текущую цель (вызывает AI после Targeting.FindTarget).</summary>
        public void SetCurrentTarget(CreatureTargeting.TargetResult? target)
        {
            _currentTarget = target;
            _isAttackingPlayer = target.HasValue && target.Value.IsPlayer;
        }

        /// <summary>Сбрасывает текущую цель.</summary>
        public void ClearCurrentTarget()
        {
            _currentTarget = null;
            _isAttackingPlayer = false;
        }

        // ==========================================
        // === УРОН (Только на Сервере!) ===
        // ==========================================

        /// <summary>
        /// Основной метод нанесения урона. Вызывать ТОЛЬКО на сервере!
        /// Работает и в синглплеере (NetworkManager.Singleton == null).
        /// </summary>
        public void TakeDamageServerOnly(float damage, float torporAmount, Collider hitCollider = null,
            Vector3? hitPoint = null, CombatMember attackerType = CombatMember.Wild,
            PlayerController attackerPlayer = null)
        {

            // GUARD: если сеть есть и мы не сервер — выходим. В сингле (Singleton == null) работаем.
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                Debug.LogWarning($"[CreatureCombat] TakeDamage called on non-server for {_creature.name}. Ignoring.");
                return;
            }

            if (_creature == null || !_creature.IsAlive()) return;

            // === Запоминаем атакующего игрока ===
            // Нужно для Territorial/Skittish (реакция на удар) и AttackOwnerTarget (защита хозяина).
            if (attackerType == CombatMember.Player && attackerPlayer != null)
            {
                RememberAttackingPlayer(null, attackerType, attackerPlayer);
                Debug.Log($"[TakeDamage] attackerType={attackerType}, attackerPlayer={attackerPlayer?.PlayerId}, lastAttackingPlayer={_lastAttackingPlayer?.PlayerId}");
            }

            // 1. Расчет финального урона
            float multiplier = _creature.GetDamageMultiplier(hitCollider);
            float finalDamage = damage * multiplier;
            var netState = _creature.NetState;

            // 2. Применение урона
            if (netState != null && netState.IsSpawned)
            {
                float newHealth = Mathf.Max(0, _creature.GetHealth() - finalDamage);
                netState.SetHealth(newHealth);

                if (torporAmount > 0f)
                {
                    _creature.AddTorpor(torporAmount);
                }
            }
            else
            {
                // Синглплеер или NetState ещё не заспавнен
                _creature.ReduceHealth(finalDamage);
                if (torporAmount > 0f) _creature.AddTorpor(torporAmount);
            }

            // 3. Визуал и память — через RPC на клиентов (в сингле выполнится локально)
            Vector3 popupPos = hitPoint ?? (transform.position + Vector3.up);
            CombatMember receiver = _creature.tamed ? CombatMember.Tamed : CombatMember.Wild;

            if (finalDamage > 0f || torporAmount > 0f)
            {
                PlayDamageFeedbackClientRpc(finalDamage, torporAmount, popupPos, attackerType, receiver);
            }

            // 4. Проверка смерти
            if (_creature.GetHealth() <= 0f && !_creature.IsDead())
            {
                _creature.RequestDeath();
            }
        }


        /// <summary>
        /// Визуальная реакция на урон. Выполняется на всех клиентах.
        /// В синглплеере (без сети) вызывается напрямую.
        /// </summary>
        [Rpc(SendTo.Everyone)]
        private void PlayDamageFeedbackClientRpc(float damage, float torpor, Vector3 popupPos,
            CombatMember attacker, CombatMember receiver)
        {
            if (damage > 0f)
            {
                DamageNumberPool.Instance?.ShowDamage(damage, popupPos, attacker, receiver);
            }

            if (_creature == null) return;

            if (_creature.Animator != null && damage > 0f)
                _creature.Animator.SetTrigger(_creature.AnimIDTakeDamage);

            if (_creature.DamageEffect != null && damage > 0f)
                PlayDamageEffect(_creature.DamageEffect, popupPos);
        }

        private void PlayDamageEffect(ParticleSystem effect, Vector3 pos)
        {
            var instance = Instantiate(effect, pos, transform.rotation);
            instance.Play();
            Destroy(instance.gameObject, instance.main.duration + 1.5f);
        }

        // ==========================================
        // === ПАМЯТЬ ОБ АТАКУЮЩЕМ ===
        // ==========================================

        public void NotifyAttackedBy(Creature attacker)
        {
            if (attacker == null || attacker == _creature) return;
            _lastAttacker = attacker;
            _lastAttackedTime = Time.time;
        }

        public void ClearLastAttacker()
        {
            _lastAttacker = null;
            _lastAttackedTime = -999f;
        }

        public void ClearLastAttackingPlayer()
        {
            _lastAttackingPlayer = null;
            _lastPlayerAttackTime = -999f;
        }

        // ==========================================
        // === АТАКА ===
        // ==========================================

        public void PerformAttack()
        {
            if (_creature == null) return;

            _isAttacking = true;
            _lastAttackTime = Time.time;

            var animator = _creature.Animator;
            if (animator != null)
                animator.SetTrigger(_creature.AnimIDAttack);
            else
                Invoke(nameof(CombatDealDamageToTarget), 0.5f);

            Invoke(nameof(ResetAttackState), _creature.AttackCooldown);
        }

        /// <summary>Вызывается из Animation Event (или через Invoke).</summary>
        public void CombatDealDamageToTarget()
        {
            if (_creature == null) return;
            if (!IsServer) return;

            // 1. Верхом: бьём скиллом вокруг себя
            if (_creature.tamed && _creature.Riding != null && _creature.Riding.IsRidden)
            {
                int layerMask = LayerMask.GetMask("Creature", "Default");
                float attackRadius = _creature.AttackRange * 2f;
                Vector3 attackCenter = _creature.transform.position + _creature.transform.forward * attackRadius;
                Vector3 halfExtents = new Vector3(attackRadius, attackRadius, attackRadius);

                Collider[] hits = Physics.OverlapBox(attackCenter, halfExtents,
                    _creature.transform.rotation, layerMask, QueryTriggerInteraction.Ignore);

                foreach (var hit in hits)
                {
                    var targetCreature = hit.GetComponentInParent<Creature>();
                    if (targetCreature != null && targetCreature != _creature)
                    {
                        targetCreature.Combat?.NotifyAttackedBy(_creature);
                        targetCreature.TakeDamage(_creature.TamedAttackDamage, 0f, null, null, null,
                            CombatMember.Mounted);
                        break;
                    }
                }
                return;
            }

            // 2. Цель существа (из Targeting)
            if (_currentTarget.HasValue && _currentTarget.Value.IsValid)
            {
                var target = _currentTarget.Value;

                if (target.Creature != null && target.Creature.IsAlive())
                {
                    target.Creature.Combat?.NotifyAttackedBy(_creature);
                    float damage = _creature.tamed ? _creature.TamedAttackDamage : _creature.AttackDamage;
                    CombatMember attacker = _creature.tamed ? CombatMember.Tamed : CombatMember.Wild;
                    target.Creature.TakeDamage(damage, 0f, null, null, null, attacker);
                    return;
                }

                if (target.Player != null)
                {
                    // Если игрок верхом — бьём маунта (target.Transform уже маунт)
                    var mountCreature = target.Transform.GetComponent<Creature>();
                    if (mountCreature != null && mountCreature.IsAlive())
                    {
                        mountCreature.TakeDamage(_creature.AttackDamage, 0f, null, null, null, CombatMember.Wild);
                        return;
                    }

                    // === ИСПРАВЛЕНИЕ: Урон по игроку через PlayerNetworkState (Server-Authoritative) ===
                    // PlayerSurvivalSystem на сервере у болванчиков не инициализирован (_health=0),
                    // поэтому используем только NetworkVariable как источник истины.
                    var netState = target.Player.GetComponent<PlayerNetworkState>();
                    if (netState != null && netState.IsSpawned && netState.Health.Value > 0f)
                    {
                        float newHealth = Mathf.Max(0f, netState.Health.Value - _creature.AttackDamage);
                        netState.SetHealth(newHealth);

                        // Запоминаем атакующего для AI питомцев (AttackOwnerTarget)
                        // PlayerController на сервере существует и работает корректно
                        var pc = target.Player.GetComponent<PlayerController>();
                        pc?.NotifyAttackedBy(_creature);
                        
                        // Визуальный фидбек (попадание) реплицируется отдельно через RPC,
                        // но здесь мы можем вызвать его для consistency, если нужно.
                        // Однако TakeDamageServerOnly уже вызывает PlayDamageFeedbackClientRpc.
                        // Для игрока визуал урона обрабатывается в PlayerSurvivalSystem.OnPlayerDamaged
                        // который подписан на изменения Health через SetHealthFromNetwork.
                        return;
                    }
                    
                    // Fallback: если NetworkState отсутствует (синглплеер или ошибка спавна)
                    // В синглплеере PlayerSurvivalSystem инициализирован корректно
                    if (NetworkManager.Singleton == null)
                    {
                        var survival = target.Player.GetComponent<PlayerSurvivalSystem>();
                        survival?.TakeDamage(_creature.AttackDamage, _creature);
                    }
                }
            }

            // 3. Fallback: цель не задана — бьём LocalPlayer (старое поведение)
            var lp = PlayerController.LocalPlayer;
            if (lp != null && lp.IsMounted && lp.RidingController != null &&
                lp.RidingController.CurrentMount != null)
            {
                var mountCreature = lp.RidingController.CurrentMount.GetComponent<Creature>();
                if (mountCreature != null && mountCreature.IsAlive())
                {
                    mountCreature.TakeDamage(_creature.AttackDamage, 0f, null, null, null, CombatMember.Wild);
                    return;
                }
            }

            if (lp != null)
            {
                var targetPlayer = lp.GetComponent<PlayerSurvivalSystem>();
                if (targetPlayer != null)
                {
                    targetPlayer.TakeDamage(_creature.AttackDamage, _creature);
                }
                    
            }

        }

        public void ResetAttackState()
        {
            _isAttacking = false;

            if (_creature.tamed)
            {
                ClearCurrentTarget();
                return;
            }

            // Дикий — к chase/wander на игрока
            if (_creature.PlayerTransform != null &&
                Vector3.Distance(transform.position, _creature.PlayerTransform.position) <= _creature.AggressionRadius)
            {
                _creature.WildAI.SetState(CreatureWildAI.State.Chase);
            }
            else
            {
                _creature.WildAI.SetState(CreatureWildAI.State.Wander);
            }
        }

        public void ChaseAndAttack(Transform target)
        {
            if (target == null) return;
            if (_creature.Agent == null) return;

            float dist = Vector3.Distance(transform.position, target.position);

            if (dist <= _creature.AttackRange)
            {
                _creature.Agent.isStopped = true;

                if (Time.time >= _lastAttackTime + _creature.AttackCooldown)
                    PerformAttack();
            }
            else
            {
                float chaseSpeed = _creature.tamed ? _creature.TamedSprintSpeed : _creature.SprintSpeed;
                _creature.Agent.isStopped = false;
                _creature.Agent.speed = chaseSpeed;
                _creature.Agent.SetDestination(target.position);
            }
        }

        /// <summary>
        /// Единый метод бегства. Используется и дикими, и прирученными.
        /// </summary>
        /// <param name="threat">От кого убегаем.</param>
        /// <param name="fleeSpeed">Скорость бегства.</param>
        /// <param name="fleeDistance">На сколько метров убегаем.</param>
        public void FleeFrom(Transform threat, float fleeSpeed, float fleeDistance)
        {
            if (threat == null) return;
            if (_creature.Agent == null) return;

            Vector3 awayDir = (transform.position - threat.position).normalized;
            Vector3 targetPos = transform.position + awayDir * fleeDistance;

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, fleeDistance, NavMesh.AllAreas))
            {
                _creature.Agent.isStopped = false;
                _creature.Agent.speed = fleeSpeed;
                _creature.Agent.SetDestination(hit.position);
            }
        }

        // ==========================================
        // === ВЕРХОМ ===
        // ==========================================

        /// <summary>
        /// Атака по команде игрока (когда он сидит верхом).
        /// Не ищет цели сама — урон наносится через Animation Event (CombatDealDamageToTarget).
        /// </summary>
        public void AttackFromRider()
        {
            if (_creature == null) return;
            if (Time.time < _lastAttackTime + _creature.RideAttackCooldown) return;

            _isAttacking = true;
            _lastAttackTime = Time.time;

            var animator = _creature.Animator;
            if (animator != null)
                animator.SetTrigger(_creature.AnimIDAttack);
            else
                Invoke(nameof(CombatDealDamageToTarget), 0.5f);

            Invoke(nameof(ResetAttackState), _creature.RideAttackCooldown);
        }

        // ==========================================
        // === ПАМЯТЬ ОБ ИГРОКЕ-АТАКУЮЩЕМ ===
        // ==========================================

        /// <summary>
        /// Запоминает игрока-атакующего. Источник — PlayerInteraction (клиент),
        /// либо явно переданный PlayerController (снаряды, дротики).
        /// </summary>
        public void RememberAttackingPlayer(PlayerInteraction pi, CombatMember attackerType,
            PlayerController explicitAttacker = null)
        {
            PlayerController pc = explicitAttacker;

            if (pc == null && pi != null)
                pc = pi.GetComponent<PlayerController>();

            if (pc == null && _lastAttacker != null)
            {
                var rider = _lastAttacker.Riding != null ? _lastAttacker.Riding.Rider : null;
                if (rider != null) pc = rider;
            }

            if (pc == null || string.IsNullOrEmpty(pc.PlayerId)) return;

            _lastAttackingPlayer = pc;
            _lastPlayerAttackTime = Time.time;
        }

        private PlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var player in PlayerController.AllPlayers)
            {
                if (player == null) continue;
                var netObj = player.GetComponent<NetworkObject>();
                if (netObj != null && netObj.OwnerClientId == clientId)
                    return player;
            }
            return null;
        }
    }
}