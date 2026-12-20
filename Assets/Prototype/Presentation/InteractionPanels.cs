using System;
using System.Linq;
using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class PrototypeUi
    {
        public void DrawInteraction(WorldState world, PlayerState player, Action close)
        {
            var active = world.CraftFor(player.id);
            int stamp = mode switch
            {
                ScreenMode.Inventory => 0,
                ScreenMode.Craft => active == null ? -1 : (int)active.step,
                ScreenMode.Site => SiteStamp(world, player),
                _ => int.MinValue
            };
            if (stamp == int.MinValue) return;
            if (contentStamp != stamp)
            {
                contentStamp = stamp;
                float scrollPosition = scroll != null ? scroll.verticalNormalizedPosition : 1;
                scroll = null;
                UiFactory.Clear(panel);
                if (mode == ScreenMode.Inventory) Inventory(world, player, close);
                if (mode == ScreenMode.Site) SitePanel(world, player, close);
                if (mode == ScreenMode.Craft && active != null) CraftPanel(active);
                if (scroll != null)
                {
                    Canvas.ForceUpdateCanvases();
                    scroll.verticalNormalizedPosition = scrollPosition;
                }
            }

            if (mode == ScreenMode.Site && site == Site.Shelf) RefreshPrice(world);
            if (mode == ScreenMode.Inventory) RefreshInventory(player);
            if (mode == ScreenMode.Craft && active != null && progress != null)
            {
                StationSession brew = active;
                ReagentPiece mortar = brew.pieces.Find(piece => piece.stage is ReagentStage.Mortar or ReagentStage.Ground);
                int added = brew.pieces.Count(piece => piece.stage == ReagentStage.Pot);
                progress.text = brew.step == CraftStep.Stir
                    ? T("craft.Stir", brew.stir, balance.stirSeconds, balance.stirSeconds + 2)
                    : mortar?.stage == ReagentStage.Mortar
                        ? T("craft.grind", ItemName(mortar.item), mortar.turns, GameWorld.TurnsToGrind, added, brew.pieces.Count)
                        : mortar?.stage == ReagentStage.Ground
                            ? T("craft.ground", ItemName(mortar.item), added, brew.pieces.Count)
                            : T("craft.Ingredients", added, brew.pieces.Count);
                if (finish != null) finish.interactable = brew.stir >= 0.1f;
            }
        }

        private static int InventoryStamp(PlayerState player)
        {
            int stamp = HashCode.Combine(player.selected, player.Offhand, player.inventory.Count, player.crateActive);
            foreach (var stack in player.inventory) stamp = HashCode.Combine(stamp, stack.item, stack.count);
            return stamp;
        }

        private int SiteStamp(WorldState world, PlayerState player)
        {
            return site switch
            {
                Site.Chest or Site.Cabinet => world.furniture.Find(f => f.id == StorageId)?.revision ?? -1,
                Site.Carpenter => world.money,
                Site.Shelf => world.day,
                Site.Supplier => HashCode.Combine(world.day, world.deliveries.Count, player.quickSlots),
                Site.Bench => HashCode.Combine(world.CraftAt(Display)?.id ?? 0, InventoryStamp(player)),
                Site.Bank => HashCode.Combine(world.money, world.debt),
                _ => 0
            };
        }

        private void SitePanel(WorldState world, PlayerState player, Action close)
        {
            if (site == Site.Shelf)
            {
                PricePanel(world, close);
                return;
            }
            Heading("site." + site);
            switch (site)
            {
                case Site.Carpenter: Carpenter(world, close); break;
                case Site.Cabinet:
                case Site.Chest: Storage(world, player); break;
                case Site.Supplier: Supplier(world, player); break;
                case Site.Bank:
                    ui.Label(panel, T("register.report", Currency(world.money), Currency(world.debt), Currency(balance.dailyTax),
                        Currency(balance.loanPayment), Currency(world.arrears)), 58);
                    ui.Label(panel, T("register.yesterday", Currency(world.lastTax), Currency(world.lastPayment)), 40);
                    ui.Button(panel, T("bank.loan", Currency(45), Currency(50)), () => command(ActionKind.Loan, 0, 0));
                    ui.Button(panel, T("bank.repay", Currency(20)), () => command(ActionKind.Repay, 0, 0));
                    break;
                case Site.Bench:
                    if (world.CraftAt(Display)?.id > 0) ui.Label(panel, T("bench.busy"));
                    else ChooseIngredients(player);
                    break;
            }

            Button(panel, "panel.close", close);
        }

        public int Display { get; set; }

        private void ChooseIngredients(PlayerState player)
        {
            ui.Label(panel, T("bench.hint"), 64);
            var choices = ui.Scroll(panel, 300, out scroll);
            UnityEngine.UI.Text[] quantities = new UnityEngine.UI.Text[Catalog.Count];
            UnityEngine.UI.Button begin = null;
            for (int item = 0; item < Catalog.Count; item++)
            {
                if (!Catalog.IsIngredient(item)) continue;
                int selectedItem = item;
                int available = player.Count(item);
                ingredients[item] = Mathf.Min(ingredients[item], available);
                ui.Label(choices, T("bench.effects", ItemName(item), Effects(PotionEffects.Ingredient((Item)item, false)),
                    Effects(PotionEffects.Ingredient((Item)item, true))), 28, 16);
                RectTransform row = ui.Row(choices, 40);
                quantities[item] = ui.Label(row, "");
                ui.Button(row, "−", () =>
                {
                    if (ingredients[selectedItem] > 0) ingredients[selectedItem]--;
                    Refresh();
                }).interactable = available > 0;
                ui.Button(row, "+", () =>
                {
                    if (ingredients[selectedItem] < available && ingredients.Sum() < GameWorld.MaxReagents)
                        ingredients[selectedItem]++;
                    Refresh();
                }).interactable = available > 0;
            }

            begin = Button(panel, "bench.begin", () => beginBrew(Display, (int[])ingredients.Clone()));
            Refresh();

            void Refresh()
            {
                for (int item = 0; item < quantities.Length; item++)
                    if (quantities[item] != null)
                        quantities[item].text = T("bench.ingredient", ItemName(item), ingredients[item], player.Count(item));
                begin.interactable = ingredients.Sum() >= 2;
            }
        }

        private void Supplier(WorldState world, PlayerState player)
        {
            ui.Label(panel, T("supplier.hint"), 52);
            if (player.quickSlots < InventoryLayout.HotbarSize)
                ui.Button(panel, T("belt.expand", player.quickSlots + 1, Currency(InventoryLayout.BeltPrice(player))),
                    () => command(ActionKind.ExpandBelt, 0, 0));
            RectTransform list = ui.Scroll(panel, 340, out scroll);
            foreach (PendingDelivery delivery in world.deliveries)
                ui.Label(list, T("warehouse.wait", ItemName(delivery.crate.item), delivery.crate.count, Currency(delivery.paid)));
            for (int item = 0; item < Catalog.Count; item++)
            {
                if (!Catalog.Get(item).Supplier) continue;
                int selection = item;
                RectTransform row = ui.Row(list, 37);
                row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
                var image = ui.Rect(row, "Product");
                var side = image.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                side.minWidth = side.preferredWidth = 36;
                ui.SetIcon(ui.ItemIcon(image, Vector2.zero, Vector2.zero), item);
                var label = ui.Label(row, ItemName(item) + " ×" + GameWorld.OrderQuantity(world, item));
                label.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1;
                var order = ui.Button(row, T("supplier.order", Currency(GameWorld.OrderCost(world, item))),
                    () => command(ActionKind.Order, selection, 0));
                order.GetComponent<UnityEngine.UI.LayoutElement>().minWidth = 240;
            }
        }

        private void CraftPanel(StationSession brew)
        {
            finish = null;
            progress = ui.Label(panel, "", 52);
            if (brew.step == CraftStep.Stir)
            {
                finish = Button(panel, "craft.finish", () => command(ActionKind.FinishCraft, brew.id, 0));
            }
            Act(panel, "craft.cancel", ActionKind.CancelCraft, brew.id);
        }
    }
}
