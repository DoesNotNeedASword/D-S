using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    public enum Missile { Arrow, Fireball, Grenade }

    [System.Serializable]
    public sealed class Projectile
    {
        public int id;
        public Missile kind;
        public int enemyKind = -1, power;
        public Item payload;
        public Vector3 origin, position, velocity;
        public float left;
        public PotionEffects coating;
    }

    [System.Serializable]
    public sealed class Hazard
    {
        public int id;
        public Vector3 center;
        public Item payload;
        public float left, pulse;
        public const float Radius = 2.8f;
    }

    public sealed partial class RaidState
    {
        public List<Projectile> projectiles = new();
        public List<Hazard> hazards = new();

        internal void InitializeCombat(bool legacy = false)
        {
            projectiles ??= new();
            hazards ??= new();
            foreach (var enemy in enemies)
            {
                if (!legacy && enemy.combat != null)
                {
                    enemy.combat.EnsureCapacity();
                    continue;
                }
                enemy.combat = CombatState.Creature(enemy.kind);
                enemy.home = enemy.position;
            }
        }

        internal bool Active(Enemy enemy) => enemy.phase != EnemyPhase.Defeated && !Sealed(enemy.position)
            && (enemy.kind != RaidSpecies.Guardian || bossUnlocked);
    }

    public sealed partial class GameWorld
    {
        private static Vector3 Look(Controls control, PlayerState player) =>
            Quaternion.Euler(control.expires > 0 ? Mathf.Clamp(control.input.pitch, -85, 85) : player.pitch,
                control.expires > 0 ? control.input.yaw : player.yaw, 0) * Vector3.forward;

        private void Launch(Projectile shot)
        {
            shot.id = State.nextId++;
            shot.position = shot.origin;
            State.raid.projectiles.Add(shot);
        }

        private string Throw(PlayerState player, InventoryStack item)
        {
            var control = controls[player.id];
            if (player.zone != Zone.Raid || control.blocking || control.strikeDelay > 0) return "error.throw";
            Vector3 aim = Look(control, player);
            Launch(new Projectile
            {
                kind = Missile.Grenade, payload = (Item)item.item, left = 1.6f,
                origin = player.position + Vector3.up * (player.EyeHeight - .12f),
                velocity = aim * 10 + Vector3.up * 2.4f
            });
            control.strikeDelay = .8f;
            player.swing = .36f;
            InventoryLayout.Consume(player, item, 1);
            return null;
        }

        private void Shoot(Enemy shooter, PlayerState victim)
        {
            var kind = RaidSpecies.Get(shooter.kind).Projectile.Value;
            bool bow = kind == Missile.Arrow;
            Vector3 start = shooter.position + Vector3.up * (bow ? 1.18f : 1);
            Vector3 aim = victim.position + Vector3.up * (victim.EyeHeight * .65f) - start;
            Launch(new Projectile
            {
                kind = kind, enemyKind = shooter.kind,
                origin = start, velocity = aim.normalized * (bow ? 14 : 7.5f), left = 2.6f
            });
        }

        private static bool Touches(Vector3 point, Vector3 feet, float height, float radius)
        {
            Vector3 axis = feet + Vector3.up * Mathf.Clamp(point.y - feet.y, radius, Mathf.Max(radius, height - radius));
            return (point - axis).sqrMagnitude <= radius * radius;
        }

        private void TickMissiles(RaidState raid, float delta)
        {
            for (int i = raid.hazards.Count - 1; i >= 0; i--)
            {
                var zone = raid.hazards[i];
                zone.left -= delta;
                zone.pulse -= delta;
                // Ignore sub-millisecond residue at exact expiry so a five-second field cannot pulse a fifth time.
                if (zone.left <= .0001f) raid.hazards.RemoveAt(i);
                else if (zone.pulse <= 0)
                {
                    zone.pulse += 1;
                    Pulse(raid, zone, false);
                }
            }
            for (int i = raid.projectiles.Count - 1; i >= 0; i--)
            {
                var shot = raid.projectiles[i];
                bool grenade = shot.kind == Missile.Grenade;
                float gravity = grenade ? 12 : shot.kind == Missile.Arrow && shot.enemyKind < 0 ? Archery.Gravity : 0;
                Vector3 travel = shot.velocity * delta + Vector3.down * (.5f * gravity * delta * delta);
                shot.velocity.y -= gravity * delta;
                int steps = Mathf.Max(1, Mathf.CeilToInt(travel.magnitude / .12f));
                shot.left -= delta;
                bool impact = false;
                for (int n = 0; n < steps && !impact; n++)
                {
                    Vector3 next = shot.position + travel / steps;
                    if (next.y <= .06f || next.y >= 3.87f || !Map.Visible(shot.position, next, raid)) { impact = true; break; }
                    shot.position = next;
                    impact = StrikeUnit(raid, shot);
                }
                if (!impact && shot.left > 0) continue;
                raid.projectiles.RemoveAt(i);
                if (!grenade) continue;
                var zone = new Hazard
                {
                    id = State.nextId++, payload = shot.payload, center = new Vector3(shot.position.x, 0, shot.position.z),
                    pulse = 1, left = shot.payload == Item.ShardBomb ? .36f : 5
                };
                raid.hazards.Add(zone);
                Pulse(raid, zone, true);
            }
        }

        private bool StrikeUnit(RaidState raid, Projectile shot)
        {
            if (shot.enemyKind >= 0)
            {
                foreach (var player in State.players)
                {
                    if (!player.online || player.zone != Zone.Raid ||
                        !Touches(shot.position, player.position, player.EyeHeight + .22f, shot.kind == Missile.Fireball ? .51f : .36f)) continue;
                    DamagePlayer(player, Hit.Creature(shot.enemyKind), shot.origin);
                    return true;
                }
                return false;
            }
            foreach (var enemy in raid.enemies)
            {
                if (!raid.Active(enemy)) continue;
                var (height, radius) = enemy.kind switch
                {
                    RaidSpecies.Guardian => (3.5f, 1f),
                    RaidSpecies.Wolf => (1.05f, .49f),
                    RaidSpecies.Shaman => (1.42f, .39f),
                    _ => (1.82f, .43f)
                };
                if (enemy.combat.Left(Status.Knockdown) > .3f) height = radius * 2;
                if (!Touches(shot.position, enemy.position, height, radius)) continue;
                if (shot.kind == Missile.Arrow)
                    DamageEnemy(enemy, new Hit(DamageType.Pierce, shot.power, Hit.Weapon(Item.Bow).Chance), shot.coating);
                return true;
            }
            return false;
        }

        private void Pulse(RaidState raid, Hazard zone, bool burst)
        {
            // Ice is terrain. Anyone standing on it can slip, even the thrower.
            if (!burst && zone.payload == Item.FrostBomb)
                foreach (var player in State.players)
                    if (player.online && player.zone == Zone.Raid && player.position.y <= .01f && !player.combat.Disabled &&
                        Map.Distance(zone.center, player.position) <= Hazard.Radius && Map.Visible(zone.center, player.position, raid))
                        player.combat.Apply(Status.Knockdown, 30);

            foreach (var target in raid.enemies)
            {
                if (!raid.Active(target) || Map.Distance(zone.center, target.position) > Hazard.Radius ||
                    !Map.Visible(zone.center, target.position, raid)) continue;
                switch (zone.payload)
                {
                    case Item.ShardBomb:
                        DamageEnemy(target, new Hit(DamageType.Slash, 18, 20));
                        DamageEnemy(target, new Hit(DamageType.Pierce, 18, 20));
                        break;
                    case Item.FireBomb:
                        DamageEnemy(target, new Hit(DamageType.Fire, burst ? 17 : 4, 100));
                        break;
                    case Item.FrostBomb:
                        if (burst) DamageEnemy(target, new Hit(DamageType.Cold, 20, 100));
                        else if (!target.combat.Disabled) target.combat.Apply(Status.Knockdown, 30);
                        break;
                    case Item.GasBomb:
                        DamageEnemy(target, new Hit(DamageType.Poison, burst ? 14 : 3, 100));
                        break;
                }
            }
        }
    }
}
