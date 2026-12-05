// Assets/Scripts/UI/HUDView.cs
using System.Collections.Generic;
using UnityEngine;
using Assets.Scripts.Core;
using Assets.Scripts.Player;

namespace Assets.Scripts.UI
{
    /// <summary>
    /// Представление HUD. Живёт на корне префаба HUD.
    /// Хранит внутренние ссылки (назначаются в префабе) и умеет
    /// создавать/обновлять строки статов и показывать/скрывать себя.
    /// Не решает, когда появляться и для какого игрока — это делает HUDManager.
    /// </summary>
    public class HUDView : MonoBehaviour
    {
        [Header("Внутренние ссылки (назначаются в префабе)")]
        [Tooltip("Контейнер, в который будут добавляться строки статов. Должен быть внутри этого префаба.")]
        [SerializeField] private GameObject statContainer;

        [Tooltip("Префаб одной строки стата (содержит компонент StatUI).")]
        [SerializeField] private StatUI statPrefab;

        [Tooltip("Корневой Canvas HUD. Используется для показа/скрытия. Если не назначен, " +
                 "SetVisible будет включать/выключать весь GameObject.")]
        [SerializeField] private Canvas canvas;

        private readonly List<StatUI> _stats = new();
        private PlayerProgress _progress;
        private PlayerSurvivalSystem _survival;

        private static readonly StatType[] HUDStatTypes =
        {
            StatType.Health,
            StatType.Stamina,
            StatType.Food,
            StatType.Water,
            StatType.Weight,
            StatType.XP,
            StatType.Oxygen
        };

        /// <summary>
        /// Инициализация HUD системами конкретного (локального) игрока.
        /// Можно вызывать повторно при смене/респавне игрока — старые строки пересоздадутся,
        /// а StatUI переподпишутся на новые системы.
        /// </summary>
        /// <param name="progress">Система прогресса игрока (уровни, статы, опыт).</param>
        /// <param name="survival">Система выживания игрока (здоровье, голод, кислород и т.д.).</param>
        public void Initialize(PlayerProgress progress, PlayerSurvivalSystem survival)
        {
            _progress = progress;
            _survival = survival;
            Rebuild();
        }

        /// <summary>
        /// Показывает или скрывает HUD. Если назначен Canvas — управляет им,
        /// иначе включает/выключает весь GameObject.
        /// </summary>
        /// <param name="visible">true — показать, false — скрыть.</param>
        public void SetVisible(bool visible)
        {
            if (canvas != null)
                canvas.gameObject.SetActive(visible);
            else
                gameObject.SetActive(visible);
        }

        /// <summary>
        /// Принудительно обновляет все строки статов.
        /// Обычно не требуется: строки сами подписаны на события систем игрока.
        /// </summary>
        public void Refresh()
        {
            foreach (var row in _stats)
                row.Refresh();
        }

        /// <summary>
        /// Пересоздаёт строки статов под текущие ссылки на системы игрока.
        /// Вызывается из Initialize.
        /// </summary>
        private void Rebuild()
        {
            if (statPrefab == null || statContainer == null)
            {
                Debug.LogError("[HUDView] statPrefab or statContainer is not assigned!");
                return;
            }

            // Чистим старые строки
            foreach (Transform child in statContainer.transform)
                Destroy(child.gameObject);
            _stats.Clear();

            foreach (var stat in HUDStatTypes)
            {
                var row = Instantiate(statPrefab, statContainer.transform);
                // statType назначаем ДО Initialize, чтобы StatUI прочитал правильный конфиг
                row.statType = stat;
                row.Initialize(_progress, _survival);
                _stats.Add(row);
            }
        }

        private void OnDestroy()
        {
            _stats.Clear();
        }
    }
}