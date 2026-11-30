using Assets.Scripts.InventorySystem;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Interactables
{
    [RequireComponent(typeof(Collider))]
    public class ChestController : MonoBehaviour, IInteractable, IInventorySource
    {
        [Header("Animation")]
        public Animator chestAnim;

        [Header("Inventory")]
        [SerializeField] private ChestInventory _inventory;

        private bool _isOpen = false;

        private void Awake()
        {
            if (_inventory == null)
                _inventory = GetComponent<ChestInventory>();
        }

        // === IInteractable ===
        public InteractType GetInteractType() => InteractType.OpenTargetInventory;
        public InteractType GetInteractType2() => InteractType.None;
        public bool ShouldDetachAfterInteract() => false;

        public void Interact(InteractContext context)
        {
            if (!context.isTargetInventory) return;
            Open();
        }

        // === IInventorySource ===
        public ChestInventory GetInventory() => _inventory;
        public bool HasInventory() => _inventory != null;

        public void OnInventoryOpened()
        {
            // ПРАВКА (Пункт 11b-7): идемпотентность — иначе пара open/close в одном кадре
            // оставляет модель сундука открытой при закрытом UI.
            if (_isOpen) return;
            _isOpen = true;
            if (chestAnim != null) chestAnim.SetTrigger("open");
        }

        public void OnInventoryClosed()
        {
            if (!_isOpen) return;
            _isOpen = false;
            if (chestAnim != null) chestAnim.SetTrigger("close");
        }

        // === Управление через менеджер ===
        public void Open()
        {
            if (ChestUIManager.Instance == null)
            {
                Debug.LogError("[ChestController] ChestUIManager не найден!");
                return;
            }

            if (_inventory == null)
            {
                Debug.LogError($"[ChestController] _inventory == null на {gameObject.name}!");
                return;
            }

            ChestUIManager.Instance.Toggle(this);
        }

        public void Close()
        {
            // ПРАВКА (Пункт 11b-7): решение о закрытии принимает МЕНЕДЖЕР, а не локальный _isOpen.
            // _isOpen расходился с CurrentSource при реентерабельном Open→CloseAllPanels→Close,
            // после чего закрыть окно было нельзя ни с F, ни с кнопки.
            //удалить: if (_isOpen && ChestUIManager.Instance != null)
            //удалить: {
            //удалить:     ChestUIManager.Instance.Close();
            //удалить: }
            ChestUIManager.Instance?.Close();
        }

        private void OnDestroy()
        {
            // Если этот сундук был открыт — закрываем UI
            // ПРАВКА (Пункт 11b): CloseForDestroyedSource вместо Close().
            // Close() требует LocalPlayer != null и не закроет окно, если игрок
            // в этот момент мёртв/пересоздаётся. Источник умирает независимо от игрока.
            //удалить: if (ChestUIManager.Instance != null && ReferenceEquals(ChestUIManager.Instance.CurrentSource, this))
            //удалить: {
            //удалить:     ChestUIManager.Instance.Close();
            //удалить: }
            ChestUIManager.Instance?.CloseForDestroyedSource(this);
        }




    }
}