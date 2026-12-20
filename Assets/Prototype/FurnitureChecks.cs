#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class FurnitureChecks
    {
        public static void Run()
        {
            var world = new GameWorld(new Balance());
            world.Connect("host", true);
            world.Connect("guest", false);
            var state = world.State;
            var player = state.players[0];
            var guest = state.players[1];
            var chest = state.Piece(Site.Chest);
            guest.position = player.position = chest.position + Vector3.back * 2;
            void Act(ActionKind kind, int value = 0, int extra = 0, PlayerState actor = null)
            {
                actor ??= player;
                world.Execute(actor.id, new GameAction { operation = actor.lastOperation + 1, kind = kind, value = value, extra = extra });
            }
            void Aim(Vector3 destination, Vector3 from)
            {
                player.position = from;
                var angles = Quaternion.LookRotation(destination - from - Vector3.up * player.EyeHeight).eulerAngles;
                world.ReceiveMove(player.id, new MoveInput { yaw = angles.y, pitch = Mathf.DeltaAngle(0, angles.x) });
            }
            void Lift(Furnishing piece)
            {
                Aim(piece.Bounds.center, piece.position + Vector3.back * 1.7f);
                Act(ActionKind.LiftFurniture, piece.id);
                Check(player.movingFurniture == piece.id, "lift " + piece.kind);
            }
            player.inventory.Clear();
            InventoryLayout.Add(player, (int)Item.Blade, 1);
            var sword = player.inventory.Single();
            sword.coating = new PotionEffects { health = -12 };
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(0, 8, 79));
            Check(chest.contents.Count == 0 && sword.cell == 0, "too tall");
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(0, 8, 40));
            Check(chest.contents.Single() == sword && player.inventory.Count == 0, "deposit");
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(0, 40, 0), guest);
            Check(chest.contents.Count == 1, "stale drag");
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(1, 56, 0));
            Check(player.inventory.Single().coating.health == -12 && chest.contents.Count == 0, "retrieve");
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(2, 0, 40));
            Lift(chest);
            Act(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(3, 40, 0), guest);
            Check(chest.contents.Count == 1, "unavailable in transit");
            var bench = state.Piece(Site.Bench);
            Aim(bench.position, bench.position + Vector3.back * 2);
            Act(ActionKind.PlaceFurniture);
            Check(chest.position == chest.Origin && player.movingFurniture == chest.id, "overlap blocked");
            Act(ActionKind.CancelFurniture);
            var seller = Map.SitePosition(Site.Carpenter);
            player.position = seller + Vector3.back;
            Act(ActionKind.BuyFurniture, (int)Site.Cabinet);
            Act(ActionKind.CancelFurniture);
            Check(state.money == 120, "free cancellation");
            Act(ActionKind.BuyFurniture, (int)Site.Cabinet);
            Aim(new Vector3(4, 0, -5), new Vector3(4, 0, -7));
            Act(ActionKind.PlaceFurniture);
            Check(state.money == 75 && state.Piece(Site.Cabinet).contents.Count == 0, "purchase " + player.notice + " / " + state.money);
            Lift(bench);
            Act(ActionKind.RotateFurniture);
            Aim(new Vector3(-5, 0, -5), new Vector3(-5, 0, -7));
            Act(ActionKind.PlaceFurniture);
            Check(bench.position.x == -5 && bench.turns == 1, "bench rotation");
            state.benchBottles.Add(new BenchDrop { id = 900 });
            var bottle = bench.Point(BenchDrop.Position(0));
            Aim(bottle, bottle + Vector3.right * 1.8f - Vector3.up * bottle.y);
            Act(ActionKind.TakeBrew, 900);
            Check(state.benchBottles.Count == 0, "moved brew");
            var till = state.Piece(Site.Register);
            Lift(till);
            Act(ActionKind.RotateFurniture);
            Aim(new Vector3(-.5f, 0, 3), new Vector3(-.5f, 0, 1));
            Act(ActionKind.PlaceFurniture);
            Check(till.position.x == -.5f && till.turns == 1, "relocate checkout");
            var shelf = state.Piece(Site.Shelf);
            Lift(shelf);
            Act(ActionKind.RotateFurniture);
            Aim(new Vector3(-3, 0, 4), new Vector3(-3, 0, 2));
            Act(ActionKind.PlaceFurniture);
            Check(shelf.position.z == 4 && shelf.turns == 1, "relocate stock");
            Check(!ShopLayout.Valid(state, new Furnishing { kind = Site.Cabinet, id = -1, position = new Vector3(-2,0,4) }),
                "no access to display");
            Check(!ShopLayout.Valid(state, new Furnishing { kind = Site.Bed, id = -1, position = new Vector3(8,0,-9.5f) }), "wall");
            player.position = seller + Vector3.back;
            Act(ActionKind.BuyFurniture, (int)Site.Shelf);
            Aim(new Vector3(3, 0, 1), new Vector3(3, 0, -1));
            Act(ActionKind.PlaceFurniture);
            var second = state.Piece(Site.Shelf, 1);
            Check(second != null && state.money == 10, "second display");
            player.carriedCrate = new Crate { id = 710, item = (int)Item.Herb, count = 40 };
            Aim(second.Bounds.center, second.position + Vector3.back * 2);
            Act(ActionKind.Stock, 710);
            Check(state.shelf.UsedAt(1) == ShopShelf.Capacity && state.shelf.UsedAt(0) == 0, "independent shelf capacities");
            var herb = state.shelf.stock.Single();
            player.carriedCrate = null;
            Act(ActionKind.Price, herb.Key, 1);
            Check(GameWorld.ShelfPrice(state, herb) == 1, "own price tag");
            state.phase = DayPhase.Trading;
            state.shelf.stock.Add(new ShelfStock { item = (int)Item.Tonic, count = 1, manualPrice = 1, marketPrice = false });
            for (int i = 0; i < 900 && state.customer?.phase != CustomerPhase.Checkout; i++)
            {
                world.Tick(.04f);
                if (state.customer != null)
                    Check(ShopLayout.Clear(state.furniture, state.customer.position, .32f), "shopper clips furniture");
            }
            Check(state.customer?.phase == CustomerPhase.Checkout &&
                state.customer.position == till.Point(CustomerRoute.Checkout), "shopper finds rotated till");
            Check(state.customer.display == 1 && state.customer.cart.Count == 2 &&
                state.shelf.UsedAt(0) == 0 && state.shelf.UsedAt(1) < ShopShelf.Capacity, "browse and carry from both displays");
            Aim(till.Point(ShopTargets.CoinPosition(0)), till.position + till.Rotation * Vector3.back * 1.6f);
            int before = state.money;
            Act(ActionKind.Sell, state.customer.id);
            Check(state.money == before + 2 && state.customer.phase == CustomerPhase.Leaving, "rotated coin collection");
            var saved = WorldSave.Decode(JsonUtility.ToJson(state));
            Check(saved.Piece(Site.Chest).contents.Single().coating.health == -12 && saved.Piece(Site.Register).turns == 1, "save");
            var old = WorldSave.Decode(JsonUtility.ToJson(new WorldState { version = 7, furniture = new() }));
            Check(old.Piece(Site.Chest) != null && old.version == WorldState.CurrentVersion, "old layout migration");
            state.customer = null;
            state.phase = DayPhase.Night;
            Lift(chest);
            world.Disconnect(player.id);
            Check(!state.Moving(chest.id) && chest.position == chest.Origin && chest.contents.Single() == sword,
                "disconnect restores reserved storage");
            world.Dispose();
            Debug.Log("FURNITURE CHECKS PASSED: collisions, transfers, rotation, shopping, relocated stock and till, save");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Furniture: " + message);
        }
    }
}
#endif
