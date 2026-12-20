using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    public sealed partial class GameWorld
    {
        private string Equipment(PlayerState player, GameAction action)
        {
            if (player.ready || player.night == NightChoice.Sleeping || State.CraftFor(player.id) != null)
                return "error.busy";

            switch (action.kind)
            {
                case ActionKind.Select:
                    if (action.value < 0 || action.value >= player.quickSlots) return "error.beltLocked";
                    if (action.value == 1 && InventoryLayout.TwoHands(player)) return "error.hands";
                    player.selected = action.value;
                    return null;
                case ActionKind.MoveInventory:
                    return InventoryLayout.Move(player, action.value, action.extra);
                case ActionKind.Use:
                    return UseItem(player, player.Quick(player.selected));
                case ActionKind.CoatWeapon:
                    var bottle = InventoryLayout.At(player, action.value);
                    var weapon = player.Quick(action.extra == 1 ? 1 : 0);
                    if (bottle == null || !PotionEffects.IsBottle(bottle.item) || weapon == null ||
                        Catalog.Get(weapon.item).Damage == 0) return "error.use";
                    var coating = PotionEffects.Bottle(bottle.item, bottle.formula);
                    if (coating.Empty || !weapon.coating.Empty) return "error.coating";
                    weapon.coating = coating;
                    InventoryLayout.Consume(player, bottle, 1);
                    return null;
                default: return "error.use";
            }
        }

        private string UseItem(PlayerState player, InventoryStack stack)
        {
            if (stack == null) return "error.use";
            if (Catalog.IsBomb(stack.item)) return Throw(player, stack);
            if (stack.item == (int)Item.Trap)
            {
                if (player.zone != Zone.Raid || State.raid.traps.Count >= 12) return "error.trap";
                State.raid.traps.Add(player.position);
            }
            else
            {
                if (!PotionEffects.IsBottle(stack.item)) return "error.use";
                var effect = PotionEffects.Bottle(stack.item, stack.formula);
                if (effect.health > 0 && player.hp >= 100 && effect.energy == 0 && effect.armor == 0 && effect.fireResist == 0) return "error.fullHp";
                if (effect.energy > 0 && player.ep >= 100 && effect.health == 0 && effect.armor == 0 && effect.fireResist == 0) return "error.fullEp";
                player.hp = Mathf.Clamp(player.hp + effect.health, 0, 100);
                player.ep = Mathf.Clamp(player.ep + effect.energy, 0, 100);
                if (effect.armor != 0) { player.armorPower = effect.armor; player.ward = 18; }
                if (effect.fireResist > 0) player.fireWard = Mathf.Max(player.fireWard, effect.fireResist);
            }
            InventoryLayout.Consume(player, stack, 1);
            if (player.hp <= 0) Defeat(player);
            return null;
        }

        private string Expedition(PlayerState player, Controls control, GameAction action)
        {
            if (player.ready || player.night == NightChoice.Sleeping || State.CraftFor(player.id) != null)
                return "error.busy";

            if (action.kind == ActionKind.Enter)
            {
                if (!At(player, Site.Gate)) return "error.reach";
                if (State.phase != DayPhase.Night) return "error.night";
                if (player.night != NightChoice.Raiding)
                {
                    if (player.ep < balance.raidEnergy) return "error.energy";
                    player.ep -= balance.raidEnergy;
                }

                State.raid ??= CreateRaid();
                player.night = NightChoice.Raiding;
                player.zone = Zone.Raid;
                player.crateActive = false;
                player.position = Map.RaidSpawn;
                player.yaw = player.pitch = 0;
                control.verticalSpeed = 0;
                control.expires = 0;
                Notify(player, "notice.raid");
                return null;
            }

            if (player.zone != Zone.Raid || State.raid == null) return "error.reach";
            switch (action.kind)
            {
                case ActionKind.OpenBossGate:
                    if (!State.raid.NearGate(player.position)) return "error.reach";
                    State.raid.bossUnlocked = true;
                    return null;
                case ActionKind.Exit:
                    if (!At(player, Site.Exit)) return "error.reach";
                    ReturnToShop(player, true);
                    control.expires = 0;
                    control.verticalSpeed = 0;
                    Notify(player, "notice.return");
                    return null;
                case ActionKind.ReleaseBow:
                    return ReleaseBow(player, control);
                case ActionKind.Strike:
                    if (player.Main == (int)Item.Bow) return DrawBow(player, control);
                    if (player.selected < 2) Strike(player, control);
                    return null;
                case ActionKind.Loot:
                    return Loot(player, action.value);
                default:
                    return "error.reach";
            }
        }

        private RaidState CreateRaid()
        {
            var raid = new RaidState
            {
                id = State.nextId++,
                seed = UnityEngine.Random.Range(1, int.MaxValue)
            };
            raid.bonusLoot = Catalog.RollLoot(raid.seed);
            raid.enemies = raid.Plan.Spawn();
            return raid;
        }

        private void ReturnToShop(PlayerState player, bool extract)
        {
            InventoryLayout.EndRaid(player, extract);
            player.combat.effects.Clear();
            player.reload = 0;
            player.LowerBow();
            player.zone = Zone.Shop;
            player.position = Map.ShopReturn;
            player.yaw = 180;
            player.pitch = 0;
        }

        private void Strike(PlayerState player, Controls control)
        {
            if (control.strikeDelay > 0 || player.reload > 0 || control.blocking || player.sp < 12) return;
            Spend(player, control, 12);
            control.strikeDelay = 0.64f;
            player.swing = 0.36f;
            RaidState raid = State.raid;
            Vector3 aim = Look(control, player);
            Vector3 origin = player.position + Vector3.up * player.EyeHeight;
            var weapon = player.Weapon;
            Enemy nearest = null;
            float distance = 2.85f;
            foreach (Enemy enemy in raid.enemies)
            {
                if (!raid.Active(enemy)) continue;
                Vector3 offset = enemy.position + Vector3.up - origin;
                if (offset.magnitude >= distance || Vector3.Dot(aim, offset.normalized) < 0.73f ||
                    !Map.Visible(player.position, enemy.position, raid)) continue;
                distance = offset.magnitude;
                nearest = enemy;
            }

            if (nearest == null) return;
            var coating = weapon?.coating ?? default;
            if (weapon != null) weapon.coating = default;
            DamageEnemy(nearest, weapon == null ? new Hit(DamageType.Blunt, 7) : Hit.Weapon((Item)weapon.item), coating);
        }

        private string Loot(PlayerState player, int index)
        {
            RaidState raid = State.raid;
            if (index < -1 || index >= raid.enemies.Length + raid.Plan.Pickups.Count ||
                !TryLoot(raid, index, out var drop, out int count) ||
                Map.Distance(player.position, drop.Position) > 2.8f ||
                !Map.Visible(player.position, drop.Position, raid)) return "error.loot";

            if (index >= 0 && index < raid.enemies.Length && raid.enemies[index].kind == RaidSpecies.Archer)
            {
                if (!LootArcher(player, raid.enemies[index])) return "error.capacity";
                Notify(player, "notice.loot");
                return null;
            }
            if (!InventoryLayout.Add(player, (int)drop.Item, count, unsecured: true)) return "error.capacity";
            if (index == -1) raid.cacheTaken = true;
            else if (index >= raid.enemies.Length) raid.veinsTaken |= 1 << (index - raid.enemies.Length);
            else raid.enemies[index].looted = true;
            Notify(player, "notice.loot");
            return null;
        }

        // Preserve action IDs for older saves. -1 is the coat, then enemy drops,
        // then fixed pickups (resources and settlement chests) in bitmask order.
        private static bool TryLoot(RaidState raid, int index, out DungeonPickup pickup, out int count)
        {
            count = 1;
            if (index == -1)
            {
                pickup = new DungeonPickup(Map.Cache, Item.Coat);
                return !raid.cacheTaken;
            }
            if (index >= raid.enemies.Length)
            {
                int node = index - raid.enemies.Length;
                pickup = raid.Plan.Pickups[node];
                return !raid.Sealed(pickup.Position) && (raid.veinsTaken & (1 << node)) == 0;
            }

            Enemy enemy = raid.enemies[index];
            pickup = new DungeonPickup(enemy.position, RaidSpecies.Loot(enemy.kind, raid.Plan.Legacy));
            count = RaidSpecies.Get(enemy.kind).Count;
            return enemy.phase == EnemyPhase.Defeated && enemy.HasLoot;
        }

        public static int NearbyLoot(PlayerState player, RaidState raid)
        {
            if (player.zone != Zone.Raid || raid == null) return -2;
            int nearest = -2;
            float radius = 2.6f;
            int end = raid.enemies.Length + raid.Plan.Pickups.Count;
            for (int i = -1; i < end; i++)
            {
                if (!TryLoot(raid, i, out var drop, out _)) continue;
                float distance = Map.Distance(player.position, drop.Position);
                if (distance >= radius || !Map.Visible(player.position, drop.Position, raid)) continue;
                nearest = i;
                radius = distance;
            }
            return nearest;
        }

        private void TickRaid(float delta)
        {
            RaidState raid = State.raid;
            if (raid == null || !State.players.Any(p => p.online && p.zone == Zone.Raid)) return;

            foreach (var player in State.players)
            {
                if (!player.online || player.zone != Zone.Raid) continue;
                player.hp -= player.combat.Advance(delta, FireMultiplier(player));
                if (player.hp <= 0) Defeat(player);
            }
            TickMissiles(raid, delta);
            foreach (Enemy enemy in raid.enemies)
            {
                if (!raid.Active(enemy)) continue;
                TickEnemy(raid, enemy, delta);
            }
        }

        private void TickEnemy(RaidState raid, Enemy enemy, float delta)
        {
            RaidSpecies species = RaidSpecies.Get(enemy.kind);
            enemy.running = false;
            Hurt(enemy, enemy.combat.Advance(delta));
            if (enemy.phase == EnemyPhase.Defeated) return;
            enemy.ward = Mathf.Max(0, enemy.ward - delta);
            enemy.swing = Mathf.Max(0, enemy.swing - delta);
            for (int i = raid.traps.Count - 1; i >= 0; i--)
            {
                if (Map.Distance(enemy.position, raid.traps[i]) >= 1.25f || !Map.Visible(enemy.position, raid.traps[i], raid)) continue;
                raid.traps.RemoveAt(i);
                DamageEnemy(enemy, new Hit(DamageType.Pierce, enemy.kind == RaidSpecies.Guardian ? 52 : 42));
                enemy.stun = 2.4f;
                if (enemy.phase != EnemyPhase.Defeated) enemy.phase = EnemyPhase.Recovery;
                break;
            }

            if (enemy.phase == EnemyPhase.Defeated) return;
            enemy.stun -= delta;
            if (enemy.stun > 0 || enemy.combat.Disabled)
            {
                enemy.phase = EnemyPhase.Recovery;
                enemy.remaining = .2f;
                return;
            }
            enemy.remaining -= delta;
            if (enemy.phase == EnemyPhase.Recovery && enemy.remaining > 0)
            {
                if (species.Ranged) Retreat(raid, enemy, species, delta);
                return;
            }
            if (enemy.phase == EnemyPhase.Windup)
            {
                if (enemy.remaining > 0) return;
                PlayerState victim = State.players.Find(p => p.id == enemy.target);
                if (victim != null && victim.online && victim.zone == Zone.Raid &&
                    Map.Distance(victim.position, enemy.position) <= species.Reach + 0.4f &&
                    Map.Visible(enemy.position, victim.position, raid))
                {
                    if (species.Ranged) Shoot(enemy, victim);
                    else DamagePlayer(victim, Hit.Creature(enemy.kind), enemy.position);
                }
                enemy.phase = EnemyPhase.Recovery;
                enemy.swing = 0.36f;
                enemy.remaining = species.Recovery;
                return;
            }

            PlayerState target = null;
            Vector3 destination = default;
            bool inSight = false;
            float nearest = enemy.kind == RaidSpecies.Guardian ? 14 : 10;
            foreach (PlayerState player in State.players)
            {
                if (!player.online || player.zone != Zone.Raid) continue;
                float distance = Map.Distance(enemy.position, player.position);
                if (distance >= nearest || !CanDetect(enemy, player, distance)) continue;
                bool visible = Map.Visible(enemy.position, player.position, raid);
                Vector3 goal = player.position;
                // Only a previously acquired, noisy target can be followed around a corner.
                if (!visible && (enemy.target != player.id || player.crouched || distance > 6 ||
                    !raid.Plan.TryDetour(enemy.position, player.position, raid.bossUnlocked, out goal))) continue;
                if (target != null && inSight && !visible) continue;
                inSight = visible;
                destination = goal;
                target = player;
                nearest = distance;
            }

            if (target == null)
            {
                enemy.phase = EnemyPhase.Idle;
                enemy.target = null;
                Patrol(raid, enemy, species, delta);
                return;
            }

            Vector3 direction = destination - enemy.position;
            direction.y = 0;
            if (direction.sqrMagnitude > 0.001f)
                enemy.yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            enemy.target = target.id;
            if (inSight && nearest <= species.Reach)
            {
                enemy.phase = EnemyPhase.Windup;
                enemy.target = target.id;
                enemy.remaining = species.Windup;
                return;
            }

            enemy.phase = EnemyPhase.Pursuit;
            enemy.running = true;
            enemy.position = Map.Move(Zone.Raid, enemy.position, Vector3.ClampMagnitude(direction, species.Speed * delta), raid);
        }

        internal static bool CanDetect(Enemy enemy, PlayerState player, float distance)
        {
            if (!player.crouched || enemy.target == player.id || distance <= 2.4f) return true;
            if (distance > (enemy.kind == RaidSpecies.Guardian ? 6f : 4.5f)) return false;
            Vector3 direction = player.position - enemy.position;
            direction.y = 0;
            Vector3 forward = Quaternion.Euler(0, enemy.yaw, 0) * Vector3.forward;
            return Vector3.Dot(forward, direction.normalized) >= 0.48f;
        }

        private void Hurt(Enemy enemy, float damage)
        {
            enemy.hp = Mathf.Max(0, enemy.hp - damage);
            if (enemy.hp > 0) return;
            enemy.phase = EnemyPhase.Defeated;
            if (enemy.kind == RaidSpecies.Guardian) State.bossDefeated = true;
        }

        private static readonly Vector3[] PatrolOffsets =
        {
            Vector3.back * 1.9f, Vector3.left * 2.1f, Vector3.forward * 1.9f, Vector3.right * 2.1f
        };

        private static void Patrol(RaidState raid, Enemy enemy, RaidSpecies species, float delta)
        {
            Vector3 goal = enemy.home + PatrolOffsets[enemy.patrol];
            if (!Map.Visible(enemy.home, goal, raid)) goal = enemy.home;
            if (!Map.Visible(enemy.position, goal, raid) &&
                !raid.Plan.TryDetour(enemy.position, goal, raid.bossUnlocked, out goal)) goal = enemy.home;
            Vector3 step = goal - enemy.position;
            if (step.sqrMagnitude < .04f)
            {
                enemy.patrol = (enemy.patrol + 1) % PatrolOffsets.Length;
                return;
            }
            enemy.yaw = Mathf.MoveTowardsAngle(enemy.yaw, Mathf.Atan2(step.x, step.z) * Mathf.Rad2Deg, 180 * delta);
            enemy.position = Map.Move(Zone.Raid, enemy.position, Vector3.ClampMagnitude(step, species.Speed * .28f * delta), raid);
        }

        private void Retreat(RaidState raid, Enemy enemy, RaidSpecies species, float delta)
        {
            var target = State.players.Find(p => p.id == enemy.target && p.online && p.zone == Zone.Raid);
            if (target == null || Map.Distance(target.position, enemy.position) >= species.Reach * .78f ||
                !Map.Visible(enemy.position, target.position, raid)) return;
            Vector3 away = enemy.position - target.position;
            away.y = 0;
            if (away.sqrMagnitude < .001f) away = Vector3.back;
            enemy.yaw = Mathf.Atan2(-away.x, -away.z) * Mathf.Rad2Deg;
            float stride = species.Speed * delta;
            Vector3 step = away.normalized * stride;
            for (int i = 0; i < 3; i++)
            {
                Vector3 candidate = Map.Move(Zone.Raid, enemy.position, step, raid);
                if (Map.Distance(enemy.position, candidate) >= stride * .6f && Map.Visible(candidate, target.position, raid))
                {
                    enemy.position = candidate;
                    enemy.running = true;
                    return;
                }
                step = Quaternion.Euler(0, i == 0 ? 75 : -150, 0) * step;
            }
        }

        private void Defeat(PlayerState player)
        {
            ReturnToShop(player, false);
            controls[player.id].expires = 0;
            player.hp = 65;
            player.ep = Mathf.Max(0, player.ep - 5);
            Notify(player, "notice.defeated");
        }
    }
}
