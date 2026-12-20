namespace DungeonsNShops
{
    // Kind indices are persisted in Enemy.kind. Keep existing entries stable.
    internal readonly struct RaidSpecies
    {
        public const int Hunter = 0, Shaman = 1, Guardian = 2, Wolf = 3;

        private static readonly RaidSpecies[] Catalog =
        {
            new(64, 2.25f, 1.95f, .95f, 1.7f, 16, Item.Club),
            new(48, 2.25f, 8f,    .95f, 1.7f, 13, Item.Staff),
            new(175,2.25f, 4.6f, 1.45f,1.25f, 35, Item.Ember, 2),
            new(44, 3.65f, 1.7f,  .72f, 1.3f, 12, Item.Fang)
        };

        public readonly float Health, Speed, Reach, Windup, Recovery, Damage;
        public readonly Item Drop;
        public readonly int Count;

        private RaidSpecies(float hp, float speed, float reach, float windup, float recovery, float damage,
            Item drop, int count = 1)
        {
            Health = hp;
            Speed = speed;
            Reach = reach;
            Windup = windup;
            Recovery = recovery;
            Damage = damage;
            Drop = drop;
            Count = count;
        }

        public static RaidSpecies Get(int kind) => Catalog[kind];

        public static Item Loot(int kind, bool legacy) => legacy && kind != Guardian
            ? kind == Shaman ? Item.Herb : Item.Ore
            : Get(kind).Drop;
    }
}
