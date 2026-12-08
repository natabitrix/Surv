// Assets/Scripts/Player/Profile/CharacterService.cs
using System;
using System.IO;
using UnityEngine;

namespace Assets.Scripts.Player.Profile
{
    public static class CharacterService
    {
        private static string Root => Application.persistentDataPath;

        public static string PlayerSavePath(string id) =>
            Path.Combine(Root, $"Player_{id}.save");

        public static bool CharacterSaveExists(string id) =>
            !string.IsNullOrEmpty(id) && File.Exists(PlayerSavePath(id));

        /// <summary>Сколько прирученных/нокаутнутых принадлежит персонажу (для текста подтверждения).</summary>
        public static int CountOwnedCreatures(string id)
        {
            string dir = Path.Combine(Root, "Taming");
            if (!Directory.Exists(dir) || string.IsNullOrEmpty(id)) return 0;

            int count = 0;
            foreach (var file in Directory.GetFiles(dir, "taming_*.save"))
            {
                try
                {
                    // дешёвая проверка без десериализации всего объекта
                    if (File.ReadAllText(file).Contains($"\"ownerPlayerId\": \"{id}\"")) count++;
                }
                catch { /* битый файл — пропускаем */ }
            }
            return count;
        }

        /// <summary>
        /// Полное удаление персонажа: профиль + прирученные + локальная привязка.
        /// Как в ARK: создание нового = потеря персонажа и всего его имущества.
        /// </summary>
        public static void DeleteCharacter(string id, bool deleteCreatures = true)
        {
            if (string.IsNullOrEmpty(id)) return;

            // 1. Сейв персонажа (+ бэкап, если появится)
            TryDelete(PlayerSavePath(id));
            TryDelete(PlayerSavePath(id) + ".bak");

            // 2. Прирученные и нокаутнутые
            if (deleteCreatures)
            {
                string dir = Path.Combine(Root, "Taming");
                if (Directory.Exists(dir))
                {
                    foreach (var file in Directory.GetFiles(dir, "taming_*.save"))
                    {
                        try
                        {
                            if (File.ReadAllText(file).Contains($"\"ownerPlayerId\": \"{id}\""))
                                File.Delete(file);
                        }
                        catch (Exception e) { Debug.LogWarning($"[CharacterService] {file}: {e.Message}"); }
                    }
                }
            }

            // 3. Локальная привязка
            if (LocalProfile.CharacterId == id) LocalProfile.Clear();

            Debug.Log($"[CharacterService] Персонаж {id} удалён.");
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Debug.LogWarning($"[CharacterService] Не удалён {path}: {e.Message}"); }
        }
    }
}