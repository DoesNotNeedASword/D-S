using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game.Items.Core;
using Game.Items.Unity;
using UnityEditor;
using UnityEngine;

namespace Game.Items.Editor
{
    /// <summary>Editor destination indexed by logical identity inside one project folder.</summary>
    public sealed class AssetDatabaseItemSink : IItemSink
    {
        /// <summary>Definitions here are visible to ItemRegistry.LoadResources().</summary>
        public const string DefaultFolder = "Assets/Resources/GameItems";
        private readonly string folder;
        private readonly Dictionary<string, ItemDefinition> index = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> duplicateIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> keys = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> planned = new(StringComparer.OrdinalIgnoreCase);
        private readonly ItemAssetResolver resolver;

        /// <summary>Scan once per import. No assets or folders are created during preflight.</summary>
        public AssetDatabaseItemSink(string folder = DefaultFolder)
        {
            this.folder = folder.Trim().TrimEnd('/');
            if (!this.folder.StartsWith("Assets/", StringComparison.Ordinal) || !SafeKey(this.folder))
                throw new ArgumentException("Нужна папка внутри Assets");
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                paths.Add(path);
                int start = path.LastIndexOf("/Resources/", StringComparison.OrdinalIgnoreCase);
                if (start < 0 || !Path.HasExtension(path)) continue;
                string key = path.Substring(start + "/Resources/".Length);
                key = key.Substring(0, key.Length - Path.GetExtension(key).Length);
                if (keys.ContainsKey(key)) keys[key] = null;
                else keys.Add(key, path);
            }
            resolver = new ItemAssetResolver(Load<Texture2D>, Load<GameObject>, SafeKey);
            if (!AssetDatabase.IsValidFolder(this.folder)) return;
            foreach (var guid in AssetDatabase.FindAssets("t:ItemDefinition", new[] { this.folder }))
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (!item || string.IsNullOrWhiteSpace(item.Id)) continue;
                if (!index.TryAdd(item.Id.Trim(), item)) duplicateIds.Add(item.Id.Trim());
            }
        }

        private static bool SafeKey(string key)
        {
            if (key.Contains("\\") || key.Contains(":") || key.StartsWith("/", StringComparison.Ordinal)) return false;
            foreach (var part in key.Split('/'))
                if (part == "." || part == ".." || string.IsNullOrWhiteSpace(part) || part != part.TrimEnd(' ', '.')
                    || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            return true;
        }

        private T Load<T>(string key) where T : UnityEngine.Object
        {
            string path = key;
            if (!key.StartsWith("Assets/", StringComparison.Ordinal))
            {
                if (!keys.TryGetValue(key, out path)) return null;
                if (path == null) throw new InvalidOperationException("Неоднозначный ключ Resources — " + key);
            }
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }

        private static string FileName(string id)
        {
            var name = new StringBuilder("item_");
            foreach (char c in id)
            {
                if (name.Length >= 53) break;
                name.Append(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' ? c : '_');
            }
            return name + "_" + Hash128.Compute(id.ToUpperInvariant()) + ".asset";
        }

        /// <inheritdoc/>
        public ItemChange Prepare(ItemDto item)
        {
            if (duplicateIds.Contains(item.Id)) throw new InvalidOperationException("Несколько ассетов с таким Id");
            var (icon, model) = resolver.Resolve(item);
            bool exists = index.TryGetValue(item.Id, out var current);
            string path = exists ? AssetDatabase.GetAssetPath(current) : folder + "/" + FileName(item.Id);
            if (!exists && (paths.Contains(path) || File.Exists(path) ||
                planned.TryGetValue(path, out var other) && !StringComparer.OrdinalIgnoreCase.Equals(other, item.Id)))
                throw new InvalidOperationException("Путь уже занят — " + path);
            planned[path] = item.Id;
            return new ItemChange(exists, () =>
            {
                if (!exists)
                {
                    EnsureFolder();
                    if (File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path))
                        throw new IOException("Путь уже занят — " + path);
                    current = ScriptableObject.CreateInstance<ItemDefinition>();
                    current.Assign(item, icon, model);
                    AssetDatabase.CreateAsset(current, path);
                    if (!AssetDatabase.Contains(current)) throw new IOException("Не удалось создать " + path);
                    index[item.Id] = current;
                    paths.Add(path);
                }
                else
                {
                    Undo.RecordObject(current, "Update item");
                    current.Assign(item, icon, model);
                }
                EditorUtility.SetDirty(current);
            });
        }

        private void EnsureFolder()
        {
            string path = "Assets";
            foreach (var part in folder.Substring(7).Split('/'))
            {
                string next = path + "/" + part;
                if (!AssetDatabase.IsValidFolder(next))
                {
                    if (File.Exists(next) || paths.Contains(next)) throw new IOException("Путь уже занят — " + next);
                    string guid = AssetDatabase.CreateFolder(path, part);
                    if (AssetDatabase.GUIDToAssetPath(guid) != next) throw new IOException("Не удалось создать " + next);
                }
                path = next;
            }
        }

        /// <inheritdoc/>
        public void Flush() => AssetDatabase.SaveAssets();
    }
}
