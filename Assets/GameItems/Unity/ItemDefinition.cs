using Game.Items.Core;
using UnityEngine;

namespace Game.Items.Unity
{
    /// <summary>Serialized item data with resolved Unity assets. Independent of the legacy numeric catalog.</summary>
    public sealed class ItemDefinition : ScriptableObject
    {
        [SerializeField] private ItemDto data = new();
        [SerializeField] private Texture2D icon;
        [SerializeField] private GameObject model;

        /// <summary>Stable item identifier.</summary>
        public string Id => data?.Id;
        /// <summary>Localized name lookup key.</summary>
        public string NameKey => data.NameKey;
        /// <summary>Item grouping.</summary>
        public ItemCategory Category => data.Category;
        /// <summary>Item quality tier.</summary>
        public ItemRarity Rarity => data.Rarity;
        /// <summary>Unit price in copper.</summary>
        public int Price => data.Price;
        /// <summary>Unit weight.</summary>
        public float Weight => data.Weight;
        /// <summary>Whether identical units may stack.</summary>
        public bool Stackable => data.Stackable;
        /// <summary>Resolved inventory texture, if supplied.</summary>
        public Texture2D Icon => icon;
        /// <summary>Resolved prefab or imported model, if supplied.</summary>
        public GameObject Model => model;

        /// <summary>Read a custom stat without allocating a copy of the record.</summary>
        public bool TryGetStat(string key, out string value)
        {
            foreach (var pair in data.Stats)
                if (string.Equals(pair.Key, key, System.StringComparison.OrdinalIgnoreCase))
                {
                    value = pair.Value;
                    return true;
                }
            value = null;
            return false;
        }

        /// <summary>Return an editable copy for workshop use.</summary>
        public ItemDto Export() => data.Copy();

        /// <summary>Apply a prevalidated record and its resolved references together.</summary>
        public void Assign(ItemDto item, Texture2D texture, GameObject prefab)
        {
            data = item.Copy();
            icon = texture;
            model = prefab;
        }
    }
}
