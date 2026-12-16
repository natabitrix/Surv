// Assets/Scripts/Creatures/Components/CreatureKnockout.cs
using UnityEngine;
using UnityEngine.AI;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Interactables;
using Assets.Scripts.Corpses;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.UI;
using Assets.Scripts.Core;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Нокаут существа: KnockOut, KnockOutFromLoad, RecoverFromKnockout, ExitKnockoutState.
    /// </summary>
    public class CreatureKnockout : MonoBehaviour
    {
        private Creature _creature;

        private void Awake()
        {
            _creature = GetComponent<Creature>();
            if (_creature == null)
                Debug.LogError($"[CreatureKnockout] Нет Creature на {gameObject.name}!");
        }

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureKnockout] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === НОКАУТ ===
        // ==========================================

        public void KnockOut_OLD()
        {
            if (_creature.IsDead() || _creature.knockedOut) return;

            if (TamingManager.Instance == null)
            {
                Debug.LogError("[KnockOut] TamingManager.Instance == null!");
                return;
            }

            if (_creature.Riding != null && _creature.Riding.IsRidden)
                _creature.Riding.ForceDismount();

            _creature.knockedOut = true;

            SetBodyRagdoll(false);

            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;

            if (_creature.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            if (_creature.Interactable.GetInventory() == null)
            {
                var chestInv = _creature.gameObject.AddComponent<ChestInventory>();
                string key = $"TamingCorpse_{System.Guid.NewGuid().ToString().Substring(0, 8)}";
                chestInv.Initialize(SessionMode.CreatureInventorySize, key);
                _creature.Interactable.SetInventory(chestInv);
            }

            // === контекст навешиваем ВСЕГДА, а не только при создании ===
            AttachTamingContext(_creature.Interactable.GetInventory() as ChestInventory);

            if (string.IsNullOrEmpty(_creature.TamingInstanceId))
            {
                // Если оглушило существо — владельца НЕТ, его возьмёт первый, кто положит еду
                _creature.ownerPlayerId = ResolveKnockoutOwner();
                _creature.ownerTribeId = "";

                _creature.TamingInstanceId =
                    TamingManager.Instance.RegisterCreature(_creature.gameObject);
            }
        }

        public void KnockOut()
        {
            if (_creature.IsDead() || _creature.knockedOut) return;

            // Сеть: только сервер. В сингле NetworkManager.Singleton == null — работаем.
            if (Unity.Netcode.NetworkManager.Singleton != null && !Unity.Netcode.NetworkManager.Singleton.IsServer)
                return;

            if (TamingManager.Instance == null)
            {
                Debug.LogError("[KnockOut] TamingManager.Instance == null!");
                return;
            }

            if (_creature.Riding != null && _creature.Riding.IsRidden)
                _creature.Riding.ForceDismount();

            // 1. Локальный флаг (на сервере)
            _creature.knockedOut = true;

            // 2. Сетевой флаг -> все клиенты получат OnIsKnockedOutChanged
            if (_creature.NetState != null)
                _creature.NetState.SetKnockedOut(true);

            // 3. Серверная логика
            SetBodyRagdoll(false);

            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;

            if (_creature.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            if (_creature.Interactable.GetInventory() == null)
            {
                var chestInv = _creature.gameObject.AddComponent<ChestInventory>();
                string key = $"TamingCorpse_{System.Guid.NewGuid().ToString().Substring(0, 8)}";
                chestInv.Initialize(SessionMode.CreatureInventorySize, key);
                _creature.Interactable.SetInventory(chestInv);
            }

            AttachTamingContext(_creature.Interactable.GetInventory() as ChestInventory);

            if (string.IsNullOrEmpty(_creature.TamingInstanceId))
            {
                var resolved = ResolveKnockoutOwner();
                // Debug.Log($"[KnockOut] resolved='{resolved}', before owner='{_creature.ownerPlayerId}'");
                _creature.ownerPlayerId = resolved;
                // Debug.Log($"[KnockOut] after owner='{_creature.ownerPlayerId}', NetState={(_creature.NetState != null)}");
                _creature.NetState?.SetOwner(_creature.ownerPlayerId, _creature.ownerTribeId);   // если добавила

                _creature.TamingInstanceId =
                    TamingManager.Instance.RegisterCreature(_creature.gameObject);
            }
        }

        /// <summary>
        /// Визуальная часть нокаута. Вызывается на КЛИЕНТАХ (из OnIsKnockedOutChanged).
        /// Ragdoll, остановка агента, отключение аниматора, Corpse.enabled = false,
        /// RadialMenu.enabled = true, создание ChestInventory (компонент, без Data).
        /// </summary>
        public void ApplyKnockoutVisuals()
        {
            if (_creature == null) return;

            Debug.Log($"[Knockout] ApplyKnockoutVisuals START: {_creature?.name}, inv before={_creature.Interactable.GetInventory()}");

            _creature.knockedOut = true;

            // 1. Ragdoll (визуал)
            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null)
                ragdoll.ActivateRagdoll();

            // 2. Остановить NavMeshAgent
            var agent = _creature.Agent;
            if (agent != null)
            {
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                agent.enabled = false;
            }

            // 3. Отключить Animator
            var animator = _creature.Animator;
            if (animator != null)
            {
                animator.WriteDefaultValues();
                animator.enabled = false;
            }

            // 4. Corpse выключен (труп ещё не нужен)
            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;

            // 5. RadialMenu включён (клиент должен видеть меню для кормления)
            if (_creature.TryGetComponent<RadialMenu>(out var menu))
                menu.enabled = true;

            // 6. Инвентарь — компонент (Data пустая на клиенте; синхронизация позже)
            if (_creature.Interactable.GetInventory() == null)
            {
                var chestInv = _creature.gameObject.AddComponent<ChestInventory>();
                string key = $"TamingCorpse_{System.Guid.NewGuid().ToString().Substring(0, 8)}";
                chestInv.Initialize(SessionMode.CreatureInventorySize, key);
                _creature.Interactable.SetInventory(chestInv);
            }

            Debug.Log($"[Knockout] ApplyKnockoutVisuals inv after={_creature.Interactable.GetInventory()}");
        }


        private void AttachTamingContext(ChestInventory inv)
        {
            if (inv?.Data == null) return;

            inv.Data.Context = new InventoryData.InventoryContext
            {
                creature = _creature,
                actingPlayerId = () =>
                {
                    var lp = PlayerController.LocalPlayer;
                    return lp != null ? lp.PlayerId : null;
                }
            };
        }

        /// <summary>
        /// Владелец при нокауте: игрок, нанёсший решающий торпор,
        /// либо всадник/владелец оглушившего существа. Иначе "" (ничей).
        /// </summary>
        private string ResolveKnockoutOwner()
        {
            var combat = _creature.Combat;
            if (combat == null) return "";

            // 1. Прямой удар игрока
            var pc = combat.LastAttackingPlayer;
            if (pc != null && !string.IsNullOrEmpty(pc.PlayerId))
                return pc.PlayerId;

            // 2. Оглушило существо: берём всадника, иначе владельца прирученного
            var attackerCreature = combat.LastAttacker;
            if (attackerCreature != null)
            {
                var rider = attackerCreature.Riding != null ? attackerCreature.Riding.Rider : null;
                if (rider != null && !string.IsNullOrEmpty(rider.PlayerId))
                    return rider.PlayerId;

                if (attackerCreature.tamed && attackerCreature.HasOwner)
                    return attackerCreature.ownerPlayerId;
            }

            // 3. Оглушено диким существом или средой — ничей
            return "";
        }

        public void KnockOutFromLoad()
        {
            _creature.knockedOut = true;
            SetBodyRagdoll(false);
            _creature.SetCreatureLayer();
            if (_creature.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;
        }

        public void RecoverFromKnockout()
        {
            if (_creature.IsDead()) return;
            if (!_creature.knockedOut) return;
            ExitKnockoutState();
        }

        public void ExitKnockoutState_OLD()
        {
            _creature.knockedOut = false;
            _creature.torpor = 0f;
            Debug.Log($"[{gameObject.name}] ВЫШЕЛ ИЗ НОКАУТА");

            if (!_creature.tamed)
            {
                if (!string.IsNullOrEmpty(_creature.TamingInstanceId) && TamingManager.Instance != null)
                    TamingManager.Instance.UnregisterCreature(_creature.TamingInstanceId);

                _creature.TamingInstanceId = "";
                _creature.ownerPlayerId = "";
                _creature.ownerTribeId = "";
            }

            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null)
                ragdoll.DeactivateRagdoll();

            if (_creature.Agent != null)
            {
                var agent = _creature.Agent;
                if (!agent.isOnNavMesh)
                {
                    if (NavMesh.SamplePosition(transform.position, out var hit, 5f, NavMesh.AllAreas))
                        agent.Warp(hit.position);
                    else
                        Debug.LogWarning($"[{gameObject.name}] Не удалось вернуть на NavMesh после нокаута!");
                }

                agent.enabled = true;
                if (agent.isOnNavMesh) agent.isStopped = false;
            }

            if (_creature.Animator != null)
            {
                var animator = _creature.Animator;
                animator.Rebind();
                animator.Update(0f);
                animator.enabled = true;
                animator.SetFloat(_creature.AnimIDSpeed, 0f);
                animator.SetBool(_creature.AnimIDIsMoving, false);
            }

            _creature.enabled = true;

            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;


            ChestUIManager.Instance?.CloseForDestroyedSource(_creature.Interactable);

            // Стал диким — инвентарь удаляется ВМЕСТЕ с содержимым.
            // Ничего не выпадает, сумка не создаётся (решение по 11b-4).
            if (!_creature.tamed)
            {
                var inv = _creature.Interactable.GetInventory();
                if (inv != null)
                {
                    Destroy(inv);
                    _creature.Interactable.SetInventory(null);
                }
            }
        }

        public void ExitKnockoutState()
        {
            if (_creature.IsDead()) return;
            if (!_creature.knockedOut) return;

            // Сеть: только сервер.
            if (Unity.Netcode.NetworkManager.Singleton != null && !Unity.Netcode.NetworkManager.Singleton.IsServer)
                return;

            _creature.knockedOut = false;
            _creature.torpor = 0f;
            _creature.NetState?.SetTorpor(0f);

            Debug.Log($"[CreatureKnockout.ExitKnockoutState] {gameObject.name} ВЫШЕЛ ИЗ НОКАУТА");

            // 1. Сетевой флаг -> все клиенты получат OnIsKnockedOutChanged(false)
            if (_creature.NetState != null)
                _creature.NetState.SetKnockedOut(false);

            // 2. Серверная логика
            if (!_creature.tamed)
            {
                if (!string.IsNullOrEmpty(_creature.TamingInstanceId) && TamingManager.Instance != null)
                    TamingManager.Instance.UnregisterCreature(_creature.TamingInstanceId);

                _creature.TamingInstanceId = "";
                _creature.ownerPlayerId = "";
                _creature.ownerTribeId = "";
            }

            // 3. Серверный визуал (агент, аниматор) — на сервере тоже нужно
            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null) ragdoll.DeactivateRagdoll();

            if (_creature.Agent != null)
            {
                var agent = _creature.Agent;
                if (!agent.isOnNavMesh)
                {
                    if (NavMesh.SamplePosition(transform.position, out var hit, 5f, NavMesh.AllAreas))
                        agent.Warp(hit.position);
                    else
                        Debug.LogWarning($"[{gameObject.name}] Не удалось вернуть на NavMesh после нокаута!");
                }

                agent.enabled = true;
                if (agent.isOnNavMesh) agent.isStopped = false;
            }

            if (_creature.Animator != null)
            {
                var animator = _creature.Animator;
                animator.Rebind();
                animator.Update(0f);
                animator.enabled = true;
                animator.SetFloat(_creature.AnimIDSpeed, 0f);
                animator.SetBool(_creature.AnimIDIsMoving, false);
            }

            _creature.enabled = true;

            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;

            ChestUIManager.Instance?.CloseForDestroyedSource(_creature.Interactable);

            // Стал диким — инвентарь удаляется ВМЕСТЕ с содержимым.
            if (!_creature.tamed)
            {
                var inv = _creature.Interactable.GetInventory();
                if (inv != null)
                {
                    Destroy(inv);
                    _creature.Interactable.SetInventory(null);
                }
            }
        }

        /// <summary>
        /// Визуальная часть выхода из нокаута. Вызывается на КЛИЕНТАХ (из OnIsKnockedOutChanged(false)).
        /// Деактивация ragdoll, возврат агента, аниматор, Corpse.enabled = false.
        /// </summary>
        public void ApplyRecoverVisuals()
        {
            if (_creature == null) return;

            _creature.knockedOut = false;

            // 1. Деактивация ragdoll
            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null)
                ragdoll.DeactivateRagdoll();

            // 2. Возврат агента
            if (_creature.Agent != null)
            {
                var agent = _creature.Agent;
                if (!agent.isOnNavMesh)
                {
                    if (NavMesh.SamplePosition(transform.position, out var hit, 5f, NavMesh.AllAreas))
                        agent.Warp(hit.position);
                }

                agent.enabled = true;
                if (agent.isOnNavMesh) agent.isStopped = false;
            }

            // 3. Аниматор
            if (_creature.Animator != null)
            {
                var animator = _creature.Animator;
                animator.Rebind();
                animator.Update(0f);
                animator.enabled = true;
                animator.SetFloat(_creature.AnimIDSpeed, 0f);
                animator.SetBool(_creature.AnimIDIsMoving, false);
            }

            // 4. Corpse выключен
            if (_creature.TryGetComponent<Corpse>(out var corpse))
                corpse.enabled = false;

            // 5. Закрыть UI инвентаря (если был открыт)
            ChestUIManager.Instance?.CloseForDestroyedSource(_creature.Interactable);
        }

        // ==========================================
        // === RAGDOLL ===
        // ==========================================

        private void SetBodyRagdoll(bool destroyAgent = false)
        {
            var animator = _creature.Animator;
            if (animator != null)
            {
                animator.WriteDefaultValues();
                animator.enabled = false;
            }

            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null)
            {
                ragdoll.ActivateRagdoll();
                _creature.StartCoroutine(ragdoll.StopMovingRagdoll());
            }

            var agent = _creature.Agent;
            if (agent != null)
            {
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                agent.enabled = false;
                if (destroyAgent) Destroy(agent);
            }
        }
    }
}