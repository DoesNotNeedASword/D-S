using UnityEngine;

namespace DungeonsNShops
{
    // Keep the customer's feet in the open aisle west of the till. All legs are travelled
    // on the host, including an interrupted visit, so guests only need the replicated pose.
    internal static class CustomerRoute
    {
        public const float PickSeconds = .65f;
        public static readonly Vector3 Entrance = new(4.5f, 0, 8.7f);
        private static readonly Vector3 Shelf = Map.SitePosition(Site.Shelf) + Vector3.forward * .88f;
        private static readonly Vector3 Till = Map.SitePosition(Site.Register);
        private static readonly Vector3 Corner = Till + new Vector3(-2.12f, 0, 1.32f);
        public static readonly Vector3 Checkout = Till + new Vector3(.48f, 0, 1.03f);
        public static readonly Vector3 ShelfEnd = Shelf - Vector3.right * .69f;
        private static readonly Vector3[] Arrival = { Corner, Shelf + Vector3.right * .69f };
        private static readonly Vector3[] ToTill = { Corner, Checkout };
        private static readonly Vector3[] Exit = { Corner, Entrance };

        public static Vector3 AtProduct(int used, int size) =>
            new(ShopTargets.Product(used, size).center.x, 0, Shelf.z);

        public static void Leave(Customer buyer)
        {
            buyer.phase = CustomerPhase.Leaving;
            // From the cashier or the upper aisle there is a clear line to the exit.
            buyer.waypoint = buyer.position.z >= Checkout.z ? 1 : 0;
        }

        public static bool Walk(Customer buyer, float dt)
        {
            var path = buyer.phase switch
            {
                CustomerPhase.Walking => Arrival,
                CustomerPhase.Carrying => ToTill,
                _ => Exit
            };
            if (!Approach(buyer, path[buyer.waypoint], dt, 1.9f)) return false;
            if (++buyer.waypoint < path.Length) return false;
            buyer.waypoint = 0;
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
