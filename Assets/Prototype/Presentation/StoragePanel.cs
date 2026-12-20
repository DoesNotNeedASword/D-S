using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonsNShops
{
    internal sealed partial class PrototypeUi
    {
        public int StorageId { get; set; }

        public bool CanViewStorage(WorldState state, PlayerState player) =>
            site is not (Site.Chest or Site.Cabinet) ||
            (!state.Moving(StorageId) && state.furniture.Exists(f => f.id == StorageId && f.Storage && f.Near(player.position)));

        private void Carpenter(WorldState state, Action close)
        {
            ui.Label(panel, T("layout.sale", Currency(state.money)), 62);
            foreach (var offer in ShopLayout.Offers)
            {
                int price = ShopLayout.Price(offer);
                string label = T("site." + offer) + "    ·    " + Currency(price);
                if (offer == Site.Shelf) label += "    ·    " + T("layout.capacity", ShopShelf.Capacity);
                if (offer is Site.Chest or Site.Cabinet) label += "    ·    8 × 5";
                ui.Button(panel, label, () => { command(ActionKind.BuyFurniture, (int)offer, 0); close(); }, 55)
                    .interactable = state.money >= price;
            }
        }

        private void Storage(WorldState state, PlayerState player)
        {
            var piece = state.furniture.Find(f => f.id == StorageId);
            if (piece == null) return;
            tooltip.gameObject.SetActive(false);
            ClearGhost();
            ui.Label(panel, T("layout.storage"), 50, 18);
            var headers = ui.Row(panel, 36);
            foreach (string title in new[] { T("panel.inventory"), T("site." + piece.kind) })
            {
                var caption = ui.Label(headers, title).GetComponent<LayoutElement>();
                caption.minWidth = caption.preferredWidth = 44 * InventoryLayout.Columns;
            }
            var grids = ui.Row(panel, 235);
            Grid(player.inventory, 0);
            Grid(piece.contents, InventoryLayout.BackpackSize);

            void Grid(List<InventoryStack> items, int offset)
            {
                const int step = 44;
                var grid = ui.Rect(grids, "Storage grid");
                var width = grid.gameObject.AddComponent<LayoutElement>();
                width.minWidth = width.preferredWidth = step * InventoryLayout.Columns;
                int revision = piece.revision;
                for (int i = 0; i < InventoryLayout.BackpackSize; i++)
                {
                    var rect = ui.Box(grid, "Storage cell", UiFactory.Accent);
                    Position(rect, i, Vector2Int.one, step);
                    var cell = rect.gameObject.AddComponent<InventoryCell>();
                    var item = InventoryLayout.At(items, i);
                    cell.Index = i + offset;
                    cell.Item = item?.item ?? -1;
                    cell.Drag = MoveGhost;
                    cell.EndDrag = ClearGhost;
                    cell.Drop = (from, to) => command(ActionKind.TransferChest, piece.id, GameWorld.StorageCode(revision, from, to));
                    cell.Hover = (_, enter) =>
                    {
                        if (!enter || item == null) tooltip.gameObject.SetActive(false);
                        else ShowItemInfo(item.item, item.formula, item.count, item.coating,
                            UnityEngine.InputSystem.Mouse.current?.position.ReadValue() ?? Vector2.zero);
                    };
                }
                foreach (var stack in items)
                {
                    if (stack.cell < 0 || stack.cell >= InventoryLayout.BackpackSize) continue;
                    var tile = ui.Box(grid, "Stored item", new Color(.31f, .27f, .19f));
                    tile.GetComponent<Image>().raycastTarget = false;
                    Position(tile, stack.cell, InventoryLayout.Size(stack.item), step);
                    var icon = ui.ItemIcon(tile, Vector2.one * 3, Vector2.one * -3);
                    ui.SetIcon(icon, stack.item, inBackpack: true);
                    if (stack.count < 2) continue;
                    var label = ui.Text(tile, "×" + stack.count, 16, TextAnchor.LowerRight);
                    AddOutline(label);
                    UiFactory.Stretch(label.rectTransform, Vector2.zero, new Vector2(-2, 0));
                }
            }
        }
    }
}
