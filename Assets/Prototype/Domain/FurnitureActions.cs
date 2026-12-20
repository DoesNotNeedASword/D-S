namespace DungeonsNShops
{
    public sealed partial class GameWorld
    {
        private string Furnish(PlayerState player, MoveInput aim, GameAction action)
        {
            if (player.zone != Zone.Shop || player.ready || State.CraftFor(player.id) != null)
                return "error.busy";

            if (action.kind == ActionKind.TransferChest) return Transfer(player, action);
            if (action.kind == ActionKind.CancelFurniture)
            {
                player.movingFurniture = 0;
                return null;
            }
            if (State.customer?.id > 0) return "error.layoutTrading";
            if (action.kind is ActionKind.BuyFurniture or ActionKind.LiftFurniture)
            {
                if (action.kind == ActionKind.BuyFurniture)
                {
                    int price = ShopLayout.Price((Site)action.value);
                    if (!At(player, Site.Carpenter) || price == 0) return "error.reach";
                    if (State.money < price) return "error.money";
                    player.movingFurniture = -action.value;
                    player.furnitureTurns = 0;
                }
                else
                {
                    var piece = ShopLayout.Aimed(State, player, aim.yaw, aim.pitch);
                    if (piece == null || action.value != piece.id) return "error.reach";
                    if (State.Moving(piece.id) || (piece.kind == Site.Bench && State.CraftAt(piece.rack) != null) ||
                        (piece.kind == Site.Bed && State.players.Exists(p => p.night == NightChoice.Sleeping)))
                        return "error.busy";
                    player.movingFurniture = piece.id;
                    player.furnitureTurns = piece.turns;
                }
                return null;
            }

            if (player.movingFurniture == 0) return "error.reach";
            if (action.kind == ActionKind.RotateFurniture)
            {
                player.furnitureTurns = (player.furnitureTurns + 1) % 4;
                return null;
            }
            var next = ShopLayout.Preview(State, player, aim.yaw, aim.pitch);
            if (!ShopLayout.Valid(State, next)) return "error.layout";
            if (next.id < 0)
            {
                State.money -= ShopLayout.Price(next.kind);
                next.id = State.furniture.Count + 1;
                State.furniture.Add(next);
                if (next.kind == Site.Warehouse) FillRack();
            }
            else
            {
                var piece = State.furniture.Find(f => f.id == next.id);
                piece.turns = next.turns;
                piece.position = next.position;
                piece.revision++;
            }
            player.movingFurniture = 0;
            State.layoutRevision++;
            cratePhysics?.Dispose();
            cratePhysics = null;
            return null;
        }

        // Both grids share the existing inventory footprints. Moving the actual stack preserves
        // coatings, formulae and quantities. A stale drag from the other client must not move a new item.
        internal const int StorageCells = InventoryLayout.BackpackSize * 2;
        internal const int MoveCodes = StorageCells * StorageCells;
        internal static int StorageCode(int revision, int from, int to) =>
            (revision & 65535) * MoveCodes + from * StorageCells + to;

        private string Transfer(PlayerState player, GameAction action)
        {
            var piece = State.furniture.Find(f => f.id == action.value);
            if (piece == null || !piece.Storage || !piece.Near(player.position) || State.Moving(piece.id))
                return "error.reach";
            if (action.extra < 0 || action.extra / MoveCodes != (piece.revision & 65535)) return "error.stock";
            const int count = InventoryLayout.BackpackSize;
            int from = action.extra / StorageCells % StorageCells, to = action.extra % StorageCells;
            var source = from < count ? player.inventory : piece.contents;
            var target = to < count ? player.inventory : piece.contents;
            var stack = InventoryLayout.At(source, from % count);
            if (stack == null) return "error.stock";
            if (!InventoryLayout.Fits(target, stack.item, to % count, stack)) return "error.capacity";
            if (source != target)
            {
                source.Remove(stack);
                target.Add(stack);
            }
            stack.cell = to % count;
            piece.revision++;
            return null;
        }
    }
}
