// Assets/Scripts/Player/SelfieCameraOrbit.cs
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Орбита селфи-камеры вокруг PlayerCameraRoot: вращение мышью, зум колесом.
    /// Висит на дочернем объекте SelfieCamera префаба игрока.
    /// Компонент пассивен: в Awake только кэш ссылок своего игрока,
    /// запуск — через Bind()/Activate() из оркестратора PlayerInitializer.
    /// </summary>
    [DefaultExecutionOrder(1200)] // после PlayerController (1100), чтобы камера не отставала на кадр
    public class SelfieCameraOrbit : MonoBehaviour
    {
        [Header("Rotation")]
        public float sensitivity = 2f;

        [Header("Zoom")]
        public float minDistance = 0.5f;
        public float maxDistance = 20f;
        [SerializeField] private float _defaultDistance = 5f;
        [SerializeField] private float _zoomStep = 0.5f;

        private float _distance;
        private float _yaw;
        private float _pitch = 10f;

        private PlayerInputHandler _inputHandler;
        private PlayerController _playerController;
        private CameraManager _cameraManager;
        private Transform _playerCameraRoot;

        private bool _isBound;
        private bool _isActive;
        private bool _wasSelfie;

        /// <summary>True после Bind() — ссылки на системы своего игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — орбита обслуживает локального игрока.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО игрока через GetComponentInParent.
        /// Никаких FindAnyObjectByType и PlayerController.LocalPlayer: на хосте живут
        /// болванчики клиентов, и они получили бы ввод и камеру хоста.
        /// </summary>
        private void Awake()
        {
            _playerController = GetComponentInParent<PlayerController>(true);
            _cameraManager    = GetComponentInParent<CameraManager>(true);
            _inputHandler     = GetComponentInParent<PlayerInputHandler>(true);

            if (_playerController == null)
                Debug.LogError("[SelfieCameraOrbit] PlayerController не найден в родителе!", this);
            if (_cameraManager == null)
                Debug.LogError("[SelfieCameraOrbit] CameraManager не найден в родителе!", this);
            if (_inputHandler == null)
                Debug.LogError("[SelfieCameraOrbit] PlayerInputHandler не найден в родителе!", this);

            _distance = _defaultDistance;
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем своего игрока. Только сохранение ссылок.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerController controller, CameraManager cameraManager, PlayerInputHandler input)
        {
            _playerController = controller    != null ? controller    : _playerController;
            _cameraManager    = cameraManager != null ? cameraManager : _cameraManager;
            _inputHandler     = input         != null ? input         : _inputHandler;

            if (_cameraManager != null)
                _playerCameraRoot = _cameraManager.PlayerCameraRoot;

            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает орбиту селфи-камеры локального игрока.
        /// Вызывать после CameraManager.Activate(). Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _cameraManager == null)
            {
                Debug.LogError("[SelfieCameraOrbit] Activate вызван до Bind()!", this);
                return;
            }

            _playerCameraRoot = _cameraManager.PlayerCameraRoot;
            if (_playerCameraRoot == null)
                Debug.LogError("[SelfieCameraOrbit] PlayerCameraRoot не назначен в CameraManager!", this);

            ResetOrbit();
            _isActive = true;
        }

        /// <summary>
        /// Запрещает орбиту и сбрасывает состояние.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            _wasSelfie = false;
            ResetOrbit();
        }

        /// <summary>
        /// Позиционирует камеру вокруг PlayerCameraRoot.
        /// Работает только у активного локального игрока в режиме Selfie.
        /// </summary>
        private void LateUpdate()
        {
            if (!_isActive) return;
            if (_playerCameraRoot == null || _cameraManager == null) return;

            bool isSelfie = _cameraManager.IsSelfie;

            // Вход в Selfie — начинаем из-за спины игрока, а не с углов прошлого сеанса.
            if (isSelfie && !_wasSelfie) ResetOrbit();
            _wasSelfie = isSelfie;

            if (!isSelfie) return;
            if (_playerController != null && _playerController.LockCamera) return;

            // Вращение мышью
            Vector2 mouseDelta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
            if (mouseDelta != Vector2.zero)
            {
                _yaw += mouseDelta.x * sensitivity * 0.1f;
                _pitch -= mouseDelta.y * sensitivity * 0.1f;
                _pitch = Mathf.Clamp(_pitch, -89f, 89f);
            }

            // Зум колесом
            if (_inputHandler != null && Mathf.Abs(_inputHandler.mouseScrollDelta) > 0.01f)
            {
                _distance -= _inputHandler.mouseScrollDelta * _zoomStep;
                _distance = Mathf.Clamp(_distance, minDistance, maxDistance);
                _inputHandler.mouseScrollDelta = 0f;
            }

            // Позиционирование
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            transform.position = _playerCameraRoot.position - rotation * Vector3.forward * _distance;
            transform.LookAt(_playerCameraRoot);
        }

        /// <summary>
        /// Сбрасывает зум и углы орбиты к стартовым значениям.
        /// Yaw берётся от текущего поворота тела, чтобы камера стартовала из-за спины.
        /// </summary>
        private void ResetOrbit()
        {
            _distance = _defaultDistance;
            _yaw = _playerController != null ? _playerController.transform.eulerAngles.y : 0f;
            _pitch = 10f;
        }
    }
}