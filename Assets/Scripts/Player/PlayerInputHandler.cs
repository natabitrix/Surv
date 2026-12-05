// Assets/Scripts/Player/PlayerInputHandler.cs
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using Assets.Scripts.UI;
using System;
using System.Collections;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Core;

namespace Assets.Scripts.Player
{
    [RequireComponent(typeof(PlayerInput))]
    public class PlayerInputHandler : MonoBehaviour
    {
        [Header("Character Input Values")]
        public Vector2 move;
        public Vector2 look;
        public float mouseScrollDelta;
        public bool selfieCamera;
        public bool jump;
        public bool sprint;
        public bool leftShift;
        public bool crouch;
        public bool crawl;
        public bool interact;
        public bool targetInventory;
        public bool interactHold;
        public bool openInventory;
        public bool cancel;
        public bool turnLeft;
        public bool turnRight;
        public bool attack;
        public bool rightClick;
        public bool drop;
        public bool hideTool;

        private PlayerController _playerController;
        private PauseManager _pauseManager;
        private PanelsUIController _panelsUIController;

        [SerializeField] private InputActionReference _fireAction;
        [SerializeField] private InputActionReference _interactAction;
        [SerializeField] private InputActionReference _targetInventoryAction;
        [SerializeField] private float _fireRepeatDelay = 0.4f;
        [SerializeField] private float _fireRepeatInterval = 0.1f;
        [SerializeField] private float _holdingRepeatDelay = 0.4f;
        [SerializeField] private float _holdingRepeatInterval = 0.1f;


        // События для Interact/Fire
        public event Action OnInteractPressed;
        public event Action OnInteractTriggered;
        public event Action OnTargetInventoryPressed;
        public event Action OnInteractStopPressed;

        public event Action OnFireTriggered;
        public event Action OnFireEnded;

        private Coroutine _repeatFireCoroutine;
        private Coroutine _repeatInteractCoroutine;

        // СОБЫТИЕ ДЛЯ ХОТБАРА: передает индекс слота (0-9)
        public event Action<int> OnHotbarSlotPressed;

        private Coroutine[] _hotbarCoroutines; // Массив корутин для каждого слота (0-9)
        private InputAction[] _hotbarActions; // Массив ссылок на действия хотбара

        private bool _isPanelOpened;
        private bool _isPauseOpened;
        private bool _attackPressedThisFrame = false;

        /// <summary>
        /// ДОБАВЛЕНО (Шаг 3.7c): болванчик (не LocalPlayer) не должен реагировать на ввод.
        /// </summary>
        private bool IsLocalPlayer()
        {
            var pc = GetComponent<PlayerController>();
            return pc != null && pc == PlayerController.LocalPlayer;
        }

        private void Awake()
        {
            _hotbarCoroutines = new Coroutine[10];
            _hotbarActions = new InputAction[10];
        }

        private void Start()
        {
            
            _playerController = PlayerController.LocalPlayer;

            // Если LocalPlayer еще не назначен, значит это не наш игрок (или порядок Awake такой)
            if (_playerController == null)
            {
                // Для второго игрока это нормально, так как он отключен
                Debug.LogWarning($"[PlayerInputHandler] LocalPlayer is null in Awake for {gameObject.name}. Skipping initialization.", this);
                return;
            }

            // Инициализация ссылок на действия хотбара
            var playerInput = _playerController.GetComponent<PlayerInput>();
            if (playerInput != null)
            {
                for (int i = 0; i < 10; i++)
                {
                    // Ожидаем имена действий: Hotbar1, Hotbar2, ... Hotbar10
                    string actionName = $"Hotbar{i + 1}";
                    _hotbarActions[i] = playerInput.actions.FindAction(actionName);

                    if (_hotbarActions[i] == null)
                    {
                        Debug.LogWarning($"[PlayerInputHandler] Action '{actionName}' not found. Check your .inputactions file.");
                    }
                }
            }

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogError($"[PlayerInputHandler] PanelsUIController is NULL!", this);

            _pauseManager = PauseManager.Instance;
            if (_pauseManager == null)
                Debug.LogError($"[PlayerInputHandler] PauseManager is NULL!", this);
        }

        private void OnEnable()
        {
            if (_interactAction != null && _interactAction.action != null)
            {
                _interactAction.action.Enable();
                _interactAction.action.started += OnInteractStarted;
                _interactAction.action.canceled += OnInteractCanceled;
            }

            if (_targetInventoryAction != null && _targetInventoryAction.action != null)
            {
                _targetInventoryAction.action.Enable();
                _targetInventoryAction.action.started += OnTargetInventoryStarted;
                _targetInventoryAction.action.canceled += OnTargetInventoryCanceled;
            }

            if (_fireAction != null && _fireAction.action != null)
            {
                _fireAction.action.Enable();
                _fireAction.action.started += OnFireStarted;
                _fireAction.action.canceled += OnFireCanceled;
            }


            // Включаем действия хотбара
            if (_hotbarActions != null)
            {
                foreach (var action in _hotbarActions)
                {
                    if (action != null) action.Enable();
                }
            }
        }

        private void OnDisable()
        {
            // ПРАВКА (11c-7): Не отключаем Actions, если это не LocalPlayer.
            // Иначе смерть болванчика отключит ввод для всех игроков.
            if (!IsLocalPlayer()) return;

            _interactAction.action.Disable();
            _interactAction.action.started -= OnInteractStarted;
            _interactAction.action.canceled -= OnInteractCanceled;

            _targetInventoryAction.action.Disable();
            _targetInventoryAction.action.started -= OnTargetInventoryStarted;
            _targetInventoryAction.action.canceled -= OnTargetInventoryCanceled;

            _fireAction.action.Disable();
            _fireAction.action.started -= OnFireStarted;
            _fireAction.action.canceled -= OnFireCanceled;

            StopRepeatFire();
            StopRepeatInteract();
            StopAllHotbarRepeats();

            foreach (var action in _hotbarActions)
            {
                if (action != null) action.Disable();
            }

        }

        #region Interact & Fire Logic (Existing)

        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            if (!IsLocalPlayer()) return;

            // ПРАВКА (11c-6): Если игрок мертв — игнорируем ввод
            var survival = GetComponent<PlayerSurvivalSystem>();
            if (survival != null && !survival.IsAlive()) return;

            OnInteractPressed.Invoke();
            TriggerInteract();
            _repeatInteractCoroutine = StartCoroutine(RepeatInteract());

        }

        private void OnInteractCanceled(InputAction.CallbackContext context)
        {
            if (!IsLocalPlayer()) return;
            StopRepeatInteract();
            OnInteractStopPressed?.Invoke();
        }

        private void OnTargetInventoryStarted(InputAction.CallbackContext context)
        {
            if (!IsLocalPlayer()) return;

            // ПРАВКА (11c-6): Если игрок мертв — игнорируем ввод
            var survival = GetComponent<PlayerSurvivalSystem>();
            if (survival != null && !survival.IsAlive()) return;

            OnTargetInventoryPressed?.Invoke();
        }

        private void OnTargetInventoryCanceled(InputAction.CallbackContext context)
        {
        }


        private IEnumerator RepeatInteract()
        {
            yield return new WaitForSeconds(_holdingRepeatDelay);
            while (true)
            {
                bool shouldBlock = false;

                if (_panelsUIController != null && _panelsUIController.IsRadialMenuOpened())
                {
                    shouldBlock = true;
                }

                if (_pauseManager != null && _pauseManager.IsPauseOpened())
                {
                    shouldBlock = true;
                }

                if (!shouldBlock)
                {
                    TriggerInteract();
                }
                yield return new WaitForSeconds(_holdingRepeatInterval);
            }
        }

        private void TriggerInteract()
        {
            OnInteractTriggered?.Invoke();
        }

        private void StopRepeatInteract()
        {
            if (_repeatInteractCoroutine != null)
            {
                StopCoroutine(_repeatInteractCoroutine);
                _repeatInteractCoroutine = null;
            }
        }


        // === FIRE ===
        private void OnFireStarted(InputAction.CallbackContext context)
        {
            if (!IsLocalPlayer()) return;
            TriggerFire();
            _repeatFireCoroutine = StartCoroutine(RepeatFire());
        }

        private void OnFireCanceled(InputAction.CallbackContext context)
        {
            if (!IsLocalPlayer()) return;
            StopRepeatFire();
            OnFireEnded?.Invoke();
        }

        private IEnumerator RepeatFire()
        {
            yield return new WaitForSeconds(_fireRepeatDelay);
            while (true)
            {
                TriggerFire();
                yield return new WaitForSeconds(_fireRepeatInterval);
            }
        }

        private void TriggerFire()
        {
            OnFireTriggered?.Invoke();
        }

        private void StopRepeatFire()
        {
            if (_repeatFireCoroutine != null)
            {
                StopCoroutine(_repeatFireCoroutine);
                _repeatFireCoroutine = null;
            }
        }


        #endregion

        private void Update()
        {
            if (!IsLocalPlayer()) return;

            // ПРАВКА (11c-6): Если мертв — обнуляем ввод и выходим
            var survival = GetComponent<PlayerSurvivalSystem>();
            if (survival != null && !survival.IsAlive())
            {
                move = Vector2.zero;
                look = Vector2.zero;
                attack = false;
                return;
            }

            _isPanelOpened = _panelsUIController != null && _panelsUIController.IsPanelOpened();
            _isPauseOpened = _pauseManager != null && _pauseManager.IsPauseOpened();
            bool isDeathOpened = DeathScreenManager.Instance != null
                              && DeathScreenManager.Instance.IsDeathScreenOpened();

            bool isUIOpened = _isPanelOpened || _isPauseOpened || isDeathOpened;

            // --- Атака ---
            if (_attackPressedThisFrame)
            {
                attack = !isUIOpened && !IsPointerOverUI();
                _attackPressedThisFrame = false;
            }
            else
            {
                attack = false;
            }

            // --- Хотбар ---
            HandleHotbarInput();
        }

        private void HandleHotbarInput()
        {

            if (_isPauseOpened)
            {
                // ПРАВКА (11c-6): Если игрок мертв — игнорируем ввод
                var survival = GetComponent<PlayerSurvivalSystem>();
                if (survival != null && !survival.IsAlive()) return;

                StopAllHotbarRepeats();
                return;
            }

            for (int i = 0; i < 10; i++)
            {
                if (_hotbarActions[i] == null) continue;

                InputAction action = _hotbarActions[i];

                // 1. Если кнопка только что нажата (сработала один раз)
                if (action.triggered)
                {
                    FireHotbarEvent(i);

                    // Если корутина еще не запущена, запускаем её для обработки удержания
                    if (_hotbarCoroutines[i] == null)
                    {
                        _hotbarCoroutines[i] = StartCoroutine(RepeatHotbarUse(i));
                    }
                }
                // 2. Если кнопка отпущена, а корутина работает — останавливаем
                else if (!action.IsPressed() && _hotbarCoroutines[i] != null)
                {
                    StopCoroutine(_hotbarCoroutines[i]);
                    _hotbarCoroutines[i] = null;
                }
            }
        }

        private IEnumerator RepeatHotbarUse(int slotIndex)
        {
            // Ждем начальную задержку перед повтором
            yield return new WaitForSeconds(_holdingRepeatDelay);

            // Пока кнопка нажата, повторяем действие
            while (_hotbarActions[slotIndex].IsPressed())
            {
                FireHotbarEvent(slotIndex);
                yield return new WaitForSeconds(_holdingRepeatInterval);
            }

            _hotbarCoroutines[slotIndex] = null;
        }

        private void FireHotbarEvent(int slotIndex)
        {
            if (!IsLocalPlayer()) return;
            // Вызываем событие. Кто подписан (HotbarUI), тот и реагирует.
            OnHotbarSlotPressed?.Invoke(slotIndex);
        }

        private void StopAllHotbarRepeats()
        {
            for (int i = 0; i < 10; i++)
            {
                if (_hotbarCoroutines[i] != null)
                {
                    StopCoroutine(_hotbarCoroutines[i]);
                    _hotbarCoroutines[i] = null;
                }
            }
        }

        #region Input Callbacks (Standard)

        public void OnMove(InputValue value) => move = value.Get<Vector2>();
        public void OnLook(InputValue value) => look = value.Get<Vector2>();
        public void OnJump(InputValue value) => jump = value.isPressed;
        public void OnSprint(InputValue value) => sprint = value.isPressed;
        public void OnLeftShift(InputValue value) => leftShift = value.isPressed;
        public void OnCrouch(InputValue value) => crouch = value.isPressed;
        public void OnCrawl(InputValue value) => crawl = value.isPressed;
        public void OnSelfieCamera(InputValue value) => selfieCamera = !selfieCamera;
        public void OnAttack(InputValue value) => _attackPressedThisFrame = value.isPressed;
        public void OnRightClick(InputValue value) => rightClick = value.isPressed;
        public void OnMouseScroll(InputValue value) => mouseScrollDelta = value.Get<Vector2>().y;
        public void OnTurnLeft(InputValue value) => turnLeft = value.isPressed;
        public void OnTurnRight(InputValue value) => turnRight = value.isPressed;
        public void OnDrop(InputValue value) => drop = value.isPressed;
        public void OnOpenInventory(InputValue value) => openInventory = value.isPressed;
        public void OnHideTool(InputValue value) => hideTool = value.isPressed;
        public void OnCancel(InputValue value) => cancel = value.isPressed;

        #endregion

        public void ResetAttack() => attack = false;
        public void ResetCancel() => cancel = false;
        public void ResetOpenInventory() => openInventory = false;
        public void ResetInteract() => interact = false;
        public void ResetTargetInventory() => targetInventory = false;
        public void ResetJump() => jump = false;
        public void ResetCrouch() => crouch = false;
        public void ResetCrawl() => crawl = false;
        public void ResetDrop() => drop = false;
        public void ResetHideTool() => hideTool = false;

        public void LockCamera(bool isLock) => _playerController.LockCamera = isLock;

        public void SetCursorVisible(bool isCursorVisible)
        {
            Cursor.lockState = isCursorVisible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = isCursorVisible;
        }

        private bool IsPointerOverUI()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        public bool GetTurnLeft() => turnLeft;
        public bool GetTurnRight() => turnRight;


        /// <summary>
        /// Принудительно сбросить состояние «E зажата».
        /// Вызывать при клике по Action-кнопке радиального меню, чтобы
        /// «унаследованное» удержание не провалилось в UI.
        /// </summary>


        public void ForceResetInteract()
        {
            // Debug.Log("ForceResetInteract");
            StopRepeatInteract();
            IsForceReset = true; // Ставим флаг
            OnInteractStopPressed?.Invoke();
            IsForceReset = false; // Сразу снимаем (т.к. Invoke синхронный)
        }

        public bool IsForceReset { get; private set; } = false;
    }
}