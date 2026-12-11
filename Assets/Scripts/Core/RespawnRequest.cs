// Assets/Scripts/Core/RespawnRequest.cs
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Источник точки возрождения.
    /// </summary>
    public enum RespawnSource
    {
        /// <summary>Первый вход нового персонажа (или дефолт).</summary>
        NewPlayer,
        
        /// <summary>Выбор региона спавна из GameSettings.</summary>
        Region,
        
        /// <summary>Возрождение у кровати/спального мешка игрока (будущее).</summary>
        Bed
    }

    /// <summary>
    /// Контейнер запроса на возрождение.
    /// Формируется UI экрана смерти или оркестратором при первом входе.
    /// Передается в SpawnPointRegistry.Resolve() для получения финальной позиции.
    /// </summary>
    public struct RespawnRequest
    {
        /// <summary>Тип источника возрождения.</summary>
        public RespawnSource Source;

        /// <summary>ID региона (актуально только если Source == Region).</summary>
        public string RegionId;

        /// <summary>Позиция кровати (актуально только если Source == Bed).</summary>
        public Vector3? BedPosition;

        // === Статические фабрики для удобства ===

        /// <summary>Запрос для нового персонажа или дефолтного респавна.</summary>
        public static RespawnRequest ForNewPlayer() => new RespawnRequest
        {
            Source = RespawnSource.NewPlayer
        };

        /// <summary>Запрос для возрождения в выбранном регионе.</summary>
        public static RespawnRequest ForRegion(string regionId) => new RespawnRequest
        {
            Source = RespawnSource.Region,
            RegionId = regionId
        };

        /// <summary>Запрос для возрождения у конкретной кровати.</summary>
        public static RespawnRequest ForBed(Vector3 bedPos) => new RespawnRequest
        {
            Source = RespawnSource.Bed,
            BedPosition = bedPos
        };
    }
}