// Assets/Scripts/Creatures/Components/CreatureInteractable.cs
using UnityEngine;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Audio;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Отвечает за всё взаимодействие с существом (IInteractable, инвентарь, звуки).
    /// Заменяет логику из BaseLivingEntity.
    /// </summary>
    public class CreatureInteractable : MonoBehaviour, IInteractable, IInventorySource, IImpactSoundProvider
    {
        private Creature _creature;

        [Header("Interaction")]
        private Collider _interactionCollider;
        public Collider InteractionCollider => _interactionCollider;

        public ImpactType GetImpactType()
        {
            if (_creature != null && _creature.Data != null)
                return _creature.Data.impactType;
            return ImpactType.Flesh;
        }

        [Header("Inventory")]
        [SerializeField] private ChestInventory _inventory;
        // private bool _isOpen = false;

        public Creature Creature => _creature;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureInteractable] Нет Creature на {gameObject.name}!");

            _interactionCollider = _creature.InteractionCollider;
        }

        // ==========================================
        // === IInteractable ===
        // ==========================================

        public InteractType GetInteractType()
        {
            // Если приручен или нокаутнут (для КО-приручения) — открываем инвентарь (F)
            if (_creature.tamed || (_creature.TamableKO && _creature.knockedOut))
                return InteractType.OpenTargetInventory;

            return InteractType.None;
        }

        public InteractType GetInteractType2()
        {
            // Если пассивное приручение или приручен и можно ездить (Оседлать/Спешиться на E)
            if ((_creature.Tamable && _creature.TamablePassive) || (_creature.tamed && _creature.Data != null && _creature.Data.canBeRidden))
                return InteractType.Interact;

            return InteractType.None;
        }

        public void Interact(InteractContext context)
        {
            if (context.isTargetInventory && (_creature.tamed || (_creature.TamableKO && _creature.knockedOut)))
            {
                ToggleInventory();
            }
        }

        public bool ShouldDetachAfterInteract() => false;

        // ==========================================
        // === IInventorySource ===
        // ==========================================

        public ChestInventory GetInventory() => _inventory;
        public bool HasInventory() => _inventory != null;
        public void SetInventory(ChestInventory inventory) => _inventory = inventory;

        public void OnInventoryOpened() { }
        public void OnInventoryClosed() { }

        public void OpenInventory()
        {
            if (ChestUIManager.Instance == null)
            {
                Debug.LogError("[CreatureInteractable] ChestUIManager не найден!");
                return;
            }

            // === НОВОЕ: ставим explicitActorId перед открытием ===
            SetExplicitActorOnContext();

            ChestUIManager.Instance.Open(this);
        }

        public void CloseInventory()
        {
            ChestUIManager.Instance?.Close();
        }

        public void ToggleInventory()
        {
            if (ChestUIManager.Instance == null)
            {
                Debug.LogError("[CreatureInteractable] ChestUIManager не найден!");
                return;
            }

            // === НОВОЕ ===
            SetExplicitActorOnContext();

            ChestUIManager.Instance.Toggle(this);
        }

        /// <summary>
        /// Ставит explicitActorId в контекст инвентаря из LocalPlayer.
        /// В будущем заменится на senderClientId из ServerRpc.
        /// </summary>
        private void SetExplicitActorOnContext()
        {
            if (_inventory?.Data?.Context == null) return;
            var lp = PlayerController.LocalPlayer;
            _inventory.Data.Context.explicitActorId = lp != null ? lp.PlayerId : null;
        }

        private void OnDestroy()
        {
            ChestUIManager.Instance?.CloseForDestroyedSource(this);
        }
    }
}