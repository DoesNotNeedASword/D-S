#if UNITY_EDITOR
using System;
using System.Linq;
using Game.Items.Core;
using Game.Items.Editor;
using Game.Items.Unity;
using UnityEditor;
using UnityEngine;

namespace DungeonsNShops
{
    internal static class CatalogChecks
    {
        public static void Run()
        {
            string suffix = Guid.NewGuid().ToString("N");
            string id = "test.relic." + suffix;
            string folder = AssetDatabaseItemSink.DefaultFolder + "/Check_" + suffix;
            string signature = Catalog.Signature;
            var random = UnityEngine.Random.state;
            try
            {
                var names = new Localization("ru");
                Check(Catalog.Get((int)Item.Helm).Asset.NameKey == "item.helm.iron" &&
                    names.ItemName((int)Item.Helm) != Catalog.Id((int)Item.Helm), "semantic localization key");
                var batch = new ItemBatch();
                var dto = new ItemDto
                {
                    Id = id, NameKey = "item." + id, Category = ItemCategory.Misc, Price = 8,
                    Stackable = true, IconKey = "InventoryArt/24", ModelKey = "Atelier/WolfFang"
                };
                dto.Stats.Add(new ItemStat { Key = "shelfSize", Value = "2" });
                dto.Stats.Add(new ItemStat { Key = "width", Value = "2" });
                batch.Rows.Add(new ItemRow { Number = 1, Item = dto });
                var result = new ItemImportPipeline().Run(batch, new AssetDatabaseItemSink(folder), false);
                Check(result.Created == 1, string.Join(", ", result.Errors));
                using var registry = ItemRegistry.LoadResources();
                Catalog.Load(registry);
                Check(Catalog.TryFind(id.ToUpperInvariant(), out var code) && Catalog.Signature != signature &&
                    names.ItemName(code) == id && Catalog.Get(code).Asset.Icon && Catalog.Get(code).Asset.Model &&
                    InventoryLayout.Size(code).x == 2, "workshop item in game");
                string serialized = TradeAndLoot(code, id);
                dto.Id = "aaa." + suffix;
                var sink = new RuntimeItemSink(registry, new ItemAssetResolver(Resources.Load<Texture2D>,
                    Resources.Load<GameObject>, key => key == "InventoryArt/24" || key == "Atelier/WolfFang"));
                Check(new ItemImportPipeline().Run(batch, sink, false).Created == 1, "new preceding ID");
                Catalog.Load(registry);
                var loaded = WorldSave.Decode(serialized);
                Check(Catalog.TryFind(id, out int moved) && moved != code && loaded.players[0].Count(moved) == 1 &&
                    loaded.warehouse.Any(c => c.item == moved) && loaded.shelf.stock.Any(s => s.item == moved) &&
                    loaded.market[moved] == 8 && loaded.raid.Plan.Pickups.Any(p => (int)p.Item == moved),
                    "stable saved identity after adding a new item");
                Debug.Log("CATALOG PASSED: real workshop asset, localization, delivery, stocking, customer payment, dungeon loot, save remap");
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
                Catalog.Load(ItemRegistry.LoadResources());
                UnityEngine.Random.state = random;
            }
        }

        private static string TradeAndLoot(int code, string id)
        {
            var world = new GameWorld(new Balance());
            try
            {
                world.Connect("catalog", true);
                var state = world.State;
                var player = state.players[0];
                void Act(ActionKind kind, int value = 0, int extra = 0) => world.Execute(player.id,
                    new GameAction { kind = kind, value = value, extra = extra, operation = player.lastOperation + 1 });
                void Aim(Vector3 point, Vector3 from)
                {
                    player.position = from;
                    var angles = Quaternion.LookRotation(point - from - Vector3.up * player.EyeHeight).eulerAngles;
                    world.ReceiveMove(player.id, new MoveInput { yaw = angles.y, pitch = Mathf.DeltaAngle(0, angles.x) });
                }
                void Sign()
                {
                    var point = ShopTargets.Station(Site.Sign).center;
                    Aim(point, new Vector3(point.x, 0, point.z - 1.3f));
                }

                player.position = Map.SitePosition(Site.Supplier);
                Act(ActionKind.Order, code);
                Check(state.deliveries.Single().crate.item == code && state.money < 120, "supplier");
                Sign();
                Act(ActionKind.Close);
                Act(ActionKind.Ready);
                var box = state.warehouse.Single(c => c.item == code);
                var location = ShopTargets.CratePosition(box.rackSlot);
                Aim(location, new Vector3(-7, 0, location.z));
                Act(ActionKind.CarryCrate, box.id);
                var shelf = ShopTargets.Station(Site.Shelf).center;
                Aim(shelf, new Vector3(shelf.x, 0, shelf.z - 1.3f));
                Act(ActionKind.Stock, box.id, 1);
                Check(state.shelf.Used == 2, "stock custom item");
                Aim(new Vector3(-8.22f, .3f, 3.7f), new Vector3(-7, 0, 3.7f));
                Act(ActionKind.PlaceCrate, box.id);
                Sign();
                Act(ActionKind.Open);
                for (int i = 0; i < 900 && state.customer?.phase != CustomerPhase.Checkout; i++) world.Tick(1f / 30);
                var customer = state.customer;
                Check(customer?.phase == CustomerPhase.Checkout && customer.cart.Single().item == code, "buyer carried new goods");
                int before = state.money;
                for (int i = 0; i < customer.payment.Length; i++)
                {
                    var target = ShopTargets.CoinPosition(i);
                    Aim(target, new Vector3(target.x, 0, target.z - .65f));
                    Act(ActionKind.Sell, customer.id, i);
                }
                Check(state.money == before + 8 && state.shelf.Used == 0, "checkout");
                Sign();
                Act(ActionKind.Close);
                player.position = Map.SitePosition(Site.Gate);
                Act(ActionKind.Enter);
                var raid = state.raid;
                // Select a deterministic roll even in a project with hundreds of optional drops.
                int seed = 1;
                while (seed <= Catalog.Count && !Catalog.RollLoot(seed).Contains(id)) seed++;
                Check(seed <= Catalog.Count, "eligible for loot");
                state.raid = raid = new RaidState { seed = seed, id = raid.id, bonusLoot = Catalog.RollLoot(seed) };
                raid.enemies = raid.Plan.Spawn();
                int index = raid.Plan.Pickups.ToList().FindIndex(p => p.Container != null && (int)p.Item == code);
                Check(index >= 0 && raid.Plan.Pickups.Any(p => p.Container == null && (int)p.Item == code), "both routes");
                player.position = raid.Plan.Pickups[index].Position;
                Act(ActionKind.Loot, raid.enemies.Length + index);
                Act(ActionKind.Loot, raid.enemies.Length + index);
                Check(player.Count(code) == 1, "loot exactly once");
                return state.SerializeForDisk();
            }
            finally { world.Dispose(); }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Catalog: " + message);
        }
    }
}
#endif
