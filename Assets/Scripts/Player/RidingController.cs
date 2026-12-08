// Assets/Scripts/Player/RidingController.cs
using Assets.Scripts.Creatures.Components;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;

namespace Assets.Scripts.Player
{
    // Выполняться ПОСЛЕДНИМ
    [DefaultExecutionOrder(1000)]
    public class RidingController : MonoBehaviour
    {
        [Header("Follow Settings")]
        [SerializeField] private Vector3 _seatLocalOffset = Vector3.zero;
        [SerializeField] private Vector3 _seatLocalEulerOffset = Vector3.zero;
        [SerializeField] private bool _compensateParentScale = true;

        private PlayerController _playerController;
        private NetworkTransform _playerNetworkTransform;
        private CharacterController _characterController;

        private bool _isMounted = false;
        private CreatureRiding _currentMount;

        private Vector3 _savedLocalScale;
        private Transform _attachPointCache;

        public bool IsMounted => _isMounted;
        public CreatureRiding CurrentMount => _currentMount;

        private void Awake()
        {
            _playerController = GetComponent<PlayerController>();
            _playerNetworkTransform = GetComponent<NetworkTransform>();
            _characterController = GetComponent<CharacterController>();
        }

        public void Mount(CreatureRiding mount)
        {
            if (mount == null || _isMounted) return;
            if (mount.RiderAttachPoint == null) return;

            _currentMount = mount;
            _attachPointCache = mount.RiderAttachPoint;
            _isMounted = true;

            _savedLocalScale = transform.localScale;

            // 1. Отключаем физику
            if (_characterController != null) _characterController.enabled = false;

            // 2. ОТКЛЮЧАЕМ СЕТЕВУЮ СИНХРОНИЗАЦИЮ ПОЗИЦИИ ИГРОКА
            if (_playerNetworkTransform != null)
            {
                _playerNetworkTransform.enabled = false;
            }

            if (_playerController != null)
            {
                _playerController.SetMounted(true);
                if (_playerController.PlayerAnimator != null)
                    _playerController.PlayerAnimator.SetTrigger("Mounting");
            }

            SnapToSeat();
        }

        public void Dismount(CreatureRiding mount)
        {
            if (!_isMounted) return;

            Vector3 dismountPos = FindDismountPosition(mount);

            // Возвращаем масштаб
            transform.localScale = _savedLocalScale;

            // Ставим на землю
            transform.position = dismountPos;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            // 1. Включаем физику
            if (_characterController != null) _characterController.enabled = true;

            // 2. ВКЛЮЧАЕМ СЕТЬ ОБРАТНО
            if (_playerNetworkTransform != null)
            {
                _playerNetworkTransform.enabled = true;
                
                // ВАЖНО: Убрали Teleport. 
                // Просто включаем NT. Он сам синхронизирует transform.position на следующем тике.
                // Если нужно мгновенно - можно попробовать SetState, но Teleport вызывает ошибку прав.
            }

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

        private void LateUpdate()
        {
            if (!_isMounted || _currentMount == null) return;

            if (_currentMount.RidingCreature == null || !_currentMount.IsRidden)
            {
                ForceDismountIfMounted();
                return;
            }

            SnapToSeat();
        }

        private void SnapToSeat()
        {
            if (_attachPointCache == null) return;

            Vector3 targetPos = _attachPointCache.TransformPoint(_seatLocalOffset);
            Quaternion targetRot = _attachPointCache.rotation * Quaternion.Euler(_seatLocalEulerOffset);

            // ЖЁСТКАЯ УСТАНОВКА
            transform.position = targetPos;
            transform.rotation = targetRot;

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

        private void OnApplicationQuit() { ForceDismountIfMounted(); }
        private void OnDestroy() { ForceDismountIfMounted(); }

        public void ForceDismountIfMounted()
        {
            if (!_isMounted || _currentMount == null) return;
            _currentMount.ForceDismount();
        }
    }
}