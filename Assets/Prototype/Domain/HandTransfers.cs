using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    [Serializable]
    public sealed class CrateBatch
    {
        public int count;
        public PotionEffects formula, coating;
    }

    public sealed partial class Crate
    {
        // The original fields describe the front batch and the total. A single-batch save
        // therefore needs no conversion, and cycling doesn't change the weight of a box.
        public PotionEffects coating;
        public List<CrateBatch> other = new();
        public int Capacity => item == (int)Item.Arrow ? Catalog.Get(item).StackLimit : 12;
        public int FrontCount
        {
            get
            {
                int front = count;
                if (other != null) foreach (var batch in other) front -= batch.count;
                return front;
            }
        }
        public bool Mixed => other?.Count > 0;
        public bool Accepts(int product) => count == 0 || item == product && count < Capacity;

        internal void Store(InventoryStack stack)
        {
            if (count == 0)
            {
                item = stack.item;
                formula = stack.formula;
                coating = stack.coating;
                quality = unitCost = 0;
            }
            else if (!formula.Equals(stack.formula) || !coating.Equals(stack.coating))
            {
                other ??= new();
                var match = other.Find(b => b.formula.Equals(stack.formula) && b.coating.Equals(stack.coating));
                if (match == null)
                {
                    match = new CrateBatch { formula = stack.formula, coating = stack.coating };
                    other.Add(match);
                }
                match.count++;
            }
            count++;
        }

        internal void Cycle()
        {
            if (!Mixed) return;
            other.Add(new CrateBatch { count = FrontCount, formula = formula, coating = coating });
            Promote();
        }

        internal void RemoveFront(int amount)
        {
            int front = FrontCount;
            if (amount < 1 || amount > front) throw new ArgumentOutOfRangeException(nameof(amount));
            count -= amount;
            if (front == amount && Mixed) Promote();
            if (count == 0) formula = coating = default;
        }

        private void Promote()
        {
            formula = other[0].formula;
            coating = other[0].coating;
            other.RemoveAt(0);
        }
    }

    public sealed partial class GameWorld
    {
        // A display product's hit ID is its price key. For deposits identify the furniture instead.
        internal static int DepositTarget(WorldState world, ShopTarget target) => target.Site == Site.Shelf
            ? world.Piece(Site.Shelf, target.Display).id : target.Id;

        private string Deposit(PlayerState player, ShopTarget target, GameAction action)
        {
            var stack = player.Held;
            if (stack == null || stack.count < 1) return "error.stock";
            if (target.Site is not (Site.Shelf or Site.Warehouse) || (int)target.Kind != action.extra ||
                DepositTarget(State, target) != action.value) return "error.reach";

            if (target.Site == Site.Shelf)
            {
                if (DisplayRoom(target.Display, stack.item) == 0) return "error.capacity";
                DisplayGoods(target.Display, stack.item, stack.formula, stack.coating, 1);
            }
            else
            {
                Crate destination;
                if (target.Kind == ShopTargetKind.Crate)
                {
                    destination = State.warehouse.Find(c => c.id == target.Id);
                    if (destination == null) return "error.reach";
                    if (!destination.Accepts(stack.item))
                        return destination.item == stack.item ? "error.crateFull" : "error.crateType";
                }
                else
                {
                    destination = FirstBox(target.Display, stack.item);
                    if (destination == null) return "error.noBox";
                }
                destination.Store(stack);
            }
            InventoryLayout.Consume(player, stack, 1);
            return null;
        }

        private Crate FirstBox(int rack, int item)
        {
            int used = 0;
            Crate first = null;
            foreach (var box in State.warehouse)
            {
                if (box.rackSlot < 0 || ShopTargets.RackOf(box.rackSlot) != rack) continue;
                used++;
                if (box.Accepts(item) && (first == null || first.rackSlot > box.rackSlot)) first = box;
            }
            if (first != null || used >= ShopTargets.SlotsPerRack) return first;
            var fresh = new Crate { id = State.nextId++ };
            PutOnRack(fresh, rack);
            return fresh;
        }

        private int DisplayRoom(int display, int item) =>
            (ShopShelf.Capacity - State.shelf.UsedAt(display)) / Catalog.Get(item).ShelfSize;

        private void DisplayGoods(int display, int item, PotionEffects formula, PotionEffects coating, int count)
        {
            var line = State.shelf.stock.Find(s => s.display == display && s.item == item &&
                s.formula.Equals(formula) && s.coating.Equals(coating));
            if (line == null)
            {
                line = new ShelfStock
                {
                    display = display, item = item, formula = formula, coating = coating,
                    batch = display > 0 || item == (int)Item.Brew || !coating.Empty ? State.nextId++ : 0,
                    manualPrice = State.market[item]
                };
                State.shelf.stock.Add(line);
            }
            line.count += count;
        }

        private string Unpack(Crate crate, int display, bool single)
        {
            if (crate.count == 0) return "error.stock";
            int left = Mathf.Min(DisplayRoom(display, crate.item), single ? 1 : crate.count);
            if (left <= 0) return "error.capacity";
            while (left > 0)
            {
                int amount = Mathf.Min(left, crate.FrontCount);
                DisplayGoods(display, crate.item, crate.formula, crate.coating, amount);
                crate.RemoveFront(amount);
                left -= amount;
            }
            return null;
        }
    }
}
