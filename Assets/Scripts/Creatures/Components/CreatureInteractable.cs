// Assets/Scripts/Creatures/Components/CreatureInteractable.cs
using UnityEngine;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Audio;
using Assets.Scripts.Player;
using Unity.Netcode;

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
            // Прирученное: инвентарь (F) — только владелец или его трайб.
            if (_creature.tamed)
                return CanLocalPlayerAccessTamed() ? InteractType.OpenTargetInventory : InteractType.None;

            // Нокаутнутое (КО-приручение): открываем инвентарь (F) любому — чтобы можно было кормить.
            if (_creature.TamableKO && _creature.knockedOut)
                return InteractType.OpenTargetInventory;

            return InteractType.None;
        }

        /// <summary>
        /// Доступ к прирученному существу: владелец или член его трайба.
        /// Трайбы пока не реализованы — сравниваем только ownerPlayerId.
        /// </summary>
        private bool CanLocalPlayerAccessTamed()
        {
            var lp = PlayerController.LocalPlayer;
            if (lp == null) 
            {
                Debug.LogWarning($"[CanLocalPlayerAccessTamed] PlayerController.LocalPlayer is null");
                return false;
            }

            if (string.IsNullOrEmpty(_creature.ownerPlayerId)) 
            {   
                Debug.LogWarning($"[CanLocalPlayerAccessTamed] _creature.ownerPlayerId is null");
                return false;
            }

            // Владелец 
            if (lp.PlayerId == _creature.ownerPlayerId) 
                return true;
            // else
                // Debug.LogWarning($"[CanLocalPlayerAccessTamed] PlayerController.LocalPlayer.PlayerId ({lp.PlayerId}) != Сreature.ownerPlayerId ({_creature.ownerPlayerId})");


            // Трайб (когда появится) — сравнение ownerTribeId с трайбом игрока.
            // Пока трайбов нет — только владелец.
            return false;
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

            // На сервере LocalPlayer = хост (или null). explicitActorId должен
            // устанавливаться из RPC (senderPlayer.PlayerId), а не из LocalPlayer.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                return;

            var lp = PlayerController.LocalPlayer;
            _inventory.Data.Context.explicitActorId = lp != null ? lp.PlayerId : null;
        }

        private void OnDestroy()
        {
            ChestUIManager.Instance?.CloseForDestroyedSource(this);
        }
    }
}