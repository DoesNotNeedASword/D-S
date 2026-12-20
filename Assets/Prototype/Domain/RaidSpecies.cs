namespace DungeonsNShops
{
    // Kind indices are persisted in Enemy.kind. Keep existing entries stable.
    internal readonly struct RaidSpecies
    {
        public const int Hunter = 0, Shaman = 1, Guardian = 2, Wolf = 3, Archer = 4;

        private static readonly RaidSpecies[] Catalog =
        {
            new(64, 3.75f, 1.95f, .95f, 1.7f, 16, Item.Club),
            new(48, 3.1f, 8f,    .95f, 1.7f, 13, Item.Staff, projectile: Missile.Fireball),
            new(175,3.2f, 4.6f, 1.45f,1.25f, 35, Item.Ember, 2),
            new(44, 4.7f, 1.7f,  .72f, 1.3f, 12, Item.Fang),
            new(51, 3.5f, 9f, .85f, 1.6f, 15, Item.Bow, projectile: Missile.Arrow)
        };

        public readonly float Health, Speed, Reach, Windup, Recovery, Damage;
        public readonly Item Drop;
        public readonly Missile? Projectile;
        public bool Ranged => Projectile.HasValue;
        public readonly int Count;

        private RaidSpecies(float hp, float speed, float reach, float windup, float recovery, float damage,
            Item drop, int count = 1, Missile? projectile = null)
        {
            Health = hp;
            Speed = speed;
            Reach = reach;
            Windup = windup;
            Recovery = recovery;
            Damage = damage;
            Drop = drop;
            Count = count;
            Projectile = projectile;
        }

        public static RaidSpecies Get(int kind) => Catalog[kind];

        public static Item Loot(int kind, bool legacy) => legacy && kind != Guardian
            ? kind == Shaman ? Item.Herb : Item.Ore
            : Get(kind).Drop;
    }
}
