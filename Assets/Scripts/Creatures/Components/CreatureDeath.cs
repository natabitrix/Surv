// Assets/Scripts/Creatures/Components/CreatureDeath.cs
using UnityEngine;
using Assets.Scripts.Corpses;
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Creatures.Taming;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Смерть существа: Die, создание трупа, ragdoll.
    /// </summary>
    public class CreatureDeath : MonoBehaviour
    {
        private Creature _creature;
        private bool _deathVisualsApplied = false;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureDeath] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === СМЕРТЬ ===
        // ==========================================

        /// <summary>
        /// Смерть существа. Вызывать ТОЛЬКО на сервере (или в сингле).
        /// Серверная логика: флаг смерти, труп, лут, ragdoll, unregister.
        /// Клиенты получают визуал через CreatureNetworkState.OnIsDeadChanged -> ApplyDeathVisuals.
        /// </summary>
        public void Die()
        {
            if (_creature == null) return;

            if (_creature.IsDead()) return;

            // Сеть: только сервер. В синглплеере NetworkManager.Singleton == null — работаем.
            if (!NetRole.IsServer) return;

            // 1. Локальный флаг (на сервере) — чтобы IsDead() сразу вернул true
            _creature.SetDead();

            // 2. Сетевой флаг -> все клиенты получат OnIsDeadChanged
            if (_creature.NetState != null)
                _creature.NetState.SetDead(true);

            // 3. Серверная логика
            _creature.Riding?.ForceDismount();

            var interactable = _creature.Interactable;
            if (interactable != null)
                ChestUIManager.Instance?.CloseForDestroyedSource(interactable);

            if (!string.IsNullOrEmpty(_creature.TamingInstanceId) && TamingManager.Instance != null)
            {
                TamingManager.Instance.UnregisterCreature(_creature.TamingInstanceId);
                _creature.TamingInstanceId = "";
            }

            _creature.CancelInvoke();
            CreateCorpseServerOnly();
            SetBodyRagdoll();

            _creature.OnDeath?.Invoke(_creature);
        }

        // ==========================================
        // === ТРУП: СЕРВЕРНАЯ ЧАСТЬ ===
        // ==========================================

        /// <summary>
        /// Серверная часть создания трупа: перенос инвентаря, ролл лута, сейв.
        /// Вызывается ТОЛЬКО на сервере (из Die).
        /// Визуальная часть (слой, Corpse, RadialMenu, компоненты) — в ApplyCorpseState.
        /// </summary>
        private void CreateCorpseServerOnly()
        {
            if (_creature == null)
            {
                Debug.LogError("[CreatureDeath.CreateCorpseServerOnly] Не найден Creature!");
                return;
            }
            if (_creature.Data == null)
            {
                Debug.LogError("[CreatureDeath.CreateCorpseServerOnly] Не найден creature.Data!");
                return;
            }

            var corpse = _creature.GetComponent<Corpse>();
            if (corpse == null) return;

            // 1. Общая визуальная часть (слой, Corpse, RadialMenu, harvest-данные, компоненты)
            ApplyCorpseState();

            // 2. Серверная часть: инвентарь, лут, сейв
            var aliveInventory = _creature.Interactable != null ? _creature.Interactable.GetInventory() : null;
            if (aliveInventory != null)
                corpse.SetInventory(aliveInventory);

            corpse.CreateCorpseInventory("CreatureCorpse");   // компонент + Data (сервер)
            corpse.PopulateInventoryFromLootTable();          // ролл — только сервер

            if (CorpseManager.Instance != null)
            {
                CorpseManager.Instance.RegisterCorpse(
                    _creature.gameObject,
                    "world",
                    _creature.creatureId
                );
            }
        }

        // ==========================================
        // === ТРУП: ОБЩАЯ ВИЗУАЛЬНАЯ ЧАСТЬ ===
        // ==========================================

        /// <summary>
        /// Общая визуальная часть «стал трупом»: слой, Corpse, RadialMenu,
        /// harvest-данные, компонент инвентаря, отключение живых компонентов.
        /// Вызывается и на сервере (CreateCorpseServerOnly), и на клиенте (ApplyDeathVisuals).
        /// НЕ трогает сейв, НЕ роллит лут, НЕ переносит инвентарь.
        /// </summary>
        private void ApplyCorpseState()
        {
            if (_creature == null) return;

            int corpseLayer = LayerMask.NameToLayer("Corpse");
            if (corpseLayer != -1) SetLayerRecursively(_creature.gameObject, corpseLayer);

            var corpse = _creature.GetComponent<Corpse>();
            if (corpse == null) return;

            corpse.enabled = true;

            if (_creature.Data != null)
            {
                ApplyHarvestDataToCorpse(corpse);
            }

            corpse.CreateCorpseInventory("CreatureCorpse");

            if (corpse.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            if (CorpseManager.Instance != null)
                CorpseManager.Instance.RemoveAliveComponentsFromCreatureCorpse(_creature.gameObject);
        }

        public void ApplyHarvestDataToCorpse(Corpse corpse)
        {
            if (_creature?.Data == null || corpse == null) return;
            var data = _creature.Data;
            corpse.harvestDrops = data.harvestDrops;
            corpse.inventoryLootTable = data.inventoryLootTable;
            corpse.maxHarvestHits = data.maxHarvestHits;
            corpse.InitializeCorpse();
        }

        // ==========================================
        // === СМЕРТЬ: КЛИЕНТСКАЯ ЧАСТЬ ===
        // ==========================================

        /// <summary>
        /// Визуальная часть смерти. Вызывается на КЛИЕНТАХ (из OnIsDeadChanged).
        /// Ragdoll, агент, аниматор, закрытие UI + общая ApplyCorpseState.
        /// НЕ создаёт сейв, НЕ роллит лут, НЕ переносит инвентарь.
        /// </summary>
        public void ApplyDeathVisuals()
        {
            if (_creature == null) return;
            if (_deathVisualsApplied) return;

            Debug.Log($"[ApplyDeathVisuals] {_creature?.name} _deathVisualsApplied={_deathVisualsApplied} IsDead={_creature?.IsDead()}");

            _deathVisualsApplied = true;
            _creature.SetDead();

            // 1. Остановить NavMeshAgent — иначе «бежит на месте»
            var agent = _creature.Agent;
            if (agent != null)
            {
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                agent.enabled = false;
            }

            // 2. Отключить Animator — ragdoll перехватит управление
            var animator = _creature.Animator;
            if (animator != null)
            {
                animator.WriteDefaultValues();
                animator.enabled = false;
            }

            // 3. Ragdoll
            var ragdoll = _creature.GetComponent<RagdollController>();
            if (ragdoll != null)
            {
                ragdoll.ActivateRagdoll();
                _creature.StartCoroutine(ragdoll.StopMovingRagdoll());   // ← добавить
            }

            // 4. Отключить взаимодействие (живой коллайдер)
            if (_creature.InteractionCollider != null)
                _creature.InteractionCollider.enabled = false;

            // 5. Закрыть UI инвентаря, если он был открыт у этого клиента
            var interactable = _creature.Interactable;
            if (interactable != null)
                ChestUIManager.Instance?.CloseForDestroyedSource(interactable);

            // 6. Общая визуальная часть трупа
            ApplyCorpseState();
        }



        // ==========================================
        // === RAGDOLL ===
        // ==========================================

        public void SetBodyRagdoll(bool destroyAgent = false)
        {
            // var animator = _creature.Animator;
            // if (animator != null)
            // {
            //     animator.WriteDefaultValues();
            //     animator.enabled = false;
            // }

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
                if (destroyAgent)
                {
                    Destroy(agent);
                }
            }
        }


        private void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
                SetLayerRecursively(child.gameObject, layer);
        }
    }
}