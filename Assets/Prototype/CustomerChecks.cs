#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace DungeonsNShops
{
    internal static class CustomerChecks
    {
        private const float Step = 1f / 30;

        public static void Run()
        {
            var random = Random.state;
            try
            {
                Random.InitState(48154);
                CheckPreferences();
                CheckVisit();
                CheckClosing();
                CheckUpgrade();
                Debug.Log("CUSTOMER CHECKS PASSED: demand, supply, route, pickup, restock, timeout, closing, legacy checkout");
            }
            finally { Random.state = random; }
        }

        private static GameWorld Visit()
        {
            var world = new GameWorld(new Balance());
            var state = world.State;
            state.phase = DayPhase.Trading;
            state.demand = new MarketDay { news = MarketEvent.Quiet, effects = Enumerable.Repeat(100, (int)Need.Gear).ToArray() };
            var buyer = state.customer = new CustomerFactory().Create(state.nextId++);
            buyer.archetype = (int)BuyerClass.Warrior;
            return world;
        }

        private static void CheckPreferences()
        {
            var world = Visit();
            var state = world.State;
            int Score(BuyerClass role, Item item, PotionEffects effects = default)
            {
                state.customer.archetype = (int)role;
                var stock = new ShelfStock { item = (int)item, count = 1, formula = effects };
                return CustomerDemand.Evaluate(state, state.customer, stock, 1.6f).utility;
            }

            var poison = new PotionEffects { health = -32 };
            var fire = new PotionEffects { fireResist = 24 };
            Check(Score(BuyerClass.Warrior, Item.Shield) > Score(BuyerClass.Mage, Item.Shield), "warrior prefers shield");
            Check(Score(BuyerClass.Mage, Item.Focus) > Score(BuyerClass.Warrior, Item.Focus), "mage prefers energy");
            Check(Score(BuyerClass.Rogue, Item.Brew, poison) > Score(BuyerClass.Warrior, Item.Brew, poison), "rogue prefers poison");
            int neutral = Score(BuyerClass.Warrior, Item.Coat), potion = Score(BuyerClass.Warrior, Item.Brew, fire);
            state.demand.news = MarketEvent.Dragon;
            state.demand.effects[(int)Need.Fire] = 180;
            Check(Score(BuyerClass.Warrior, Item.Coat) > neutral && Score(BuyerClass.Warrior, Item.Brew, fire) > potion, "dragon fire demand");
            Check(GameWorld.OrderQuantity(state, (int)Item.Coat) == 4, "dragon coat shortage");
            state.demand.news = MarketEvent.Caravan;
            Check(GameWorld.OrderQuantity(state, (int)Item.Herb) == 8, "caravan supply");
            var saved = Reload(world);
            Check(saved.State.demand.news == MarketEvent.Caravan && saved.State.demand.effects.SequenceEqual(state.demand.effects),
                "market persists without reroll on reload");
            saved.Dispose();
            world.Dispose();
        }

        private static void CheckVisit()
        {
            var world = Visit();
            var state = world.State;
            var blend = new PotionEffects { health = 30, fireResist = 15 };
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Brew, batch = state.nextId++, count = 1, formula = blend });
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Helm, count = 1 });
            int cash = state.money;
            bool lifted = false;
            for (int i = 0; i < 600 && state.customer.phase != CustomerPhase.Checkout; i++)
            {
                Advance(world);
                var visitor = state.customer;
                Check(visitor.phase == CustomerPhase.Checkout || visitor.payment == null || visitor.payment.Length == 0,
                    "no coins before reaching the till");
                if (visitor.phase != CustomerPhase.Carrying || lifted) continue;
                Check(state.shelf.Used == 0 && visitor.cart.Count == 2 && state.money == cash,
                    "stock physically removed before checkout");
                Check(VisitorHasBlend(visitor, blend), "carried potion keeps formula");
                var original = world;
                world = Reload(world);
                original.Dispose();
                state = world.State;
                lifted = true;
                Check(state.customer.position == visitor.position && state.customer.phase == CustomerPhase.Carrying &&
                      VisitorHasBlend(state.customer, blend), "carried goods and position survive rejoin");
            }
            Check(lifted && state.customer.phase == CustomerPhase.Checkout && state.customer.payment.Sum() == state.customer.price,
                "payment appears at till");
            // While the visitor was walking the player filled the shelf with other stock.
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Herb, count = ShopShelf.Capacity });
            int crates = state.warehouse.Count;
            world.Tick(56);
            Check(state.money == cash && state.customer.phase == CustomerPhase.Leaving && state.customer.cart.Count == 0,
                "unclaimed sale cancelled on timeout");
            Check(state.shelf.Used == ShopShelf.Capacity && state.warehouse.Count == crates + 2 &&
                state.warehouse.Any(c => c.formula.Equals(blend) && c.count == 1), "overflow safely returned");
            for (int i = 0; i < 200 && state.customer != null; i++) Advance(world);
            Check(state.customer == null && state.warehouse.Count == crates + 2, "no double return");
            world.Dispose();
        }

        private static bool VisitorHasBlend(Customer buyer, PotionEffects blend) =>
            buyer.cart.Exists(p => p.item == (int)Item.Brew && p.count == 1 && p.formula.Equals(blend));

        private static void CheckClosing()
        {
            var world = Visit();
            var state = world.State;
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Tonic, count = 1 });
            world.Connect("owner", true);
            var player = state.players[0];
            for (int i = 0; i < 600 && state.customer.phase != CustomerPhase.Carrying; i++) Advance(world);
            Check(state.customer.phase == CustomerPhase.Carrying && state.shelf.Used == 0, "picked up before closing");
            var sign = ShopTargets.Station(Site.Sign);
            player.position = Map.SitePosition(Site.Sign) + Vector3.back * 1.5f;
            Vector3 aim = Quaternion.LookRotation(sign.center - player.position - Vector3.up * player.EyeHeight).eulerAngles;
            world.ReceiveMove(player.id, new MoveInput { yaw = aim.y, pitch = aim.x });
            world.Execute(player.id, new GameAction { operation = 1, kind = ActionKind.Close });
            Check(state.phase == DayPhase.Night && state.shelf.Used == 1 && state.customer.phase == CustomerPhase.Leaving,
                "closing returns unclaimed goods");
            for (int i = 0; i < 270 && state.customer != null; i++) Advance(world);
            Check(state.customer == null && state.shelf.Used == 1, "visitor walks out after closing");
            world.Dispose();
        }

        private static void CheckUpgrade()
        {
            var world = Visit();
            var state = world.State;
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Tonic, count = 2 });
            var buyer = state.customer = new Customer { id = 33, phase = CustomerPhase.Checkout,
                price = 14, payment = Money.Stacks(14), collected = 1, remaining = 10 };
            buyer.cart.Add(new PurchaseLine { item = (int)Item.Tonic, count = 1, unitPrice = 14 });
            var migrated = Reload(world);
            var restored = Reload(migrated);
            restored.Tick(80);
            Check(restored.State.shelf.Used == 1 && restored.State.customer?.collected == 1,
                "old reservation deducted once and partial payment preserved");
            restored.Dispose();
            migrated.Dispose();
            world.Dispose();
        }

        private static GameWorld Reload(GameWorld world) =>
            new(new Balance(), WorldSave.Decode(JsonUtility.ToJson(world.State)));

        private static void Advance(GameWorld world)
        {
            var buyer = world.State.customer;
            Vector3 from = buyer.position;
            world.Tick(Step);
            Check(Map.Distance(buyer.position, from) < 2 * Step, "continuous shopper motion");
            var p = buyer.position;
            foreach (var rect in Map.ShopObstacles)
                Check(p.x < rect.xMin - .32f || p.x > rect.xMax + .32f ||
                      p.z < rect.yMin - .32f || p.z > rect.yMax + .32f, "route clearance around furniture");
        }

        private static void Check(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException("Customer check failed: " + reason);
        }
    }
}
#endif
