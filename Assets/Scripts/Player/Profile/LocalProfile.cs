// Assets/Scripts/Player/Profile/LocalProfile.cs
using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Assets.Scripts.Player.Profile
{
    /// <summary>
    /// Локальная привязка устройства к персонажу.
    /// characterId создаётся ОДИН раз и живёт, пока игрок сам не удалит персонажа.
    /// Статы/инвентарь тут НЕ хранятся — они в Player_&lt;characterId&gt;.save.
    /// </summary>
    public static class LocalProfile
    {
        [Serializable]
        public class Data
        {
            public string characterId = "";
            public string displayName = "";
            public long createdAtUtc;      // Unix seconds
            public long lastSeenAtUtc;     // для будущего auto-decay имущества
            public int schemaVersion = 1;
        }

        private static Data _cached;
        private static bool _loaded;

        private static string FilePath =>
            Path.Combine(Application.persistentDataPath, "LocalProfile.json");

        public static bool HasCharacter => !string.IsNullOrEmpty(Current?.characterId);
        public static string CharacterId => Current?.characterId ?? "";
        public static string DisplayName => Current?.displayName ?? "";

        public static Data Current
        {
            get
            {
                if (!_loaded) Load();
                return _cached;
            }
        }

        public static void Load()
        {
            _loaded = true;
            _cached = null;
            try
            {
                if (!File.Exists(FilePath)) return;
                var data = JsonConvert.DeserializeObject<Data>(File.ReadAllText(FilePath));
                if (data == null || string.IsNullOrEmpty(data.characterId)) return;
                _cached = data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalProfile] Ошибка чтения профиля: {e.Message}");
            }
        }

        /// <summary>Создаёт нового персонажа. Вызывается ТОЛЬКО с экрана создания.</summary>
        public static Data Create(string displayName)
        {
            var data = new Data
            {
                characterId = Guid.NewGuid().ToString("N"), // 32 hex, безопасен для имён файлов
                displayName = string.IsNullOrWhiteSpace(displayName) ? "Survivor" : displayName.Trim(),
                createdAtUtc = Now(),
                lastSeenAtUtc = Now()
            };
            _cached = data;
            _loaded = true;
            Save();
            Debug.Log($"[LocalProfile] Создан персонаж {data.displayName} ({data.characterId})");
            return data;
        }

        public static void Touch()
        {
            if (_cached == null) return;
            _cached.lastSeenAtUtc = Now();
            Save();
        }

        public static void Save()
        {
            if (_cached == null) return;
            try { File.WriteAllText(FilePath, JsonConvert.SerializeObject(_cached, Formatting.Indented)); }
            catch (Exception e) { Debug.LogError($"[LocalProfile] Ошибка записи: {e.Message}"); }
        }

        /// <summary>Удаляет локальную привязку. Файлы персонажа удаляет CharacterService.</summary>
        public static void Clear()
        {
            _cached = null;
            _loaded = true;
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (Exception e) { Debug.LogError($"[LocalProfile] Ошибка удаления: {e.Message}"); }
        }

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}