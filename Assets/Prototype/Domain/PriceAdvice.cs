using UnityEngine;

namespace DungeonsNShops
{
    // The asking price and the market index stay independent of this optional suggestion.
    internal readonly struct PriceAdvice
    {
        public readonly int Demand, Lot, Recommended;

        public PriceAdvice(WorldState world, ShelfStock line)
        {
            var day = world.demand;
            var item = (Item)line.item;
            Demand = day.GoodsDemand(item);
            if (PotionEffects.IsBottle(line.item))
            {
                var p = PotionEffects.Bottle(line.item, line.formula);
                int weight = 0, sum = 0;
                void Add(int amount, Need gain, Need loss)
                {
                    int strength = Mathf.Abs(amount);
                    weight += strength;
                    sum += strength * day.effects[(int)(amount >= 0 ? gain : loss)];
                }
                Add(p.health, Need.Healing, Need.Poison);
                Add(p.energy, Need.Energy, Need.Fatigue);
                Add(p.armor, Need.Armour, Need.Corrosion);
                Add(p.fireResist, Need.Fire, Need.Flammable);
                Demand = weight > 0 ? Mathf.RoundToInt(sum / (float)weight) : 50;
            }

            Lot = Catalog.Get(line.item).Supplier ? day.Quantity(item) : 0;
            int displayed = 0;
            foreach (var stock in world.shelf.stock)
                if (stock.item == line.item && stock.formula.Equals(line.formula) && stock.coating.Equals(line.coating)) displayed += stock.count;
            // Smaller supplier lots increase scarcity. Many identical units on display reduce it.
            float supply = 1 + (GameWorld.OrderSize - (Lot == 0 ? GameWorld.OrderSize : Lot)) * .06f
                - Mathf.Min(10, Mathf.Max(0, displayed - 1)) * .025f;
            float factor = Mathf.Clamp((.5f + .005f * Demand) * supply, .5f, 1.65f);
            Recommended = Mathf.Clamp(Mathf.RoundToInt(world.market[line.item] * factor), 1, Money.MaxPrice);
        }
    }
}
