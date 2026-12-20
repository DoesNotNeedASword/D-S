using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    public enum BuyerClass { Warrior, Mage, Rogue }
    public enum MarketEvent { Quiet, Dragon, Caravan, Tournament }
    public enum Need { Healing, Energy, Armour, Fire, Poison, Fatigue, Corrosion, Flammable, Gear }
    public enum Choice { Take, Overpriced, OverBudget, Unwanted }

    [Serializable]
    public sealed class CustomerNote
    {
        public int item, price, classPercent, dayPercent, utility;
        public Need need;
        public Choice reason;
    }

    public sealed partial class Customer
    {
        public BuyerClass Profession => (BuyerClass)archetype;
        public int budget, display, pickingKey = -1;
        public Vector3 position;
        public float yaw;
        public List<CustomerNote> notes = new();
    }

    public sealed partial class PurchaseLine
    {
        public PotionEffects formula;
    }

    public sealed partial class WorldState
    {
        public MarketDay demand;
    }

    [Serializable]
    public sealed class MarketDay
    {
        public MarketEvent news;
        public int[] effects;

        public static MarketDay Roll()
        {
            var day = new MarketDay
            {
                news = (MarketEvent)UnityEngine.Random.Range(0, 4),
                effects = new int[(int)Need.Gear]
            };
            for (int i = 0; i < day.effects.Length; i++)
                day.effects[i] = UnityEngine.Random.Range(80, 121);
            if (day.news == MarketEvent.Dragon) day.effects[(int)Need.Fire] += 80;
            if (day.news == MarketEvent.Tournament) day.effects[(int)Need.Armour] += 45;
            if (day.news == MarketEvent.Caravan) day.effects[(int)Need.Energy] += 35;
            return day;
        }

        public int Quantity(Item item)
        {
            int size = Catalog.Get((int)item).OrderSize;
            if (size > 0) return size;
            return news switch
            {
                MarketEvent.Dragon when item is Item.Coat or Item.Ember => 4,
                MarketEvent.Tournament when IsArmament(item) => 4,
                MarketEvent.Caravan when item is Item.Ore or Item.Herb => 8,
                _ => GameWorld.OrderSize
            };
        }

        public int GoodsDemand(Item item) => news switch
        {
            MarketEvent.Dragon when item == Item.Coat => effects[(int)Need.Fire],
            MarketEvent.Tournament when IsArmament(item) => 145,
            _ => 100
        };

        private static bool IsArmament(Item item) =>
            Catalog.Get((int)item).Asset.Category is Game.Items.Core.ItemCategory.Weapon or Game.Items.Core.ItemCategory.Armor;
    }
}
