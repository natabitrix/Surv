using UnityEngine;
using Unity.Cinemachine;

namespace Assets.Scripts.Player
{
    public class CameraManager : MonoBehaviour
    {
        public enum CameraMode
        {
            ThirdPerson,
            FirstPerson,
            Selfie
        }

        [Header("Cameras")]
        [SerializeField] private CinemachineCamera _thirdPersonVcam;
        [SerializeField] private CinemachineCamera _firstPersonVcam;
        [SerializeField] private CinemachineCamera _selfieVcam;
        [SerializeField] private Transform _playerCameraRoot;

        [Header("Priorities")]
        [SerializeField] private int _inactivePriority = 0;
        [SerializeField] private int _activePriority = 100;
        [SerializeField] private int _selfiePriority = 150;

        public CameraMode CurrentMode => _currentMode;
        public bool IsSelfie => _currentMode == CameraMode.Selfie;
        public bool IsFirstPerson => _currentMode == CameraMode.FirstPerson;
        public bool IsThirdPerson => _currentMode == CameraMode.ThirdPerson;
        public Transform PlayerCameraRoot => _playerCameraRoot;

        public event System.Action<CameraMode> OnCameraModeChanged;

        private CameraMode _currentMode = CameraMode.ThirdPerson;
        private CameraMode _modeBeforeSelfie = CameraMode.ThirdPerson;
        private PlayerInputHandler _input;

        private PlayerController _playerController;

        private bool _isBound;      // ссылки назначены оркестратором
        private bool _isActive;     // локальный владелец: ввод камеры разрешён

        /// <summary>True после Bind() — ссылки на системы игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — камера обслуживает локального игрока.</summary>
        public bool IsActive => _isActive;

        public CinemachineCamera ActiveVcam
        {
            get
            {
                switch (_currentMode)
                {
                    case CameraMode.FirstPerson: return _firstPersonVcam;
                    case CameraMode.Selfie: return _selfieVcam;
                    default: return _thirdPersonVcam;
                }
            }
        }

        /// <summary>Позиция активной виртуальной камеры. Zero, если камера недоступна.</summary>
        public Vector3 AimPosition
        {
            get
            {
                var vcam = ActiveVcam;
                return vcam != null ? vcam.transform.position : transform.position;
            }
        }

        /// <summary>Направление взгляда активной камеры. Forward объекта, если камера недоступна.</summary>
        public Vector3 AimForward
        {
            get
            {
                var vcam = ActiveVcam;
                return vcam != null ? vcam.transform.forward : transform.forward;
            }
        }

        /// <summary>
        /// Только кэш компонентов своего объекта и принудительное обнуление приоритетов vcam.
        /// Приоритеты в префабе ненулевые, поэтому БЕЗ этого чужой болванчик на хосте
        /// перехватит CinemachineBrain в первом же кадре.
        /// Поднимает приоритеты только Activate() для локального владельца.
        /// </summary>
        private void Awake()
        {
            _input = GetComponent<PlayerInputHandler>();
            _playerController = GetComponent<PlayerController>();

            if (_input == null)
                Debug.LogError("[CameraManager] PlayerInputHandler не найден!", this);
            if (_playerController == null)
                Debug.LogError("[CameraManager] PlayerController не найден!", this);

            SilenceAllCameras();
        }

        /// <summary>
        /// Обнуляет приоритеты всех виртуальных камер этого игрока,
        /// включая не перечисленные в инспекторе (страховка от забытой ссылки).
        /// </summary>
        private void SilenceAllCameras()
        {
            var vcams = GetComponentsInChildren<CinemachineCamera>(true);
            foreach (var vcam in vcams)
            {
                if (vcam != null) vcam.Priority = _inactivePriority;
            }
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка контроллера игрока. Только сохранение ссылки.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerController controller)
        {
            _playerController = controller != null ? controller : _playerController;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: включает камеру локального игрока и применяет стартовый режим (TPS).
        /// Вызывать ПОСЛЕ применения позиции из сейва, чтобы не было рывка камеры.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _playerController == null)
            {
                Debug.LogError("[CameraManager] Activate вызван до Bind()!", this);
                return;
            }

            if (_thirdPersonVcam == null || _firstPersonVcam == null || _selfieVcam == null)
                Debug.LogError("[CameraManager] Не все vcam назначены в инспекторе!", this);

            _isActive = true;
            _currentMode = CameraMode.ThirdPerson;
            _modeBeforeSelfie = CameraMode.ThirdPerson;
            ApplyMode(CameraMode.ThirdPerson, force: true);
        }

        /// <summary>
        /// Выключает камеру игрока: гасит все приоритеты и сбрасывает режим.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            SilenceAllCameras();
            _currentMode = CameraMode.ThirdPerson;
            _modeBeforeSelfie = CameraMode.ThirdPerson;
        }

        /// <summary>
        /// Уборка при уничтожении объекта: чужая камера не должна остаться активной.
        /// </summary>
        private void OnDestroy()
        {
            SilenceAllCameras();
            _isActive = false;
            _isBound = false;
        }

        /// <summary>
        /// Переключение режимов камеры по вводу (K — селфи, колесо — FPS/TPS).
        /// Работает только у активного локального игрока.
        /// </summary>
        private void Update()
        {
            if (!_isActive || _input == null) return;

            // Если открыто меню/пауза — не трогаем камеру
            if (_playerController != null && _playerController.LockCamera)
                return;

            // K — toggle Selfie
            if (_input.selfieCamera)
            {
                _input.selfieCamera = false; // сброс флага, чтобы не срабатывало многократно
                ToggleSelfie();
                return;
            }

            // В Selfie колесо уходит в SelfieCameraOrbit — не трогаем
            if (IsSelfie) return;

            // Колесо: >0 → FPS, <0 → TPS
            float scroll = _input.mouseScrollDelta;
            if (Mathf.Abs(scroll) < 0.01f) return;

            _input.mouseScrollDelta = 0f;

            if (scroll > 0f && _currentMode != CameraMode.FirstPerson)
                ApplyMode(CameraMode.FirstPerson);
            else if (scroll < 0f && _currentMode != CameraMode.ThirdPerson)
                ApplyMode(CameraMode.ThirdPerson);
        }

        /// <summary>
        /// Переключает режим Selfie: вход запоминает предыдущий режим, выход возвращает его.
        /// </summary>
        private void ToggleSelfie()
        {
            if (!_isActive) return;

            if (IsSelfie)
            {
                ApplyMode(_modeBeforeSelfie);
            }
            else
            {
                _modeBeforeSelfie = _currentMode;
                ApplyMode(CameraMode.Selfie);
            }
        }

        /// <summary>
        /// Применяет режим камеры: гасит все vcam и поднимает приоритет выбранной.
        /// Для неактивного игрока работает как «погасить всё».
        /// </summary>
        /// <param name="mode">Целевой режим камеры.</param>
        /// <param name="force">Применить даже если режим уже текущий.</param>
        private void ApplyMode(CameraMode mode, bool force = false)
        {
            if (!force && _currentMode == mode) return;

            SilenceAllCameras();

            // Болванчик/мёртвый игрок: приоритеты остаются нулевыми.
            if (!_isActive)
            {
                _currentMode = mode;
                return;
            }

            switch (mode)
            {
                case CameraMode.ThirdPerson:
                    if (_thirdPersonVcam != null) _thirdPersonVcam.Priority = _activePriority;
                    break;
                case CameraMode.FirstPerson:
                    if (_firstPersonVcam != null) _firstPersonVcam.Priority = _activePriority;
                    break;
                case CameraMode.Selfie:
                    if (_selfieVcam != null) _selfieVcam.Priority = _selfiePriority;
                    break;
            }

            _currentMode = mode;
            OnCameraModeChanged?.Invoke(mode);
        }
    }
}