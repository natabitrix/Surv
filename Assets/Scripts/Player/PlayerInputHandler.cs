// Assets/Scripts/Player/PlayerInputHandler.cs
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using Assets.Scripts.UI;
using System;
using System.Collections;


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

        private PlayerController _controller;
        private PlayerSurvivalSystem _survival;
        private PauseManager _pauseManager;
        private PanelsUIController _panelsUIController;

        // === Рантайм-действия из playerInput.actions (клон, свой у каждого игрока) ===
        // НЕ InputActionReference: тот указывает на общий ассет-исходник,
        // из-за чего подписки/Enable/Disable были бы глобальными на всех игроков.
        private InputAction _fireActionRuntime;
        private InputAction _interactActionRuntime;
        private InputAction _targetInventoryActionRuntime;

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
        private bool _isBound;      // ссылки назначены оркестратором
        private bool _isActive;     // локальный владелец: выполнение ввода разрешено

        /// <summary>True после Bind() — ссылки на системы своего игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — ввод обрабатывается (локальный владелец).</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта. Никаких обращений к LocalPlayer.
        /// Подписка на InputAction происходит в Bind() — она не зависит от того,
        /// локальный это игрок или нет (actions — клон, свой у каждого игрока).
        /// </summary>
        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _survival = GetComponent<PlayerSurvivalSystem>();

            _hotbarCoroutines = new Coroutine[10];
            _hotbarActions = new InputAction[10];

            if (_controller == null)
                Debug.LogError($"[PlayerInputHandler] PlayerController is missing on {gameObject.name}!", this);
            if (_survival == null)
                Debug.LogError($"[PlayerInputHandler] PlayerSurvivalSystem is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем и подписка на InputAction.
        /// Подписка НЕ зависит от того, локальный это игрок: actions — клон,
        /// свой у каждого игрока. Выполнение callback'ов блокируется флагом _isActive.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerController controller, PlayerSurvivalSystem survival)
        {
            _controller = controller != null ? controller : _controller;
            _survival = survival != null ? survival : _survival;

            InitializeActions();
            SubscribeInput();

            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает обработку ввода локальному игроку.
        /// Резолвит UI-менеджеры (к этому моменту они уже созданы). Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound)
            {
                Debug.LogError("[PlayerInputHandler] Activate вызван до Bind()!", this);
                return;
            }

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogWarning("[PlayerInputHandler] PanelsUIController.Instance == null на момент Activate.", this);

            _pauseManager = PauseManager.Instance;
            if (_pauseManager == null)
                Debug.LogWarning("[PlayerInputHandler] PauseManager.Instance == null на момент Activate.", this);

            _isActive = true;
        }

        /// <summary>
        /// Запрещает обработку ввода. Callback'и продолжают вызываться,
        /// но сразу выходят по guard'у _isActive. Вызывается для болванчика,
        /// при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            ResetAllInputs();
        }


        /// <summary>
        /// Основной Update: фильтр ввода (UI/пауза/смерть), атака и хотбар.
        /// Работает только у активного локального игрока.
        /// </summary>
        private void Update()
        {
            if (!_isActive) return;

            // Мёртвый игрок: обнуляем ввод и выходим
            if (_survival != null && !_survival.IsAlive())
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

        /// <summary>
        /// Инициализирует ссылки на InputAction из клона playerInput.actions.
        /// Вызывается в Bind() — к этому моменту PlayerInput уже создан.
        /// </summary>
        private void InitializeActions()
        {
            var playerInput = _controller != null ? _controller.GetComponent<PlayerInput>() : null;
            if (playerInput == null || playerInput.actions == null)
            {
                Debug.LogError($"[PlayerInputHandler] PlayerInput/actions is NULL on {gameObject.name}.", this);
                return;
            }

            _fireActionRuntime = playerInput.actions.FindAction("Attack");
            _interactActionRuntime = playerInput.actions.FindAction("Interact");
            _targetInventoryActionRuntime = playerInput.actions.FindAction("TargetInventory");

            if (_fireActionRuntime == null)
                Debug.LogWarning("[PlayerInputHandler] Action 'Attack' not found.", this);
            if (_interactActionRuntime == null)
                Debug.LogWarning("[PlayerInputHandler] Action 'Interact' not found.", this);
            if (_targetInventoryActionRuntime == null)
                Debug.LogWarning("[PlayerInputHandler] Action 'TargetInventory' not found.", this);

            for (int i = 0; i < 10; i++)
            {
                string actionName = $"Hotbar{i + 1}";
                _hotbarActions[i] = playerInput.actions.FindAction(actionName);

                if (_hotbarActions[i] == null)
                    Debug.LogWarning($"[PlayerInputHandler] Action '{actionName}' not found.", this);
            }
        }

        /// <summary>
        /// Сбрасывает все поля ввода в дефолтные значения.
        /// Вызывается при деактивации, чтобы остаточные значения не повлияли
        /// на следующий цикл активации.
        /// </summary>
        private void ResetAllInputs()
        {
            move = Vector2.zero;
            look = Vector2.zero;
            mouseScrollDelta = 0f;
            selfieCamera = false;
            jump = false;
            sprint = false;
            leftShift = false;
            crouch = false;
            crawl = false;
            interact = false;
            targetInventory = false;
            interactHold = false;
            openInventory = false;
            cancel = false;
            turnLeft = false;
            turnRight = false;
            attack = false;
            rightClick = false;
            drop = false;
            hideTool = false;
            _attackPressedThisFrame = false;

            StopRepeatFire();
            StopRepeatInteract();
            StopAllHotbarRepeats();
        }

        /// <summary>
        /// Подписка на рантайм-действия клона playerInput.actions.
        /// Enable/Disable НЕ трогаем — этим управляет PlayerInput при спавне/деспавне.
        /// </summary>
        private void SubscribeInput()
        {
            if (_interactActionRuntime != null)
            {
                _interactActionRuntime.started += OnInteractStarted;
                _interactActionRuntime.canceled += OnInteractCanceled;
            }

            if (_targetInventoryActionRuntime != null)
            {
                _targetInventoryActionRuntime.started += OnTargetInventoryStarted;
                _targetInventoryActionRuntime.canceled += OnTargetInventoryCanceled;
            }

            if (_fireActionRuntime != null)
            {
                _fireActionRuntime.started += OnFireStarted;
                _fireActionRuntime.canceled += OnFireCanceled;
            }
        }

        /// <summary>
        /// Безусловная отписка от рантайм-действий.
        /// Вызывается из OnDestroy (вызывается всегда, даже если OnDisable пропущен).
        /// Раньше отписка была в OnDisable с ранним return по IsLocalPlayer() —
        /// из-за этого уничтоженный объект оставался подписанным на InputAction
        /// и получал MissingReferenceException.
        /// </summary>
        private void UnsubscribeInput()
        {
            if (_interactActionRuntime != null)
            {
                _interactActionRuntime.started -= OnInteractStarted;
                _interactActionRuntime.canceled -= OnInteractCanceled;
            }

            if (_targetInventoryActionRuntime != null)
            {
                _targetInventoryActionRuntime.started -= OnTargetInventoryStarted;
                _targetInventoryActionRuntime.canceled -= OnTargetInventoryCanceled;
            }

            if (_fireActionRuntime != null)
            {
                _fireActionRuntime.started -= OnFireStarted;
                _fireActionRuntime.canceled -= OnFireCanceled;
            }

            StopRepeatFire();
            StopRepeatInteract();
            StopAllHotbarRepeats();
        }

        private void OnDestroy()
        {
            UnsubscribeInput();
        }

        #region Interact & Fire Logic (Existing)

        /// <summary>
        /// Старт взаимодействия (E). Игнорируется для не-LocalPlayer и мёртвого игрока.
        /// </summary>
        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            if (!_isActive) return;

            if (_survival != null && !_survival.IsAlive()) return;

            OnInteractPressed.Invoke();
            TriggerInteract();
            _repeatInteractCoroutine = StartCoroutine(RepeatInteract());
        }

        /// <summary>
        /// Конец взаимодействия (E отпущена).
        /// </summary>
        private void OnInteractCanceled(InputAction.CallbackContext context)
        {
            if (!_isActive) return;
            StopRepeatInteract();
            OnInteractStopPressed?.Invoke();
        }

        /// <summary>
        /// Старт взаимодействия с инвентарём цели (F). Игнорируется для не-LocalPlayer и мёртвого игрока.
        /// </summary>
        private void OnTargetInventoryStarted(InputAction.CallbackContext context)
        {
            if (!_isActive) return;

            if (_survival != null && !_survival.IsAlive()) return;

            OnTargetInventoryPressed?.Invoke();
        }

        private void OnTargetInventoryCanceled(InputAction.CallbackContext context)
        {
        }

        /// <summary>
        /// Повтор взаимодействия при удержании E (с задержкой и интервалом).
        /// Блокируется, если открыто радиальное меню или пауза.
        /// </summary>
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

        /// <summary>
        /// Старт стрельбы/атаки (ЛКМ). Запускает повтор при удержании.
        /// </summary>
        private void OnFireStarted(InputAction.CallbackContext context)
        {
            if (!_isActive) return;
            TriggerFire();
            _repeatFireCoroutine = StartCoroutine(RepeatFire());
        }

        /// <summary>
        /// Конец стрельбы/атаки (ЛКМ отпущена).
        /// </summary>
        private void OnFireCanceled(InputAction.CallbackContext context)
        {
            if (!_isActive) return;
            StopRepeatFire();
            OnFireEnded?.Invoke();
        }

        /// <summary>
        /// Повтор стрельбы при удержании ЛКМ.
        /// </summary>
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


        /// <summary>
        /// Обработка нажатий/удержания хотбара (1-0). Блокируется при паузе,
        /// останавливает повторные корутины. Игнорируется для мёртвого игрока.
        /// </summary>
        private void HandleHotbarInput()
        {
            if (_isPauseOpened)
            {
                if (_survival != null && !_survival.IsAlive()) return;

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

        /// <summary>
        /// Повтор использования слота хотбара при удержании клавиши.
        /// </summary>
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

        /// <summary>
        /// Вызывает событие нажатия слота хотбара (подписан HotbarUI).
        /// </summary>
        private void FireHotbarEvent(int slotIndex)
        {
            if (!_isActive) return;
            // Вызываем событие. Кто подписан (HotbarUI), тот и реагирует.
            OnHotbarSlotPressed?.Invoke(slotIndex);
        }

        private void StopAllHotbarRepeats()
        {
            if (_hotbarCoroutines == null) return;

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

        public void LockCamera(bool isLock)
        {
            if (_controller != null) _controller.LockCamera = isLock;
        }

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