// Assets/Scripts/Player/Profile/LocalProfile.cs
using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Assets.Scripts.Player.Profile
{
    /// <summary>
    /// Локальная привязка устройства к персонажу.
    /// Один файл LocalProfile.json на устройство (в своей папке).
    /// GUID — единственный источник истины для имени сейва и сетевого ID.
    /// 
    /// Для тестирования на одной машине (хост в билде + клиент в редакторе)
    /// используем разные папки: Player/ (билд) и Player_Editor/ (редактор).
    /// </summary>
    public static class LocalProfile
    {
        [Serializable]
        public class Data
        {
            public string characterId = "";
            public string displayName = "";
            public long createdAtUtc;
            public long lastSeenAtUtc;
            public int schemaVersion = 1;
        }

        private static Data _cached;
        private static bool _loaded;

        // === НОВОЕ: разделение папок для билда и редактора ===
        public static string SaveDirectory =>
            Path.Combine(Application.persistentDataPath,
                Application.isEditor ? "Player_Editor" : "Player");

        private static string FilePath =>
            Path.Combine(SaveDirectory, "LocalProfile.json");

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
                EnsureDirectoryExists();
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

        public static Data Create(string displayName)
        {
            EnsureDirectoryExists();
            var data = new Data
            {
                characterId = Guid.NewGuid().ToString("N"),
                displayName = string.IsNullOrWhiteSpace(displayName)
                    ? "Survivor" : displayName.Trim(),
                createdAtUtc = Now(),
                lastSeenAtUtc = Now()
            };
            _cached = data;
            _loaded = true;
            Save();
            Debug.Log($"[LocalProfile] Создан персонаж {data.displayName} ({data.characterId}) в {SaveDirectory}");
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
            try
            {
                EnsureDirectoryExists();
                File.WriteAllText(FilePath,
                    JsonConvert.SerializeObject(_cached, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalProfile] Ошибка записи: {e.Message}");
            }
        }

        public static void Clear()
        {
            _cached = null;
            _loaded = true;
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError($"[LocalProfile] Ошибка удаления: {e.Message}");
            }
        }

        private static void EnsureDirectoryExists()
        {
            if (!Directory.Exists(SaveDirectory))
                Directory.CreateDirectory(SaveDirectory);
        }

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}