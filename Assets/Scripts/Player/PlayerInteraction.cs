// Assets/Scripts/Player/PlayerInteraction.cs
using System.Text;
using System.Collections.Generic;
using Assets.Scripts.Core;
using Assets.Scripts.Interactables;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Player;
using Assets.Scripts.Player.Data;
using Assets.Scripts.UI;
using TMPro;
using UnityEngine;
using Assets.Scripts.Utils;
using Unity.VisualScripting;
using Assets.Scripts.Creatures;
using Assets.Scripts.Audio;
using Assets.Scripts.Corpses;
using Assets.Scripts.UI.Notifications;
using Assets.Scripts.Structures;
using Assets.Scripts.Creatures.Components;

namespace Assets.Scripts.Player
{
    public class PlayerInteraction : MonoBehaviour
    {

        [SerializeField] private GameObject _interactionUI;
        [SerializeField] private TextMeshProUGUI _interactionText;

        [Header("References")]
        private PlayerInputHandler _input;
        private PlayerController _playerController;
        private PlayerEquipment _equipment;
        private PlayerProgress _progress;
        private PanelsUIController _panelsUIController;

        private bool _isBound;      // ссылки на системы игрока назначены оркестратором
        private bool _isActive;     // Update/ввод разрешены (только локальный владелец)
        private bool _subscribed;   // подписки на события ввода оформлены

        /// <summary>True после Bind() — ссылки на системы игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — компонент обрабатывает ввод и лучи.</summary>
        public bool IsActive => _isActive;

        [Header("Raycast Settings")]
        [SerializeField] private LayerMask _interactableLayers;
        [SerializeField] private float _playerInteractionRadius = 1f;

        [Header("Contact Settings")]
        [SerializeField] private LayerMask _harvestableLayers;

        [Header("Hold Settings")]
        [SerializeField] private float _holdThreshold = 0.5f;
        [SerializeField] private float _radialMenuMaxDistance = 5f;

        [Header("Combat")]
        [SerializeField] private LayerMask _damageLayers;
        [SerializeField] private float _equippedItemContactRadius = 2f;

        [Header("Audio")]
        public AudioClip SwingAudioClip;
        [Range(0, 1)] public float SwingAudioVolume = 0.5f;
        public AudioClip TakeDamageAudioClip;
        [Range(0, 1)] public float TakeDamageAudioVolume = 0.5f;
        public AudioClip DeathAudioClip;
        [Range(0, 1)] public float DeathAudioVolume = 0.5f;

        // === Цели ===
        private List<IInteractable> _allTargets = new List<IInteractable>();
        private GameObject _targetGO;
        private Vector3 _targetHitPosition;
        private Vector3 _targetHitNormal;
        private Collider _targetHitCollider;
        public Collider GetTargetHitCollider() => _targetHitCollider;
        public Vector3 GetTargetHitPosition() => _targetHitPosition;
        public Vector3 GetTargetHitNormal() => _targetHitNormal;

        // === Логика удержания ===
        private bool _isInteractHeld = false;
        private float _interactionHoldTimer = 0f;
        private bool _radialMenuOpenedThisHold = false;

        private Animator _playerAnimator;
        private Transform _playerHead;
        private int _animIDPickup;
        private int _animIDOpenInventory;
        private bool _hasAnimator;
        private IInteractable _pendingInteractionTarget;
        private Creature _hitCreature;
        private Corpse _currentlyDraggingCorpse;
        private PauseManager _pauseManager;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к PlayerController.LocalPlayer: на хосте живут болванчики
        /// клиентов, и через LocalPlayer они получили бы голову и UI хоста.
        /// Логика запуска — в Bind()/Activate(), которые дёргает PlayerInitializer.
        /// </summary>
        private void Awake()
        {
            _input = GetComponent<PlayerInputHandler>();
            _playerController = GetComponent<PlayerController>();
            _equipment = GetComponent<PlayerEquipment>();
            _progress = GetComponent<PlayerProgress>();

            if (_input == null)
                Debug.LogError($"[PlayerInteraction] PlayerInputHandler is missing on {gameObject.name}!", this);
            if (_playerController == null)
                Debug.LogError($"[PlayerInteraction] PlayerController is missing on {gameObject.name}!", this);

            _playerAnimator = _playerController != null ? _playerController.PlayerAnimator : null;
            _playerHead = _playerController != null ? _playerController.Head : null;
            _hasAnimator = _playerAnimator != null;
            _animIDPickup = Animator.StringToHash("Pickup");
            _animIDOpenInventory = Animator.StringToHash("OpenInventory");

            if (_interactionUI != null)
                _interactionUI.SetActive(false);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем игрока. Только сохранение ссылок,
        /// без побочных эффектов. Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerController controller, PlayerProgress progress, PlayerEquipment equipment)
        {
            _playerController = controller != null ? controller : _playerController;
            _progress = progress != null ? progress : _progress;
            _equipment = equipment != null ? equipment : _equipment;

            if (_playerController != null)
            {
                _playerAnimator = _playerController.PlayerAnimator;
                _playerHead = _playerController.Head;
                _hasAnimator = _playerAnimator != null;
            }

            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: включает взаимодействие локального игрока.
        /// Резолвит сценовые UI-менеджеры (к этому моменту они уже созданы),
        /// оформляет подписки на ввод. Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _playerController == null)
            {
                Debug.LogError("[PlayerInteraction] Activate вызван до Bind()!", this);
                return;
            }

            _pauseManager = PauseManager.Instance;
            if (_pauseManager == null)
                Debug.LogWarning("[PlayerInteraction] PauseManager.Instance == null на момент Activate.", this);

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogError("[PlayerInteraction] PanelsUIController.Instance == null!", this);

            SubscribeInput();
            _isActive = true;
        }

        /// <summary>
        /// Выключает взаимодействие: снимает подписки, сбрасывает цели и прячет подсказку.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            UnsubscribeInput();

            _isActive = false;
            _isInteractHeld = false;
            _interactionHoldTimer = 0f;
            _radialMenuOpenedThisHold = false;
            _pendingInteractionTarget = null;
            _hitCreature = null;
            ClearTriggerTarget();

            if (_interactionUI != null)
                _interactionUI.SetActive(false);
        }

        /// <summary>
        /// Оформляет подписки на события ввода. Безопасно вызывать повторно.
        /// </summary>
        private void SubscribeInput()
        {
            if (_subscribed || _input == null) return;

            _input.OnInteractPressed += HandleInteractStarted;
            _input.OnInteractTriggered += HandleInteractHeld;
            _input.OnInteractStopPressed += HandleInteractEnded;
            _input.OnTargetInventoryPressed += HandleTargetInventory;
            _subscribed = true;
        }

        /// <summary>
        /// Снимает подписки на события ввода. Безопасно вызывать повторно.
        /// </summary>
        private void UnsubscribeInput()
        {
            if (!_subscribed || _input == null)
            {
                _subscribed = false;
                return;
            }

            _input.OnInteractPressed -= HandleInteractStarted;
            _input.OnInteractTriggered -= HandleInteractHeld;
            _input.OnInteractStopPressed -= HandleInteractEnded;
            _input.OnTargetInventoryPressed -= HandleTargetInventory;
            _subscribed = false;
        }

        /// <summary>
        /// Подписки оформляются только в Activate(). Здесь лишь восстанавливаем их,
        /// если компонент был выключен и включён обратно уже активным игроком.
        /// </summary>
        private void OnEnable()
        {
            if (_isActive) SubscribeInput();
        }

        /// <summary>
        /// Снятие подписок и сброс состояния при выключении компонента (смерть/деспавн).
        /// </summary>
        private void OnDisable()
        {
            UnsubscribeInput();
            HandleMenuClosed();

            _isInteractHeld = false;
            _interactionHoldTimer = 0f;
            _radialMenuOpenedThisHold = false;

            if (_interactionUI != null)
                _interactionUI.SetActive(false);
        }

        /// <summary>
        /// Финальная уборка. Ссылки берём из кэша Awake — соседние компоненты
        /// во время OnDestroy могут быть уже уничтожены.
        /// </summary>
        private void OnDestroy()
        {
            UnsubscribeInput();
            _isActive = false;
            _isBound = false;
        }

        /// <summary>
        /// Лучи поиска целей, подсказки и удержание E.
        /// Работает только у активного локального игрока.
        /// </summary>
        private void Update()
        {
            if (!_isActive) return;
            bool isPauseOpened = _pauseManager != null && _pauseManager.IsPauseOpened();
            bool isPanelOpened = _panelsUIController != null && _panelsUIController.IsPanelOpened();

            if (isPanelOpened || isPauseOpened)
            {
                if (_interactionUI != null && _interactionUI.activeSelf)
                    _interactionUI.SetActive(false);
            }

            if (!isPanelOpened && !isPauseOpened)
            {
                PerformInteractionRaycast();
                UpdateInteractionUI();
                HandleHoldLogic();
                CheckCorpsePhysicsState();
            }

            CheckRadialMenuTargetDistance();
            CheckInventoryTargetDistance();

        }

        private void CheckRadialMenuTargetDistance()
        {
            if (_panelsUIController == null || !_panelsUIController.IsRadialMenuOpened()) return;

            var target = _panelsUIController.RadialMenuCurrentTargetGO;

            if (target == null)
            {
                HandleMenuClosed();
                return;
            }

            float dist = Vector3.Distance(transform.position, target.transform.position);
            if (dist > _radialMenuMaxDistance)
                HandleMenuClosed();
        }

        private void CheckInventoryTargetDistance()
        {
            if (_panelsUIController == null || !_panelsUIController.IsInventoryOpened()) return;

            var source = ChestUIManager.Instance?.CurrentSource;
            if (source == null) return;

            if (source is MonoBehaviour mb)
            {
                float dist = Vector3.Distance(transform.position, mb.transform.position);
                if (dist > _radialMenuMaxDistance)   // или отдельный порог
                {
                    // ПРАВКА (Пункт 11b-7): было CloseAllPanels — не уведомляло менеджер
                    ChestUIManager.Instance?.Close();
                }
            }
        }

        private void HandleHoldLogic()
        {
            if (_isInteractHeld)
            {
                _interactionHoldTimer += Time.deltaTime;

                if (_interactionHoldTimer >= _holdThreshold && !_radialMenuOpenedThisHold)
                {
                    OpenRadialMenuIfAvailable();
                    _radialMenuOpenedThisHold = true;
                }
            }


        }


        private void HandleMenuOpened(GameObject targetGO)
        {
            if (_panelsUIController != null)
            {
                _panelsUIController.OpenRadialMenu(targetGO);

            }
        }

        private void HandleMenuClosed()
        {
            if (_panelsUIController != null)
            {
                _panelsUIController.CloseRadialMenu();
            }
        }

        // Зажимаем E
        private void HandleInteractStarted()
        {
            if (!_isActive) return;

            // Мёртв/выключен — ввод игнорируем (проверяем СВОЙ контроллер).
            if (_playerController == null || !_playerController.enabled) return;

            // В инвентаре мир не трогаем
            if (_panelsUIController != null && _panelsUIController.IsPanelOpened())
                return;

            if (_playerController != null && _playerController.IsMounted)
                return;   // <-- верхом E не начинает удержание

            _isInteractHeld = true;
            _interactionHoldTimer = 0f;
            _radialMenuOpenedThisHold = false;

        }

        /// <summary>
        /// Кадровое событие удержания E. Логика удержания считается в HandleHoldLogic(),
        /// обработчик оставлен для совместимости с PlayerInputHandler.
        /// </summary>
        private void HandleInteractHeld() { }

        // Отпускаем E
        private void HandleInteractEnded()
        {
            if (!_isActive) return;

            _isInteractHeld = false;

            // Если это был принудительный сброс (клик по меню) — игнорируем
            if (_input != null && _input.IsForceReset) return;

            if (_radialMenuOpenedThisHold)
            {
                _radialMenuOpenedThisHold = false;
                HandleMenuClosed();
                return;
            }

            // в инвентаре мир не трогаем
            if (_panelsUIController != null && _panelsUIController.IsInventoryOpened())
                return;

            // 1. Тащим труп — отпускаем (без цели)
            if (_currentlyDraggingCorpse != null)
            {
                _currentlyDraggingCorpse.StopDragging();
                HandleMenuClosed();
                _interactionHoldTimer = 0f;
                _radialMenuOpenedThisHold = false;
                return;
            }

            // 2. Верхом — спешиваемся (без цели)
            if (_playerController != null && _playerController.IsMounted)
            {
                var mount = _playerController.RidingController?.CurrentMount;
                if (mount != null) mount.ForceDismount();
                HandleMenuClosed();
                _interactionHoldTimer = 0f;
                _radialMenuOpenedThisHold = false;
                // _input?.ForceResetInteract();
                return;
            }

            // 3. Не верхом — ищем цель для оседлания/взаимодействия
            if (!_radialMenuOpenedThisHold)
            {
                // Сначала проверяем, не ездовое ли существо под прицелом
                foreach (var target in _allTargets)
                {
                    if (target is CreatureInteractable interactable
                        && interactable.Creature != null
                        && interactable.Creature.Data != null
                        && interactable.Creature.Data.canBeRidden
                        && interactable.Creature.tamed
                        && interactable.Creature.Riding != null
                        && !interactable.Creature.Riding.IsRidden
                        )
                    {
                        // interactable.Creature.Riding.Mount(_playerController);
                        interactable.Creature.Riding.RequestMount(_playerController);

                        HandleMenuClosed();
                        _interactionHoldTimer = 0f;
                        _radialMenuOpenedThisHold = false;
                        return;
                    }
                }

                // Обычная логика анимации: играем Pickup, если есть цель для E
                var primary = PickPrimaryInteractTarget();
                if (primary != null)
                {
                    InteractType type = primary.GetInteractType();
                    InteractType type2 = primary.GetInteractType2();

                    if ((type != InteractType.RadialMenu && type != InteractType.OpenTargetInventory) || type2 == InteractType.Interact)
                    {
                        _playerAnimator.SetTrigger(_animIDPickup);
                        return;
                    }
                }
            }

            HandleMenuClosed();
            _interactionHoldTimer = 0f;
            _radialMenuOpenedThisHold = false;
        }

        private void HandleTargetInventory()
        {
            PruneDeadTargets();

            if (!_isActive) return;

            if (_panelsUIController != null && _panelsUIController.IsInventoryOpened())
            {
                _panelsUIController.CloseAllPanels();
                return;
            }

            // Верхом — F открывает инвентарь оседланного существа без анимации
            if (_playerController != null && _playerController.IsMounted)
            {
                var mount = _playerController.RidingController?.CurrentMount;
                if (mount == null) return;

                var creatureInteractable = mount.GetComponent<CreatureInteractable>();
                if (creatureInteractable != null)
                    OnOpenInventoryFinished(creatureInteractable);
                return;
            }

            // Обычный путь — поиск цели, анимация
            foreach (var target in _allTargets)
            {
                if (target is MonoBehaviour mb && !mb.enabled) continue;

                InteractType type = target.GetInteractType();
                InteractType type2 = target.GetInteractType2();

                if (type == InteractType.OpenTargetInventory || type2 == InteractType.OpenTargetInventory)
                {
                    _pendingInteractionTarget = target;
                    if (_hasAnimator)
                        _playerAnimator.SetTrigger(_animIDOpenInventory);
                    else
                        Invoke(nameof(OnOpenInventoryFinishedNoArg), 0.5f);
                    return;
                }
            }
        }

        public void OnOpenInventoryFinishedNoArg()
        {
            if (_pendingInteractionTarget != null)
            {
                OnOpenInventoryFinished(_pendingInteractionTarget);
                _pendingInteractionTarget = null;
            }
        }

        public void OnInteractFinished(IInteractable specificTarget = null)
        {
            
            if (!_isActive) return;

            // IInteractable target = specificTarget ?? (_allTargets.Count > 0 ? _allTargets[0] : null);
            IInteractable target = specificTarget ?? PickPrimaryInteractTarget();

            if (IsDeadTarget(target)) return;

            if (target == null)
            {
                // Debug.Log("[OnInteractFinished] target == null");
                return;
            }

            // Debug.Log($"[OnInteractFinished] target={target.GetType().Name}, " +
            //           $"mb.enabled={(target is MonoBehaviour m ? m.enabled : true)}, " +
            //           $"allTargets=[{string.Join(", ", _allTargets.ConvertAll(t => t.GetType().Name))}]");

            var context = new InteractContext
            {
                Tool = AttackAnimationType.Fists,
                IsAttack = false,
                isTargetInventory = false,
                PlayerInteraction = this
            };

            target.Interact(context);

            if (target.ShouldDetachAfterInteract())
                ClearTriggerTarget();
        }

        /// <summary>
        /// Выбирает цель для E (Interact) с приоритетом:
        /// Corpse (тащить) > прочие IInteractable, кроме RadialMenu/CreatureInteractable.
        /// На трупе существа CreatureInteractable остаётся enabled и иначе перехватывает E.
        /// </summary>
        private IInteractable PickPrimaryInteractTarget()
        {
            PruneDeadTargets();

            if (_allTargets.Count == 0) return null;

            // 1. Труп — всегда приоритет для E (тащить/отпустить).
            foreach (var t in _allTargets)
            {
                if (t is Corpse c && c.enabled)
                    return c;
            }

            // 2. Пропускаем RadialMenu (только для долгого E) и CreatureInteractable
            //    (он про живое существо — на трупе не должен ловить E).
            foreach (var t in _allTargets)
            {
                if (t is RadialMenu) continue;
                if (t is CreatureInteractable) continue;
                if (t is MonoBehaviour mb && !mb.enabled) continue;
                return t;
            }

            // 3. Fallback — первый валидный.
            foreach (var t in _allTargets)
            {
                if (t is MonoBehaviour mb && !mb.enabled) continue;
                return t;
            }
            return null;
        }

        public void OnInteractFinishedAnimationEvent()
        {
            OnInteractFinished();
        }

        public void OnOpenInventoryFinished(IInteractable specificTarget = null)
        {

            // Debug.Log($"[OnOpenInventoryFinished] isActive={_isActive}, target={specificTarget}, pending={_pendingInteractionTarget}, allTargets={_allTargets.Count}");
            // Только активный локальный игрок (не болванчик). Иначе AnimationEvent
            // от NetworkAnimator на сервере (болванчик клиента) откроет UI хоста.
            if (!_isActive) return;

            IInteractable target = specificTarget ?? _pendingInteractionTarget;
            if (IsDeadTarget(target)) return;
            _pendingInteractionTarget = null;

            if (target == null && _allTargets.Count > 0)
            {
                foreach (var t in _allTargets)
                {
                    if (t is MonoBehaviour mb && !mb.enabled) continue;

                    if (t.GetInteractType() == InteractType.OpenTargetInventory ||
                        t.GetInteractType2() == InteractType.OpenTargetInventory)
                    {
                        target = t;
                        // Debug.Log($"GetInteractType(): {t.GetInteractType()}");
                        break;
                    }
                }
            }

            if (target == null)
            {
                // Debug.LogWarning("[OnOpenInventoryFinished] target == null — пропускаем");
                return;
            }

            // ВЕТКА ЗАКРЫТИЯ
            // ПРАВКА (Пункт 11b-7): одна точка закрытия. Раньше тут были
            // CloseAllPanels + ручные chest.Close()/corpse.CloseInventory(),
            // и для CreatureInteractable ветки не было вовсе -> CurrentSource залипал.
            if (_panelsUIController != null && _panelsUIController.IsInventoryOpened())
            {
                ChestUIManager.Instance?.Close();
                return;
            }
            // ВЕТКА ОТКРЫТИЯ
            var context = new InteractContext
            {
                Tool = AttackAnimationType.Fists,
                IsAttack = false,
                isTargetInventory = true,
                PlayerInteraction = this
            };

            target.Interact(context);

        }

        public void OnOpenInventoryFinisheddAnimationEvent()
        {
            OnOpenInventoryFinished();
        }

        private void OpenRadialMenuIfAvailable()
        {
             PruneDeadTargets();

            if (_panelsUIController != null && _panelsUIController.IsPanelOpened())
                return;

            foreach (var target in _allTargets)
            {
                if (target.GetInteractType() == InteractType.RadialMenu)
                {
                    HandleMenuOpened(_targetGO);
                    return;
                }
            }

        }

        private void PerformInteractionRaycast()
        {
            _allTargets.Clear();
            _targetGO = null;
            _hitCreature = null;

            if (_playerHead == null) return;

            Vector3 headPos = _playerHead.position;
            Vector3 headDir = _playerHead.forward;
            float dist = _playerInteractionRadius;

            if (Physics.Raycast(
                    headPos,
                    headDir,
                    out RaycastHit hit,
                    dist,
                    _interactableLayers,
                    QueryTriggerInteraction.Collide))
            {
                _targetHitCollider = hit.collider;
                if (TryProcessHit(hit.collider.gameObject, hit.point))
                    return;
            }

            const float sphereRadius = 0.35f;
            if (Physics.SphereCast(
                    headPos,
                    sphereRadius,
                    headDir,
                    out RaycastHit sphereHit,
                    dist,
                    _interactableLayers,
                    QueryTriggerInteraction.Collide))
            {
                _targetHitCollider = sphereHit.collider;
                if (TryProcessHit(sphereHit.collider.gameObject, sphereHit.point))
                    return;
            }
        }

        private bool TryProcessHit(GameObject hitObject, Vector3 hitPoint)
        {
            if (hitObject == null) return false;

            GameObject candidateRoot = FindInteractableRoot(hitObject);   // <-- вместо ручного цикла
            if (candidateRoot == null) return false;

            Collider col = hitObject.GetComponent<Collider>();
            Vector3 targetPoint = (col != null) ? col.ClosestPoint(_playerHead.position) : candidateRoot.transform.position;
            float distToTarget = Vector3.Distance(_playerHead.position, targetPoint);

            if (distToTarget > _playerInteractionRadius + 0.2f)
                return false;

            _targetHitPosition = hitPoint;
            _targetHitNormal = _playerHead.forward;

            ProcessHitObject(candidateRoot);

            return _allTargets.Count > 0;
        }

        private void FindInteractablesOnObject(GameObject obj)
        {
            var interactables = obj.GetComponents<IInteractable>();
            foreach (var interactable in interactables)
            {
                if (!_allTargets.Contains(interactable))
                    _allTargets.Add(interactable);
            }
        }

        private GameObject FindInteractableRoot(GameObject hit)
        {
            if (hit == null) return null;

            Transform current = hit.transform;
            for (int i = 0; i < 10 && current != null; i++)
            {
                if (current.TryGetComponent<Corpse>(out var corpse) && corpse.enabled)
                    return current.gameObject;

                if (current.TryGetComponent<Creature>(out var living) && living.IsAlive())
                    return current.gameObject;

                var interactable = current.GetComponent<IInteractable>();
                if (interactable != null
                    && !(interactable is Corpse)
                    && !(interactable is Creature))
                    return current.gameObject;

                current = current.parent;
            }
            return null;
        }

        private void UpdateInteractionUI()
        {
            PruneDeadTargets();

            if (_currentlyDraggingCorpse != null || (_playerController != null && _playerController.IsMounted))
            {
                if (_interactionUI != null) _interactionUI.SetActive(false);
                return;
            }

            StringBuilder sb = new StringBuilder();
            bool isMenuAlreadyOpen = _panelsUIController?.IsRadialMenuOpened() == true;
            foreach (var target in _allTargets)
            {
                InteractType type = target.GetInteractType();
                InteractType type2 = target.GetInteractType2();

                bool isActive = true;
                if (target is MonoBehaviour mb)
                {
                    isActive = mb.enabled && mb.gameObject.activeInHierarchy;
                }

                if (!isActive)
                {
                    continue;
                }

                if (type != InteractType.RadialMenu)
                {
                    string actionText = GetActionText(type, _targetGO);
                    // Debug.Log($"[UI] Цель: {target.GetType().Name}, Тип: {type}, Текст: '{actionText}'");

                    if (!string.IsNullOrEmpty(actionText))
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(actionText);
                    }
                }

                if (type2 != InteractType.None && type2 != InteractType.RadialMenu)
                {
                    string actionText2 = GetActionText(type2, _targetGO);
                    if (!string.IsNullOrEmpty(actionText2))
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(actionText2);
                    }
                }

                if (type == InteractType.RadialMenu && !isMenuAlreadyOpen)
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append("Удерживайте [E] для меню");
                }
            }

            if (_interactionUI != null)
            {
                _interactionText.text = sb.ToString();

                // ПРАВКА (Network-Ready): Явное управление активностью UI
                bool hasContent = sb.Length > 0;

                // Если контент есть, а UI выключен — включаем принудительно
                if (hasContent && !_interactionUI.activeSelf)
                {
                    _interactionUI.SetActive(true);
                }
                // Если контента нет, а UI включен — выключаем
                else if (!hasContent && _interactionUI.activeSelf)
                {
                    _interactionUI.SetActive(false);
                }
            }
        }

        private void ProcessHitObject(GameObject hitObject)
        {
            if (hitObject == null) return;

            var corpse = hitObject.GetComponent<Corpse>();
            bool hasCorpse = corpse != null && corpse.enabled;

            var interactables = hitObject.GetComponents<IInteractable>();
            foreach (var interactable in interactables)
            {
                if (interactable is MonoBehaviour mb && !mb.enabled)
                    continue;

                // if (hasCorpse && interactable is Creature) continue;
                if (hasCorpse && (interactable is Creature || interactable is CreatureInteractable)) continue;
                if (!_allTargets.Contains(interactable)) _allTargets.Add(interactable);
            }

            if (!hasCorpse && _allTargets.Count == 0)
            {
                var childInteractables = hitObject.GetComponentsInChildren<IInteractable>();
                foreach (var child in childInteractables)
                {
                    var childCorpse = child as Corpse;
                    var childBLE = child as Creature;

                    if (childCorpse != null || childBLE == null)
                    {
                        if (!_allTargets.Contains(child))
                            _allTargets.Add(child);
                    }
                }
            }

            if (_allTargets.Count > 0 && _targetGO == null)
            {
                _targetGO = hitObject;
            }

            if (_hitCreature == null)
            {
                if (!hasCorpse)
                {
                    _hitCreature = hitObject.GetComponent<Creature>() ??
                                  hitObject.GetComponentInChildren<Creature>();

                    if (_hitCreature == null)
                    {
                        Transform parent = hitObject.transform.parent;
                        int depth = 0;
                        while (parent != null && depth < 5)
                        {
                            _hitCreature = parent.GetComponent<Creature>();
                            if (_hitCreature != null) break;
                            parent = parent.parent;
                            depth++;
                        }
                    }
                }
            }
        }

        public void OnAttackInteractFinished()
        {
            PruneDeadTargets();

            Item equipped = GetEquippedTool();
            if (equipped != null && equipped.isRanged) return;

            Item equippedTool = GetEquippedTool();
            AttackAnimationType weaponType = equippedTool?.attackAnimation ?? AttackAnimationType.Fists;

            bool hitSomething = false;
            Vector3? hitPosition = null;
            ImpactType? hitImpactType = null;

            if (equippedTool != null)
            {
                GetEquippedItemContact();
            }
            else
            {
                GetHandContact();
            }

            if (_allTargets.Count > 0)
            {
                foreach (var target in _allTargets)
                {
                    var go = target is MonoBehaviour mb ? mb.gameObject : null;
                    if (go != null)
                    {
                        var impactProvider = go.GetComponent<IImpactSoundProvider>()
                            ?? go.GetComponentInChildren<IImpactSoundProvider>();

                        if (impactProvider != null)
                        {
                            hitImpactType = impactProvider.GetImpactType();
                            hitPosition = go.transform.position;
                            hitSomething = true;
                            break;
                        }
                    }
                }
            }

            if (_hitCreature != null)
            {
                if (_hitCreature.IsAlive())
                {
                    float damage = _playerController.GetAttackDamage();
                    _hitCreature.TakeDamage(damage, 0f, this, null, null, CombatMember.Player, _playerController);
                    _playerController.NotifyAttackedTarget(_hitCreature);
                }

                var provider = _hitCreature.GetComponent<IImpactSoundProvider>();
                if (provider != null)
                {
                    hitImpactType = provider.GetImpactType();
                }

                hitPosition ??= _hitCreature.transform.position;
                hitSomething = true;
                _hitCreature = null;
            }

            if (_currentlyDraggingCorpse != null)
            {
                _currentlyDraggingCorpse.InterruptByAttack();
                CombatAudioManager.Instance?.PlayMissSound(AttackAnimationType.Fists, transform.position);
            }

            if (hitSomething && hitPosition.HasValue)
            {
                var equipment = _equipment;
                var slot = equipment?.GetCurrentEquippedSlot();
                var progress = _progress;

                if (slot != null && slot.item != null && slot.currentDurability > 0)
                {
                    slot.currentDurability -= 10.0f;

                    if (progress != null)
                    {
                        progress.mainInventoryData.NotifyChanged();
                        progress.hotbarInventoryData.NotifyChanged();
                    }

                    if (slot.currentDurability <= 0)
                    {
                        equipment.Unequip();
                        NotificationManager.Instance.Show("Инструмент сломался!", null);
                    }
                }

                var impactType = hitImpactType ?? ImpactType.Air;
                CombatAudioManager.Instance?.PlayHitSound(weaponType, impactType, hitPosition.Value);
            }
            else
            {
                CombatAudioManager.Instance?.PlayMissSound(weaponType, transform.position);
            }

            foreach (var target in _allTargets)
            {
                if (target.GetInteractType() == InteractType.Harvest || target is Corpse || target is Structure)
                {
                    var context = new InteractContext
                    {
                        Tool = weaponType,
                        IsAttack = true,
                        PlayerInteraction = this
                    };

                    target.Interact(context);

                    if (target.ShouldDetachAfterInteract())
                        ClearTriggerTarget();

                    return;
                }

                // if (target is Structure)
                // {
                //     float damage = _playerController.GetAttackDamage();
                //     Structure targetStructure = target.GetComponent<Structure>();
                //     targetStructure.TakeDamage(damage, this);
                //     if (target.ShouldDetachAfterInteract())
                //         ClearTriggerTarget();
                //     return;
                // }

            }
        }

        private void GetEquippedItemContact()
        {
            Item equippedItem = GetEquippedTool();
            if (equippedItem == null) return;

            var equipment = _equipment;
            if (equipment == null || equipment.toolAttachPoint == null) return;

            Transform toolParent = equipment.toolAttachPoint;
            if (toolParent.childCount == 0) return;
            Transform itemModel = toolParent.GetChild(0);

            var meshFilter = itemModel.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null) return;

            Bounds localBounds = meshFilter.sharedMesh.bounds;

            Vector3 boxCenterWorld = itemModel.TransformPoint(localBounds.center);
            Vector3 boxExtents = Vector3.Scale(localBounds.extents, itemModel.lossyScale) * _equippedItemContactRadius;

            itemModel.transform.GetPositionAndRotation(out Vector3 placementPosition, out Quaternion placementRotation);

            Collider[] hits = Physics.OverlapBox(
                boxCenterWorld,
                boxExtents,
                placementRotation,
                _damageLayers | _harvestableLayers,
                QueryTriggerInteraction.Collide);

            foreach (var hit in hits)
            {
                _targetHitCollider = hit;

                if (hit.TryGetComponent<Collider>(out var targetCollider))
                    _targetHitPosition = targetCollider.ClosestPoint(boxCenterWorld);
                else
                    _targetHitPosition = placementPosition;

                ProcessHitObject(hit.gameObject);
            }

            _targetHitNormal = _playerController.transform.forward;
        }

        private void GetHandContact()
        {
            Transform rightHand = _playerAnimator?.GetBoneTransform(HumanBodyBones.RightHand);
            Transform leftHand = _playerAnimator?.GetBoneTransform(HumanBodyBones.LeftHand);

            if (rightHand == null && leftHand == null) return;

            float hitRadius = 0.3f;
            int layerMask = _damageLayers | _harvestableLayers | _interactableLayers;

            HashSet<Collider> processedHits = new HashSet<Collider>();

            if (rightHand != null)
            {
                Collider[] hits = Physics.OverlapSphere(rightHand.position, hitRadius, layerMask, QueryTriggerInteraction.Collide);
                foreach (var hit in hits)
                {
                    if (processedHits.Add(hit))
                    {
                        _targetHitCollider = hit;
                        ProcessHitObject(hit.gameObject);
                    }
                }
            }

            if (leftHand != null)
            {
                Collider[] hits = Physics.OverlapSphere(leftHand.position, hitRadius, layerMask, QueryTriggerInteraction.Collide);
                foreach (var hit in hits)
                {
                    if (processedHits.Add(hit))
                    {
                        _targetHitCollider = hit;
                        ProcessHitObject(hit.gameObject);
                    }
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            var root = FindInteractableRoot(other.gameObject);
            if (root == null) return;

            FindInteractablesOnObject(root);
            if (_allTargets.Count > 0)
                _targetGO = root;
        }

        private void OnTriggerExit(Collider other)
        {
            if (_targetGO == null) return;
            if (other.gameObject != _targetGO) return;
            ClearTriggerTarget();
        }

        private void ClearTriggerTarget()
        {
            _allTargets.Clear();
            _targetGO = null;
        }

        private string GetActionText(InteractType type, GameObject targetGO)
        {
            string targetName = "";
            if (targetGO != null)
            {
                if (type == InteractType.Interact)
                {
                    if (targetGO.TryGetComponent(out DoorController doorController))
                    {
                        return doorController.IsVisuallyOpen() ? "[E] Закрыть" + targetName : "[E] Открыть" + targetName;
                    }

                    if (targetGO.TryGetComponent(out Corpse corpse))
                    {
                        if (corpse.enabled)
                            return corpse.IsDragging ? "[E] Отпустить тело" + targetName : "[E] Тащить тело" + targetName;
                    }

                    if (targetGO.TryGetComponent(out Creature creature))
                    {
                        if (creature.Data != null && creature.Data.canBeRidden && creature.tamed)
                            return creature.Riding.IsRidden ? "[E] Спешиться" : "[E] Оседлать";
                    }
                }
            }

            return type switch
            {
                InteractType.None => "",
                InteractType.OpenTargetInventory => "[F] Открыть инвентарь" + targetName,
                InteractType.Interact => "[E] Использовать" + targetName,
                InteractType.Pickup => "[E] Подобрать" + targetName,
                InteractType.Gather => "[E] Собрать" + targetName,
                InteractType.Drink => "[E] Пить" + targetName,
                InteractType.Harvest => "[ЛКМ] Добывать" + targetName,
                InteractType.RadialMenu => "",
                _ => "[E] Взаимодействовать" + targetName
            };
        }

        private void PlaySound(AudioClip audioClip, float audioClipVolume)
        {
            if (audioClip != null)
            {
                float globalVolume = 1f;
                if (AudioManager.Instance != null)
                {
                    globalVolume = AudioManager.Instance.masterVolume;
                }

                float finalVolume = globalVolume * audioClipVolume;

                GameObject soundObj = new GameObject($"{audioClip.name}");
                soundObj.transform.position = transform.position;

                AudioSource source = soundObj.AddComponent<AudioSource>();
                source.clip = audioClip;
                source.volume = finalVolume;
                source.spatialBlend = 1f;
                source.Play();

                Destroy(soundObj, audioClip.length + 0.1f);
            }
        }

        private Item GetEquippedTool()
        {
            var equipment = _equipment;
            if (equipment != null && equipment.IsEquipped)
            {
                var item = equipment.GetCurrentItem();
                if (item != null && (item.itemType == ItemType.Tool || item.itemType == ItemType.Weapon))
                    return item;
            }
            return null;
        }

        public void RegisterDraggingCorpse(Corpse corpse)
        {
            _currentlyDraggingCorpse = corpse;
        }

        public void UnregisterDraggingCorpse(Corpse corpse)
        {
            if (_currentlyDraggingCorpse == corpse)
                _currentlyDraggingCorpse = null;
        }

        public bool IsDraggingCorpse() => _currentlyDraggingCorpse != null;

        public void TryClosePanels()
        {
            if (_panelsUIController != null && _panelsUIController.IsPanelOpened())
            {
                if (_panelsUIController.IsInventoryOpened() || _panelsUIController.IsRadialMenuOpened())
                {
                    _panelsUIController.CloseAllPanels();
                }
            }
        }

        private void CheckCorpsePhysicsState()
        {
            if (_currentlyDraggingCorpse == null) return;

            float currentSpeed = 0f;
            if (_playerController != null)
            {
                currentSpeed = _playerController.CurrentHorizontalSpeed;
            }

            bool shouldStabilize = currentSpeed < 0.3f;

            _currentlyDraggingCorpse.StabilizeRagdoll(shouldStabilize);

        }

        private static bool IsDeadTarget(IInteractable target)
        {
            if (target == null) return true;
            if (target is UnityEngine.Object obj && obj == null) return true;
            return false;
        }

        private void PruneDeadTargets()
        {
            for (int i = _allTargets.Count - 1; i >= 0; i--)
            {
                if (IsDeadTarget(_allTargets[i]))
                    _allTargets.RemoveAt(i);
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying) return;

            float currentInteractionDistance = 5.0f;
            Vector3 headPos = _playerHead != null ? _playerHead.position : transform.position;
            Vector3 headDir = _playerHead != null ? _playerHead.forward : transform.forward;

            Debug.DrawRay(headPos, headDir * 5.0f, Color.orange);

            if (_targetGO != null)
            {
                Debug.DrawLine(headPos, _targetGO.transform.position, Color.green);
            }

            Gizmos.color = new Color(0, 1, 0, 0.1f);
            Gizmos.DrawWireSphere(headPos, currentInteractionDistance);
        }
#endif
    }
}