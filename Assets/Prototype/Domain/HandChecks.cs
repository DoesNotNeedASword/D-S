#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class HandChecks
    {
        private static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Hands: " + why);
        }

        public static void Run()
        {
            var world = new GameWorld(new Balance());
            try
            {
                world.Connect("hands", true);
                var state = world.State;
                var p = state.players.Single();
                void Act(ActionKind kind, int value = 0, int extra = 0) => world.Execute(p.id, new GameAction
                    { kind = kind, operation = p.lastOperation + 1, value = value, extra = extra });
                ShopTarget Aim(Vector3 point, Vector3 from)
                {
                    p.position = from;
                    Vector3 look = Quaternion.LookRotation(point - from - Vector3.up * p.EyeHeight).eulerAngles;
                    float pitch = Mathf.DeltaAngle(0, look.x);
                    world.ReceiveMove(p.id, new MoveInput { yaw = look.y, pitch = pitch });
                    return ShopTargets.Find(state, from, look.y, pitch, p.HoldingCrate, p.EyeHeight);
                }
                void Deposit(ShopTarget target) => Act(ActionKind.DepositItem,
                    GameWorld.DepositTarget(state, target), (int)target.Kind);
                ShopTarget Rack() => Aim(new Vector3(-8.22f, .28f, 3.7f), new Vector3(-7, 0, 3.7f));
                ShopTarget Shelf() => Aim(ShopTargets.Station(Site.Shelf).center, Map.SitePosition(Site.Shelf) + Vector3.back * 1.6f);
                ShopTarget Box() => Aim(ShopTargets.CratePosition(0), new Vector3(-7, 0, 1.15f));
                void Hold(Item item, int count, int health = 0)
                {
                    Check(p.Quick(3) == null, "slot not cleared");
                    p.inventory.Add(new InventoryStack { item = (int)item, count = count, cell = InventoryLayout.HotbarStart + 3,
                        formula = new PotionEffects { health = health } });
                    Act(ActionKind.Select, 3);
                    Check(p.Held?.count == count, "selection must not apply item");
                }

                var ammo = state.warehouse.Single(b => b.item == (int)Item.Arrow);
                Check(ammo.count == 12, "starting ammunition");
                p.position = Map.SitePosition(Site.Supplier);
                state.money = 1000;
                Act(ActionKind.Order, (int)Item.Arrow);
                Check(state.deliveries.Single().crate.count == 12 && state.money < 1000, "supplier");
                state.warehouse.Clear();
                var box = new Crate { id = state.nextId++, rackSlot = 0 };
                state.warehouse.Add(new Crate { id = state.nextId++, rackSlot = 2 });
                state.warehouse.Add(box);
                Hold(Item.Brew, 2, 15);
                Check(Rack().Site == Site.Warehouse && Rack().Kind == ShopTargetKind.Site, "aim at rack");
                Deposit(Rack());
                Check(box.count == 1 && p.Held?.count == 1, "first box in rack order");
                Deposit(Box());
                Hold(Item.Brew, 2, -12);
                Deposit(Box());
                Deposit(Rack());
                Check(box.count == 4 && box.FrontCount == 2 && box.Mixed && box.other.Count == 1, "merge by formula");
                Act(ActionKind.NextBatch, box.id);
                Check(box.formula.health == 15, "cannot cycle a box out of focus");
                Box();
                Act(ActionKind.NextBatch, box.id);
                var copy = WorldSave.Decode(JsonUtility.ToJson(state)).warehouse.Single(b => b.id == box.id);
                Check(copy.formula.health == -12 && copy.other.Single().formula.health == 15 && copy.FrontCount == 2, "save batches");
                Act(ActionKind.TakeCrate, box.id);
                Check(p.inventory.Single(s => s.item == (int)Item.Brew).formula.health == -12 && box.FrontCount == 1, "take selected formula");

                Hold(Item.Ore, 2);
                Deposit(Box());
                Check(box.count == 3 && p.Held?.count == 2 && p.notice == "error.crateType", "wrong box");
                Act(ActionKind.CarryCrate, box.id);
                Shelf();
                Act(ActionKind.Stock, box.id, 1);
                Check(box.count == 2 && box.formula.health == 15 && state.shelf.stock.Single().formula.health == -12, "promote next formula");
                Act(ActionKind.Stock, box.id);
                Check(box.count == 0 && !box.Mixed && state.shelf.stock.Single(s => s.formula.health == 15).count == 2, "stock both variants");
                Rack();
                Act(ActionKind.PlaceCrate, box.id);
                Deposit(Shelf());
                Check(p.Held?.count == 1 && state.shelf.Used == 4, "hand to shop");
                state.warehouse.Clear();
                Deposit(Rack());
                Check(p.Held == null && state.warehouse.Single().rackSlot == 0, "box on free rack");
                state.warehouse.Clear();
                for (int i = 0; i < ShopTargets.SlotsPerRack; i++)
                    state.warehouse.Add(new Crate { id = state.nextId++, rackSlot = 2 * i, item = (int)Item.Ore, count = 12 });
                Hold(Item.Ore, 1);
                Deposit(Box());
                Check(p.Held != null && p.notice == "error.crateFull", "full box");
                Deposit(Rack());
                Check(p.Held != null && p.notice == "error.noBox", "full rack");
                Act(ActionKind.Select, 0);
                p.Held.coating = new PotionEffects { health = -11 };
                Deposit(Shelf());
                Check(state.shelf.stock.Single(s => s.item == (int)Item.Blade).coating.health == -11, "coating on shelf");
                state.shelf.stock.Single(s => s.item == (int)Item.Ore).count += ShopShelf.Capacity - state.shelf.Used;
                Act(ActionKind.Select, 3);
                Deposit(Shelf());
                Check(p.Held?.count == 1 && state.shelf.Used == ShopShelf.Capacity, "full shelf");

                p.position = Map.SitePosition(Site.Gate);
                state.phase = DayPhase.Night;
                Act(ActionKind.Enter);
                var raid = state.raid;
                int index = Array.FindIndex(raid.enemies, e => e.kind == RaidSpecies.Archer);
                var archer = raid.enemies[index];
                archer.phase = EnemyPhase.Defeated;
                archer.position = p.position;
                p.inventory.Clear();
                for (int cell = 0; cell < InventoryLayout.BackpackSize; cell++)
                    if (cell % 8 < 6 || cell >= 32)
                        p.inventory.Add(new InventoryStack { cell = cell, count = 4, item = (int)Item.Tonic });
                Act(ActionKind.Loot, index);
                Check(archer.HasLoot && archer.looted && !archer.arrowsLooted, "bow fits, arrows remain");
                p.inventory.RemoveAll(s => s.item == (int)Item.Tonic);
                Act(ActionKind.Loot, index);
                Act(ActionKind.Loot, index);
                Check(!archer.HasLoot && p.Count((int)Item.Arrow) == 4 && p.Count((int)Item.Bow) == 1, "one archer drop");
                state.version = 10;
                Array.Resize(ref state.market, 24);
                var upgraded = WorldSave.Decode(JsonUtility.ToJson(state));
                Check(upgraded.market.Length == Catalog.Count && !upgraded.raid.enemies[index].HasLoot, "migrate v10");
                Debug.Log("HAND CHECKS PASSED: rack, targeted crate, mixed brews, saves, shelf, supplier, partial archer loot");
            }
            finally { world.Dispose(); }
        }
    }
}
#endif
