// Assets/Scripts/Creatures/Components/CreatureRiding.cs
using Assets.Scripts.Player;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Creatures.Components
{
    public class CreatureRiding : MonoBehaviour
    {
        private Creature _creature;
        private bool _isRidden = false;
        private Transform _riderAttachPoint;
        private Vector3 _dismountOffset;
        private PlayerController _rider;
        private CameraManager _cameraManager;

        private CreatureRidingNetworkState _netState;

        public bool IsRidden => _isRidden;
        public Transform RiderAttachPoint => _riderAttachPoint;
        public Vector3 DismountOffset => _dismountOffset;
        public PlayerController Rider => _rider;
        public Creature RidingCreature => _creature;
        /// <summary>Ссылка на сетевой компонент для отправки RPC.</summary>
        public CreatureRidingNetworkState NetState => _netState;

        /// <summary>
        /// true, если локальный игрок — всадник этого существа.
        /// Только он читает ввод и двигает существо.
        /// </summary>
        public bool IsLocallyRidden =>
            _isRidden && _rider != null && _rider == PlayerController.LocalPlayer;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
            {
                Debug.LogError($"[CreatureRiding] Нет Creature на {gameObject.name}!");
                return;
            }

            _riderAttachPoint = _creature.CreatureRidingRiderAttachPoint;
            _dismountOffset = _creature.CreatureRidingDismountOffset;

            EnsureNetworkState();
        }

        /// <summary>
        /// Гарантируем наличие сетевого компонента на корне.
        /// Работает и для префаба, и для уже созданного объекта.
        /// </summary>
        private void EnsureNetworkState()
        {
            var netObj = GetComponent<NetworkObject>();

            if (netObj == null)
                return; // синглплеер без NGO

            _netState = GetComponent<CreatureRidingNetworkState>();

            if (_netState == null)
                _netState = gameObject.AddComponent<CreatureRidingNetworkState>();
        }

        // ==========================================
        // === ПРОВЕРКИ ===
        // ==========================================

        public bool CanBeMounted()
        {
            if (_creature == null) return false;
            if (_isRidden) return false;
            if (!_creature.tamed) return false;
            if (_creature.knockedOut) return false;
            if (_creature.IsDead()) return false;
            if (!_creature.IsAlive()) return false;
            if (_creature.Data == null) return false;
            if (!_creature.Data.canBeRidden) return false;
            if (_riderAttachPoint == null) return false;

            return true;
        }

        // ==========================================
        // === ЗАПРОС ОТ ЛОКАЛЬНОГО ИГРОКА ===
        // ==========================================

        /// <summary>
        /// Вызывается из PlayerInteraction. В сети уходит через NetworkVariable,
        /// фактический Mount произойдёт в RidingNetworkState.ApplyRider на всех клиентах.
        /// </summary>
        public bool RequestMount(PlayerController rider)
        {
            if (rider == null) return false;
            if (!CanBeMounted()) return false;

            if (_netState != null && _netState.IsSpawned)
                return _netState.TryRequestMount();

            // Синглплеер — сразу.
            return Mount(rider);
        }

        public void RequestDismount()
        {
            if (!_isRidden) return;

            if (_netState != null && _netState.IsSpawned)
            {
                _netState.RequestDismount();
                return;
            }

            Dismount();
        }

        // ==========================================
        // === ФАКТИЧЕСКИЕ MOUNT / DISMOUNT ===
        // ==========================================

        /// <summary>
        /// Выполняется на ВСЕХ машинах (по событию NetworkVariable или напрямую в сингле).
        /// </summary>
        public bool Mount(PlayerController rider)
        {
            if (rider == null) return false;
            if (_isRidden) return false;

            // Проверки tamed/dead здесь намеренно мягкие:
            // состояние уже подтверждено сетью.
            if (_creature == null || _riderAttachPoint == null) return false;

            _rider = rider;
            _isRidden = true;
            _cameraManager = rider.GetComponent<CameraManager>();

            // var netObj = GetComponent<Unity.Netcode.NetworkObject>();
            // Debug.Log($"[Mount] IsOwner={netObj.IsOwner}, OwnerClientId={netObj.OwnerClientId}, LocalClientId={NetworkManager.Singleton.LocalClientId}");

            StopAgent();

            // ДОБАВЛЕНО: Принудительный сброс скорости на ВСЕХ машинах.
            // На клиенте NavMeshAgent может иметь остаточную velocity от AI,
            // что вызывает ложную анимацию ходьбы при нулевом перемещении.
            if (_creature.Agent != null && _creature.Agent.isOnNavMesh)
            {
                _creature.Agent.velocity = Vector3.zero;
                _creature.Agent.nextPosition = transform.position; // Сбрасываем внутреннюю позицию агента
            }


            var rc = rider.GetComponent<PlayerRidingController>();

            if (rc != null)
                rc.Mount(this);
            else
                Debug.LogWarning("[CreatureRiding.Mount] У игрока нет RidingController.");

            return true;
        }

        public bool Dismount()
        {
            if (!_isRidden) return false;

            var rider = _rider;

            _rider = null;
            _isRidden = false;
            _cameraManager = null;

            ResumeAgent();

            // // включаем агент обратно на клиентах
            // var netObj = GetComponent<NetworkObject>();
            // if (netObj != null && !netObj.IsOwner)
            // {
            //     if (_creature.Agent != null)
            //     {
            //         _creature.Agent.enabled = true;
            //         _creature.Agent.ResetPath();
            //     }
            // }

            if (rider != null && rider.RidingController != null)
                rider.RidingController.Dismount(this);

            return true;
        }

        public void ForceDismount()
        {
            if (!_isRidden) return;

            // Если мы владелец — сообщаем сети, иначе просто локально.
            if (_netState != null && _netState.IsSpawned && _netState.IsOwner)
            {
                _netState.RequestDismount();
                return;
            }

            Dismount();
        }

        private void StopAgent()
        {
            var agent = _creature.Agent;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.ResetPath();
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                agent.updateRotation = false;
                agent.autoRepath = false;
                // // отключаем агент на клиентах, чтобы он не дрался с NT
                // var netObj = GetComponent<NetworkObject>();
                // if (netObj != null && !netObj.IsOwner)
                // {
                //     _creature.Agent.enabled = false;
                // }
            }
        }

        private void ResumeAgent()
        {
            var agent = _creature.Agent;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.autoRepath = true;
                agent.isStopped = false;
                agent.updateRotation = true;
            }
        }

        // ==========================================
        // === TICK (только для локального всадника) ===
        // ==========================================

        public void TickRidden(Vector2 move, Vector2 look, bool sprint, bool jump)
        {
            if (_creature == null) return;

            var agent = _creature.Agent;

            if (agent == null || !agent.enabled || !agent.isOnNavMesh)
                return;

            // Селфи: не вращаем существо.
            // bool isSelfie = _cameraManager != null && _cameraManager.IsSelfie;

            // if (isSelfie)
            //     look = Vector2.zero;

            // // === 1. Поворот по look.x ===
            // if (Mathf.Abs(look.x) > 0.01f)
            // {
                // float turnSpeed = 5f; // скорость поворота (подберите под ощущение)
                // float yaw = look.x * turnSpeed * Time.deltaTime;
                // Quaternion targetRotation = _creature.transform.rotation * Quaternion.Euler(0f, yaw, 0f);
                // _creature.transform.rotation = Quaternion.Slerp(
                //     _creature.transform.rotation,
                //     targetRotation,
                //     turnSpeed * Time.deltaTime
                // );
                // float creatureTurnSpeedMult = 1f;

                // Для геймпада look.x будет маленьким (-1..1), там нужен Time.deltaTime.
                // Для мыши look.x — это дельта пикселей, Time.deltaTime не нужен.
                // Эвристика: если look.x > 1, считаем это мышью (или быстрым геймпадом).
                // Но лучше всего передать флаг или просто убрать Time.deltaTime, 
                // так как в ARK-клонах управление обычно резкое.

                // Универсальный вариант, который работает для мыши (как у тебя сейчас):
                // float yaw = look.x * creatureTurnSpeedMult;

                // _creature.transform.Rotate(Vector3.up, yaw, Space.World);





            // }

            // === 2. Движение по move ===
            float speed = sprint ? _creature.RideSprintSpeed : _creature.RideSpeed;

            Vector3 dir = _creature.transform.forward * move.y + _creature.transform.right * move.x;
            dir.y = 0f;

            if (dir.sqrMagnitude > 0.01f)
            {
                dir.Normalize();
                agent.isStopped = false;
                agent.velocity = dir * speed;
            }
            else
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                // ДОБАВЛЕНО: фиксируем позицию агента, чтобы он не "дрейфовал"
                // из-за внутренней интеграции NavMeshAgent на клиенте
                if (agent.isOnNavMesh)
                    agent.nextPosition = _creature.transform.position;
            }
        }
    }
}