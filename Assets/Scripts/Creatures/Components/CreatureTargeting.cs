// Assets/Scripts/Creatures/Components/CreatureTargeting.cs
using UnityEngine;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Единственное место поиска целей для AI существ (диких и прирученных).
    /// 
    /// Заменяет разрозненные FindWildTarget / FindTamedTarget / FindNearestEnemy /
    /// FindWildOrPlayerTarget / FindEnemyNearPlayer из CreatureCombat.
    /// 
    /// Использует Creature.OwnerGroupKey для фильтра «свой/чужой»:
    ///   - у прирученных: ownerTribeId (если есть), иначе ownerPlayerId;
    ///   - у диких: своего ключа нет, они бьют всех.
    /// 
    /// Возвращает TargetResult (Transform + типизированная ссылка на Creature/PlayerController),
    /// чтобы вызывающий код не делал GetComponent повторно.
    /// </summary>
    public class CreatureTargeting : MonoBehaviour
    {
        /// <summary>Что искать.</summary>
        public enum TargetFilter
        {
            /// <summary>Дикий Aggressive: все игроки + все существа (дикие и прирученные).</summary>
            WildAggressive,

            /// <summary>Прирученный Aggressive: все чужие (игроки и существа), кроме своей группы.</summary>
            TamedAggressive,

            /// <summary>Прирученный AttackOwnerTarget: цель хозяина или враг рядом с хозяином.</summary>
            TamedOwnerTarget
        }

        /// <summary>Результат поиска цели.</summary>
        public struct TargetResult
        {
            /// <summary>Transform цели (может быть маунтом, если игрок верхом).</summary>
            public Transform Transform;

            /// <summary>Существо-цель. null, если цель — игрок.</summary>
            public Creature Creature;

            /// <summary>Игрок-цель (или всадник маунта). null, если цель — существо.</summary>
            public PlayerController Player;

            /// <summary>True, если цель — игрок (или его маунт).</summary>
            public bool IsPlayer;

            /// <summary>True, если цель валидна.</summary>
            public bool IsValid => Transform != null;
        }

        private Creature _creature;

        /// <summary>Идемпотентная инициализация. Вызывается из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureTargeting] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === ПУБЛИЧНЫЙ API ===
        // ==========================================

        /// <summary>
        /// Находит ближайшую цель согласно фильтру в радиусе.
        /// Возвращает null, если целей нет.
        /// </summary>
        public TargetResult? FindTarget(TargetFilter filter, float radius)
        {
            if (_creature == null || _creature.Data == null) return null;

            switch (filter)
            {
                case TargetFilter.WildAggressive:
                    return FindWildAggressive(radius);
                case TargetFilter.TamedAggressive:
                    return FindTamedAggressive(radius);
                case TargetFilter.TamedOwnerTarget:
                    return FindTamedOwnerTarget(radius);
                default:
                    return null;
            }
        }

        /// <summary>
        /// Находит ближайшего врага рядом с позицией хозяина.
        /// Используется AttackOwnerTarget для «защиты хозяина».
        /// </summary>
        public TargetResult? FindEnemyNearPlayer(float radius)
        {
            if (_creature == null || _creature.PlayerTransform == null) return null;
            return FindHostilesAroundPoint(_creature.PlayerTransform.position, radius, _creature.ownerPlayerId);
        }

        /// <summary>
        /// Находит цель, которую атакует хозяин (для AttackOwnerTarget).
        /// Берём PlayerController.GetCurrentCombatTarget — его заполняет PlayerInteraction.
        /// </summary>
        public TargetResult? FindPlayerAttackerTarget(PlayerController owner)
        {
            if (owner == null) return null;

            var target = owner.GetCurrentCombatTarget();
            if (target == null || !target.IsAlive()) return null;

            return MakeCreatureResult(target);
        }

        // ==========================================
        // === ВНУТРЕННЯЯ ЛОГИКА ===
        // ==========================================

        /// <summary>Дикий Aggressive: ближайший игрок или существо, без фильтра «свой/чужой».</summary>
        private TargetResult? FindWildAggressive(float radius)
        {
            TargetResult? best = null;
            float bestDist = float.MaxValue;

            // 1. Игроки
            foreach (var player in PlayerController.AllPlayers)
            {
                if (player == null) continue;

                var progress = player.GetComponent<PlayerProgress>();
                var survival = player.GetComponent<PlayerSurvivalSystem>();

                if (!player.IsAliveSynced()) continue;

                Transform targetPos = ResolvePlayerTargetTransform(player);
                float d = Vector3.Distance(transform.position, targetPos.position);
                if (d <= radius && d < bestDist)
                {
                    bestDist = d;
                    best = MakePlayerResult(player, targetPos);
                }
            }

            // 2. Существа (все, кроме себя)
            var creatureBest = FindNearestCreature(radius, ownerGroupKey: null, excludeTamed: false);
            if (creatureBest.HasValue && creatureBest.Value.dist < bestDist)
            {
                best = MakeCreatureResult(creatureBest.Value.creature);
            }

            return best;
        }

        /// <summary>Прирученный Aggressive: ближайший чужой игрок или существо (не из своей группы).</summary>
        private TargetResult? FindTamedAggressive(float radius)
        {
            string myGroup = _creature.OwnerGroupKey;

            TargetResult? best = null;
            float bestDist = float.MaxValue;

            // Debug.Log($"[Targeting.TamedAggressive] myGroup='{myGroup}', ownerPlayerId='{_creature.ownerPlayerId}', myOwnerTribe='{_creature.ownerTribeId}'");

            // 1. Игроки
            foreach (var player in PlayerController.AllPlayers)
            {
                // Debug.Log($"[Targeting.TamedAggressive] player={player.name}, PlayerId='{player.PlayerId}', IsSameGroup={IsSameGroup(player.PlayerId, myGroup)}");

                if (player == null || !player.IsAliveSynced()) continue;
                if (IsSameGroup(player.PlayerId, myGroup)) continue;

                Transform targetPos = ResolvePlayerTargetTransform(player);
                float d = Vector3.Distance(transform.position, targetPos.position);
                if (d <= radius && d < bestDist)
                {
                    bestDist = d;
                    best = MakePlayerResult(player, targetPos);
                }
            }

            // 2. Существа (не из своей группы)
            var creatureBest = FindNearestCreature(radius, ownerGroupKey: myGroup, excludeTamed: false);
            if (creatureBest.HasValue && creatureBest.Value.dist < bestDist)
            {
                best = MakeCreatureResult(creatureBest.Value.creature);
            }

            return best;
        }

        /// <summary>
        /// Прирученный AttackOwnerTarget. Приоритет:
        /// 1) защита хозяина — кто его бьёт (FindEnemyNearPlayer — враги рядом);
        /// 2) помощь — цель, которую бьёт хозяин (FindPlayerAttackerTarget).
        /// Хозяин должен быть жив и в радиусе ownerProtectRadius.
        /// </summary>
        private TargetResult? FindTamedOwnerTarget(float radius)
        {
            var owner = FindLocalOwnerPlayer();
            if (owner == null || !owner.IsAliveSynced()) return null;

            // Приоритет 1: защита хозяина — враг рядом с ним
            var protectTarget = FindEnemyNearPlayer(radius);
            if (protectTarget.HasValue) return protectTarget;

            // Приоритет 2: помочь хозяину — атаковать того, кого бьёт хозяин
            return FindPlayerAttackerTarget(owner);
        }

        /// <summary>Общий поиск врагов вокруг точки (для защиты хозяина).</summary>
        private TargetResult? FindHostilesAroundPoint(Vector3 point, float radius, string myOwnerId)
        {
            string myGroup = !string.IsNullOrEmpty(_creature.ownerTribeId)
                ? _creature.ownerTribeId
                : myOwnerId;

            TargetResult? best = null;
            float bestDist = float.MaxValue;

            // Игроки
            foreach (var player in PlayerController.AllPlayers)
            {
                if (player == null || !player.IsAliveSynced()) continue;
                if (IsSameGroup(player.PlayerId, myGroup)) continue;

                Transform targetPos = ResolvePlayerTargetTransform(player);
                float d = Vector3.Distance(point, targetPos.position);
                if (d <= radius && d < bestDist)
                {
                    bestDist = d;
                    best = MakePlayerResult(player, targetPos);
                }
            }

            // Существа
            int creatureLayer = LayerMask.NameToLayer("Creature");
            if (creatureLayer != -1)
            {
                var hits = Physics.OverlapSphere(point, radius, 1 << creatureLayer, QueryTriggerInteraction.Ignore);
                foreach (var hit in hits)
                {
                    var living = hit.GetComponentInParent<Creature>();
                    if (living == null || living == _creature) continue;
                    if (!living.IsAlive() || living.knockedOut || living.IsDead()) continue;
                    if (IsSameGroup(living.OwnerGroupKey, myGroup)) continue;

                    float d = Vector3.Distance(point, living.transform.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = MakeCreatureResult(living);
                    }
                }
            }

            return best;
        }

        // ==========================================
        // === ХЕЛПЕРЫ ===
        // ==========================================

        /// <summary>
        /// Если игрок верхом — целью становится его маунт (чтобы бить коня, а не всадника в воздухе).
        /// Иначе — сам игрок.
        /// </summary>
        private static Transform ResolvePlayerTargetTransform(PlayerController player)
        {
            if (player.IsMounted && player.RidingController?.CurrentMount != null)
            {
                var mountCreature = player.RidingController.CurrentMount.GetComponent<Creature>();
                if (mountCreature != null && mountCreature.IsAlive())
                    return mountCreature.transform;
            }
            return player.transform;
        }

        /// <summary>Ищет ближайшее существо. ownerGroupKey == null — без фильтра группы.</summary>
        private (Creature creature, float dist)? FindNearestCreature(float radius, string ownerGroupKey, bool excludeTamed)
        {
            int creatureLayer = LayerMask.NameToLayer("Creature");
            if (creatureLayer == -1) return null;

            var hits = Physics.OverlapSphere(transform.position, radius, 1 << creatureLayer, QueryTriggerInteraction.Ignore);
            Creature nearest = null;
            float bestDist = float.MaxValue;

            foreach (var hit in hits)
            {
                var living = hit.GetComponentInParent<Creature>();
                if (living == null || living == _creature) continue;
                if (!living.IsAlive() || living.knockedOut || living.IsDead()) continue;
                if (excludeTamed && living.tamed) continue;
                if (ownerGroupKey != null && IsSameGroup(living.OwnerGroupKey, ownerGroupKey)) continue;

                float d = Vector3.Distance(transform.position, living.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = living;
                }
            }

            if (nearest == null) return null;
            return (nearest, bestDist);
        }

        /// <summary>«Свой/чужой»: совпадает ли группа. Пустые ключи — всегда «чужой» (кроме совпадения).</summary>
        private static bool IsSameGroup(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return a == b;
        }

        private static TargetResult MakePlayerResult(PlayerController player, Transform targetTransform)
        {
            return new TargetResult
            {
                Transform = targetTransform,
                Player = player,
                Creature = targetTransform != player.transform
                    ? targetTransform.GetComponent<Creature>()
                    : null,
                IsPlayer = true
            };
        }

        private static TargetResult MakeCreatureResult(Creature creature)
        {
            return new TargetResult
            {
                Transform = creature.transform,
                Creature = creature,
                Player = null,
                IsPlayer = false
            };
        }

        /// <summary>
        /// Находит PlayerController хозяина (для AttackOwnerTarget).
        /// В мультиплеере — по ownerPlayerId среди AllPlayers.
        /// </summary>
        private PlayerController FindLocalOwnerPlayer()
        {
            if (string.IsNullOrEmpty(_creature.ownerPlayerId)) return null;
            foreach (var p in PlayerController.AllPlayers)
            {
                if (p != null && p.PlayerId == _creature.ownerPlayerId) return p;
            }
            return null;
        }
    }
}