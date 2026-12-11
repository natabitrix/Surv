// Assets/Scripts/Player/PlayerAimingSystem.cs
using UnityEngine;
using Unity.Cinemachine;
using Assets.Scripts.Items;
using Assets.Scripts.UI;
using Assets.Scripts.Core;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Отвечает за:
    /// 1. Прицеливание по ПКМ — плавный зум FOV активной камеры.
    /// 2. Видимость прицела UI — прицел виден всегда, когда экипировано
    ///    дальнобойное оружие и активна не-Selfie камера.
    /// </summary>
    public class PlayerAimingSystem : MonoBehaviour
    {
        [Header("References")]
        private PlayerInputHandler _input;
        private PlayerEquipment _equipment;
        private CameraManager _cameraManager;
        private PanelsUIController _panelsUIController;

        [Header("Cameras (назначить те же, что в CameraManager)")]
        [SerializeField] private CinemachineCamera _thirdPersonVcam;
        [SerializeField] private CinemachineCamera _firstPersonVcam;
        [SerializeField] private CinemachineCamera _selfieVcam;

        // === Зум (ПКМ) ===
        public bool IsAiming { get; private set; }
        public event System.Action<bool> OnAimingChanged;

        // === Прицел UI ===
        public bool IsCrosshairVisible { get; private set; }
        public event System.Action<bool> OnCrosshairVisibilityChanged;

        private float _baseFov = 60f;
        private float _targetFov = 60f;
        private float _currentFov = 60f;
        private float _blendTime = 0.15f;
        private bool _fovInitialized = false;
        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — ссылки назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — прицеливание работает.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта. PanelsUIController резолвится
        /// в Activate(), когда сценовые менеджеры гарантированно созданы.
        /// </summary>
        private void Awake()
        {
            _input         = GetComponent<PlayerInputHandler>();
            _equipment     = GetComponent<PlayerEquipment>();
            _cameraManager = GetComponent<CameraManager>();

            if (_input == null)
                Debug.LogError($"[PlayerAimingSystem] PlayerInputHandler is missing on {gameObject.name}!", this);
            if (_equipment == null)
                Debug.LogError($"[PlayerAimingSystem] PlayerEquipment is missing on {gameObject.name}!", this);
            if (_cameraManager == null)
                Debug.LogError($"[PlayerAimingSystem] CameraManager is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем своего игрока.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerInputHandler input, PlayerEquipment equipment, CameraManager camera)
        {
            _input         = input     != null ? input     : _input;
            _equipment     = equipment != null ? equipment : _equipment;
            _cameraManager = camera    != null ? camera    : _cameraManager;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: включает прицеливание локального игрока.
        /// Резолвит UI-менеджер. Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _cameraManager == null)
            {
                Debug.LogError("[PlayerAimingSystem] Activate вызван до Bind()!", this);
                return;
            }

            _panelsUIController = PanelsUIController.Instance;
            if (_panelsUIController == null)
                Debug.LogWarning("[PlayerAimingSystem] PanelsUIController.Instance == null на момент Activate.", this);

            _isActive = true;
        }

        /// <summary>
        /// Выключает прицеливание: сбрасывает зум и скрывает прицел.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;

            // Сброс зума к базовому, чтобы чужая камера не осталась с изменённым FOV
            if (IsAiming)
            {
                IsAiming = false;
                OnAimingChanged?.Invoke(false);
            }

            if (IsCrosshairVisible)
            {
                IsCrosshairVisible = false;
                OnCrosshairVisibilityChanged?.Invoke(false);
            }

            _targetFov = _baseFov;
            _currentFov = _baseFov;
            ApplyFovToActiveCamera();
        }

        private void Update()
        {
            if (!_isActive) return;
            UpdateCrosshairVisibility();
            UpdateAiming();
            UpdateFovBlend();
        }

        // === Прицел UI: виден, если экипировано дальнобойное оружие и не Selfie ===
        private void UpdateCrosshairVisibility()
        {
            bool shouldShow = false;

            bool isSelfie = _cameraManager != null && _cameraManager.IsSelfie;

            if (!isSelfie && _equipment != null && _equipment.IsEquipped)
            {
                Item item = _equipment.GetCurrentItem();
                if (item != null && item.isRanged)
                    shouldShow = true;
            }

            if (shouldShow != IsCrosshairVisible)
            {
                IsCrosshairVisible = shouldShow;
                OnCrosshairVisibilityChanged?.Invoke(IsCrosshairVisible);
            }
        }

        // === Зум по ПКМ ===
        private void UpdateAiming()
        {
            bool wantAim = _input.rightClick;

            // Не прицеливаемся в Selfie
            if (_cameraManager != null && _cameraManager.IsSelfie)
                wantAim = false;

            if (_panelsUIController != null && _panelsUIController.IsPanelOpened())
                wantAim = false;

            // Не прицеливаемся, если не экипировано дальнобойное оружие
            if (wantAim)
            {
                if (_equipment == null || !_equipment.IsEquipped)
                {
                    wantAim = false;
                }
                else
                {
                    Item item = _equipment.GetCurrentItem();
                    if (item == null || !item.isRanged)
                        wantAim = false;
                }
            }

            if (wantAim != IsAiming)
            {
                IsAiming = wantAim;
                OnAimingChanged?.Invoke(IsAiming);
                RecalculateTargetFov();
            }
        }

        private void UpdateFovBlend()
        {
            if (_currentFov != _targetFov)
            {
                float step = (_baseFov / _blendTime) * Time.deltaTime;
                _currentFov = Mathf.MoveTowards(_currentFov, _targetFov, step);
                ApplyFovToActiveCamera();
            }
        }

        private void RecalculateTargetFov()
        {
            var cam = GetActiveCamera();
            if (cam == null) return;

            if (!_fovInitialized)
            {
                _baseFov = cam.Lens.FieldOfView;
                _currentFov = _baseFov;
                _fovInitialized = true;
            }

            if (IsAiming && _equipment != null && _equipment.IsEquipped)
            {
                Item item = _equipment.GetCurrentItem();
                if (item != null && item.aimFov > 0f)
                {
                    _targetFov = item.aimFov;
                    _blendTime = Mathf.Max(0.01f, item.aimBlendTime);
                }
                else
                {
                    _targetFov = _baseFov;
                }
            }
            else
            {
                _targetFov = _baseFov;
            }
        }

        private CinemachineCamera GetActiveCamera()
        {
            if (_cameraManager == null) return null;

            switch (_cameraManager.CurrentMode)
            {
                case CameraManager.CameraMode.FirstPerson: return _firstPersonVcam;
                case CameraManager.CameraMode.ThirdPerson: return _thirdPersonVcam;
                case CameraManager.CameraMode.Selfie: return _selfieVcam;
            }
            return null;
        }

        private void ApplyFovToActiveCamera()
        {
            var cam = GetActiveCamera();
            if (cam == null) return;

            var lens = cam.Lens;
            lens.FieldOfView = _currentFov;
            cam.Lens = lens;
        }

        /// <summary>
        /// Сброс состояния при уничтожении объекта игрока.
        /// </summary>
        private void OnDestroy()
        {
            _isActive = false;
            _isBound = false;
        }

    }
}