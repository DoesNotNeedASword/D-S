using System;
using System.Collections.Generic;
using System.IO;

namespace Game.Items.Core
{
    /// <summary>Stable names in schema 1. Append new members to preserve serialized assets.</summary>
    public enum ItemCategory { Weapon, Armor, Consumable, Ingredient, Ammunition, Misc }

    /// <summary>Rarity tier, independent of category.</summary>
    public enum ItemRarity { Common, Uncommon, Rare, Epic, Legendary }

    /// <summary>Extensible scalar stored as text without locale-dependent conversions.</summary>
    [Serializable]
    public sealed class ItemStat
    {
        /// <summary>Unique stat identifier within the item.</summary>
        public string Key;
        /// <summary>Raw scalar value, interpreted by the consuming system.</summary>
        public string Value;
    }

    /// <summary>Portable, serializable authoring data. No scene objects or file handles.</summary>
    [Serializable]
    public sealed class ItemDto
    {
        /// <summary>Persistent identifier, compared using OrdinalIgnoreCase.</summary>
        public string Id;
        /// <summary>Display name localization key.</summary>
        public string NameKey;
        /// <summary>Gameplay group.</summary>
        public ItemCategory Category;
        /// <summary>Rarity tier.</summary>
        public ItemRarity Rarity;
        /// <summary>Unit price in copper coins.</summary>
        public int Price;
        /// <summary>Non-negative weight per unit.</summary>
        public float Weight;
        /// <summary>Whether multiple identical items can share a stack.</summary>
        public bool Stackable;
        /// <summary>Optional texture lookup key.</summary>
        public string IconKey = "";
        /// <summary>Optional prefab or model lookup key.</summary>
        public string ModelKey = "";
        /// <summary>Extensible parameters. A list also works with Unity serialization.</summary>
        public List<ItemStat> Stats = new();

        /// <summary>Detaches the record from mutable form or source data.</summary>
        public ItemDto Copy()
        {
            var copy = (ItemDto)MemberwiseClone();
            copy.Stats = new List<ItemStat>();
            if (Stats != null)
                foreach (var stat in Stats)
                    copy.Stats.Add(stat == null ? null : new ItemStat { Key = stat.Key, Value = stat.Value });
            return copy;
        }
    }

    /// <summary>One source record. A row conversion error can be reported without losing siblings.</summary>
    public sealed class ItemRow
    {
        /// <summary>One-based JSON record or worksheet row.</summary>
        public int Number;
        /// <summary>Parsed item, if conversion succeeded.</summary>
        public ItemDto Item;
        /// <summary>Conversion failure for this record only.</summary>
        public string Error;
    }

    /// <summary>Decoded source before validation and persistence.</summary>
    public sealed class ItemBatch
    {
        /// <summary>Highest supported interchange schema.</summary>
        public const int CurrentVersion = 1;
        /// <summary>Schema declared by this source.</summary>
        public int Version = CurrentVersion;
        /// <summary>Records in source order.</summary>
        public readonly List<ItemRow> Rows = new();
        /// <summary>Source-level diagnostics such as worksheet fallback.</summary>
        public readonly List<string> Warnings = new();
    }

    /// <summary>Decodes a caller-owned stream. Never opens paths.</summary>
    public interface IItemSourceReader
    {
        /// <summary>Read a batch or throw on a structurally invalid source.</summary>
        ItemBatch Read(Stream source);
    }

    /// <summary>Domain validation independent of asset resolution.</summary>
    public interface IItemValidator
    {
        /// <summary>Return all reasons the row cannot be applied.</summary>
        IEnumerable<string> Errors(ItemDto item);
    }

    /// <summary>Deferred single-item change returned after checking keys and collisions.</summary>
    public sealed class ItemChange
    {
        /// <summary>Whether the same logical item already exists.</summary>
        public bool Exists { get; }
        /// <summary>Preflighted write, executed once during apply only.</summary>
        public Action Apply { get; }
        /// <summary>Build a deferred insert or update.</summary>
        public ItemChange(bool exists, Action apply)
        {
            Exists = exists;
            Apply = apply ?? throw new ArgumentNullException(nameof(apply));
        }
    }

    /// <summary>Destination for validated records.</summary>
    public interface IItemSink
    {
        /// <summary>Check references and return a deferred write. Do not mutate the destination.</summary>
        ItemChange Prepare(ItemDto item);
        /// <summary>Persist completed writes once per non-preview batch.</summary>
        void Flush();
    }

    /// <summary>Counts represent planned changes for previews, applied changes otherwise.</summary>
    public sealed class ImportReport
    {
        /// <summary>True when no writes were requested.</summary>
        public bool Preview { get; internal set; }
        /// <summary>New records.</summary>
        public int Created { get; internal set; }
        /// <summary>Existing records.</summary>
        public int Updated { get; internal set; }
        /// <summary>Rejected or failed rows.</summary>
        public int Skipped { get; internal set; }
        /// <summary>Non-blocking issues.</summary>
        public readonly List<string> Warnings = new();
        /// <summary>Row failures and fatal source or persistence failures.</summary>
        public readonly List<string> Errors = new();
        /// <summary>Successfully processed identifiers in source order.</summary>
        public readonly List<string> Accepted = new();
    }
}
