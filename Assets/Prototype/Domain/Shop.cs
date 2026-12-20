using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    public sealed partial class GameWorld
    {
        public const int OrderSize = 6;
        private readonly CustomerFactory customers = new();

        public static int ShelfPrice(WorldState state, ShelfStock stock) =>
            stock.marketPrice ? state.market[stock.item] : stock.manualPrice;

        public static int OrderQuantity(WorldState state, int item) =>
            state.demand?.Quantity((Item)item) ?? OrderSize;

        public static int OrderCost(WorldState state, int item) =>
            Mathf.Max(1, Mathf.RoundToInt(state.market[item] * OrderQuantity(state, item) * 0.8f));

        private void RollMarket()
        {
            State.demand = MarketDay.Roll();
            for (int item = 0; item < Catalog.Count; item++)
            {
                int value = Catalog.Get(item).BaseValue;
                State.market[item] = value + Random.Range(-value / 10, value / 10 + 1);
            }
        }

        private void AddCrate(int item, int count, int unitCost, int quality = 0, PotionEffects formula = default)
        {
            PutOnRack(new Crate { id = State.nextId++, item = item, count = count, unitCost = unitCost, quality = quality, formula = formula });
        }

        private void PutOnRack(Crate crate, int preferredRack = -1)
        {
            crate.rackSlot = -1;
            State.warehouse.Add(crate);
            FillRack(preferredRack);
        }

        private void FillRack(int preferredRack = -1)
        {
            int capacity = State.PieceCount(Site.Warehouse) * ShopTargets.SlotsPerRack;
            var occupied = new bool[capacity];
            foreach (var crate in State.warehouse)
            {
                int at = crate.rackSlot;
                if (at < 0 || at >= capacity || occupied[at]) crate.rackSlot = -1;
                else occupied[at] = true;
            }
            foreach (var crate in State.warehouse)
            {
                if (crate.rackSlot >= 0) continue;
                int fallback = -1;
                for (int i = 0; i < capacity; i++)
                {
                    if (occupied[i]) continue;
                    if (fallback < 0) fallback = i;
                    if (preferredRack < 0 || ShopTargets.RackOf(i) == preferredRack)
                    {
                        fallback = i;
                        break;
                    }
                }
                if (fallback < 0) break;
                occupied[fallback] = true;
                crate.rackSlot = fallback;
            }
        }

        private string Trade(PlayerState player, Controls control, GameAction action)
        {
            if (player.ready || player.night == NightChoice.Sleeping || State.CraftFor(player.id) != null)
                return "error.busy";

            if (player.zone != Zone.Shop) return "error.reach";
            ShopTarget target = default;
            if (action.kind is ActionKind.CarryCrate or ActionKind.TakeCrate or ActionKind.PlaceCrate or
                ActionKind.DiscardCrate or ActionKind.Stock or ActionKind.Open or ActionKind.Close or ActionKind.Sell)
                target = ShopTargets.Find(State, player.position, control.input.yaw, control.input.pitch, player.HoldingCrate, player.EyeHeight);

            switch (action.kind)
            {
                case ActionKind.DropCrate:
                    if (!player.HoldingCrate) return "error.stock";
                    Crate thrown = player.carriedCrate;
                    Vector3 aim = Quaternion.Euler(control.input.pitch, control.input.yaw, 0) * Vector3.forward;
                    thrown.position = player.position + Vector3.up * (player.EyeHeight - 0.15f);
                    thrown.angles = Vector3.up * control.input.yaw;
                    thrown.velocity = aim * 3.8f + Vector3.up * 0.55f;
                    thrown.spin = new Vector3(1.4f, 1.8f, 0.7f);
                    State.dropped.Add(thrown);
                    player.carriedCrate = null;
                    player.crateActive = false;
                    break;
                case ActionKind.DiscardCrate:
                    if (!player.HoldingCrate || player.carriedCrate.id != action.value || target.Site != Site.Bin) return "error.reach";
                    player.carriedCrate = null;
                    player.crateActive = false;
                    break;
                case ActionKind.CarryCrate:
                    if (player.carriedCrate?.id > 0) return "error.holding";
                    if (target.Kind != ShopTargetKind.Crate || target.Id != action.value) return "error.reach";
                    var container = target.Site == Site.Warehouse ? State.warehouse : State.dropped;
                    Crate picked = container.Find(c => c.id == action.value);
                    if (picked == null) return "error.stock";
                    container.Remove(picked);
                    cratePhysics?.Release(picked.id);
                    picked.rackSlot = -1;
                    player.carriedCrate = picked;
                    player.crateActive = true;
                    FillRack();
                    break;
                case ActionKind.TakeCrate:
                    bool own = player.HoldingCrate && player.carriedCrate.id == action.value;
                    if (!own && (target.Kind != ShopTargetKind.Crate || target.Id != action.value)) return "error.reach";
                    Crate source = own ? player.carriedCrate : State.warehouse.Find(c => c.id == action.value) ?? State.dropped.Find(c => c.id == action.value);
                    if (source == null || source.count <= 0) return "error.stock";
                    if (!InventoryLayout.Add(player, source.item, 1, formula: source.formula)) return "error.capacity";
                    source.count--;
                    break;
                case ActionKind.PlaceCrate:
                    if (!player.HoldingCrate || player.carriedCrate.id != action.value ||
                        target.Kind != ShopTargetKind.Site || target.Site != Site.Warehouse) return "error.reach";
                    PutOnRack(player.carriedCrate, target.Display);
                    player.carriedCrate = null;
                    player.crateActive = false;
                    break;
                case ActionKind.Stock:
                    if (!player.HoldingCrate || player.carriedCrate.id != action.value ||
                        target.Kind != ShopTargetKind.Site || target.Site != Site.Shelf) return "error.reach";
                    Crate crate = player.carriedCrate;
                    if (crate.count <= 0) return "error.stock";
                    int size = Catalog.Get(crate.item).ShelfSize;
                    int room = (ShopShelf.Capacity - State.shelf.UsedAt(target.Display)) / size;
                    int count = Mathf.Min(room, action.extra == 1 ? 1 : crate.count);
                    if (count <= 0) return "error.capacity";
                    ShelfStock line = State.shelf.stock.Find(s => s.display == target.Display && s.item == crate.item && s.formula.Equals(crate.formula));
                    if (line == null)
                    {
                        line = new ShelfStock
                        {
                            display = target.Display, item = crate.item, formula = crate.formula,
                            batch = target.Display > 0 || crate.item == (int)Item.Brew ? State.nextId++ : 0,
                            manualPrice = State.market[crate.item]
                        };
                        State.shelf.stock.Add(line);
                    }
                    line.count += count;
                    crate.count -= count;
                    break;
                case ActionKind.Retrieve:
                    ShelfStock returned = State.shelf.stock.Find(s => s.Key == action.value);
                    if (returned == null || returned.count == 0) return "error.stock";
                    if (!NearDisplay(player, returned.display)) return "error.reach";
                    AddCrate(returned.item, returned.count, 0, formula: returned.formula);
                    returned.count = 0;
                    break;
                case ActionKind.Price:
                    ShelfStock priced = State.shelf.stock.Find(s => s.Key == action.value);
                    if (priced == null || priced.count <= 0) return "error.stock";
                    if (action.extra == 0 || action.extra < -Money.MaxPrice || action.extra > Money.MaxPrice)
                        return "error.price";
                    if (!NearDisplay(player, priced.display)) return "error.reach";
                    priced.manualPrice = Mathf.Abs(action.extra);
                    priced.marketPrice = action.extra < 0;
                    break;
                case ActionKind.Open:
                    if (State.players.Exists(p => p.movingFurniture != 0)) return "error.busy";
                    if (target.Site != Site.Sign) return "error.reach";
                    if (State.phase != DayPhase.Preparation || player.ep < balance.shiftEnergy) return "error.shift";
                    State.phase = DayPhase.Trading;
                    State.nextCustomer = 1;
                    WorkShift(player);
                    break;
                case ActionKind.Sell:
                    return CollectPayment(player, target, action);
                case ActionKind.Close:
                    if (target.Site != Site.Sign) return "error.reach";
                    if (State.phase == DayPhase.Night) return "error.night";
                    if (State.customer?.phase == CustomerPhase.Checkout && State.customer.collected != 0)
                        return "error.payment";
                    State.phase = DayPhase.Night;
                    if (State.customer != null && State.customer.phase != CustomerPhase.Leaving)
                        CancelVisit(State.customer);
                    Notify(player, "notice.night");
                    return null;
                case ActionKind.PackStock:
                    if (!At(player, Site.Warehouse)) return "error.reach";
                    InventoryStack stock = InventoryLayout.At(player, action.value);
                    if (stock == null || stock.cell >= InventoryLayout.BackpackSize) return "error.stock";
                    if (!stock.coating.Empty) return "error.packCoating";
                    AddCrate(stock.item, stock.count, 0, formula: stock.formula);
                    InventoryLayout.Consume(player, stock, stock.count);
                    break;
                case ActionKind.ExpandBelt:
                    if (!At(player, Site.Supplier)) return "error.reach";
                    if (player.quickSlots >= InventoryLayout.HotbarSize) return "error.capacity";
                    int beltCost = InventoryLayout.BeltPrice(player);
                    if (State.money < beltCost) return "error.money";
                    State.money -= beltCost;
                    player.quickSlots++;
                    break;
                case ActionKind.Order:
                    if (!At(player, Site.Supplier)) return "error.reach";
                    if (!Catalog.Valid(action.value) || action.value == (int)Item.Brew) return "error.stock";
                    if (State.deliveries.Count >= 8) return "error.capacity";
                    int cost = OrderCost(State, action.value);
                    if (State.money < cost) return "error.money";
                    State.money -= cost;
                    int quantity = OrderQuantity(State, action.value);
                    State.deliveries.Add(new PendingDelivery
                    {
                        morning = State.day + 1,
                        paid = cost,
                        crate = new Crate { id = State.nextId++, item = action.value, count = quantity, unitCost = Mathf.RoundToInt((float)cost / quantity) }
                    });
                    Notify(player, "notice.order");
                    break;
                case ActionKind.Loan:
                    if (!At(player, Site.Bank)) return "error.reach";
                    if (State.debt > 50) return "error.debt";
                    State.debt += 50;
                    State.money += 45;
                    break;
                case ActionKind.Repay:
                    if (!At(player, Site.Bank)) return "error.reach";
                    int payment = Mathf.Min(20, Mathf.Min(State.money, State.debt));
                    State.money -= payment;
                    State.debt -= payment;
                    break;
                case ActionKind.Decor:
                    var stand = State.Piece(Site.Decor, action.value);
                    if (stand == null || !stand.Near(player.position) || State.Moving(stand.id)) return "error.reach";
                    if (stand.rack == 0) State.decorated = !State.decorated;
                    else stand.decorated = !stand.decorated;
                    break;
                default:
                    return "error.reach";
            }

            if (State.phase == DayPhase.Night && player.night == NightChoice.Free)
                player.night = NightChoice.Working;
            return null;
        }

        private bool NearDisplay(PlayerState player, int display)
        {
            var shelf = State.Piece(Site.Shelf, display);
            return shelf != null && !State.Moving(shelf.id) && shelf.Near(player.position);
        }

        private string CollectPayment(PlayerState player, ShopTarget target, GameAction action)
        {
            Customer customer = State.customer;
            if (target.Kind != ShopTargetKind.Payment || target.Id != action.value || target.Index != action.extra ||
                customer?.phase != CustomerPhase.Checkout) return "error.customer";
            if (customer.collected == 0 && !player.workedShift && player.ep < balance.shiftEnergy) return "error.shift";

            if (player.ep >= balance.shiftEnergy) WorkShift(player);
            customer.collected |= 1 << target.Index;
            if (customer.collected != (1 << customer.payment.Length) - 1) return null;

            // Stock already left the shelf at pickup. Only the last stack of coins settles the till.
            State.money += customer.price;
            CustomerRoute.Leave(customer);
            Notify(player, "notice.sold");
            return null;
        }

        private void WorkShift(PlayerState player)
        {
            if (player.workedShift) return;
            player.ep -= balance.shiftEnergy;
            player.workedShift = true;
        }

        private void RestoreMarket()
        {
            if (State.demand?.effects?.Length != (int)Need.Gear) State.demand = MarketDay.Roll();
            var buyer = State.customer;
            if (buyer == null || buyer.budget > 0) return;

            // Older saves reserved shelf goods until payment. Convert once, preserving paid stacks.
            buyer.budget = CustomerDemand.Budget(buyer.Profession);
            buyer.notes = new();
            buyer.pickingKey = -1;
            buyer.position = buyer.phase switch
            {
                CustomerPhase.Walking => CustomerRoute.Entrance,
                CustomerPhase.Choosing => CustomerRoute.ShelfEnd,
                _ => CustomerRoute.Checkout
            };
            buyer.yaw = 180 + State.Piece(Site.Register, buyer.checkout).turns * 90;
            if (buyer.phase == CustomerPhase.Leaving) CustomerRoute.Leave(buyer);
            if (buyer.phase != CustomerPhase.Checkout) return;
            foreach (var line in buyer.cart)
            {
                var source = State.shelf.stock.Find(s => s.Key == line.Key);
                if (source == null) continue;
                line.formula = source.formula;
                source.count = Mathf.Max(0, source.count - line.count);
            }
        }

        private void CancelVisit(Customer buyer)
        {
            foreach (var line in buyer.cart)
            {
                var original = State.shelf.stock.Find(s => s.Key == line.Key);
                int fits = original == null ? 0 :
                    Mathf.Min(line.count, (ShopShelf.Capacity - State.shelf.UsedAt(original.display)) / Catalog.Get(line.item).ShelfSize);
                if (fits > 0) original.count += fits;
                if (fits < line.count) AddCrate(line.item, line.count - fits, 0, formula: line.formula);
            }
            buyer.cart.Clear();
            buyer.price = 0;
            CustomerRoute.Leave(buyer);
        }

        private void TickCustomer(float delta)
        {
            var buyer = State.customer;
            if (buyer == null)
            {
                if (State.phase != DayPhase.Trading || State.players.Exists(p => p.movingFurniture != 0)) return;
                State.nextCustomer -= delta;
                if (State.nextCustomer <= 0)
                {
                    State.customer = customers.Create(State.nextId++);
                    Dirty = true;
                }
                return;
            }

            switch (buyer.phase)
            {
                case CustomerPhase.Walking:
                    if (!CustomerRoute.Walk(State, buyer, delta)) return;
                    buyer.phase = CustomerPhase.Choosing;
                    buyer.remaining = .7f;
                    break;
                case CustomerPhase.Choosing:
                    Browse(buyer, delta);
                    return;
                case CustomerPhase.Carrying:
                    if (!CustomerRoute.Walk(State, buyer, delta)) return;
                    buyer.phase = CustomerPhase.Checkout;
                    buyer.payment = Money.Stacks(buyer.price);
                    buyer.remaining = 55;
                    buyer.yaw = 180 + State.Piece(Site.Register, buyer.checkout).turns * 90;
                    break;
                case CustomerPhase.Checkout:
                    if (buyer.collected != 0) return;
                    buyer.remaining -= delta;
                    if (buyer.remaining > 0) return;
                    CancelVisit(buyer);
                    break;
                case CustomerPhase.Leaving:
                    if (!CustomerRoute.Walk(State, buyer, delta)) return;
                    State.customer = null;
                    State.nextCustomer = balance.customerInterval;
                    break;
            }
            Dirty = true;
        }

        private void Browse(Customer buyer, float delta)
        {
            var shelf = State.Piece(Site.Shelf, buyer.display);
            if (buyer.pickingKey < 0)
            {
                if (!CustomerRoute.Approach(buyer, shelf.Point(CustomerRoute.ShelfEnd), delta)) return;
                buyer.yaw = 180 + shelf.turns * 90;
                buyer.remaining -= delta;
                if (buyer.remaining <= 0) ChooseNext(buyer);
                return;
            }

            // Recalculate the item's location after each player action. Stock can move or sell out.
            int used = 0;
            foreach (var stock in State.shelf.stock)
            {
                if (stock.display != buyer.display) continue;
                int size = Catalog.Get(stock.item).ShelfSize;
                if (stock.Key == buyer.pickingKey && stock.count > 0)
                {
                    if (!CustomerRoute.Approach(buyer, shelf.Point(CustomerRoute.AtProduct(used, size)), delta)) return;
                    buyer.yaw = 180 + shelf.turns * 90;
                    buyer.remaining -= delta;
                    if (buyer.remaining > 0) return;
                    var decision = CustomerDemand.Evaluate(State, buyer, stock, balance.demandElasticity);
                    if (decision.reason == Choice.Take)
                    {
                        stock.count--;
                        buyer.cart.Add(new PurchaseLine
                        {
                            item = stock.item, count = 1, batch = stock.batch,
                            formula = stock.formula, unitPrice = decision.price
                        });
                        buyer.price += decision.price;
                        RecordChoice(buyer, decision);
                    }
                    break;
                }
                used += stock.count * size;
            }
            ChooseNext(buyer);
        }

        private void ChooseNext(Customer buyer)
        {
            Dirty = true;
            ShelfStock best = null;
            CustomerNote chosen = null;
            CustomerNote rejected = null;
            if (buyer.cart.Count < CustomerDemand.Limit(buyer.Profession))
            {
                foreach (var stock in State.shelf.stock)
                {
                    if (stock.display != buyer.display || stock.count <= 0 || buyer.cart.Exists(line => line.Key == stock.Key)) continue;
                    var decision = CustomerDemand.Evaluate(State, buyer, stock, balance.demandElasticity);
                    if (decision.reason != Choice.Take)
                    {
                        if (rejected == null || decision.utility > rejected.utility) rejected = decision;
                        continue;
                    }
                    if (chosen != null && decision.utility <= chosen.utility) continue;
                    chosen = decision;
                    best = stock;
                }
            }

            if (best != null)
            {
                buyer.pickingKey = best.Key;
                buyer.remaining = CustomerRoute.PickSeconds;
                return;
            }
            if (rejected != null) RecordChoice(buyer, rejected);
            if (buyer.cart.Count < CustomerDemand.Limit(buyer.Profession) && State.Piece(Site.Shelf, buyer.display + 1) != null)
            {
                buyer.display++;
                buyer.phase = CustomerPhase.Walking;
                buyer.pickingKey = -1;
                return;
            }
            if (buyer.cart.Count > 0)
            {
                float nearest = float.PositiveInfinity;
                foreach (var till in State.furniture)
                {
                    if (till.kind != Site.Register) continue;
                    float distance = Map.Distance(buyer.position, till.Point(CustomerRoute.Checkout));
                    if (distance >= nearest) continue;
                    nearest = distance;
                    buyer.checkout = till.rack;
                }
                buyer.phase = CustomerPhase.Carrying;
            }
            else
            {
                foreach (PlayerState player in State.players.Where(p => p.online && p.zone == Zone.Shop))
                    Notify(player, State.shelf.Used == 0 ? "notice.empty" : "market.noMatch");
                CustomerRoute.Leave(buyer);
            }
        }

        private static void RecordChoice(Customer buyer, CustomerNote note)
        {
            buyer.notes.Add(note);
            Debug.Log($"[Market #{buyer.id}] {buyer.Profession} {note.reason} {(Item)note.item} at {note.price}, " +
                      $"budget {buyer.budget}, main need {note.need}, class {note.classPercent}%, day {note.dayPercent}%, score {note.utility}");
        }
    }
}
