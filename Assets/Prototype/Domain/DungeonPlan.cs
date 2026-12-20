using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    public enum RaidWing { Unchosen, Settlement, Wilds }

    public sealed partial class RaidState
    {
        // Zero is reserved for a raid already in progress in a pre-fork save.
        public int seed;
        public RaidWing wing;
        public bool NearGate(Vector3 p) => !bossUnlocked && Mathf.Abs(p.z - Map.BossGate.z) < 3 &&
            Mathf.Abs(p.x) < (seed == 0 ? 6 : 3);

        // Lock both ends. The upper hall remains accessible from either chosen route.
        internal bool Sealed(Vector3 point)
        {
            if (seed == 0 || wing == RaidWing.Unchosen || point.z <= 13.75f || point.z >= 53) return false;
            float side = wing == RaidWing.Settlement ? point.x : -point.x;
            return side > (point.z < 45.25f ? 0 : 3.75f);
        }

        internal void EnterWing(Vector3 point)
        {
            if (seed == 0 || wing != RaidWing.Unchosen || point.z <= 13.75f || point.z >= 53) return;
            if (point.z >= 45 && Mathf.Abs(point.x) <= 3.75f) return;
            wing = point.x < 0 ? RaidWing.Settlement : RaidWing.Wilds;
        }

        [NonSerialized] private DungeonPlan plan;

        // Keep the roll stable when more workshop assets are installed between sessions.
        public string[] bonusLoot;
        internal DungeonPlan Plan => plan ??= new DungeonPlan(seed, bonusLoot);

        internal void ReusePlan(RaidState previous)
        {
            if (previous != null && previous.seed == seed && previous.id == id)
                plan = previous.plan;
        }
    }

    internal readonly struct DungeonPickup
    {
        public readonly Vector3 Position;
        public readonly Item Item;
        public readonly string Container;

        public DungeonPickup(Vector3 position, Item item, string container = null)
        {
            Position = position;
            Item = item;
            Container = container;
        }
    }

    internal readonly struct DungeonBuilding
    {
        public readonly Vector3 Position;
        public readonly string Model;
        public readonly int Width;

        public DungeonBuilding(Vector3 center, string model, int width)
        {
            Position = center;
            Model = model;
            Width = width;
        }
    }

    // A camp's inhabitants, architecture and stock can change independently of its floor plan.
    internal sealed class DungeonCamp
    {
        public static readonly DungeonCamp Goblins = new(RaidSpecies.Hunter, RaidSpecies.Shaman, RaidSpecies.Archer,
            "GoblinHut", "GoblinTent", "GoblinChest", Item.Dagger, Item.Helm);
        public readonly int Guard, Ranged, Sentry;
        public readonly string Lodge, Tent, Chest;
        public readonly Item Weapon, Armor;

        public DungeonCamp(int guard, int ranged, int sentry, string lodge, string tent, string chest, Item weapon, Item armor)
        {
            Guard = guard;
            Ranged = ranged;
            Sentry = sentry;
            Lodge = lodge;
            Tent = tent;
            Chest = chest;
            Weapon = weapon;
            Armor = armor;
        }
    }

    // A one-metre occupancy grid drives both movement and visible walls. Only seed and
    // mutable raid state go over the wire. Generation order is part of the save format.
    internal sealed class DungeonPlan
    {
        internal const int HalfWidth = 25, Width = 2 * HalfWidth, MinZ = -2, MaxZ = 82;
        private const int Area = Width * (MaxZ - MinZ);
        private readonly bool[] floor = new bool[Area];
        private readonly bool[] blocked = new bool[Area];
        private readonly List<(int kind, Vector3 position)> encounters = new();
        private readonly List<DungeonPickup> pickups = new();
        private readonly List<DungeonBuilding> buildings = new();
        private uint random;
        public readonly bool Legacy;
        public IReadOnlyList<DungeonPickup> Pickups => pickups;
        public IReadOnlyList<DungeonBuilding> Buildings => buildings;
        public int ResourceMask { get; private set; }

        public DungeonPlan(int seed, string[] bonusLoot = null)
        {
            Legacy = seed == 0;
            if (Legacy)
            {
                // Preserve the exact ordering of the former vein bitmask.
                Resource(-4.3f, 46.5f, Item.Ore);
                Resource(3.8f, 48, Item.Ore);
                Resource(-3.6f, 52, Item.Ore);
                Resource(3.7f, 54, Item.Ore);
                Resource(0, 55, Item.Ore);
                return;
            }

            random = unchecked((uint)seed);
            Carve(-9, -1, 9, 14);
            Carve(-5, 45, 5, 53);
            Carve(-3, 52, 3, 62);
            Carve(-8, 61, 8, 80);
            BuildWing(-1, DungeonCamp.Goblins);
            BuildWing(1, null);
            // Append after fixed pickups so the existing bitmask keeps its meaning.
            if (bonusLoot != null)
            {
                for (int i = 0; i < bonusLoot.Length && i < 3; i++)
                {
                    if (!Catalog.TryFind(bonusLoot[i], out int code))
                        throw new InvalidOperationException("Missing raid loot " + bonusLoot[i]);
                    var entrance = encounters[0].position;
                    var wilds = encounters[4].position;
                    pickups.Add(new DungeonPickup(entrance + new Vector3(-3, 0, 2 * i - 2), (Item)code, DungeonCamp.Goblins.Chest));
                    pickups.Add(new DungeonPickup(wilds + new Vector3(2, 0, 2 * i - 2), (Item)code));
                }
            }
            encounters.Add((RaidSpecies.Guardian, new Vector3(0, 0, 72)));
        }

        private int Roll(int exclusive)
        {
            // Fixed algorithm, independent of the Unity RNG and .NET runtime version.
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (int)(random % (uint)exclusive);
        }

        private void BuildWing(int side, DungeonCamp camp)
        {
            int prevX = side * 6;
            int prevZ = 12;
            for (int i = 0; i < 3; i++)
            {
                int x = side * (11 + Roll(6));
                int z = 23 + 12 * i;
                int halfWidth = i == 1 && camp != null ? 7 : 5 + Roll(3);
                int halfDepth = i == 2 ? 4 + Roll(2) : 5;
                Carve(x - halfWidth, z - halfDepth, x + halfWidth, z + halfDepth);
                int bend = (prevZ + z) / 2;
                Carve(prevX - 2, prevZ, prevX + 2, bend + 2);
                Carve(Math.Min(prevX, x) - 2, bend - 2, Math.Max(prevX, x) + 2, bend + 2);
                Carve(x - 2, bend, x + 2, z);
                prevX = x;
                prevZ = z;

                if (camp != null)
                {
                    if (i == 1)
                    {
                        Settlement(camp, x, z);
                        encounters.Add((camp.Ranged, new Vector3(x, 0, z + 3)));
                        encounters.Add((camp.Guard, new Vector3(x - 1, 0, z - 2)));
                    }
                    else encounters.Add((i == 0 ? camp.Guard : camp.Sentry, new Vector3(x, 0, z)));
                }
                else
                {
                    encounters.Add((RaidSpecies.Wolf, new Vector3(x, 0, z)));
                    int herbSide = Roll(2) == 0 ? 1 : -1;
                    Resource(x + herbSide * (halfWidth - 1.35f), z - 2 + Roll(5), Item.Herb);
                    Resource(x - herbSide * (halfWidth - 1.35f), z - 2 + Roll(5), Item.Ore);
                }
            }
            Carve(Math.Min(0, prevX), prevZ - 1, Math.Max(0, prevX), prevZ + 3);
        }

        private void Settlement(DungeonCamp camp, int x, int z)
        {
            int side = Roll(2) == 0 ? -1 : 1;
            Building(new Vector3(x + side * 4.5f, 0, z + 1.5f), camp.Lodge, 3, camp.Weapon);
            Building(new Vector3(x - side * 4, 0, z + 1), camp.Tent, 2, camp.Armor);

            void Building(Vector3 position, string model, int size, Item contents)
            {
                buildings.Add(new DungeonBuilding(position, model, size));
                int left = (int)(position.x - size * .5f);
                for (int dz = 0; dz < size; dz++)
                    for (int dx = 0; dx < size; dx++)
                        blocked[Index(left + dx, z + dz)] = true;
                pickups.Add(new DungeonPickup(new Vector3(position.x, 0, z - 1.1f), contents, camp.Chest));
            }
        }

        private void Resource(float x, float z, Item item)
        {
            ResourceMask |= 1 << pickups.Count;
            pickups.Add(new DungeonPickup(new Vector3(x, 0, z), item));
        }

        public Enemy[] Spawn()
        {
            var enemies = new Enemy[encounters.Count];
            for (int i = 0; i < enemies.Length; i++)
            {
                var (kind, position) = encounters[i];
                float hp = RaidSpecies.Get(kind).Health;
                enemies[i] = new Enemy { kind = kind, combat = CombatState.Creature(kind), home = position, position = position, hp = hp, maxHp = hp, yaw = 180 };
            }
            return enemies;
        }

        private void Carve(int left, int bottom, int right, int top)
        {
            for (int z = bottom; z < top; z++)
                for (int x = left; x < right; x++)
                    floor[Index(x, z)] = true;
        }

        private static int Index(int x, int z) => (z - MinZ) * Width + x + HalfWidth;
        private static Vector3 Center(int i) => new(i % Width - HalfWidth + .5f, 0, i / Width + MinZ + .5f);
        private bool Open(int cell) => floor[cell] && !blocked[cell];

        public bool Clear(Vector3 point, bool unlocked)
        {
            const float radius = .25f;
            if (Mathf.Abs(point.x) >= HalfWidth - radius || point.z < MinZ + radius || point.z >= MaxZ - radius ||
                (!unlocked && point.z > Map.BossGate.z - .5f)) return false;
            int left = Mathf.FloorToInt(point.x - radius), right = Mathf.FloorToInt(point.x + radius);
            int back = Mathf.FloorToInt(point.z - radius), front = Mathf.FloorToInt(point.z + radius);
            return Open(Index(left, back)) && Open(Index(right, back)) &&
                   Open(Index(left, front)) && Open(Index(right, front));
        }

        // Merge adjacent exposed edges into long walls, leaving doorways at intersections.
        public IEnumerable<Rect> Walls()
        {
            const float thickness = .4f;
            foreach (int side in new[] { -1, 1 })
            {
                for (int z = MinZ + 1; z < MaxZ - 1; z++)
                {
                    int start = 0;
                    bool drawing = false;
                    for (int x = -HalfWidth; x < HalfWidth; x++)
                    {
                        bool edge = floor[Index(x, z)] && !floor[Index(x, z + side)];
                        if (edge && !drawing) start = x;
                        if (!edge && drawing)
                            yield return new Rect(start, z + (side == 1 ? 1 : -thickness), x - start, thickness);
                        drawing = edge;
                    }
                }
                for (int x = -HalfWidth + 1; x < HalfWidth - 1; x++)
                {
                    int start = 0;
                    bool drawing = false;
                    for (int z = MinZ; z < MaxZ; z++)
                    {
                        bool edge = floor[Index(x, z)] && !floor[Index(x + side, z)];
                        if (edge && !drawing) start = z;
                        if (!edge && drawing)
                            yield return new Rect(x + (side == 1 ? 1 : -thickness), start, thickness, z - start);
                        drawing = edge;
                    }
                }
            }
        }

        // Only a pursuing agent that just lost sight of a nearby, audible player
        // requests a short detour. Scratch storage is reused by the authority thread.
        private int[] previous, queue;
        private static readonly int[] Neighbors = { -1, 1, -Width, Width };

        public bool TryDetour(Vector3 from, Vector3 to, bool unlocked, out Vector3 waypoint)
        {
            waypoint = from;
            if (Legacy || !Clear(from, unlocked) || !Clear(to, unlocked)) return false;
            int start = Index(Mathf.FloorToInt(from.x), Mathf.FloorToInt(from.z));
            int goal = Index(Mathf.FloorToInt(to.x), Mathf.FloorToInt(to.z));
            if (start == goal) return false;
            previous ??= new int[Area];
            queue ??= new int[Area];
            Array.Clear(previous, 0, previous.Length);
            previous[start] = start;
            queue[0] = start;
            int head = 0, tail = 1, steps = 0;
            while (head < tail && ++steps <= 12)
            {
                int end = tail;
                while (head < end)
                {
                    int current = queue[head++];
                    foreach (int offset in Neighbors)
                    {
                        int next = current + offset;
                        if (!Open(next) || previous[next] != 0 || !unlocked && Center(next).z > Map.BossGate.z) continue;
                        previous[next] = current;
                        if (next == goal)
                        {
                            while (previous[next] != start) next = previous[next];
                            waypoint = Center(next);
                            return true;
                        }
                        queue[tail++] = next;
                    }
                }
            }
            return false;
        }
    }
}
