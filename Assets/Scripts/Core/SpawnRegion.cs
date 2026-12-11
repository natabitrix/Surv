using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Регион спавна: набор точек в определённой области мира.
    /// Игрок выбирает регион на карте возрождения, конкретная точка — случайная.
    /// </summary>
    [System.Serializable]
    public class SpawnRegion
    {
        [Tooltip("Уникальный ID региона (для сейвов и сети).")]
        public string regionId;

        [Tooltip("Отображаемое название на карте возрождения.")]
        public string displayName;

        [Tooltip("Возможные точки спавна в этом регионе.")]
        public Vector3[] spawnPoints;

        /// <summary>
        /// Возвращает случайную точку спавна из региона.
        /// Если точек нет — возвращает Vector3.zero.
        /// </summary>
        public Vector3 GetRandomPoint()
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
                return Vector3.zero;
            return spawnPoints[UnityEngine.Random.Range(0, spawnPoints.Length)];
        }
    }
}