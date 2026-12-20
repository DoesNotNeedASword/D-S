using UnityEngine;

namespace DungeonsNShops
{
    // The host walks the full route. Clients need only the current pose, phase and cart.
    internal static class CustomerRoute
    {
        public const float PickSeconds = .65f;
        public static readonly Vector3 Entrance = new(4.5f, 0, 8.7f);
        private static readonly Vector3 Shelf = Map.SitePosition(Site.Shelf) + Vector3.forward * .88f;
        private static readonly Vector3 Till = Map.SitePosition(Site.Register);
        public static readonly Vector3 Checkout = Till + new Vector3(.48f, 0, 1.03f);
        public static readonly Vector3 ShelfEnd = Shelf - Vector3.right * .69f;
        public static readonly Vector3 ShelfStart = Shelf + Vector3.right * .69f;

        public static Vector3 AtProduct(int used, int size) =>
            new(ShopTargets.Product(used, size).center.x, 0, Shelf.z);

        public static void Leave(Customer buyer)
        {
            buyer.phase = CustomerPhase.Leaving;
            buyer.route = null;
        }

        public static bool Walk(WorldState world, Customer buyer, float dt)
        {
            if (buyer.route == null || buyer.routedPhase != buyer.phase)
            {
                var goal = buyer.phase switch
                {
                    CustomerPhase.Walking => world.Piece(Site.Shelf, buyer.display).Point(ShelfStart),
                    CustomerPhase.Carrying => world.Piece(Site.Register, buyer.checkout).Point(Checkout),
                    _ => Entrance
                };
                buyer.route = new ShopNavigation(world.furniture).Find(buyer.position, goal);
                buyer.routedPhase = buyer.phase;
            }
            if (buyer.route == null || !Approach(buyer, buyer.route.Peek(), dt, 1.9f)) return false;
            buyer.route.Dequeue();
            if (buyer.route.Count != 0) return false;
            buyer.route = null;
            return true;
        }

        public static bool Approach(Customer buyer, Vector3 point, float dt, float speed = 1.05f)
        {
            Vector3 direction = point - buyer.position;
            if (direction.sqrMagnitude > .0025f)
                buyer.yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            buyer.position = Vector3.MoveTowards(buyer.position, point, dt * speed);
            return buyer.position == point;
        }
    }
}
