#if UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class CharacterReview
    {
        private void Combat()
        {
            var raid = world.State.raid;
            var hunter = raid.enemies[0];
            var archer = raid.enemies.Single(e => e.kind == RaidSpecies.Archer);
            var shaman = raid.enemies.Single(e => e.kind == RaidSpecies.Shaman);
            void Show(Enemy actor, float x, float z)
            {
                actor.phase = EnemyPhase.Idle;
                actor.looted = actor.arrowsLooted = false;
                actor.position = actor.home = new Vector3(x, 0, z);
                actor.hp = actor.maxHp = 500;
                actor.combat.effects.Clear();
                actor.stun = 0;
            }
            void Send(ActionKind kind, int slot = 0) =>
                world.Execute(player.id, new GameAction { operation = player.lastOperation + 1, kind = kind, value = slot });
            if (tick == 0)
            {
                player.position = Map.RaidSpawn;
                player.inventory.Clear();
                InventoryLayout.Add(player, (int)Item.Bow, 1);
                InventoryLayout.Move(player, 0, InventoryLayout.HotbarStart);
                hunter.phase = EnemyPhase.Defeated;
                hunter.looted = true;
                Show(archer, 0, 8);
                InventoryLayout.Add(player, (int)Item.Arrow, 12);
                Send(ActionKind.Strike);
                cam.fieldOfView = 58;
            }
            if (tick == 10)
            {
                world.ReceiveMove(player.id, new MoveInput { pitch = 6 });
                Send(ActionKind.ReleaseBow);
            }
            if (tick == 39)
            {
                archer.phase = EnemyPhase.Defeated;
                archer.looted = archer.arrowsLooted = true;
                Show(shaman, 0, 8);
            }
            if (tick == 86)
            {
                shaman.phase = EnemyPhase.Defeated;
                shaman.looted = true;
                Show(hunter, 0, 9);
            }
            if (tick == 102) hunter.combat.Apply(Status.Knockdown, 110);
            if (tick >= 130 && (tick - 130) % 64 == 0)
            {
                var bomb = new[] { Item.FireBomb, Item.GasBomb, Item.FrostBomb, Item.ShardBomb }[(tick - 130) / 64];
                raid.hazards.Clear();
                Show(hunter, 0, 8);
                hunter.stun = 5;
                player.inventory.Add(new InventoryStack { item = (int)bomb, count = 1, cell = InventoryLayout.HotbarStart + 3 });
                world.ReceiveMove(player.id, new MoveInput { pitch = 8 });
                Send(ActionKind.Select, 3);
                Send(ActionKind.Use);
            }
            world.Tick(Step);
            view.Render(world.State, player, new Vector2(0, 7), Step, tick < 11);
            void Watch(Vector3 point, Vector3 from)
            {
                cam.transform.position = point + from;
                cam.transform.LookAt(point);
            }
            if (tick == 9) Capture("Bow");
            if (tick == 13 && mode != "CombatReel")
            {
                Watch(new Vector3(0, 1.26f, 5.2f), new Vector3(2,.17f,-.6f));
                Capture("Arrow");
            }
            if (tick == 22)
            {
                Watch(archer.position + Vector3.up, new Vector3(-1.8f,.34f,-2.23f));
                Capture("Archer");
            }
            if (tick == 77) Capture("Fireball");
            if (tick == 99 || tick == 117)
            {
                Watch(hunter.position + Vector3.up * .8f, new Vector3(1.52f,.49f,-2.22f));
                Capture(tick == 99 ? "Charge" : "Knockdown");
            }
            if (tick is 182 or 246 or 310 or 341)
            {
                Watch(hunter.position + Vector3.up * .55f, new Vector3(2.4f,2.2f,-5.2f));
                Capture(tick switch { 182 => "Fire", 246 => "Gas", 310 => "Ice", _ => "Shards" });
            }
            if (mode == "CombatReel")
            {
                // Camera cuts for the review only. The projectile and actor movement comes from the host.
                if (tick is >= 11 and < 39)
                {
                    Watch(archer.position + Vector3.up, new Vector3(-1.8f,.34f,-2.23f));
                }
                else if (tick is >= 86 and < 130)
                {
                    Watch(hunter.position + Vector3.up * .82f, new Vector3(1.83f,.59f,-2.52f));
                }
                else if (tick >= 130)
                {
                    Watch(hunter.position + Vector3.up * .55f, new Vector3(2.4f,2.2f,-5.2f));
                }
                Capture($"fight{tick:D4}");
            }
            if (tick == 368) Finish();
        }
    }
}
#endif
