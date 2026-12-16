// // Assets/Scripts/Creatures/Taming/TamedEnums.cs
// namespace Assets.Scripts.Creatures.Taming
// {
//     /// <summary>
//     /// Отношение прирученного существа к врагам.
//     /// </summary>
//     public enum TamedBehavior
//     {
//         Passive,             // (Пассивный): ничего не делает, даже если его атакуют
//         Flee,                // (Пугливый): убегает когда его атакуют
//         Neutral,             // (Нейтральный): атакует в ответ когда его атакуют
//         AttackOwnerTarget,   // (Атакует цель игрока): атакует только если его хозяин атакует кого-то (помогает атаковать хозяину), или если хозяина атакует кто-то (защищает хозяина)
//         Aggressive           // (Агрессивный): Атакует всех в радиусе
//     }

//     /// <summary>
//     /// Дистанция следования за игроком.
//     /// </summary>
//     public enum FollowDistance
//     {
//         Lowest = 0,   // ~1.5 м
//         Low = 1,      // ~2.5 м
//         Medium = 2,   // ~3.5 м
//         High = 3,     // ~5 м
//         Highest = 4,  // ~7 м
//     }
// }