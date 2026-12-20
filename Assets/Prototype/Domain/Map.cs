using UnityEngine;

namespace DungeonsNShops
{
    public static class Map
    {
        public static readonly Vector3 ShopSpawn = new(0, 0, -3);
        public static readonly Vector3 RaidSpawn = new(0, 0, 2);
        public static readonly Vector3 Cache = new(0, 0, 49);
        public static readonly Vector3 BossGate = new(0, 0, 58);

        public static Vector3 SitePosition(Site site) => site switch
        {
            Site.Shelf => new(-3, 0, 2),
            Site.Warehouse => new(-7, 0, 4),
            Site.Register => new(0, 0, 5),
            Site.Supplier => new(6, 0, 5),
            Site.Bank => new(8, 0, 0),
            Site.Bench => new(-7, 0, -4),
            Site.Gate => new(0, 0, 9),
            Site.Chest => new(-2.5f, 0, -5),
            Site.Carpenter => new(6, 0, -4),
            Site.Bed => new(-7, 0, -8),
            Site.Decor => new(6, 0, -8),
            Site.Sign => new(1.9f, 0, 4.65f),
            Site.Bin => new(-4.6f, 0, -0.8f),
            Site.Exit => new(0, 0, 0),
            _ => Vector3.zero
        };

        // x/z footprints are shared by authoritative movement and the blockout renderer.
        public static readonly Rect[] ShopObstacles =
        {
            new(-8.8f, 0.5f, 0.35f, 7), new(-5.6f, 0.5f, 0.35f, 7),
            new(-4, 1.7f, 2, 0.6f), new(-1.1f, 4.7f, 2.2f, 0.65f),
            new(-8, -4.35f, 2, 0.7f)
        };

        public static readonly Rect[] RaidObstacles =
        {
            new(-6, 13, 8, 1), new(-2, 23, 8, 1), new(-6, 34, 8, 1),
            new(-2, 44, 8, 1), new(-1.1f, 65, 2.2f, 3)
        };

        public static float Distance(Vector3 a, Vector3 b) =>
            Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        public static Site NearestSite(PlayerState player)
        {
            Site nearest = Site.None;
            float distance = 2.45f;
            int first = player.zone == Zone.Raid ? (int)Site.Exit : (int)Site.Shelf;
            int last = player.zone == Zone.Raid ? (int)Site.Exit : (int)Site.Decor;
            for (int i = first; i <= last; i++)
            {
                Site site = (Site)i;
                if (player.zone == Zone.Shop && site == Site.Exit)
                    continue;
                float candidate = Distance(player.position, SitePosition(site));
                if (candidate < distance)
                {
                    distance = candidate;
                    nearest = site;
                }
            }
            return nearest;
        }

        public static Vector3 Move(Zone zone, Vector3 from, Vector3 delta, RaidState raid, WorldState world = null)
        {
            if (delta.x == 0 && delta.z == 0) return from;
            // Sweep in steps narrower than the actor, including long frames on slow hosts.
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z)) / .25f));
            for (int i = 0; i < steps; i++)
            {
                Vector3 x = from + Vector3.right * (delta.x / steps);
                if (Clear(zone, x, raid, world)) from = x;
                Vector3 z = from + Vector3.forward * (delta.z / steps);
                if (Clear(zone, z, raid, world)) from = z;
            }
            return from;
        }

        public static bool Visible(Vector3 from, Vector3 to, RaidState raid)
        {
            int steps = Mathf.CeilToInt(Distance(from, to) / .2f);
            for (int i = 0; i <= steps; i++)
                if (!Clear(Zone.Raid, Vector3.Lerp(from, to, i / (float)Mathf.Max(1, steps)), raid))
                    return false;
            return true;
        }

        private static bool Clear(Zone zone, Vector3 point, RaidState raid, WorldState world = null)
        {
            if (zone == Zone.Raid && raid != null && raid.seed != 0)
                return !raid.Sealed(point) && raid.Plan.Clear(point, raid.bossUnlocked);

            float width = zone == Zone.Shop ? 9.55f : 5.6f;
            float min = zone == Zone.Shop ? -9.55f : -0.7f;
            float max = zone == Zone.Shop ? 9.55f : raid?.bossUnlocked == true ? 79.5f : 57.5f;
            if (Mathf.Abs(point.x) > width || point.z < min || point.z > max)
                return false;

            if (zone == Zone.Shop && world != null)
                return ShopLayout.Clear(world.furniture, point, .25f);

            foreach (Rect box in zone == Zone.Shop ? ShopObstacles : RaidObstacles)
                if (point.x > box.xMin - 0.25f && point.x < box.xMax + 0.25f &&
                    point.z > box.yMin - 0.25f && point.z < box.yMax + 0.25f)
                    return false;
            return true;
        }
    }
}
