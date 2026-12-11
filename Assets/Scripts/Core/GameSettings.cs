using UnityEngine;

namespace Assets.Scripts.Core
{
    [CreateAssetMenu(fileName = "GameSettings", menuName = "Game/Game Settings")]
    public class GameSettings : ScriptableObject
    {
        [Header("Corpse")]
        public float corpseLifetime = 1800f;
        public float lootBagLifetime = 1800f;

        // ДОБАВЛЕНО (Пункт 11b): размеры инвентарей существ и трупов вынесены из хардкода.
        // Было: 100 в CreatureKnockout.KnockOut и CreatureDeath.CreateCorpse.
        [Header("Creature / Corpse Inventory")]
        [Tooltip("Количество слотов инвентаря существа (нокаутнутого / прирученного).")]
        [Min(1)] public int creatureInventorySize = 100;

        [Tooltip("Количество слотов инвентаря трупа (существа и игрока).")]
        [Min(1)] public int corpseInventorySize = 100;

        [Header("Session Mode")]
        [Tooltip("Если true — проект в режиме мультиплеера. " +
                 "Пауза НЕ останавливает симуляцию, смерть НЕ останавливает время. " +
                 "Если false — синглплеер: пауза ставит Time.timeScale = 0.")]
        public bool isMultiplayer = false;

        [Tooltip("Время, на которое ставится пауза (Time.timeScale) при синглплеерной паузе. " +
                 "0 = полная остановка.")]
        [Range(0f, 1f)] public float singleplayerPauseTimeScale = 0f;

        [Header("Death Screen")]
        [Tooltip("Если true — экран смерти морозит мир (Time.timeScale = 0). " +
                 "В ARK мир продолжает жить, тело падает естественно. " +
                 "Рекомендуется false.")]
        public bool deathScreenFreezesWorld = false;

        [Header("Projectiles")]
        [Tooltip("Время жизни стрелы на земле до исчезновения (сек).")]
        public float arrowLifetime = 300f;

        [Tooltip("Задержка перед возможностью подобрать стрелу после попадания (сек).")]
        public float arrowPickupDelay = 1f;

        [Tooltip("Размер пула стрел (создаются заранее).")]
        public int arrowPoolPrewarm = 20;

        // ==========================================
        // === SPAWN REGIONS ===
        // ==========================================

        [Header("Spawn Regions")]
        [Tooltip("Регионы спавна нового персонажа / после смерти. " +
                 "Каждый регион содержит несколько точек — игрок выберет регион, " +
                 "а конкретная точка определится случайно.")]
        public SpawnRegion[] spawnRegions = new SpawnRegion[]
        {
            new SpawnRegion
            {
                regionId = "beach",
                displayName = "Побережье",
                spawnPoints = new Vector3[]
                {
                    new Vector3(140f, 15f, 0f),
                    new Vector3(160f, 12f, 30f),
                    new Vector3(120f, 14f, -20f)
                }
            },
            new SpawnRegion
            {
                regionId = "forest",
                displayName = "Лес",
                spawnPoints = new Vector3[]
                {
                    new Vector3(300f, 45f, 200f),
                    new Vector3(280f, 50f, 180f)
                }
            }
        };

        /// <summary>
        /// Fallback-точка спавна, если_regions пуст или регион не найден.
        /// </summary>
        [Tooltip("Точка спавна по умолчанию, если регионы не настроены.")]
        public Vector3 defaultSpawnPoint = new Vector3(140f, 15f, 0f);


    }


}