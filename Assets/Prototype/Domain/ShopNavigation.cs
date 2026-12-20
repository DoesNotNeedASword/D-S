using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    public sealed partial class Customer
    {
        [NonSerialized] internal Queue<Vector3> route;
        [NonSerialized] internal CustomerPhase routedPhase;
    }

    // The preview and the authoritative placement test use the same aisle widths as the shopper.
    internal sealed class RouteProbe
    {
        private int revision = -1;
        private Furnishing previous;
        private bool accessible;

        public bool Accessible(WorldState state, Furnishing next)
        {
            if (previous?.id == next.id && previous.turns == next.turns && previous.position == next.position &&
                revision == state.layoutRevision) return accessible;
            revision = state.layoutRevision;
            previous = next;
            var items = new List<Furnishing>(state.furniture);
            items.RemoveAll(f => f.id == next.id);
            items.Add(next);
            var shelf = items.Find(f => f.kind == Site.Shelf);
            var register = items.Find(f => f.kind == Site.Register);
            var graph = new ShopNavigation(items);
            var start = shelf.Point(CustomerRoute.ShelfStart);
            var end = shelf.Point(CustomerRoute.ShelfEnd);
            var till = register.Point(CustomerRoute.Checkout);
            Vector3 edge = shelf.Rotation * Vector3.right * .2f;
            accessible = graph.Line(start + edge, end - edge) &&
                graph.Find(CustomerRoute.Entrance, start) != null && graph.Find(end, till) != null && graph.Find(till, CustomerRoute.Entrance) != null;
            return accessible;
        }
    }

    internal sealed class ShopNavigation
    {
        private const int Half = 38, Width = Half * 2 + 1;
        private readonly List<Furnishing> items;
        private readonly int[] previous = new int[Width * Width];
        private readonly int[] open = new int[Width * Width];
        private readonly bool[] free = new bool[Width * Width];
        private static int Cell(Vector3 p) => Mathf.RoundToInt(p.x * 4) + Half + Width * (Mathf.RoundToInt(p.z * 4) + Half);
        private static Vector3 Point(int i) => new((i % Width - Half) * .25f, 0, (i / Width - Half) * .25f);

        public ShopNavigation(List<Furnishing> items)
        {
            this.items = items;
            for (int i = 0; i < free.Length; i++) free[i] = ShopLayout.Clear(items, Point(i), .39f);
        }

        public bool Line(Vector3 from, Vector3 to)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Map.Distance(from, to) / .09f));
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)n);
                if (Mathf.Abs(p.x) > 9.5f || Mathf.Abs(p.z) > 9.5f || !ShopLayout.Clear(items, p, .34f)) return false;
            }
            return true;
        }

        public Queue<Vector3> Find(Vector3 start, Vector3 destination)
        {
            var result = new Queue<Vector3>();
            if (Line(start, destination))
            {
                result.Enqueue(destination);
                return result;
            }
            if (!Line(start, start) || !Line(destination, destination)) return null;
            int first = Cell(start), last = Cell(destination);
            if (!free[first] || !free[last]) return null;
            Array.Fill(previous, -1);
            int tail = 0;
            previous[first] = first;
            open[tail++] = first;
            for (int i = 0; i < tail && previous[last] == -1; i++)
            {
                int current = open[i];
                if (current % Width != 0) Visit(current - 1, current);
                if (current % Width != Width - 1) Visit(current + 1, current);
                if (current >= Width) Visit(current - Width, current);
                if (current < open.Length - Width) Visit(current + Width, current);
            }
            if (previous[last] == -1) return null;
            var corners = new List<Vector3> { destination, Point(last) };
            for (int i = last; i != first; i = previous[i])
                if (previous[i] != first && previous[i] - i != previous[previous[i]] - previous[i]) corners.Add(Point(previous[i]));
            corners.Add(Point(first));
            for (int i = corners.Count - 1; i >= 0;)
            {
                int j = 0;
                while (j < i && !Line(start, corners[j])) j++;
                if (!Line(start, corners[j])) return null;
                start = corners[j];
                result.Enqueue(start);
                i = j - 1;
            }
            return result;

            void Visit(int index, int parent)
            {
                if (!free[index] || previous[index] != -1) return;
                previous[index] = parent;
                open[tail++] = index;
            }
        }
    }
}
