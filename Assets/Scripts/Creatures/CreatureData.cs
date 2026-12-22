using UnityEngine;
using Assets.Scripts.Items;
using Assets.Scripts.Corpses;
using Assets.Scripts.Audio;
using Assets.Scripts.Loot;

namespace Assets.Scripts.Creatures
{
    public enum CreatureBehaviorType
    {
        Aggressive,   // (Агрессивный): атакует всегда
        Territorial,  // (Нейтральный): атакует в ответ когда его атакуют
        Skittish,     // (Пугливый): убегает когда его атакуют
        Timid         // (Робкий): убегает когда его атакуют или когда рядом с ним
    }

    /// <summary>
    /// Отношение прирученного существа к врагам.
    /// </summary>
    public enum TamedBehavior
    {
        Passive,             // (Пассивный): ничего не делает, даже если его атакуют
        Flee,                // (Пугливый): убегает когда его атакуют
        Neutral,             // (Нейтральный): атакует в ответ когда его атакуют
        AttackOwnerTarget,   // (Атакует цель игрока): атакует только если его хозяин атакует кого-то (помогает атаковать хозяину), или если хозяина атакует кто-то (защищает хозяина)
        Aggressive           // (Агрессивный): Атакует всех в радиусе
    }

    /// <summary>
    /// Дистанция следования за игроком.
    /// </summary>
    public enum FollowDistance
    {
        Lowest,   // ~1.5 м
        Low,      // ~2.5 м
        Medium,   // ~3.5 м
        High,     // ~5 м
        Highest,  // ~7 м
    }

    /// <summary>
    /// Команды прирученного.
    /// </summary>
    public enum TamedCommand
    {
        SetFollowing,       // Следование
        SetWandering,       // Блуждание
        SetMating,          // Спаривание
        SetTamedBehavior,   // Отношение к врагу 
        SetFollowDistance,  // Дистанция следования
        Unclaim             // Снять клеймо
    }

    // // TODO: вынести все команды и действия в енумы сюда или отдельно в общие енумы   
    // public enum TamedAction
    // {
    //     Pickup,  // Подобрать (посадить на плечо, взять в руки)
    //     Ride,    // Оседлать
    //     Unclaim, // Снять клеймо прирученного
    // }

    // public static class TamedAction
    // {
    //     public const string Pickup = "pick_up";
    //     public const string Ride = "ride";
    //     public const string Unclaim = "unclaim";
    // }

    [System.Serializable]
    public struct TamingFoodPreference
    {
        public Item food;
        public float progressAmount;
    }

    [System.Serializable]
    public class BaseStats
    {
        public int level = 1;
        public float maxHealth = 1000f;
        public float maxStamina = 100f;
        public float maxFood = 100f;
        public float maxOxygen = 100f;
        public float maxWeight = 100f;
        public float maxSpeed = 2f;
        public float maxDamage = 10f;
        public float maxTorpor = 100f;
    }

    [System.Serializable]
    public class CombatProps
    {
        [Tooltip("Радиус, в котором существо замечает врагов и начинает агрессию.")]
        public float aggressionRadius = 30f;

        [Tooltip("Дистанция, с которой существо может нанести удар.")]
        public float attackRange = 2f;

        [Tooltip("Кулдаун между ударами (сек).")]
        public float attackCooldown = 2f;

        [Tooltip("Максимальная дистанция погони Territorial за обидчиком. " +
                 "Если обидчик убежал дальше этого расстояния — погоня прекращается.")]
        public float territorialChaseRadius = 25f;

        [Tooltip("Радиус, в котором AttackOwnerTarget реагирует на цели хозяина " +
                 "(защита хозяина и помощь в атаке).")]
        public float ownerProtectRadius = 15f;
    }


    [System.Serializable]
    public class RiddenProps
    {
        public float rideAttackCooldown = 0.8f;
    }


    [CreateAssetMenu(fileName = "Creature_", menuName = "Game/Creature Data")]
    public class CreatureData : ScriptableObject
    {
        [Header("Идентификация")]
        public string creatureId;
        public string displayName;
        public Sprite icon;
        // [TextArea(2, 4)] public string description;
        public GameObject prefab;

        public CreatureBehaviorType behaviorType = CreatureBehaviorType.Territorial;

        [Header("Базовые статы")]
        public BaseStats baseStats = new();

        [Header("Общая боевка")]
        public CombatProps combatProps = new();

        [Header("Верхом: свойства")]
        public RiddenProps riddenProps = new();

        [Header("Приручение и Еда")]
        public bool tamable = false;
        public bool tamableKO = false;
        public bool tamablePassive = false;

        public TamingFoodPreference[] tamingFoodPreferences;

        public float torporRecoveryRate = 1f;
        public float foodDrainRateKnockedOut = 0.5f;
        public float foodDrainRateTamed = 0.1f;
        public float foodDrainRateDamaged = 1.0f;

        [Range(0f, 1f)] public float foodEatThresholdPercent = 0.5f;
        public float starvationDamagePerSecond = 1f;

        [Header("Лут и Добыча")]
        public LootEntry[] inventoryLootTable;
        public Corpse.ResourceDrop[] harvestDrops;
        public int maxHarvestHits = 5;

        [Header("Звуки и Эффекты")]
        public AudioClip footstepClip;
        [Range(0, 1)] public float footstepVolume = 0.5f;
        public AudioClip attackClip;
        [Range(0, 1)] public float attackVolume = 0.5f;
        public AudioClip takeDamageClip;
        [Range(0, 1)] public float takeDamageVolume = 0.5f;
        public AudioClip deathClip;
        [Range(0, 1)] public float deathVolume = 0.5f;
        public ParticleSystem damageEffect;
        public ImpactType impactType = ImpactType.Flesh;

        [Header("Ограничения")]
        public bool canBePickedUp = false;
        public bool canBeRidden = false;

    }
}