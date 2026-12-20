using UnityEngine;

namespace DungeonsNShops
{
    public enum ShopTargetKind { None, Site, Crate, Payment, Brew }

    public readonly struct ShopTarget
    {
        public readonly ShopTargetKind Kind;
        public readonly Site Site;
        public readonly int Id, Index, Display;

        public ShopTarget(ShopTargetKind kind, Site site, int id = 0, int index = 0, int display = 0)
        {
            Kind = kind;
            Site = site;
            Id = id;
            Index = index;
            Display = display;
        }
    }

    public static class ShopTargets
    {
        public const int SlotsPerRack = 12;

        // Existing saves alternate slots on the first two racks. Extra racks append twelve slots each.
        public static int RackOf(int slot) => slot < 2 * SlotsPerRack ? slot % 2 : slot / SlotsPerRack;
        public static Vector3 StoredPosition(Furnishing rack, int slot)
        {
            if (rack.rack < 2) return rack.Point(CratePosition(slot));
            int local = slot % SlotsPerRack;
            return rack.Point(CratePosition(2 * local + 1));
        }
        private const float Range = 3.1f;

        public static readonly Vector3 CrateSize = new(0.52f, 0.4f, 0.73f);
        public static readonly Vector3 SignSize = new(1.15f, 0.62f, 0.17f);
        public static readonly Vector3 CoinSize = new(0.16f, 0.16f, 0.16f);

        public static Vector3 CratePosition(int slot) =>
            new(slot % 2 == 0 ? -8.22f : -6.03f, 1.16f + slot / 12 * 0.54f, 1.15f + slot / 2 % 6 * 1.02f);

        public static Bounds Product(int used, int size) => new(
            new Vector3(-3.93f + (used + size / 2f) * 0.155f, 1.055f, 1.94f),
            new Vector3(size * 0.155f - 0.015f, size >= 4 ? 0.15f : 0.22f, 0.36f));

        public static Vector3 CoinPosition(int index) =>
            new(-0.94f + index % 10 * 0.209f, 1.02f, 4.8f + index / 10 * 0.17f);

        public static Vector3 RackPosition(int side, float height) => new(side == 0 ? -8.22f : -6.03f, height, 3.7f);

        public static Bounds Station(Site site)
        {
            Vector3 position = Map.SitePosition(site);
            return site switch
            {
                Site.Shelf => new Bounds(position + Vector3.up * 0.61f, new Vector3(2.05f, 1.22f, 0.7f)),
                Site.Register => new Bounds(position + Vector3.up * 0.45f, new Vector3(2.2f, 0.9f, 0.65f)),
                Site.Bin => new Bounds(position + Vector3.up * 0.52f, new Vector3(0.84f, 1.04f, 0.84f)),
                Site.Sign => new Bounds(position + Vector3.up * 1.42f, SignSize),
                Site.Bench => new Bounds(position + Vector3.up * 0.55f, new Vector3(2, 1.1f, 0.9f)),
                _ => new Bounds(position + Vector3.up * 0.9f, new Vector3(1.3f, 1.8f, 1.15f))
            };
        }

        public static ShopTarget Find(WorldState world, Vector3 position, float yaw, float pitch, bool holdingCrate, float eye = 1.62f)
        {
            Ray ray = new(position + Vector3.up * eye, Quaternion.Euler(pitch, yaw, 0) * Vector3.forward);
            float nearest = Range;
            ShopTarget target = default;

            void Consider(Bounds bounds, ShopTarget candidate)
            {
                if (!bounds.IntersectRay(ray, out float distance) || distance >= nearest) return;
                nearest = distance;
                target = candidate;
            }

            foreach (Crate crate in world.warehouse)
            {
                if (holdingCrate || crate.rackSlot < 0) continue;
                var rack = world.Piece(Site.Warehouse, RackOf(crate.rackSlot));
                if (world.Moving(rack.id)) continue;
                Consider(new Bounds(StoredPosition(rack, crate.rackSlot), rack.Extent(CrateSize)),
                    new ShopTarget(ShopTargetKind.Crate, Site.Warehouse, crate.id));
            }

            if (!holdingCrate)
                foreach (Crate crate in world.dropped)
                {
                    var rotation = Quaternion.Euler(crate.angles);
                    Ray localRay = new(Quaternion.Inverse(rotation) * (ray.origin - crate.position),
                        Quaternion.Inverse(rotation) * ray.direction);
                    if (new Bounds(Vector3.zero, CrateSize).IntersectRay(localRay, out float distance) && distance < nearest)
                    {
                        nearest = distance;
                        target = new ShopTarget(ShopTargetKind.Crate, Site.None, crate.id);
                    }
                }

            if (!holdingCrate && world.benchBottles.Count > 0)
                foreach (var bottle in BenchDrop.VisibleBottles(world))
                    Consider(new Bounds(bottle.point, new Vector3(.18f, .27f, .18f)),
                        new ShopTarget(ShopTargetKind.Brew, Site.Bench, bottle.drop.id));

            Customer buyer = world.customer;
            if (buyer?.phase == CustomerPhase.Checkout && buyer.payment != null)
                for (int i = 0; i < buyer.payment.Length; i++)
                    if ((buyer.collected & (1 << i)) == 0)
                        Consider(new Bounds(world.Piece(Site.Register, buyer.checkout).Point(CoinPosition(i)), CoinSize), new ShopTarget(ShopTargetKind.Payment, Site.Register, buyer.id, i));

            foreach (Site site in ShopLayout.Services)
                Consider(Station(site), new ShopTarget(ShopTargetKind.Site, site));
            foreach (var piece in world.furniture)
            {
                if (world.Moving(piece.id)) continue;
                if (piece.kind == Site.Bench && target.Kind == ShopTargetKind.Brew) continue;
                if (piece.kind == Site.Warehouse && target.Kind == ShopTargetKind.Crate && target.Site == Site.Warehouse) continue;
                Consider(piece.Bounds, new ShopTarget(ShopTargetKind.Site, piece.kind, piece.id, display: piece.rack));
            }

            if (target.Site == Site.Shelf && !holdingCrate)
            {
                var shelf = world.Piece(Site.Shelf, target.Display);
                int used = 0;
                float productDistance = Range;
                foreach (ShelfStock line in world.shelf.stock)
                {
                    if (line.display != shelf.rack) continue;
                    int size = Catalog.Get(line.item).ShelfSize;
                    for (int unit = 0; unit < line.count; unit++, used += size)
                    {
                        Bounds item = Product(used, size);
                        if (new Bounds(shelf.Point(item.center), shelf.Extent(item.size)).IntersectRay(ray, out float hit) && hit < productDistance)
                        {
                            productDistance = hit;
                            target = new ShopTarget(ShopTargetKind.Site, Site.Shelf, line.Key, 1, shelf.rack);
                        }
                    }
                }
            }
            return target;
        }
    }
}
