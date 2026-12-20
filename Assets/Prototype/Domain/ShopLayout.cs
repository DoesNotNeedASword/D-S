using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    [Serializable]
    public sealed class Furnishing
    {
        public int id, turns, rack, revision;
        public bool decorated;
        public Site kind;
        public Vector3 position;
        public List<InventoryStack> contents = new();

        public Quaternion Rotation => Quaternion.Euler(0, 90 * turns, 0);
        public Vector3 Origin => kind == Site.Warehouse ? ShopTargets.RackPosition(rack, 0) : Map.SitePosition(kind);
        public Vector3 Point(Vector3 original) => position + Rotation * (original - Origin);
        public Vector3 Size => kind switch
        {
            Site.Warehouse => new(.7f, 1.92f, 6.1f),
            Site.Shelf => new(2.05f, 1.22f, .7f),
            Site.Register => new(2.2f, .91f, .65f),
            Site.Bench => new(2, 1.1f, .9f),
            Site.Bed => new(1.15f, .7f, 1.76f),
            Site.Sign => new(1.15f, 1.73f, .2f),
            Site.Bin => new(.84f, 1.04f, .84f),
            Site.Decor => new(.9f, 1.32f, .9f),
            Site.Cabinet => new(1.32f, 1.95f, .68f),
            Site.Table => new(1.7f, .93f, .94f),
            _ => new(1.18f, .79f, .75f)
        };
        public Vector3 Extent(Vector3 size) => (turns & 1) == 0 ? size : new Vector3(size.z, size.y, size.x);
        public Bounds Bounds => new(position + Vector3.up * (Size.y * .5f), Extent(Size));
        public bool Storage => kind is Site.Chest or Site.Cabinet;
        public bool Near(Vector3 p) => Bounds.SqrDistance(p) <= 3.1f * 3.1f;
    }

    internal static class ShopLayout
    {
        public static readonly Site[] Services = { Site.Bank, Site.Supplier, Site.Gate, Site.Carpenter };
        public static readonly Site[] Offers = {
            Site.Chest, Site.Cabinet, Site.Shelf, Site.Warehouse, Site.Bench, Site.Bin,
            Site.Bed, Site.Table, Site.Register, Site.Sign, Site.Decor
        };
        public static int Price(Site kind) => kind switch
        {
            Site.Chest => 30, Site.Cabinet => 45, Site.Table => 20, Site.Bed => 55, Site.Shelf => 65,
            Site.Bench => 90, Site.Bin => 15, Site.Warehouse => 80,
            Site.Register => 75, Site.Sign => 25, Site.Decor => 10, _ => 0
        };

        public static List<Furnishing> Defaults()
        {
            var items = new List<Furnishing>();
            int nextRack = 0;
            foreach (Site kind in new[] { Site.Bed, Site.Bench, Site.Register, Site.Shelf, Site.Bin, Site.Sign,
                         Site.Decor, Site.Warehouse, Site.Warehouse, Site.Chest })
            {
                var piece = new Furnishing { kind = kind, id = items.Count + 1,
                    rack = kind == Site.Warehouse ? nextRack++ : 0 };
                piece.position = piece.Origin;
                items.Add(piece);
            }
            return items;
        }

        public static int PieceCount(this WorldState world, Site kind)
        {
            int count = 0;
            foreach (var f in world.furniture) if (f.kind == kind) count++;
            return count;
        }

        public static Furnishing Piece(this WorldState world, Site kind, int rack = 0)
        {
            foreach (var f in world.furniture) if (f.kind == kind && f.rack == rack) return f;
            return null;
        }

        public static bool Moving(this WorldState state, int id)
        {
            foreach (var p in state.players) if (p.movingFurniture == id) return true;
            return false;
        }

        public static bool Near(WorldState world, Vector3 position, Site kind)
        {
            bool movable = false;
            foreach (var piece in world.furniture)
            {
                if (piece.kind != kind) continue;
                movable = true;
                if (!world.Moving(piece.id) && piece.Near(position)) return true;
            }
            return !movable && Map.Distance(position, Map.SitePosition(kind)) <= 3.1f;
        }

        // A pre-layout save can have a player standing inside the new furniture.
        public static Vector3 SafePosition(WorldState state, Vector3 origin)
        {
            for (int step = 1; step <= 12; step++)
                for (int direction = 0; direction < 8; direction++)
                {
                    Vector3 p = origin + Quaternion.Euler(0, 45 * direction, 0) * Vector3.forward * (.25f * step);
                    if (Mathf.Abs(p.x) < 9.55f && Mathf.Abs(p.z) < 9.55f && Clear(state.furniture, p, .25f)) return p;
                }
            return Map.ShopSpawn;
        }

        public static bool Clear(List<Furnishing> items, Vector3 point, float margin)
        {
            foreach (var f in items)
            {
                var size = f.Extent(f.Size);
                if (Mathf.Abs(point.x - f.position.x) < size.x * .5f + margin &&
                    Mathf.Abs(point.z - f.position.z) < size.z * .5f + margin) return false;
            }
            foreach (var site in Services)
                if (Map.Distance(Map.SitePosition(site), point) < margin + .36f) return false;
            return true;
        }

        public static Furnishing Aimed(WorldState world, PlayerState player, float yaw, float pitch)
        {
            Ray ray = new(player.position + Vector3.up * player.EyeHeight, Quaternion.Euler(pitch, yaw, 0) * Vector3.forward);
            float best = 3.1f;
            Furnishing hit = null;
            foreach (var piece in world.furniture)
                if (piece.Bounds.IntersectRay(ray, out float distance) && distance < best)
                {
                    hit = piece;
                    best = distance;
                }
            return hit;
        }

        // Positive handles refer to placed pieces. Negative handles quote the carpenter's catalogue.
        public static Furnishing Preview(WorldState state, PlayerState player, float yaw, float pitch)
        {
            int id = player.movingFurniture;
            var source = id > 0 ? state.furniture.Find(f => f.id == id) : null;
            if (source == null && Price((Site)(-id)) == 0) return null;
            float height = player.position.y + player.EyeHeight;
            float reach = Mathf.Clamp(height / Mathf.Tan(Mathf.Clamp(pitch, 10, 85) * Mathf.Deg2Rad), 1, 4.25f);
            var point = player.position + Quaternion.Euler(0, yaw, 0) * Vector3.forward * reach;
            return new Furnishing { id = id, kind = source?.kind ?? (Site)(-id), turns = player.furnitureTurns,
                rack = source?.rack ?? state.PieceCount((Site)(-id)),
                position = new Vector3(Mathf.Round(point.x * 4) / 4, 0, Mathf.Round(point.z * 4) / 4) };
        }

        private static bool Occupies(Bounds area, Vector3 point, float radius)
        {
            point.y = 0;
            return area.SqrDistance(point) < radius * radius;
        }

        public static bool Valid(WorldState world, Furnishing next, RouteProbe probe = null)
        {
            if (next == null || (next.id < 0 && world.money < Price(next.kind))) return false;
            var area = next.Bounds;
            area.Expand(.08f);
            if (area.min.x < -9.55f || area.min.z < -9.55f || area.max.x > 9.55f || area.max.z > 9.55f) return false;
            foreach (var f in world.furniture) if (f.id != next.id && area.Intersects(f.Bounds)) return false;
            foreach (var service in Services) if (Occupies(area, Map.SitePosition(service), 1.05f)) return false;
            if (Occupies(area, Map.ShopSpawn, .74f) || Occupies(area, Map.ShopSpawn + Vector3.right, .74f) ||
                Occupies(area, CustomerRoute.Entrance, .8f) || Occupies(area, Map.ShopReturn, .65f)) return false;
            foreach (var player in world.players)
                if (player.zone == Zone.Shop && Occupies(area, player.position, .35f)) return false;
            foreach (var box in world.dropped) if (Occupies(area, box.position, .49f)) return false;
            return (probe ?? new RouteProbe()).Accessible(world, next);
        }
    }
}
