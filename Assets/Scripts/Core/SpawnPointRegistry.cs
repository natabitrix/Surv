// Assets/Scripts/Core/SpawnPointRegistry.cs
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Реестр точек спавна. Предоставляет единый API для получения
    /// точек спавна по региону или по кровати игрока.
    /// Данные о регионах берутся из GameSettings.spawnRegions.
    /// Данные о кроватях — из будущего BedManager (пока заглушка).
    /// </summary>
    public static class SpawnPointRegistry
    {
        /// <summary>
        /// Возвращает все регионы спавна из GameSettings.
        /// Пустой массив, если GameSettings не инициализирован.
        /// </summary>
        public static SpawnRegion[] GetAllRegions()
        {
            var settings = GameAssets.Instance?.GameSettings;
            return settings != null ? settings.spawnRegions : System.Array.Empty<SpawnRegion>();
        }

        /// <summary>
        /// Возвращает регион по ID или null, если не найден.
        /// </summary>
        public static SpawnRegion GetRegion(string regionId)
        {
            if (string.IsNullOrEmpty(regionId)) return null;
            var regions = GetAllRegions();
            return regions.FirstOrDefault(r => r.regionId == regionId);
        }

        /// <summary>
        /// Возвращает случайную точку спавна в указанном регионе.
        /// Если регион не найден или пуст — возвращает defaultSpawnPoint из GameSettings.
        /// </summary>
        public static Vector3 GetRandomSpawnPoint(string regionId)
        {
            var region = GetRegion(regionId);
            if (region != null && region.spawnPoints != null && region.spawnPoints.Length > 0)
                return region.GetRandomPoint();

            var settings = GameAssets.Instance?.GameSettings;
            return settings != null ? settings.defaultSpawnPoint : new Vector3(140f, 15f, 0f);
        }

        /// <summary>
        /// Возвращает точку спавна для нового персонажа (первый вход).
        /// Пока всегда первый регион. В будущем — можно выбирать ближайший
        /// к центру мира или показывать экран выбора сразу.
        /// </summary>
        public static Vector3 GetNewPlayerSpawnPoint()
        {
            var regions = GetAllRegions();
            if (regions != null && regions.Length > 0 
                && regions[0].spawnPoints != null && regions[0].spawnPoints.Length > 0)
            {
                return regions[0].GetRandomPoint();
            }

            var settings = GameAssets.Instance?.GameSettings;
            if (settings != null)
            {
                Debug.Log($"[SpawnPointRegistry] Fallback на defaultSpawnPoint: {settings.defaultSpawnPoint}");
                return settings.defaultSpawnPoint;
            }

            // Абсолютный fallback — НЕ zero, а безопасная высота
            Debug.LogWarning("[SpawnPointRegistry] GameSettings недоступен! Используется абсолютный fallback.");
            return new Vector3(140f, 15f, 0f);
        }
        
        /// <summary>
        /// Разрешает запрос на возрождение в конкретную позицию мира.
        /// Единая точка входа для всех сценариев респавна.
        /// </summary>
        /// <param name="request">Контекст возрождения (регион/кровать/новый игрок).</param>
        /// <returns>Финальная позиция спавна.</returns>
        public static Vector3 Resolve(RespawnRequest request)
        {
            switch (request.Source)
            {
                case RespawnSource.NewPlayer:
                    return GetNewPlayerSpawnPoint();

                case RespawnSource.Region:
                    if (!string.IsNullOrEmpty(request.RegionId))
                        return GetRandomSpawnPoint(request.RegionId);
                    // Fallback, если регион не указан — как новый игрок
                    return GetNewPlayerSpawnPoint();

                case RespawnSource.Bed:
                    // Пока заглушка: возвращаем позицию кровати, если она передана явно.
                    // В будущем здесь будет проверка валидности кровати через BedManager.
                    if (request.BedPosition.HasValue)
                        return request.BedPosition.Value;
                    
                    Debug.LogWarning("[SpawnPointRegistry] Запрос на кровать без позиции! Fallback на регион.");
                    return GetNewPlayerSpawnPoint();

                default:
                    return GetNewPlayerSpawnPoint();
            }
        }
        
        // ==========================================
        // === BEDS (будущее расширение) ===
        // ==========================================

        // TODO: Когда появятся кровати/спальные мешки:
        // public static List<Vector3> GetBedSpawnPoints(string playerId)
        //     → читать из BedManager / сейва кроватей
        // public static bool HasBeds(string playerId)
        //     → true если есть хотя бы одна кровать
        // На карте возрождения: если HasBeds → показать значки кроватей + регионы
        //                       иначе → только регионы
    }
}