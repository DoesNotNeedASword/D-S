using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    // Save IDs. Append new entries before Count and add a rule below.
    public enum DamageType { Pierce, Slash, Blunt, Fire, Cold, Poison, Count }
    public enum Status { Bleeding, Knockdown, Burning, Frozen, Poisoned, Count }

    [Serializable]
    public sealed class StatusTimer
    {
        public Status kind;
        public float left;
    }

    internal readonly struct StatusRule
    {
        public readonly float Duration, DamagePerSecond;
        public readonly DamageType Damage;
        public readonly bool Disables;
        public StatusRule(float duration, DamageType type, float dps = 0, bool disables = false)
        {
            Duration = duration;
            Damage = type;
            DamagePerSecond = dps;
            Disables = disables;
        }

        private static readonly StatusRule[] Rules =
        {
            new(4, DamageType.Slash, 2),
            new(1.65f, DamageType.Blunt, disables: true),
            new(3, DamageType.Fire, 4),
            new(2, DamageType.Cold, disables: true),
            new(6, DamageType.Poison, 2)
        };
        public static StatusRule Get(Status status) => Rules[(int)status];
    }

    internal readonly struct Hit
    {
        public readonly DamageType Type;
        public readonly float Power;
        public readonly int Chance;
        public Status Effect => Type switch
        {
            DamageType.Pierce or DamageType.Slash => Status.Bleeding,
            DamageType.Blunt => Status.Knockdown,
            DamageType.Fire => Status.Burning,
            DamageType.Cold => Status.Frozen,
            DamageType.Poison => Status.Poisoned,
            _ => throw new ArgumentOutOfRangeException()
        };

        public Hit(DamageType type, float power, int chance = 0)
        {
            Type = type;
            Power = power;
            Chance = chance;
        }

        public static Hit Weapon(Item item)
        {
            float power = Catalog.Get((int)item).Damage;
            return item switch
            {
                Item.Blade or Item.Greatblade => new Hit(DamageType.Slash, power, 20),
                Item.Dagger => new Hit(DamageType.Pierce, power, 25),
                Item.Bow => new Hit(DamageType.Pierce, power, 18),
                Item.Club => new Hit(DamageType.Blunt, power, 22),
                _ => new Hit(DamageType.Blunt, power, 12)
            };
        }

        public static Hit Creature(int kind)
        {
            float power = RaidSpecies.Get(kind).Damage;
            return kind switch
            {
                RaidSpecies.Hunter => new Hit(DamageType.Blunt, power, 18),
                RaidSpecies.Archer => new Hit(DamageType.Pierce, power, 18),
                RaidSpecies.Wolf => new Hit(DamageType.Pierce, power, 15),
                _ => new Hit(DamageType.Fire, power, 20)
            };
        }
    }

    [Serializable]
    public sealed class CombatState
    {
        public int[] resistance = new int[(int)DamageType.Count];
        public int[] prevention = new int[(int)Status.Count];
        public List<StatusTimer> effects = new();

        // Preserve already assigned resistance values when a later build appends new effect IDs.
        internal void EnsureCapacity()
        {
            effects ??= new();
            if (resistance == null || resistance.Length < (int)DamageType.Count)
                Array.Resize(ref resistance, (int)DamageType.Count);
            if (prevention == null || prevention.Length < (int)Status.Count)
                Array.Resize(ref prevention, (int)Status.Count);
        }

        public static CombatState Adventurer()
        {
            var result = new CombatState();
            result.prevention[(int)Status.Poisoned] = 5;
            return result;
        }

        public static CombatState Creature(int kind)
        {
            var result = new CombatState();
            switch (kind)
            {
                case RaidSpecies.Hunter:
                    result.resistance[(int)DamageType.Blunt] = 15;
                    result.prevention[(int)Status.Knockdown] = 10;
                    break;
                case RaidSpecies.Shaman:
                    result.resistance[(int)DamageType.Poison] = 30;
                    result.prevention[(int)Status.Poisoned] = 35;
                    break;
                case RaidSpecies.Guardian:
                    result.resistance[(int)DamageType.Fire] = 80;
                    result.resistance[(int)DamageType.Cold] = -20;
                    result.prevention[(int)Status.Burning] = 100;
                    result.prevention[(int)Status.Bleeding] = 100;
                    result.prevention[(int)Status.Knockdown] = 70;
                    break;
                case RaidSpecies.Wolf:
                    result.resistance[(int)DamageType.Cold] = 20;
                    result.prevention[(int)Status.Frozen] = 15;
                    break;
                case RaidSpecies.Archer:
                    result.resistance[(int)DamageType.Pierce] = 10;
                    result.prevention[(int)Status.Bleeding] = 5;
                    break;
            }
            return result;
        }

        public float Left(Status type)
        {
            foreach (var effect in effects) if (effect.kind == type) return effect.left;
            return 0;
        }
        public bool Disabled => effects.Exists(e => StatusRule.Get(e.kind).Disables);
        internal int Chance(Status type, int basis) => Mathf.Clamp(basis - prevention[(int)type], 0, 100);

        internal void Apply(Status type, int basis)
        {
            int chance = Chance(type, basis);
            if (chance <= 0 || (chance < 100 && UnityEngine.Random.Range(0, 100) >= chance)) return;
            float duration = StatusRule.Get(type).Duration;
            foreach (var effect in effects)
                if (effect.kind == type)
                {
                    effect.left = duration;
                    return;
                }
            effects.Add(new StatusTimer { kind = type, left = duration });
        }

        internal float Resolve(Hit hit)
        {
            if (hit.Chance > 0) Apply(hit.Effect, hit.Chance);
            return hit.Power * (100 - Mathf.Clamp(resistance[(int)hit.Type], -100, 100)) / 100f;
        }

        internal float Advance(float delta, float fireMultiplier = 1)
        {
            float damage = 0;
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                var effect = effects[i];
                var rule = StatusRule.Get(effect.kind);
                float tick = rule.DamagePerSecond * Mathf.Min(effect.left, delta);
                if (rule.Damage == DamageType.Fire) tick *= fireMultiplier;
                damage += Resolve(new Hit(rule.Damage, tick));
                effect.left -= delta;
                if (effect.left <= 0) effects.RemoveAt(i);
            }
            return damage;
        }
    }

    public sealed partial class GameWorld
    {
        private static float Armor(float ward, int power) => ward > 0 ? 1 - Mathf.Clamp(power, -80, 80) / 100f : 1;

        private void DamageEnemy(Enemy target, Hit hit, PotionEffects coating = default)
        {
            if (target.phase == EnemyPhase.Defeated) return;
            target.hp = Mathf.Min(target.maxHp, target.hp + Mathf.Max(0, coating.health));
            float amount = target.combat.Resolve(hit) * Armor(target.ward, target.armorPower);
            if (coating.health < 0) amount += target.combat.Resolve(new Hit(DamageType.Poison, -coating.health, 30));
            Hurt(target, amount);
            if (target.phase == EnemyPhase.Defeated) return;
            if (coating.armor != 0) { target.armorPower = coating.armor; target.ward = 18; }
            if (coating.energy < 0) target.stun += -coating.energy * .08f;
            if (coating.energy > 0) target.remaining = Mathf.Max(0, target.remaining - coating.energy * .08f);
        }

        private static float FireMultiplier(PlayerState player) => player.HasCoat || player.fireWard > 0 ? 11f / 35f : 1;

        private void DamagePlayer(PlayerState player, Hit hit, Vector3 source)
        {
            var control = controls[player.id];
            float damage = player.combat.Resolve(hit);
            if (hit.Type == DamageType.Fire) damage *= FireMultiplier(player);
            damage *= Armor(player.ward, player.armorPower);
            foreach (var stack in player.inventory)
                if (stack.cell >= InventoryLayout.ArmorStart && stack.cell != InventoryLayout.ArmorStart + (int)ArmorSlot.Torso) damage *= .92f;
            Vector3 forward = Quaternion.Euler(0, player.yaw, 0) * Vector3.forward;
            if (control.blocking && control.input.block && Vector3.Dot(forward, (source - player.position).normalized) > .15f)
            {
                damage *= .25f;
                Spend(player, control, 9);
            }
            player.hp -= damage;
            if (player.hp <= 0) Defeat(player);
        }
    }
}
