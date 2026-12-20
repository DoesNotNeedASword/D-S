using System;
using System.Collections.Generic;

namespace DungeonsNShops
{
    // Signed axes allow opposite effects to cancel before the timing multiplier is applied.
    [Serializable]
    public struct PotionEffects : IEquatable<PotionEffects>
    {
        public int health, energy, armor, fireResist;
        public bool Empty => health == 0 && energy == 0 && armor == 0 && fireResist == 0;
        public bool Equals(PotionEffects other) => health == other.health && energy == other.energy && armor == other.armor && fireResist == other.fireResist;

        public static PotionEffects Ingredient(Item item, bool ground)
        {
            var definition = Catalog.Get((int)item);
            return ground ? definition.Ground : definition.Effects;
        }

        public static PotionEffects Mix(IEnumerable<ReagentPiece> pieces, int percent)
        {
            PotionEffects result = default;
            foreach (var piece in pieces)
            {
                var effect = Ingredient((Item)piece.item, piece.ground);
                result.health += effect.health;
                result.energy += effect.energy;
                result.armor += effect.armor;
                result.fireResist += effect.fireResist;
            }
            int Scale(int value) => Math.Sign(value) * ((Math.Abs(value) * percent + 50) / 100);
            result.health = Scale(result.health);
            result.energy = Scale(result.energy);
            result.armor = Scale(result.armor);
            result.fireResist = Scale(result.fireResist);
            return result;
        }

        public static PotionEffects Bottle(int item, PotionEffects blend) =>
            item == (int)Item.Brew ? blend : Catalog.Get(item).Effects;

        public static bool IsBottle(int item) => item == (int)Item.Brew || Catalog.Valid(item) &&
            Catalog.Get(item).Asset.Category == Game.Items.Core.ItemCategory.Consumable && !Catalog.Get(item).Effects.Empty;
    }
}
