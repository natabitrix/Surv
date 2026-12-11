// Assets/Scripts/Player/PlayerRangedCombat.cs
using Assets.Scripts.Combat;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.UI.Notifications;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Стрельба из дальнего оружия (лук, арбалет).
    /// Вызывается из Animation Event "OnArrowReleased" на клипе выстрела.
    /// Компонент пассивен: в Awake только кэш ссылок своего объекта,
    /// разрешение стрельбы выдаёт оркестратор PlayerInitializer через Bind()/Activate().
    /// </summary>
    public class PlayerRangedCombat : MonoBehaviour
    {
        private PlayerEquipment _equipment;
        private PlayerProgress _progress;
        private PlayerController _playerController;
        private CameraManager _cameraManager;
        private Transform _arrowSpawnPoint;

        [Tooltip("Дистанция проецирования точки прицеливания вдоль взгляда камеры. " +
                 "Нужна только для направления — стрела летит с реальной скоростью и гравитацией.")]
        [SerializeField] private float _aimDistance = 100f;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — ссылки на системы своего игрока назначены.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — стрельба разрешена этому игроку.</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к LocalPlayer или синглтонам.
        /// </summary>
        private void Awake()
        {
            _equipment       = GetComponent<PlayerEquipment>();
            _progress        = GetComponent<PlayerProgress>();
            _playerController = GetComponent<PlayerController>();
            _cameraManager   = GetComponent<CameraManager>();

            if (_equipment == null)
                Debug.LogError($"[PlayerRangedCombat] PlayerEquipment is missing on {gameObject.name}!", this);
            if (_progress == null)
                Debug.LogError($"[PlayerRangedCombat] PlayerProgress is missing on {gameObject.name}!", this);
            if (_playerController == null)
                Debug.LogError($"[PlayerRangedCombat] PlayerController is missing on {gameObject.name}!", this);
            if (_cameraManager == null)
                Debug.LogError($"[PlayerRangedCombat] CameraManager is missing on {gameObject.name}!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка систем своего игрока. Только сохранение ссылок.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerEquipment equipment, PlayerProgress progress,
                         PlayerController controller, CameraManager camera)
        {
            _equipment       = equipment != null ? equipment : _equipment;
            _progress        = progress  != null ? progress  : _progress;
            _playerController = controller != null ? controller : _playerController;
            _cameraManager   = camera    != null ? camera    : _cameraManager;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает стрельбу локальному игроку.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _progress == null)
            {
                Debug.LogError("[PlayerRangedCombat] Activate вызван до Bind()!", this);
                return;
            }

            _isActive = true;
        }

        /// <summary>
        /// Запрещает стрельбу. Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            _arrowSpawnPoint = null;
        }

        /// <summary>
        /// Назначает точку спавна стрелы (ArrowSpawnPoint на модели лука).
        /// Вызывается из PlayerEquipment.Equip() при экипировке ranged-оружия.
        /// </summary>
        public void SetArrowSpawnPoint(Transform point)
        {
            _arrowSpawnPoint = point;
        }

        /// <summary>
        /// Вызывается из Animation Event "OnArrowReleased".
        /// Работает только у активного локального игрока после загрузки данных.
        /// </summary>
        public void SpawnArrow()
        {
            // Болванчик не активирован оркестратором — сюда не попадёт.
            if (!_isActive) return;

            // 1. Проверяем экипировку
            if (_equipment == null || !_equipment.IsEquipped) return;

            Item bow = _equipment.GetCurrentItem();
            if (bow == null || !bow.isRanged) return;

            if (bow.projectileItem == null)
            {
                Debug.LogWarning($"[PlayerRangedCombat] У лука '{bow.itemName}' не назначен projectileItem!");
                return;
            }

            // 2. Забираем стрелу из инвентаря
            if (!TryConsumeArrow(bow.projectileItem))
            {
                NotificationManager.Instance?.Show("Нет стрел!", null);
                return;
            }

            // Сохраняем прогресс после расхода стрелы
            _progress.Save("PlayerRangedCombat.SpawnArrow");

            // 3. Точка спавна
            Vector3 spawnPos = ResolveSpawnPosition();

            // 4. Направление: из точки спавна к точке прицеливания
            Vector3 direction = ResolveShotDirection(spawnPos);

            // 5. Из пула
            if (ArrowPool.Instance == null)
            {
                Debug.LogError("[PlayerRangedCombat] ArrowPool.Instance == null!");
                return;
            }

            Arrow arrow = ArrowPool.Instance.GetArrow(spawnPos, Quaternion.identity);

            // 6. Урон = лук + стрела
            float totalDamage = bow.damage + bow.projectileItem.damage;
            float totalTorpor = bow.torporDamage + bow.projectileItem.torporDamage;

            arrow.SetOwnerColliders(GetComponentsInChildren<Collider>());

            // 8. Запуск
            arrow.Launch(
                arrowItem: bow.projectileItem,
                damage: totalDamage,
                torpor: totalTorpor,
                direction: direction,
                speed: bow.projectileSpeed,
                gravityScale: bow.projectileGravityScale,
                ownerPlayerId: _progress?.PlayerId,
                shooter: _playerController
            );
        }

        /// <summary>
        /// Определяет позицию спавна стрелы: точка на модели лука,
        /// либо позиция камеры + смещение, либо fallback вперёд от игрока.
        /// </summary>
        private Vector3 ResolveSpawnPosition()
        {
            if (_arrowSpawnPoint != null)
                return _arrowSpawnPoint.position;

            if (_cameraManager != null && _cameraManager.IsActive)
                return _cameraManager.AimPosition + _cameraManager.AimForward * 0.5f;

            return transform.position + transform.forward;
        }

        /// <summary>
        /// Считает направление так, чтобы стрела летела из spawnPos в точку под прицелом.
        /// Компенсирует параллакс от смещения ArrowSpawnPoint относительно центра экрана.
        /// </summary>
        private Vector3 ResolveShotDirection(Vector3 spawnPos)
        {
            if (_cameraManager != null && _cameraManager.IsActive)
            {
                Vector3 aimPoint = _cameraManager.AimPosition + _cameraManager.AimForward * _aimDistance;
                Vector3 dir = (aimPoint - spawnPos).normalized;

                if (dir.sqrMagnitude > 0.0001f) return dir;
            }

            if (_arrowSpawnPoint != null)
                return _arrowSpawnPoint.forward;

            return transform.forward;
        }

        /// <summary>
        /// Ищет и расходует одну стрелу: сначала в хотбаре, потом в основном инвентаре.
        /// </summary>
        private bool TryConsumeArrow(Item arrowItem)
        {
            if (_progress == null) return false;
            if (TryConsumeFrom(_progress.hotbarInventoryData, arrowItem)) return true;
            if (TryConsumeFrom(_progress.mainInventoryData, arrowItem)) return true;
            return false;
        }

        /// <summary>
        /// Расходует одну единицу предмета из указанного контейнера.
        /// </summary>
        private bool TryConsumeFrom(InventoryData data, Item arrowItem)
        {
            if (data?.slots == null) return false;

            for (int i = 0; i < data.slots.Count; i++)
            {
                var slot = data.slots[i];
                if (!slot.IsEmpty && slot.item == arrowItem && slot.count > 0)
                {
                    data.RemoveItemFromSlot(i, 1);
                    data.NotifyChanged();
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Сброс состояния при уничтожении объекта игрока.
        /// </summary>
        private void OnDestroy()
        {
            _isActive = false;
            _isBound = false;
            _arrowSpawnPoint = null;
        }
    }
}