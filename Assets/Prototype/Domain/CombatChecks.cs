#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class CombatChecks
    {
        private static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Combat: " + why);
        }

        public static void Run()
        {
            var profile = CombatState.Adventurer();
            profile.resistance = new[] { 7 };
            profile.EnsureCapacity();
            Check(profile.resistance[0] == 7 && profile.resistance.Length == (int)DamageType.Count, "extend resistances");
            var dagger = Hit.Weapon(Item.Dagger);
            profile.prevention[(int)Status.Bleeding] = 10;
            Check(dagger.Type == DamageType.Pierce && dagger.Effect == Status.Bleeding &&
                profile.Chance(dagger.Effect, dagger.Chance) == 15, "dagger 25 minus 10");
            Check(Hit.Weapon(Item.Blade).Type == DamageType.Slash && Hit.Weapon(Item.Club).Effect == Status.Knockdown, "melee types");
            profile.resistance[(int)DamageType.Fire] = 50;
            profile.prevention[(int)Status.Burning] = 100;
            Check(profile.Resolve(new Hit(DamageType.Fire, 30, 100)) == 15 && profile.effects.Count == 0, "separate resistance");
            profile.Apply(Status.Poisoned, 105);
            profile.Apply(Status.Poisoned, 105);
            Check(profile.effects.Count == 1 && profile.Advance(7) == 12 && profile.effects.Count == 0, "refresh, damage and expiry");

            var world = new GameWorld(new Balance());
            try
            {
                world.Connect("test", true);
                var state = world.State;
                var player = state.players[0];
                void Act(ActionKind kind, int value = 0) => world.Execute(player.id,
                    new GameAction { kind = kind, operation = player.lastOperation + 1, value = value });
                void Step(int ticks)
                {
                    for (int i = 0; i < ticks; i++) world.Tick(1f / 30);
                }
                player.position = Map.SitePosition(Site.Gate);
                state.phase = DayPhase.Night;
                Act(ActionKind.Enter);
                var raid = state.raid;
                Check(raid.enemies.Any(e => e.kind == RaidSpecies.Archer), "archer spawned");
                var target = raid.enemies[0];
                raid.enemies = new[] { target };
                var start = target.position;
                Step(10);
                Check(target.position != start && !target.running, "patrol");
                start = target.position;
                player.position = start + Vector3.back * 3;
                Step(5);
                Check(target.running && Map.Distance(start, target.position) > .5f, "charge");
                player.position = Map.RaidSpawn;
                target.position = target.home = new Vector3(0, 0, 8);
                target.stun = 120;
                target.hp = target.maxHp = 1000;
                target.combat.prevention[(int)Status.Bleeding] = 100;
                Check(InventoryLayout.Add(player, (int)Item.Bow, 1), "pick up bow");
                Check(InventoryLayout.Move(player, player.inventory.Single(s => s.item == (int)Item.Bow).cell,
                    InventoryLayout.HotbarStart) == null && !player.HasShield && InventoryLayout.TwoHands(player), "equip bow");
                Act(ActionKind.Strike);
                Check(!player.drawing && player.notice == "error.arrows", "empty quiver");
                Check(InventoryLayout.Add(player, (int)Item.Arrow, 4), "ammo");
                Act(ActionKind.Strike);
                Step(40);
                Check(player.draw == 1 && player.Count((int)Item.Arrow) == 4 && raid.projectiles.Count == 0, "hold without firing");
                world.ReceiveMove(player.id, new MoveInput { pitch = 6 });
                Act(ActionKind.ReleaseBow);
                Act(ActionKind.ReleaseBow);
                Check(!player.drawing && player.Count((int)Item.Arrow) == 3, "debit exactly one arrow");
                Step(2);
                Check(raid.projectiles.Single().kind == Missile.Arrow && target.hp == 1000, "arrow travels");
                var saved = WorldSave.Decode(JsonUtility.ToJson(state));
                Check(saved.raid.projectiles.Single().id == raid.projectiles[0].id, "save projectile");
                Step(29);
                Check(raid.projectiles.Count == 0 && target.hp == 979, "arrow damage once");
                player.combat.Apply(Status.Frozen, 100);
                world.ReceiveMove(player.id, new MoveInput { axes = Vector2.up });
                Act(ActionKind.Strike);
                Step(61);
                Check(raid.projectiles.Count == 0 && player.position == Map.RaidSpawn && !player.combat.Disabled, "frozen player");

                foreach (var bomb in new[] { Item.ShardBomb, Item.FireBomb, Item.GasBomb, Item.FrostBomb })
                {
                    target.combat.effects.Clear();
                    var hp = target.hp;
                    player.inventory.Add(new InventoryStack { item = (int)bomb, cell = InventoryLayout.HotbarStart + 3, count = 1 });
                    world.ReceiveMove(player.id, new MoveInput { pitch = 7 });
                    Act(ActionKind.Select, 3);
                    Check(player.Main == (int)bomb && raid.projectiles.Count == 0, "hold " + bomb);
                    Act(ActionKind.Use);
                    Check(raid.projectiles.Single().payload == bomb && player.Quick(3) == null, "throw " + bomb);
                    Step(22);
                    Check(raid.hazards.Count == 1 && target.hp < hp, "burst " + bomb);
                    if (bomb == Item.ShardBomb) Check(target.hp == hp - 36, "mixed shrapnel");
                    else
                    {
                        var status = bomb == Item.FireBomb ? Status.Burning : bomb == Item.GasBomb ? Status.Poisoned : Status.Frozen;
                        Check(target.combat.Left(status) > 0, "effect " + status);
                        var snapshot = JsonUtility.FromJson<RaidState>(JsonUtility.ToJson(raid));
                        Check(snapshot.hazards.Single().payload == bomb && snapshot.enemies[0].combat.Left(status) > 0, "zone snapshot");
                        target.combat.effects.Clear();
                        target.combat.prevention[(int)Status.Knockdown] = -70;
                        if (bomb == Item.FrostBomb)
                        {
                            player.position = raid.hazards[0].center;
                            player.combat.prevention[(int)Status.Knockdown] = -70;
                        }
                        Step(31);
                        if (bomb == Item.FrostBomb) Check(player.combat.Disabled, "ice under the thrower");
                        Check(target.combat.Left(bomb == Item.FrostBomb ? Status.Knockdown : status) > 0, "zone tick " + bomb);
                    }
                    Step(160);
                    Check(raid.hazards.Count == 0, "expires " + bomb);
                }

                Check(!player.combat.Disabled, "no ice pulse at expiry");
                target.combat.effects.Clear();
                target.position = new Vector3(0, 0, 15);
                player.position = new Vector3(0, 0, 10);
                world.ReceiveMove(player.id, new MoveInput());
                float untouched = target.hp;
                Act(ActionKind.Select, 0);
                Act(ActionKind.Strike);
                Step(38);
                Act(ActionKind.ReleaseBow);
                Check(raid.projectiles.Count == 1, $"wall shot fired with slot {player.selected}, item {player.Main}, ammo {player.Count((int)Item.Arrow)}, {player.notice}");
                Step(30);
                Check(raid.projectiles.Count == 0 && target.hp == untouched, "wall blocks shot");
                player.position = Map.RaidSpawn;
                player.sp = 100;
                Act(ActionKind.Strike);
                Step(12);
                Act(ActionKind.Select, 2);
                Act(ActionKind.ReleaseBow);
                Check(!player.drawing && player.Count((int)Item.Arrow) == 2 && raid.projectiles.Count == 0, "cancel on slot change");
                Act(ActionKind.Select, 0);
                Act(ActionKind.Strike);
                Act(ActionKind.ReleaseBow);
                var weak = raid.projectiles.Single();
                Step(23);
                Check(weak.power == 7 && weak.position.y < .2f && raid.projectiles.Count == 0, "weak arrow falls");
                Act(ActionKind.Strike);
                Step(18);
                Act(ActionKind.ReleaseBow);
                var half = raid.projectiles.Single();
                Step(9);
                Check(half.power == 14 && half.position.z > weak.position.z && half.position.y > .5f, "draw increases real range and power");
                Step(30);
                target.stun = 0;
                foreach (var kind in new[] { RaidSpecies.Archer, RaidSpecies.Shaman })
                {
                    target.kind = kind;
                    target.position = new Vector3(0, 0, 7);
                    target.phase = EnemyPhase.Windup;
                    target.target = player.id;
                    target.remaining = 0;
                    player.position = Map.RaidSpawn;
                    Step(1);
                    Check(raid.projectiles.Single().kind == (kind == RaidSpecies.Archer ? Missile.Arrow : Missile.Fireball),
                        "enemy projectile");
                    player.position += Vector3.right * 2;
                    Step(7);
                    Check(target.running && target.position.z > 7, "kite");
                    Step(32);
                    Check(player.hp == 100, "dodge");
                }
                target.phase = EnemyPhase.Windup;
                target.remaining = 0;
                target.position = new Vector3(0, 0, 7);
                player.position = Map.RaidSpawn;
                player.combat.prevention[(int)Status.Burning] = 100;
                Step(25);
                Check(player.hp == 87, "fireball hits");
                state.version = 9;
                Array.Resize(ref state.market, 19);
                saved = WorldSave.Decode(JsonUtility.ToJson(state));
                Check(saved.version == WorldState.CurrentVersion && saved.market[(int)Item.Bow] > 0 &&
                    saved.raid.enemies[0].combat.resistance[(int)DamageType.Poison] == 30, "v9 upgrade");
            }
            finally { world.Dispose(); }
            Debug.Log("COMBAT CHECKS PASSED: mitigation, status timers, patrol, charge, bow, bombs, zones, kiting, dodge, saves");
        }
    }
}
#endif
