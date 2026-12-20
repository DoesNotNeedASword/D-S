using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Game.Items.Core;
using Game.Items.Unity;
using UnityEngine;

namespace DungeonsNShops
{
    // Compiled once per session. Inventory, combat and presentation never parse text in a frame loop.
    public sealed class CatalogEntry
    {
        public readonly ItemDefinition Asset;
        public readonly int BaseValue, Damage, ShelfSize, StackLimit, ArmorSlotIndex, OrderSize, StatusChance;
        public readonly bool TwoHanded, Supplier, Loot;
        public readonly Vector2Int Size;
        public readonly DamageType DamageType;
        public readonly float DrawSeconds;
        public readonly PotionEffects Effects, Ground;
        public readonly string ModelKey, IconKey;

        internal CatalogEntry(ItemDefinition asset, bool custom)
        {
            Asset = asset;
            var dto = asset.Export();
            ModelKey = dto.ModelKey;
            IconKey = dto.IconKey;
            string Stat(string key) => asset.TryGetStat(key, out var value) ? value : null;
            int Number(string key, int fallback, int min, int max) =>
                int.TryParse(Stat(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? Mathf.Clamp(n, min, max) : fallback;
            bool Flag(string key, bool fallback) => Stat(key)?.ToLowerInvariant() switch
            {
                "true" or "1" => true, "false" or "0" => false, _ => fallback
            };
            PotionEffects EffectsOf(string prefix) => new()
            {
                health = Number(prefix + "health", 0, -1000, 1000),
                energy = Number(prefix + "energy", 0, -1000, 1000),
                armor = Number(prefix + "armor", 0, -1000, 1000),
                fireResist = Number(prefix + "fireResist", 0, -1000, 1000)
            };

            BaseValue = Mathf.Clamp(asset.Price, 1, Money.MaxPrice);
            Size = new Vector2Int(Number("width", 1, 1, InventoryLayout.Columns), Number("height", 1, 1, InventoryLayout.Rows));
            ShelfSize = Number("shelfSize", 1, 1, ShopShelf.Capacity);
            Damage = asset.Category == ItemCategory.Weapon ? Number("damage", 10, 1, 10000) : 0;
            DamageType = Enum.TryParse(Stat("damageType"), true, out DamageType type) &&
                type >= 0 && type < DamageType.Count ? type : DamageType.Blunt;
            StatusChance = Number("statusChance", 12, 0, 100);
            TwoHanded = Damage > 0 && Flag("twoHanded", false);
            DrawSeconds = float.TryParse(Stat("drawSeconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds)
                && seconds > 0 ? Mathf.Clamp(seconds, .1f, 10) : 1.2f;
            ArmorSlotIndex = asset.Category == ItemCategory.Armor && Enum.TryParse(Stat("armorSlot"), true, out ArmorSlot slot)
                && Enum.IsDefined(typeof(ArmorSlot), slot) ? (int)slot : -1;
            StackLimit = asset.Stackable && Damage == 0 && asset.Category != ItemCategory.Armor ? Number("maxStack", 4, 1, 999) : 1;
            Supplier = Flag("supplier", true);
            OrderSize = Number("orderSize", 0, 1, 12);
            Loot = Flag("loot", custom);
            Effects = EffectsOf("");
            Ground = EffectsOf("ground.");
            if (Ground.Empty) Ground = Effects;
        }
    }

    public static class Catalog
    {
        // Only special game behaviours use the legacy enum. New IDs require no code or enum changes.
        private static readonly string[] Builtins =
        {
            "potion.health", "herb", "sword.long", "shield.kite", "coat.fireproof",
            "trap.spring", "sword.great", "ore.iron", "ember.guardian", "potion.focus",
            "boots.travel", "leggings.quilted", "helm.iron", "potion.ward", "potion.blend",
            "dagger", "club.hunter", "staff.shaman", "fang.wolf", "bow.hunter",
            "bomb.fragmentation", "bomb.fire", "bomb.frost", "bomb.gas", "ammo.arrow",
        };

        private sealed class Index
        {
            internal readonly CatalogEntry[] Entries;
            internal readonly string[] Ids;
            internal readonly Dictionary<string, int> Codes = new(StringComparer.OrdinalIgnoreCase);
            internal readonly string Signature;
            internal readonly int[] Drops;

            internal Index(ItemRegistry registry)
            {
                var builtin = new HashSet<string>(Builtins, StringComparer.OrdinalIgnoreCase);
                Ids = Builtins.Concat(registry.Ids.Where(id => !builtin.Contains(id))
                    .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)).ToArray();
                Entries = new CatalogEntry[Ids.Length];
                var signature = new System.Text.StringBuilder();
                for (int i = 0; i < Ids.Length; i++)
                {
                    if (!registry.TryGet(Ids[i], out var definition))
                        throw new InvalidOperationException("Missing required GameItems asset: " + Ids[i]);
                    Codes.Add(Ids[i], i);
                    Entries[i] = new CatalogEntry(definition, i >= Builtins.Length);
                    signature.Append(JsonUtility.ToJson(definition.Export())).Append('\n');
                }
                Signature = Hash128.Compute(signature.ToString()).ToString();
                Drops = Enumerable.Range(0, Ids.Length).Where(i => Entries[i].Loot).ToArray();
            }
        }

        private static Index current;
        private static Index Data => current ??= new Index(ItemRegistry.LoadResources());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        // Swap only before creating a world and its UI, never under an active session.
        internal static void Load(ItemRegistry registry) => current = new Index(registry);
        public static int Count => Data.Entries.Length;
        public static string Signature => Data.Signature;
        public static string Id(int item) => Data.Ids[item];
        public static bool TryFind(string id, out int item) => Data.Codes.TryGetValue(id, out item);
        public static bool Valid(int item) => item >= 0 && item < Count;
        public static CatalogEntry Get(int item) => Data.Entries[item];
        public static bool IsIngredient(int item) => Valid(item) && Get(item).Asset.Category == ItemCategory.Ingredient;
        public static int ArmorPosition(int item) => Valid(item) ? Get(item).ArmorSlotIndex : -1;
        public static bool CanUse(int item) => PotionEffects.IsBottle(item) || IsBomb(item) || item == (int)Item.Trap;
        public static bool IsBomb(int item) => item is >= (int)Item.ShardBomb and <= (int)Item.GasBomb;

        internal static string[] RollLoot(int seed)
        {
            var drops = Data.Drops;
            var result = new string[Math.Min(3, drops.Length)];
            for (int i = 0; i < result.Length; i++) result[i] = Id(drops[(seed % drops.Length + i) % drops.Length]);
            return result;
        }
    }
}
