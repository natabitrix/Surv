// Assets/Scripts/Player/PlayerRidingController.cs
using Assets.Scripts.Creatures.Components;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Управляет оседланием существа: привязка к седлу, отключение физики/сети,
    /// корректное спешивание. Висит на префабе игрока.
    /// Компонент пассивен: в Awake только кэш ссылок своего объекта,
    /// разрешение езды выдаёт оркестратор PlayerInitializer через Bind()/Activate().
    /// </summary>
    [DefaultExecutionOrder(1000)] // после PlayerController (1100) и камеры
    public class PlayerRidingController : MonoBehaviour
    {
        [Header("Follow Settings")]
        [SerializeField] private Vector3 _seatLocalOffset = Vector3.zero;
        [SerializeField] private Vector3 _seatLocalEulerOffset = Vector3.zero;
        [SerializeField] private bool _compensateParentScale = true;

        private PlayerController _playerController;
        private NetworkTransform _playerNetworkTransform;
        private CharacterController _characterController;

        private bool _isMounted;
        private CreatureRiding _currentMount;

        private Vector3 _savedLocalScale;
        private Transform _attachPointCache;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True, если игрок сейчас верхом.</summary>
        public bool IsMounted => _isMounted;

        /// <summary>Текущее существо-маунт или null.</summary>
        public CreatureRiding CurrentMount => _currentMount;

        /// <summary>True после Bind() — ссылки назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — езда разрешена этому игроку.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к LocalPlayer или синглтонам.
        /// </summary>
        private void Awake()
        {
            _playerController = GetComponent<PlayerController>();
            _playerNetworkTransform = GetComponent<NetworkTransform>();
            _characterController = GetComponent<CharacterController>();

            if (_playerController == null)
                Debug.LogError($"[PlayerRidingController] PlayerController is missing on {gameObject.name}!", this);
            if (_characterController == null)
                Debug.LogError($"[PlayerRidingController] CharacterController is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем своего игрока. Только сохранение ссылок.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerController controller)
        {
            _playerController = controller != null ? controller : _playerController;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает езду локальному игроку. Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _playerController == null)
            {
                Debug.LogError("[PlayerRidingController] Activate вызван до Bind()!", this);
                return;
            }

            _isActive = true;
        }

        /// <summary>
        /// Запрещает езду: принудительно спешивает, если был верхом.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            if (_isMounted) ForceDismountLocal();

            _isActive = false;
        }

        /// <summary>
        /// Оседлать существо. Доступно только активированному локальному игроку.
        /// Вызывается из CreatureRiding.RequestMount() после проверки взаимодействия.
        /// </summary>
        public void Mount(CreatureRiding mount)
        {
            if (!_isActive) return;
            if (mount == null || _isMounted) return;
            if (mount.RiderAttachPoint == null) return;

            _currentMount = mount;
            _attachPointCache = mount.RiderAttachPoint;
            _isMounted = true;
            _savedLocalScale = transform.localScale;

            // Отключаем физику игрока
            if (_characterController != null) _characterController.enabled = false;

            // Отключаем сетевую синхронизацию позиции (только у владельца!)
            // if (_playerNetworkTransform != null && IsOwner())
            // if (_playerNetworkTransform != null)
            //     _playerNetworkTransform.enabled = false;

            var playerNetObj = GetComponent<Unity.Netcode.NetworkObject>();
            Debug.Log($"[Mount] player={gameObject.name}, isOwner={playerNetObj?.IsOwner}, " +
                      $"ntEnabled={_playerNetworkTransform?.enabled}, ccEnabled={_characterController?.enabled}");

            if (_playerController != null)
            {
                _playerController.SetMounted(true);
                if (_playerController.PlayerAnimator != null)
                    _playerController.PlayerAnimator.SetTrigger("Mounting");
            }

            SnapToSeat();
        }

        /// <summary>
        /// Спешиться. Доступно только активированному локальному игроку.
        /// Вызывается из CreatureRiding или из PlayerInteraction.HandleInteractEnded().
        /// </summary>
        public void Dismount(CreatureRiding mount)
        {
            if (!_isActive) return;
            if (!_isMounted) return;

            Vector3 dismountPos = FindDismountPosition(mount);

            // Возвращаем масштаб
            transform.localScale = _savedLocalScale;

            // Ставим на землю
            transform.position = dismountPos;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            // Включаем физику
            if (_characterController != null) _characterController.enabled = true;

            // Включаем сеть обратно (только у владельца!)
            // if (_playerNetworkTransform != null && IsOwner())
            // if (_playerNetworkTransform != null)
            //     _playerNetworkTransform.enabled = true;

            if (_playerController != null)
            {
                _playerController.SetMounted(false);
                if (_playerController.PlayerAnimator != null)
                    _playerController.PlayerAnimator.SetTrigger("Dismounting");
            }

            _currentMount = null;
            _attachPointCache = null;
            _isMounted = false;
        }

        /// <summary>
        /// Привязывает игрока к седлу каждый кадр. Работает только у активного владельца.
        /// </summary>
        private void LateUpdate()
        {
            if (!_isActive || !_isMounted || _currentMount == null) return;

            if (_currentMount.RidingCreature == null || !_currentMount.IsRidden)
            {
                ForceDismountLocal();
                return;
            }

            SnapToSeat();
        }

        /// <summary>
        /// Жёсткая привязка трансформа игрока к точке седла.
        /// </summary>
        private float _nextSnapLog = 0f;
        private void SnapToSeat()
        {
            if (_attachPointCache == null) return;

            Vector3 targetPos = _attachPointCache.TransformPoint(_seatLocalOffset);
            Quaternion targetRot = _attachPointCache.rotation * Quaternion.Euler(_seatLocalEulerOffset);

            transform.SetPositionAndRotation(targetPos, targetRot);

            if (Time.time >= _nextSnapLog)
            {
                _nextSnapLog = Time.time + 2f;
                var playerNetObj = GetComponent<Unity.Netcode.NetworkObject>();
                // Debug.Log($"[SnapToSeat] player={gameObject.name}, isOwner={playerNetObj?.IsOwner}, " +
                //           $"ntEnabled={_playerNetworkTransform?.enabled}, ccEnabled={_characterController?.enabled}, " +
                //           $"delta={Vector3.Distance(transform.position, targetPos):F4}");

                // float delta = Vector3.Distance(transform.position, targetPos);
                // Debug.Log($"[SnapToSeat] delta={delta:F4}, ntEnabled={_playerNetworkTransform?.enabled}, " +
                //           $"ccEnabled={_characterController?.enabled}");
            }

            if (_compensateParentScale)
            {
                Vector3 s = _attachPointCache.lossyScale;
                transform.localScale = new Vector3(
                    s.x != 0f ? _savedLocalScale.x / s.x : _savedLocalScale.x,
                    s.y != 0f ? _savedLocalScale.y / s.y : _savedLocalScale.y,
                    s.z != 0f ? _savedLocalScale.z / s.z : _savedLocalScale.z
                );
            }
        }

        /// <summary>
        /// Находит безопасную позицию для спешивания через NavMesh.
        /// </summary>
        private Vector3 FindDismountPosition(CreatureRiding mount)
        {
            if (mount == null) return transform.position;

            Vector3 basePos = mount.transform.position;
            Vector3 offset = mount.transform.TransformDirection(mount.DismountOffset);
            Vector3 target = basePos + offset;

            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                return hit.position;

            return basePos + Vector3.up * 0.1f;
        }

        /// <summary>
        /// Локальное принудительное спешивание: НЕ трогает существо.
        /// Используется при Deactivate()/OnDestroy(), чтобы болванчик не дёргал
        /// существо хоста через ForceDismount().
        /// </summary>
        private void ForceDismountLocal()
        {
            if (!_isMounted) return;

            // Возвращаем физику и сеть
            if (_characterController != null) _characterController.enabled = true;

            // if (_playerNetworkTransform != null)
            //     _playerNetworkTransform.enabled = true;

            if (_playerController != null)
                _playerController.SetMounted(false);

            _currentMount = null;
            _attachPointCache = null;
            _isMounted = false;
        }

        /// <summary>
        /// Публичное принудительное спешивание: уведомляет существо.
        /// Вызывается из PlayerSurvivalSystem.OnPlayerDeathRoutine() и PlayerInteraction.
        /// Guard _isActive защищает от вызова болванчиком.
        /// </summary>
        public void ForceDismountIfMounted()
        {
            if (!_isActive || !_isMounted || _currentMount == null) return;
            _currentMount.ForceDismount();
        }

        /// <summary>
        /// Проверяет, является ли этот объект владельцем NetworkObject.
        /// В сингле всегда true.
        /// </summary>
        private bool IsOwner()
        {
            var netObj = GetComponent<Unity.Netcode.NetworkObject>();
            return netObj == null || netObj.IsOwner;
        }

        /// <summary>
        /// При выходе из приложения — спешиваемся, но НЕ трогаем существо
        /// (оно может быть уже уничтожено).
        /// </summary>
        private void OnApplicationQuit()
        {
            ForceDismountLocal();
        }

        /// <summary>
        /// При уничтожении объекта — локальное спешивание.
        /// Не вызываем _currentMount.ForceDismount(): болванчик не должен
        /// дёргать существо хоста при деспавне.
        /// </summary>
        private void OnDestroy()
        {
            ForceDismountLocal();
            _isActive = false;
            _isBound = false;
        }
    }
}