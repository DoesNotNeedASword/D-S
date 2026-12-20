using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class Blockout
    {
        private Transform dungeon;
        private DungeonPlan renderedPlan;
        private GameObject gate, cache;
        private readonly GameObject[] seals = new GameObject[4];
        private GameObject[] enemies, loot, sources;

        private void BuildRaid()
        {
            AddSite(Site.Exit, Teal);
            Box(raid, "Dungeon floor", new Vector3(0, -.2f, 40), new Vector3(DungeonPlan.Width, .4f, 82),
                new Color(.27f, .28f, .31f));
            var ceiling = models.Part(raid, "Vault", new Vector3(0, 4.05f, 40),
                new Vector3(DungeonPlan.Width, .3f, 82), new Color(.105f, .105f, .135f));
            ceiling.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gate = Box(raid, "Boss barrier", Map.BossGate + Vector3.up * 2, new Vector3(6, 4, .45f), Threat);
            DressGate(gate.transform);
            cache = Box(raid, "Fireproof coat", Map.Cache + Vector3.up * .321f, new Vector3(.95f, .65f, .65f), Teal);
            models.Crate(cache.transform);
        }

        private void DressGate(Transform barrier)
        {
            barrier.GetComponent<Renderer>().enabled = false;
            foreach (int side in new[] { -1, 1 })
            {
                var leaf = models.Prop(barrier, "Shelf");
                leaf.localScale = new Vector3(.5f, .9f, 1f);
                leaf.localRotation = Quaternion.Euler(-90, 0, 0);
                leaf.localPosition = Vector3.right * (.25f * side);
                foreach (float y in new[] { -.34f, .34f })
                    models.Part(barrier, "Iron brace", new Vector3(.25f * side, y, -.5f),
                        new Vector3(.46f, .065f, .22f), MedievalModels.Iron);
            }
            models.Part(barrier, "Bolt", new Vector3(0, 0, -.5f), new Vector3(.95f, .09f, .3f), MedievalModels.Iron);
            models.Part(barrier, "Guardian seal", new Vector3(0, 0, -.68f), Vector3.one * .22f, MedievalModels.Brass, roll: 45);
            models.Part(barrier, "Ruby", new Vector3(0, 0, -.81f), Vector3.one * .14f, Threat, roll: 45);
        }

        private void BuildDungeon(RaidState state)
        {
            ClearCombatArt();
            if (dungeon)
            {
                dungeon.gameObject.SetActive(false);
                foreach (var old in enemies) rigged.Remove(old);
                Object.Destroy(dungeon.gameObject);
            }
            DungeonPlan plan = state.Plan;
            dungeon = Group("Layout " + state.seed, raid);
            gate.transform.localScale = new Vector3(plan.Legacy ? 12 : 6, 4, .45f);
            if (plan.Legacy)
                BuildLegacyDungeon();
            else
            {
                foreach (Rect wall in plan.Walls()) Wall(wall);
                Portal(-6, 14, new Color(.56f, .22f, .12f));
                Portal(6, 14, new Color(.1f, .42f, .32f));
                for (int i = 0; i < seals.Length; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1;
                    bool back = i >= 2;
                    var seal = Box(dungeon, "Sealed route", new Vector3(side * (back ? 4 : 6), 2, back ? 49 : 14),
                        new Vector3(back ? 8 : 4, 4, .4f), Threat);
                    if (back) seal.transform.localRotation = Quaternion.Euler(0, 90, 0);
                    DressGate(seal.transform);
                    seals[i] = seal;
                }
                foreach (var building in plan.Buildings)
                    Landmark(building.Model, building.Position);
            }

            sources = new GameObject[plan.Pickups.Count];
            for (int i = 0; i < sources.Length; i++)
            {
                var pickup = plan.Pickups[i];
                sources[i] = pickup.Container != null
                    ? Landmark(pickup.Container, pickup.Position)
                    : DroppedItem(pickup.Item, pickup.Position, .7f);
            }

            enemies = new GameObject[state.enemies.Length];
            loot = new GameObject[enemies.Length];
            for (int i = 0; i < enemies.Length; i++)
            {
                int kind = state.enemies[i].kind;
                enemies[i] = Actor(dungeon, "Enemy", Threat, kind);
                loot[i] = DroppedItem(RaidSpecies.Loot(kind, plan.Legacy), Vector3.zero, .62f);
            }
            renderedPlan = plan;
        }

        private GameObject Landmark(string model, Vector3 point)
        {
            Transform art = models.Prop(dungeon, model);
            art.SetPositionAndRotation(point, Quaternion.Euler(0, 180, 0));
            return art.gameObject;
        }

        private GameObject DroppedItem(Item item, Vector3 point, float span)
        {
            var anchor = Group("Pickup " + item, dungeon);
            var art = Group("Model", anchor);
            models.ItemModel(art, item);
            art.localRotation = Quaternion.Euler(0, 180, 0);
            var renderer = art.GetComponentInChildren<MeshRenderer>();
            Vector3 size = renderer.bounds.size;
            art.localScale = Vector3.one * (span / Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
            var bounds = renderer.bounds;
            float burial = item switch { Item.Ore => .12f, Item.Herb => .045f, _ => .004f };
            art.localPosition = new Vector3(-bounds.center.x, -bounds.min.y - burial, -bounds.center.z);
            if (item is Item.Ore or Item.Herb)
                models.Part(anchor, "Soil", Vector3.zero, new Vector3(.92f, .006f, .76f),
                    item == Item.Herb ? new Color(.16f, .22f, .16f) : new Color(.16f, .17f, .2f), PrimitiveType.Cylinder);
            anchor.position = point;
            return anchor.gameObject;
        }

        private void Wall(Rect wall)
        {
            bool neutral = wall.center.y < 14 || wall.center.y > 53 || Mathf.Abs(wall.center.x) < 3;
            Color rock = neutral ? Stone : wall.center.x < 0 ? new Color(.32f,.24f,.21f) : new Color(.18f,.29f,.26f);
            Vector3 middle = new Vector3(wall.center.x, 0, wall.center.y);
            models.Part(dungeon, "Rock wall", middle + Vector3.up * 2, new Vector3(wall.width, 4, wall.height), rock);
            models.Part(dungeon, "Rock footing", middle + Vector3.up * .23f,
                new Vector3(wall.width + .19f, .46f, wall.height + .19f), rock * .73f);
            models.Part(dungeon, "Rock cap", middle + Vector3.up * 3.36f,
                new Vector3(wall.width + .21f, .28f, wall.height + .21f), rock * 1.24f);
        }

        private void Portal(float x, float z, Color color)
        {
            var origin = new Vector3(x, 0, z);
            foreach (int direction in new[] { -1, 1 })
            {
                Vector3 point = origin + Vector3.right * (direction * 2.18f);
                models.Part(dungeon, "Jamb", point + Vector3.up * 1.45f, new Vector3(.49f, 2.9f, .85f), color);
                models.Part(dungeon, "Capital", point + Vector3.up * 2.76f, new Vector3(.68f, .3f, .99f), MedievalModels.Brass);
            }
            models.Part(dungeon, "Lintel", origin + Vector3.up * 3.14f, new Vector3(5.1f, .5f, .92f), color);
            models.Part(dungeon, "Keystone", origin + new Vector3(0, 3.1f, -.36f),
                new Vector3(.56f, .56f, .35f), MedievalModels.Brass, roll: 45);
            for (int i = 0; i < 6; i++)
                models.Part(dungeon, "Route inlay", origin + new Vector3(-x * i / 8, .008f, -1.45f * i),
                    new Vector3(.72f, .02f, .72f), color, roll: 0);
        }

        private void BuildLegacyDungeon()
        {
            Wall(new Rect(-6.2f, -1, .4f, 82));
            Wall(new Rect(5.8f, -1, .4f, 82));
            Wall(new Rect(-6, 79.8f, 12, .4f));
            Wall(new Rect(-6, -1.2f, 12, .4f));
            foreach (Rect obstacle in Map.RaidObstacles) Footprint(dungeon, obstacle, 2.6f, Stone);
        }

        private void RenderRaid(RaidState state, float delta)
        {
            if (renderedPlan != state.Plan) BuildDungeon(state);
            if (state.seed != 0)
                for (int i = 0; i < seals.Length; i++)
                    seals[i].SetActive(state.wing == (i % 2 == 0 ? RaidWing.Wilds : RaidWing.Settlement));
            RenderCombat(state);
            gate.SetActive(!state.bossUnlocked);
            cache.SetActive(!state.cacheTaken);
            for (int i = 0; i < sources.Length; i++) sources[i].SetActive((state.veinsTaken & (1 << i)) == 0);
            for (int i = 0; i < traps.Length; i++)
            {
                traps[i].SetActive(i < state.traps.Count);
                if (traps[i].activeSelf) traps[i].transform.position = state.traps[i] + Vector3.up * .06f;
            }

            for (int i = 0; i < state.enemies.Length; i++)
            {
                Enemy enemy = state.enemies[i];
                bool defeated = enemy.phase == EnemyPhase.Defeated;
                GameObject actor = enemies[i];
                actor.SetActive(!state.Sealed(enemy.position) && !defeated && (enemy.kind != RaidSpecies.Guardian || state.bossUnlocked));
                bool arrowsOnly = enemy.kind == RaidSpecies.Archer && enemy.looted && !enemy.arrowsLooted;
                if (arrowsOnly && loot[i].name != "Loose arrows")
                {
                    Object.Destroy(loot[i]);
                    loot[i] = DroppedItem(Item.Arrow, enemy.position, .62f);
                    loot[i].name = "Loose arrows";
                }
                loot[i].SetActive(defeated && enemy.HasLoot);
                if (loot[i].activeSelf) loot[i].transform.position = enemy.position;
                if (!actor.activeSelf) continue;
                float size = enemy.kind switch { RaidSpecies.Guardian => 1.65f, RaidSpecies.Shaman => .77f, _ => 1 };
                actor.transform.SetPositionAndRotation(enemy.position + Vector3.up * size, Quaternion.Euler(0, enemy.yaw, 0));
                actor.transform.localScale = Vector3.one * size;
                float windup = enemy.phase == EnemyPhase.Windup
                    ? 1 - Mathf.Clamp01(enemy.remaining / RaidSpecies.Get(enemy.kind).Windup) : 0;
                var motion = rigged[actor];
                motion.Sample(enemy.position, enemy.running, windup, enemy.swing, delta, enemy.running,
                    enemy.phase == EnemyPhase.Recovery && enemy.running);
                motion.Pose(enemy.combat, windup);
                motion.Signal(windup, enemy.stun > 0, enemy.combat);
            }
        }
    }
}
