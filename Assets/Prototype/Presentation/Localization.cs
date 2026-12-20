using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed class Localization
    {
        [Serializable] private sealed class Table
        {
            public string code = "";
            public Entry[] entries = Array.Empty<Entry>();
        }
        [Serializable] private sealed class Entry { public string key = "", ru = "", en = "", text = ""; }

        private readonly Dictionary<string, Dictionary<string, string>> languages =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> order = new();
        public string Code { get; private set; }

        public Localization() : this(PlayerPrefs.GetString("prototype.locale",
            PlayerPrefs.GetInt("prototype.ru", 1) == 1 ? "ru" : "en"), Application.streamingAssetsPath, Application.persistentDataPath) { }

        internal Localization(string code, params string[] roots)
        {
            var ru = Language("ru");
            var en = Language("en");
            foreach (string table in new[] { "PrototypeStrings", "MarketStrings" })
            {
                var asset = Resources.Load<TextAsset>(table);
                foreach (var entry in JsonUtility.FromJson<Table>(asset.text).entries)
                {
                    ru.Add(entry.key, entry.ru);
                    en.Add(entry.key, entry.en);
                }
            }
            foreach (string root in roots) LoadPacks(Path.Combine(root, "Localization"));
            Code = languages.ContainsKey(code) ? code : "en";
        }

        private Dictionary<string, string> Language(string code)
        {
            if (!languages.TryGetValue(code, out var table))
            {
                languages.Add(code, table = new Dictionary<string, string>());
                order.Add(code);
            }
            return table;
        }

        private void LoadPacks(string folder)
        {
            if (!Directory.Exists(folder)) return;
            string[] files;
            try { files = Directory.GetFiles(folder, "*.json"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning(e.Message);
                return;
            }
            Array.Sort(files, StringComparer.Ordinal);
            foreach (var path in files)
            {
                try
                {
                    var pack = JsonUtility.FromJson<Table>(File.ReadAllText(path));
                    if (string.IsNullOrWhiteSpace(pack?.code) || pack.entries == null || pack.entries.Length == 0)
                        throw new ArgumentException("Expected code and entries");
                    var table = Language(pack.code.Trim().ToLowerInvariant());
                    foreach (var entry in pack.entries)
                        if (entry != null && !string.IsNullOrWhiteSpace(entry.key) && !string.IsNullOrEmpty(entry.text))
                            table[entry.key] = entry.text;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Debug.LogWarning($"Localization {path} — {e.Message}");
                }
            }
        }

        public string Text(string key, params object[] values)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (!languages[Code].TryGetValue(key, out string value) || string.IsNullOrEmpty(value))
            {
                if (key == "settings.locale") return Code.ToUpperInvariant();
                if (!languages["en"].TryGetValue(key, out value)) return key;
            }
            if (values.Length == 0) return value;
            try { return string.Format(value, values); }
            catch (FormatException)
            {
                if (!languages["en"].TryGetValue(key, out var fallback)) return key;
                try { return string.Format(fallback, values); }
                catch (FormatException) { return key; }
            }
        }

        public string ItemName(int item)
        {
            if (!Catalog.Valid(item)) return Text("hud.empty");
            var asset = Catalog.Get(item).Asset;
            string value = Text(asset.NameKey);
            return value == asset.NameKey ? asset.Id : value;
        }

        public void Toggle()
        {
            Code = order[(order.IndexOf(Code) + 1) % order.Count];
            PlayerPrefs.SetString("prototype.locale", Code);
            PlayerPrefs.Save();
        }
    }
}
