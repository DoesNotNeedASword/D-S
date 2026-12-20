using System;
using System.Collections.Generic;
using Game.Items.Core;
using UnityEngine;

namespace Game.Items.Unity
{
    /// <summary>Case-insensitive index. Runtime overrides never mutate serialized project assets.</summary>
    public sealed class ItemRegistry : IDisposable
    {
        private readonly Dictionary<string, ItemDefinition> items = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<ItemDefinition> owned = new();

        /// <summary>Registered identifiers, for building a session's deterministic game index.</summary>
        public IEnumerable<string> Ids => items.Keys;

        /// <summary>Number of indexed definitions.</summary>
        public int Count => items.Count;

        /// <summary>Build once at startup from the default workshop destination or another Resources folder.</summary>
        public static ItemRegistry LoadResources(string folder = "GameItems")
        {
            var registry = new ItemRegistry();
            foreach (var item in Resources.LoadAll<ItemDefinition>(folder)) registry.items.Add(item.Id, item);
            return registry;
        }

        /// <summary>Allocation-free lookup by logical Id.</summary>
        public bool TryGet(string id, out ItemDefinition definition) => items.TryGetValue(id, out definition);

        internal void Apply(ItemDto item, Texture2D icon, GameObject model)
        {
            if (!TryGet(item.Id, out var definition) || !owned.Contains(definition))
            {
                definition = ScriptableObject.CreateInstance<ItemDefinition>();
                definition.name = item.Id;
                definition.hideFlags = HideFlags.DontSave;
                owned.Add(definition);
                items[item.Id] = definition;
            }
            definition.Assign(item, icon, model);
        }

        /// <summary>Release transient objects only. Providers retain ownership of icons and models.</summary>
        public void Dispose()
        {
            foreach (var item in owned)
                if (Application.isPlaying) UnityEngine.Object.Destroy(item);
                else UnityEngine.Object.DestroyImmediate(item);
            owned.Clear();
            items.Clear();
        }
    }

    /// <summary>Main-thread asset providers. Supply preloaded Addressables, Resources or a sandboxed mod index.</summary>
    public sealed class ItemAssetResolver
    {
        private readonly Func<string, Texture2D> icons;
        private readonly Func<string, GameObject> models;
        private readonly Func<string, bool> allowed;

        /// <summary>Provide an explicit key allowlist. Do not interpret untrusted keys as file paths.</summary>
        public ItemAssetResolver(Func<string, Texture2D> icons, Func<string, GameObject> models, Func<string, bool> allowed)
        {
            this.icons = icons ?? throw new ArgumentNullException(nameof(icons));
            this.models = models ?? throw new ArgumentNullException(nameof(models));
            this.allowed = allowed ?? throw new ArgumentNullException(nameof(allowed));
        }

        /// <summary>Resolve optional references or reject this row before either reference is assigned.</summary>
        public (Texture2D icon, GameObject model) Resolve(ItemDto item) =>
            (Load(item.IconKey, icons), Load(item.ModelKey, models));

        private T Load<T>(string key, Func<string, T> provider) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!allowed(key)) throw new InvalidOperationException("Запрещённый ключ " + key);
            var asset = provider(key);
            if (!asset) throw new InvalidOperationException("Не найден " + typeof(T).Name + " — " + key);
            return asset;
        }
    }

    /// <summary>In-memory destination. Bound input before decoding (ItemInput.Snapshot) and supply trusted loaders.</summary>
    public sealed class RuntimeItemSink : IItemSink
    {
        private readonly ItemRegistry registry;
        private readonly ItemAssetResolver assets;

        /// <summary>Bind a target and an explicit asset policy.</summary>
        public RuntimeItemSink(ItemRegistry registry, ItemAssetResolver assets)
        {
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
        }

        /// <inheritdoc/>
        public ItemChange Prepare(ItemDto item)
        {
            // Provider failures are isolated by the pipeline's per-row preflight boundary.
            var (icon, model) = assets.Resolve(item);
            return new ItemChange(registry.TryGet(item.Id, out _), () => registry.Apply(item, icon, model));
        }

        /// <inheritdoc/>
        public void Flush() { }
    }
}
