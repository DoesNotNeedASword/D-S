using UnityEngine;
using UnityEngine.UI;

namespace DungeonsNShops
{
    internal sealed partial class PrototypeUi
    {
        private RectTransform goodsCard, drawMeter, drawFill;
        private Text goodsName, goodsDetail, drawLabel;
        private RawImage goodsIcon;

        private void BuildHandHud()
        {
            goodsCard = HudBox("Box contents", Vector2.up, new Vector2(22,-318), new Vector2(360,-194));
            goodsIcon = ui.ItemIcon(goodsCard, new Vector2(10,40), new Vector2(-269,-12));
            goodsName = ui.Text(goodsCard, "", 17);
            goodsName.color = new Color(1,.83f,.47f);
            UiFactory.Anchor(goodsName.rectTransform, Vector2.zero, Vector2.one, new Vector2(74,66), new Vector2(-10,-8));
            goodsDetail = ui.Text(goodsCard, "", 15);
            UiFactory.Anchor(goodsDetail.rectTransform, Vector2.zero, Vector2.one, new Vector2(74,5), new Vector2(-8,-48));
            goodsDetail.resizeTextForBestFit = true;
            goodsDetail.resizeTextMinSize = 12;
            goodsDetail.resizeTextMaxSize = 15;
            goodsCard.gameObject.SetActive(false);
            drawMeter = HudBox("Draw strength", new Vector2(.5f,.5f), new Vector2(-121,-68), new Vector2(121,-24));
            drawMeter.GetComponent<Image>().color = new Color(.085f, .06f, .04f, .8f);
            var track = ui.Box(drawMeter, "Track", new Color(.32f, .23f, .16f));
            UiFactory.Anchor(track, Vector2.zero, Vector2.right, new Vector2(10,7), new Vector2(-10,14));
            drawFill = ui.Box(track, "Power", new Color(.94f, .69f, .23f));
            drawFill.GetComponent<Image>().raycastTarget = false;
            drawLabel = HudText(drawMeter, "", new Vector2(-120,-7), new Vector2(120,21), 16, new Vector2(.5f,.5f));
            drawMeter.gameObject.SetActive(false);
        }

        private void DrawHands(WorldState world, PlayerState player, ShopTarget target, InputSettings keys)
        {
            bool playing = mode == ScreenMode.Play;
            drawMeter.gameObject.SetActive(playing && player.drawing);
            if (drawMeter.gameObject.activeSelf)
            {
                UiFactory.Anchor(drawFill, Vector2.zero, new Vector2(player.draw, 1), Vector2.zero, Vector2.zero);
                drawLabel.text = T("bow.draw", Mathf.RoundToInt(player.draw * 100), Archery.Power(player.draw));
            }
            if (playing && player.Main == (int)Item.Bow)
                hands.text += "    ·    " + T("bow.ammo", player.Count((int)Item.Arrow));
            else if (playing && Catalog.CanUse(player.Main))
            {
                if (player.Main == (int)Item.Brew) hands.text += "    ·    " + Effects(player.Held.formula);
                hands.text += "    ·    " + T("hand.use");
            }

            Crate box = player.HoldingCrate ? player.carriedCrate :
                target.Kind != ShopTargetKind.Crate ? null :
                (target.Site == Site.Warehouse ? world.warehouse : world.dropped).Find(c => c.id == target.Id);
            goodsCard.gameObject.SetActive(playing && box != null);
            if (!goodsCard.gameObject.activeSelf) return;
            ui.SetIcon(goodsIcon, box.count > 0 ? box.item : -1);
            goodsName.text = box.count > 0 ? T("box.goods", ItemName(box.item), box.count, box.Capacity) : T("box.empty");
            string detail = box.count == 0 ? T("box.available") :
                PotionEffects.IsBottle(box.item) ? Effects(PotionEffects.Bottle(box.item, box.formula)) :
                !box.coating.Empty ? T("item.coated", Effects(box.coating)) : T("box.same");
            if (box.Mixed && (player.HoldingCrate || target.Site == Site.Warehouse))
                detail += "\n" + T("box.cycle", box.FrontCount, 1 + box.other.Count, keys.Display(Bind.Batch));
            goodsDetail.text = detail;
        }

        private string DepositHint(PlayerState player, ShopTarget focus, InputSettings keys)
        {
            if (player.Held == null || focus.Site is not (Site.Warehouse or Site.Shelf)) return "";
            string key = focus.Site == Site.Shelf ? "hand.sale" :
                focus.Kind == ShopTargetKind.Crate ? "hand.box" : "hand.rack";
            return T(key, keys.Display(Bind.Crate), ItemName(player.Main));
        }
    }
}
