using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Local, offline JSON saves in Application.persistentDataPath.
    /// Each file carries a checksum so casual hand-editing is detected; a write goes
    /// to a temp file first and keeps a backup, so a crash cannot corrupt the save.
    /// Note: a checksum only discourages edits. Anything that must be trusted online
    /// (rewards, leaderboards) has to be validated by a server later.
    /// </summary>
    public static class SaveSystem
    {
        const string Salt = "vx-local-save-v1";

        [Serializable]
        class Envelope { public string data; public string hash; }

        public static string FolderPath => Application.persistentDataPath;
        static string PathFor(string name) => System.IO.Path.Combine(FolderPath, name + ".json");

        public static bool LastLoadWasTampered { get; private set; }

        public static void Save<T>(string name, T value)
        {
            try
            {
                string json = JsonUtility.ToJson(value);
                var env = new Envelope { data = json, hash = Hash(json) };
                string path = PathFor(name);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(env));
                if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Could not save {name}: {e.Message}");
            }
        }

        public static T Load<T>(string name) where T : class, new()
        {
            LastLoadWasTampered = false;
            foreach (string path in new[] { PathFor(name), PathFor(name) + ".bak" })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var env = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
                    if (env == null || string.IsNullOrEmpty(env.data)) continue;
                    if (env.hash != Hash(env.data))
                    {
                        LastLoadWasTampered = true;
                        Debug.LogWarning($"[Save] Checksum mismatch in {name}; the file was edited outside the game.");
                    }
                    var value = JsonUtility.FromJson<T>(env.data);
                    if (value != null) return value;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Save] Could not read {path}: {e.Message}");
                }
            }
            return new T();
        }

        public static void Delete(string name)
        {
            foreach (string p in new[] { PathFor(name), PathFor(name) + ".bak" })
                if (File.Exists(p)) File.Delete(p);
        }

        static string Hash(string s)
        {
            using var sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(Salt + s + Salt));
            return Convert.ToBase64String(bytes);
        }
    }
}
