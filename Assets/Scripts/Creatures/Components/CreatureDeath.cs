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

        public void Die()
        {
            if (_creature == null) return;
            if (_creature.IsDead()) return;

            _creature.Riding?.ForceDismount();

            _creature.SetDead();

            // ПРАВКА (Пункт 11b-3): закрываем окно по ПРАВИЛЬНОМУ источнику.
            // Было: ReferenceEquals(CurrentSource, _creature) — не срабатывало НИКОГДА,
            // т.к. источник инвентаря существа — CreatureInteractable, а Creature
            // не реализует IInventorySource.
            //удалить: if (ChestUIManager.Instance != null &&
            //удалить:     ReferenceEquals(ChestUIManager.Instance.CurrentSource, _creature))
            //удалить: {
            //удалить:     ChestUIManager.Instance.Close();
            //удалить: }
            // Решение: при смерти панель закрывается (игрок откроет труп заново по F).
            var interactable = _creature.Interactable;
            if (interactable != null)
                ChestUIManager.Instance?.CloseForDestroyedSource(interactable);

            // Убираем сейв приручения
            if (!string.IsNullOrEmpty(_creature.TamingInstanceId) && TamingManager.Instance != null)
            {
                TamingManager.Instance.UnregisterCreature(_creature.TamingInstanceId);
                _creature.TamingInstanceId = "";
            }

            // ПРАВКА (Пункт 11b-3): инвентарь НЕ уничтожаем.
            // Труп — тот же GameObject, поэтому Corpse подхватит этот же ChestInventory
            // (CreateCorpseInventory: get-or-add + смена saveKey). Предметы и их прочность
            // остаются, подписка ChestUI на OnInventoryChanged не рвётся.
            //удалить: var inv = _creature.Interactable.GetInventory();
            //удалить: if (inv != null)
            //удалить: {
            //удалить:     Destroy(inv);
            //удалить:     _creature.Interactable.SetInventory(null);
            //удалить: }

            _creature.CancelInvoke();
            CreateCorpse();
            SetBodyRagdoll();

            _creature.OnDeath?.Invoke(_creature);
        }

        // ==========================================
        // === RAGDOLL ===
        // ==========================================

        public void SetBodyRagdoll(bool destroyAgent = false)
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
                if (destroyAgent)
                {
                    Destroy(agent);
                }
            }
        }

        // ==========================================
        // === ТРУП ===
        // ==========================================

        private void CreateCorpse()
        {
            if (_creature == null)
            {
                Debug.LogError("[CreatureDeath.CreateCorpse] Не найден Creature!");
                return;
            }

            if (_creature.Data == null)
            {
                Debug.LogError("[CreatureDeath.CreateCorpse] Не найден creature.Data!");
                return;
            }

            int corpseLayer = LayerMask.NameToLayer("Corpse");
            if (corpseLayer != -1) SetLayerRecursively(_creature.gameObject, corpseLayer);

            var corpse = _creature.GetComponent<Corpse>();
            if (corpse == null) return;

            corpse.enabled = true;
            string creatureId = null;

            var data = _creature.Data;
            creatureId = _creature.creatureId;
            corpse.InstanceId = creatureId;

            corpse.harvestDrops = data.harvestDrops;
            corpse.inventoryLootTable = data.inventoryLootTable;
            corpse.maxHarvestHits = data.maxHarvestHits;

            corpse.InitializeCorpse();

            // ПРАВКА (Пункт 11b-3): явно передаём инвентарь существа трупу.
            // Обязательно ДО RemoveAliveComponentsFromCreatureCorpse — она уничтожает
            // CreatureInteractable, и после неё взять инвентарь будет неоткуда.
            // Если инвентаря не было (дикое существо) — CreateCorpseInventory создаст новый.
            var aliveInventory = _creature.Interactable != null ? _creature.Interactable.GetInventory() : null;
            if (aliveInventory != null)
                corpse.SetInventory(aliveInventory);

            // ПРАВКА (Пункт 11b): размер больше не передаётся — берётся из GameSettings внутри
            //удалить: corpse.CreateCorpseInventory("CreatureCorpse", 100);
            corpse.CreateCorpseInventory("CreatureCorpse");

            // Бонусный лут из inventoryLootTable докладывается ПОВЕРХ содержимого существа
            // (может не выпасть вовсе). AddItemAnywhere не затирает существующие стаки.
            corpse.PopulateInventoryFromLootTable();

            if (corpse.TryGetComponent<RadialMenu>(out var menu)) menu.enabled = true;

            if (CorpseManager.Instance != null)
            {
                CorpseManager.Instance.RegisterCorpse(
                    _creature.gameObject,
                    "world",
                    creatureId
                );

                CorpseManager.Instance.RemoveAliveComponentsFromCreatureCorpse(_creature.gameObject);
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