using UnityEngine;

namespace DungeonsNShops
{
    internal sealed class CustomerFactory
    {
        public Customer Create(int id)
        {
            var role = (BuyerClass)Random.Range(0, 3);
            return new Customer
            {
                id = id,
                archetype = (int)role,
                phase = CustomerPhase.Walking,
                position = CustomerRoute.Entrance,
                budget = CustomerDemand.Budget(role) + Random.Range(0, 26)
            };
        }
    }

    // Class taste, today's market and affordability are independent inputs to a purchase.
    internal static class CustomerDemand
    {
        // Indexed by BuyerClass and Need. Negative axes evaluate the value of a weapon coating.
        private static readonly int[,] Weights =
        {
            // Health, energy, armour, fire, poison, fatigue, corrosion, flammability
            { 140,  90, 165, 115,  40,  25,  60,  30 },
            { 115, 175,  80, 150,  60,  55,  65,  85 },
            { 105, 115,  70,  95, 175, 135, 145, 100 }
        };

        public static int Budget(BuyerClass role) => role switch
        {
            BuyerClass.Warrior => 110,
            BuyerClass.Mage => 95,
            _ => 80
        };

        public static int Limit(BuyerClass role) => role == BuyerClass.Rogue ? 3 : 2;

        private static int Preference(BuyerClass role, Item item) => (role, item) switch
        {
            (BuyerClass.Warrior, Item.Blade or Item.Greatblade or Item.Club or Item.Shield or Item.Helm) => 155,
            (BuyerClass.Mage, Item.FireBomb or Item.FrostBomb or Item.Staff or Item.Herb or Item.Ember or Item.Coat) => 155,
            (BuyerClass.Rogue, Item.Arrow or Item.Bow or Item.GasBomb or Item.ShardBomb or Item.Dagger or Item.Trap or Item.Fang or Item.Boots) => 155,
            (_, Item.Coat or Item.Blade) => 90,
            (_, Item.Staff or Item.Greatblade or Item.Helm or Item.Trap) => 45,
            _ => (role, Catalog.Get((int)item).Asset.Category) switch
            {
                (BuyerClass.Warrior, Game.Items.Core.ItemCategory.Weapon or Game.Items.Core.ItemCategory.Armor) => 125,
                (BuyerClass.Mage, Game.Items.Core.ItemCategory.Ingredient) => 125,
                (BuyerClass.Rogue, Game.Items.Core.ItemCategory.Ammunition) => 125,
                _ => 75
            }
        };

        private static float BottleDemand(BuyerClass role, MarketDay day, PotionEffects potion, CustomerNote note)
        {
            float sum = 0, strongest = 0;
            int strength = 0;

            void Add(int amount, Need benefit, Need harmful)
            {
                if (amount == 0) return;
                var need = amount > 0 ? benefit : harmful;
                int personal = Weights[(int)role, (int)need], global = day.effects[(int)need];
                int magnitude = Mathf.Abs(amount);
                float contribution = magnitude * personal * global * .0001f;
                sum += contribution;
                strength += magnitude;
                if (contribution <= strongest) return;
                strongest = contribution;
                note.need = need;
                note.classPercent = personal;
                note.dayPercent = global;
            }

            Add(potion.health, Need.Healing, Need.Poison);
            Add(potion.energy, Need.Energy, Need.Fatigue);
            Add(potion.armor, Need.Armour, Need.Corrosion);
            Add(potion.fireResist, Need.Fire, Need.Flammable);
            if (strength == 0) return 0;
            // The whole blend matters. Strong brews have a bounded premium over weak ones.
            return sum / strength * Mathf.Min(1.55f, .55f + strength / 70f);
        }

        public static CustomerNote Evaluate(WorldState world, Customer buyer, ShelfStock stock, float elasticity)
        {
            var item = (Item)stock.item;
            int price = GameWorld.ShelfPrice(world, stock);
            var note = new CustomerNote { item = stock.item, price = price, need = Need.Gear };
            float appeal;
            if (PotionEffects.IsBottle(stock.item))
                appeal = BottleDemand(buyer.Profession, world.demand, PotionEffects.Bottle(stock.item, stock.formula), note);
            else
            {
                note.classPercent = Preference(buyer.Profession, item);
                note.dayPercent = world.demand.GoodsDemand(item);
                appeal = note.classPercent * note.dayPercent * .0001f;
            }

            float ratio = price / (float)Mathf.Max(1, world.market[stock.item]);
            note.utility = Mathf.RoundToInt(100 * (appeal - elasticity * Mathf.Max(0, ratio - 1) + .25f * Mathf.Max(0, 1 - ratio)));
            note.reason = price <= 0 || price > buyer.budget - buyer.price || price > Money.MaxPrice - buyer.price
                ? Choice.OverBudget
                : note.utility >= 60 ? Choice.Take
                : ratio > 1 && appeal >= .60f ? Choice.Overpriced : Choice.Unwanted;
            return note;
        }
    }
}
