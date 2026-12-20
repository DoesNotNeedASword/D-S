#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class RaidChecks
    {
        private static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException("Dungeon: " + message);
        }

        public static void Run()
        {
            for (int i = 1; i <= 64; i++) ValidateLayout(i * 74747);
            ValidateLegacySave();
            var world = new GameWorld(new Balance());
            try { ValidateRaid(world); }
            finally { world.Dispose(); }
            Debug.Log("DUNGEON CHECKS PASSED: 64 layouts, fork, resources, chests, wolves, protection and gate");
        }

        private static void ValidateLegacySave()
        {
            const string save = "{\"version\":6,\"day\":2,\"phase\":2,\"warehouse\":[],\"shelf\":{},\"players\":[]," +
                "\"market\":[14,6,24,18,25,12,42,10,36,24,16,21,19,26,20]," +
                "\"raid\":{\"id\":11,\"veinsTaken\":5,\"cacheTaken\":true,\"traps\":[]," +
                "\"enemies\":[{\"kind\":0,\"position\":{\"x\":-3,\"z\":9},\"phase\":4}," +
                "{\"kind\":2,\"position\":{\"z\":72},\"hp\":175,\"maxHp\":175}]}}";
            var raid = WorldSave.Decode(save).raid;
            Check(raid.Plan.Legacy && raid.Plan.Pickups.Count == 5 && raid.veinsTaken == 5 && raid.cacheTaken,
                "legacy resource indices");
            var player = new PlayerState { zone = Zone.Raid, position = new Vector3(-3, 0, 9) };
            Check(GameWorld.NearbyLoot(player, raid) == 0 && RaidSpecies.Loot(0, raid.Plan.Legacy) == Item.Ore,
                "legacy enemy loot");
            player.position = raid.Plan.Pickups[1].Position;
            Check(GameWorld.NearbyLoot(player, raid) == 3 && raid.Plan.ResourceMask == 31, "legacy vein");
            Check(!Map.Visible(new Vector3(0, 0, 12), new Vector3(0, 0, 15), raid), "legacy wall");
        }

        private static void ValidateLayout(int seed)
        {
            var plan = new DungeonPlan(seed);
            Check(plan.Walls().SequenceEqual(new DungeonPlan(seed).Walls()), "stable seed " + seed);
            var enemies = plan.Spawn();
            Check(plan.Pickups.Count(p => p.Item == Item.Ore) == 3 && plan.Pickups.Count(p => p.Item == Item.Herb) == 3,
                "balanced resources");
            Check(plan.Pickups.All(p => (p.Position.x > 0) == (p.Container == null)), "separate loot pools");
            Check(plan.Buildings.All(b => b.Position.x < 0 && !plan.Clear(b.Position, false)), "solid camp");
            Check(!plan.Clear(Map.BossGate, false) && plan.Clear(Map.BossGate, true), "locked gate");
            foreach (int side in new[] { -1, 1 })
            {
                // Flood each half independently, so a blocked branch cannot pass via the other one.
                var cells = new HashSet<Vector2Int>();
                var todo = new Queue<Vector2Int>();
                var steps = new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
                todo.Enqueue(new Vector2Int(side == -1 ? -1 : 0, 2));
                while (todo.Count > 0)
                {
                    var cell = todo.Dequeue();
                    foreach (var d in steps)
                    {
                        var next = cell + d;
                        if ((next.x + .5f) * side < 0 || !plan.Clear(new Vector3(next.x + .5f, 0, next.y + .5f), false)) continue;
                        if (cells.Add(next)) todo.Enqueue(next);
                    }
                }
                bool Reachable(Vector3 p) => cells.Contains(new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)));
                Check(Reachable(Map.Cache + Vector3.right * side), "disconnected exit " + seed);
                foreach (var e in enemies.Where(e => e.kind != RaidSpecies.Guardian && e.position.x * side > 0))
                    Check(Reachable(e.position) && plan.Clear(e.position, false) && (e.kind == RaidSpecies.Wolf) == (side > 0),
                        "enemy placement " + seed);
                foreach (var drop in plan.Pickups.Where(p => p.Position.x * side > 0))
                    Check(Reachable(drop.Position) && plan.Clear(drop.Position, false), "pickup placement " + seed);
            }
        }

        private static void ValidateRaid(GameWorld world)
        {
            world.Connect("scout", true);
            var player = world.State.players[0];
            void Act(ActionKind kind, int value = 0) => world.Execute(player.id,
                new GameAction { kind = kind, value = value, operation = player.lastOperation + 1 });
            world.State.phase = DayPhase.Night;
            player.position = Map.SitePosition(Site.Gate);
            Act(ActionKind.Enter);
            var raid = world.State.raid;
            Check(raid.seed != 0 && Map.Move(Zone.Raid, Map.RaidSpawn, Vector3.forward * 40, raid).z < 14,
                "no movement through central wall");
            Act(ActionKind.OpenBossGate);
            Check(!raid.bossUnlocked, "no remote opening");
            player.position = new Vector3(-6,0,13.9f);
            world.ReceiveMove(player.id, new MoveInput { axes = Vector2.up });
            world.Tick(.1f);
            world.ReceiveMove(player.id, new MoveInput());
            Check(raid.wing == RaidWing.Settlement && raid.Sealed(new Vector3(6,0,15))
                && raid.Sealed(new Vector3(6,0,47)), "party locks the other wing from both sides");
            player.position = Map.RaidSpawn;
            Act(ActionKind.Exit);
            player.position = Map.SitePosition(Site.Gate);
            Act(ActionKind.Enter);
            Check(world.State.raid.wing == RaidWing.Settlement, "choice survives extraction");
            player.position = Map.BossGate - Vector3.forward;
            Act(ActionKind.OpenBossGate);
            Check(raid.bossUnlocked && raid.veinsTaken == 0 && raid.enemies.All(e => e.hp > 0), "gate before fighting or gathering");
            var hut = raid.Plan.Buildings[0].Position;
            var rear = hut + Vector3.forward * 2;
            var front = hut - Vector3.forward * 2;
            Check(!Map.Visible(rear, front, raid) && raid.Plan.TryDetour(rear, front, false, out _), "camp detour");
            int chest = raid.enemies.Length;
            Act(ActionKind.Loot, chest);
            Check(raid.veinsTaken == 0, "remote pickup refused");
            player.position = raid.Plan.Pickups[0].Position;
            player.inventory.Clear();
            for (int i = 0; i < InventoryLayout.BackpackSize; i++)
                player.inventory.Add(new InventoryStack { item = (int)Item.Ore, count = 8, cell = i });
            Act(ActionKind.Loot, chest);
            Check(raid.veinsTaken == 0 && GameWorld.NearbyLoot(player, raid) == chest, "full pack keeps chest");
            player.inventory.Clear();
            Act(ActionKind.Loot, chest);
            Act(ActionKind.Loot, chest);
            Check(player.Count((int)Item.Dagger) == 1, "chest grants once");
            var snapshot = JsonUtility.FromJson<RaidState>(JsonUtility.ToJson(raid));
            Check(snapshot.wing == RaidWing.Settlement && snapshot.seed == raid.seed && snapshot.veinsTaken == 1 &&
                snapshot.Plan.Pickups[0].Position == player.position, "restored layout");
            snapshot.ReusePlan(raid);
            Check(ReferenceEquals(raid.Plan, snapshot.Plan), "same raid reuses layout");
            player.position = raid.Plan.Pickups[2].Position;
            Act(ActionKind.Loot, chest + 2);
            Check(raid.veinsTaken == 1, "sealed branch cannot be looted");
            player.position = Map.RaidSpawn;
            Act(ActionKind.Exit);
            Act(ActionKind.Ready);
            Check(world.State.raid == null, "dawn resets the choice");
            world.State.phase = DayPhase.Night;
            player.position = Map.SitePosition(Site.Gate);
            Act(ActionKind.Enter);
            raid = world.State.raid;
            player.position = new Vector3(6, 0, 15);
            world.Tick(.05f);
            Check(raid.wing == RaidWing.Wilds && raid.Sealed(raid.Plan.Pickups[0].Position), "choose wilds next day");
            for (int i = 0; i < raid.Plan.Pickups.Count; i++)
            {
                var node = raid.Plan.Pickups[i];
                if (node.Container != null) continue;
                player.position = node.Position;
                Act(ActionKind.Loot, chest + i);
            }
            Check(player.Count((int)Item.Ore) == 3 && player.Count((int)Item.Herb) == 3, "harvest");
            var wolf = raid.enemies.First(e => e.kind == RaidSpecies.Wolf);
            foreach (var e in raid.enemies)
                if (e != wolf && e.kind != RaidSpecies.Guardian) e.phase = EnemyPhase.Defeated;
            void Hit(Enemy e)
            {
                player.position = e.position - Vector3.forward;
                // Each hit is isolated. A wolf's bleed must not be counted as guardian damage.
                player.combat.effects.Clear();
                player.hp = 100;
                e.target = player.id;
                e.phase = EnemyPhase.Windup;
                e.remaining = 0;
                world.Tick(.05f);
            }
            Hit(wolf);
            Check(!raid.bossUnlocked && player.hp == 88, "wild defenders and wolf attack");
            wolf.phase = EnemyPhase.Defeated;
            world.Tick(.05f);
            Check(!raid.bossUnlocked, "gate waits for interaction");
            player.position = Map.BossGate - Vector3.forward;
            Act(ActionKind.OpenBossGate);
            player.fireWard = 10;
            Hit(raid.enemies[^1]);
            Check(player.hp == 89, "fire resistance");
        }
    }
}
#endif
