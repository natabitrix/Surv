// Assets/Scripts/Player/PlayerItemHandler.cs
using UnityEngine;
using Assets.Scripts.Core;
using Assets.Scripts.Items;
using Assets.Scripts.UI.Notifications;
using Unity.Netcode;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Подбор предметов в инвентарь СВОЕГО игрока и удаление предметов из мира.
    /// Начисляет опыт за подбор, показывает уведомления, сохраняет прогресс.
    /// Компонент пассивен: в Awake только кэш ссылок своего объекта,
    /// разрешение операций выдаёт оркестратор PlayerInitializer через Bind()/Activate().
    /// </summary>
    public class PlayerItemHandler : MonoBehaviour
    {
        private PlayerProgress _progress;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — прогресс своего игрока привязан.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — подбор разрешён (данные загружены).</summary>
        public bool IsActive => _isActive;

        /// <summary>
        /// Только кэш компонентов СВОЕГО объекта игрока.
        /// Никаких обращений к PlayerController.LocalPlayer: на хосте живут болванчики
        /// клиентов, и через LocalPlayer они получили бы инвентарь и сейв хоста.
        /// </summary>
        private void Awake()
        {
            _progress = GetComponent<PlayerProgress>();

            if (_progress == null)
                Debug.LogError("[PlayerItemHandler] PlayerProgress not found on this player!", this);
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка прогресса своего игрока. Только сохранение ссылки.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerProgress progress)
        {
            _progress = progress != null ? progress : _progress;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: разрешает подбор предметов.
        /// Вызывать ПОСЛЕ LoadData()/ApplyVisualsAndStats(), иначе подобранный предмет
        /// попадёт в контейнер, который затем очистится при загрузке сейва.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _progress == null)
            {
                Debug.LogError("[PlayerItemHandler] Activate вызван до Bind()!", this);
                return;
            }

            _isActive = true;
        }

        /// <summary>
        /// Запрещает подбор. Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
        }

        /// <summary>
        /// Добавляет предмет в инвентарь своего игрока, начисляет опыт и сохраняет прогресс.
        /// Работает только у активного локального игрока после загрузки данных.
        /// </summary>
        /// <param name="item">Подбираемый предмет.</param>
        /// <param name="amount">Запрошенное количество.</param>
        /// <param name="durability">Прочность. -2 — взять дефолтную для предмета.</param>
        /// <returns>True, если хотя бы одна единица была добавлена.</returns>
        public bool PickupItem(Item item, int amount = 1, float durability = -2f)
        {
            if (item == null || amount <= 0) return false;
            if (!_isActive || _progress == null) return false;

            // === СЕТЕВОЙ ПУТЬ: оптимистично + RPC ===
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
            {
                // Оптимистично: применяем локально мгновенно
                int added = _progress.AddItemToPlayerInventory(item, amount, durability);
                if (added <= 0)
                {
                    NotificationManager.Instance?.Show("Инвентарь полон", null);
                    return false;
                }

                // Шлём RPC на сервер
                var invNetState = GetComponent<PlayerInventoryNetworkState>();
                if (invNetState != null && invNetState.IsSpawned)
                {
                    float finalDurability = (durability == -2f)
                        ? (item.hasDurability ? item.maxDurability : -1f)
                        : durability;
                    invNetState.RequestAddItemServerRpc(item.Id, added, finalDurability);
                    // === СОХРАНЯЕМ ЛОКАЛЬНО (клиент в MP пишет свой сейв) ===
                    _progress.Save("PlayerItemHandler.PickupItem.Network");
                }

                // Опыт и уведомление — локально (сервер не начисляет XP за подбор)
                if (item.experienceOnPickup > 0)
                    _progress.AddExperience(item.experienceOnPickup * added);

                string text = added == amount
                    ? $"Добавлено: {added}x {item.itemName}"
                    : $"Добавлено: {added}x {item.itemName} (часть не влезла)";
                NotificationManager.Instance?.Show(text, item.icon);
                return true;
            }

            // === СИНГЛПЛЕЕР / ХОСТ: старая логика ===
            int addedLocal = _progress.AddItemToPlayerInventory(item, amount, durability);
            if (addedLocal <= 0)
            {
                NotificationManager.Instance?.Show("Инвентарь полон", null);
                return false;
            }

            if (item.experienceOnPickup > 0)
                _progress.AddExperience(item.experienceOnPickup * addedLocal);

            string textLocal = addedLocal == amount
                ? $"Добавлено: {addedLocal}x {item.itemName}"
                : $"Добавлено: {addedLocal}x {item.itemName} (часть не влезла)";

            NotificationManager.Instance?.Show(textLocal, item.icon);

            _progress.Save("PlayerItemHandler.PickupItem");

            return true;
        }

        /// <summary>
        /// Удаляет объект предмета из мира: снимает регистрацию структуры и уничтожает GameObject.
        /// Прогресс сохраняется, только если объект действительно был удалён.
        /// </summary>
        /// <param name="obj">Удаляемый объект мира.</param>
        /// <returns>True, если объект был уничтожен.</returns>
        public bool DestroyItem(GameObject obj)
        {
            if (obj == null) return false;
            if (!_isActive) return false;

            WorldManager.Instance?.UnregisterStructure(obj);
            Destroy(obj);

            _progress?.Save("PlayerItemHandler.DestroyItem");
            return true;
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