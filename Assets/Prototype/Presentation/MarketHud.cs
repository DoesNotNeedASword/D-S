using System;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonsNShops
{
    internal sealed partial class PrototypeUi
    {
        private RectTransform marketHud;
        private Text newsTitle, newsSummary, buyerTitle, buyerStatus, thoughts;
        private int marketStamp;

        private void DrawMarket(WorldState world, bool visible)
        {
            if (!visible || world.demand?.effects?.Length != (int)Need.Gear)
            {
                if (marketHud) marketHud.gameObject.SetActive(false);
                return;
            }

            var day = world.demand;
            var buyer = world.customer?.id > 0 ? world.customer : null;
            int stamp = HashCode.Combine(world.day, day.news, buyer?.id, buyer?.phase, buyer?.collected,
                buyer?.notes?.Count, language.Russian, buyer?.price);
            if (marketHud && marketHud.gameObject.activeSelf && stamp == marketStamp) return;
            marketStamp = stamp;
            if (!marketHud)
            {
                marketHud = HudBox("Vitals", Vector2.one, new Vector2(-438,-105), new Vector2(-22,-18));
                marketHud.name = "Market news";
                Text Line(int offset, int height, int size)
                {
                    var text = ui.Text(marketHud, "", size, TextAnchor.UpperLeft);
                    var anchor = new Vector2(0, 1);
                    UiFactory.Anchor(text.rectTransform, anchor, anchor,
                        new Vector2(16, -offset-height), new Vector2(400, -offset));
                    return text;
                }
                newsTitle = Line(10, 26, 19);
                newsSummary = Line(35, 44, 15);
                buyerTitle = Line(87, 25, 18);
                buyerStatus = Line(111, 23, 15);
                thoughts = Line(138, 125, 15);
                newsTitle.color = new Color(1, .8f, .41f);
                buyerTitle.color = new Color(.58f, .9f, .72f);
            }
            marketHud.gameObject.SetActive(true);
            int high = 0, low = 0;
            for (int i = 1; i < day.effects.Length; i++)
            {
                if (day.effects[i] > day.effects[high]) high = i;
                if (day.effects[i] < day.effects[low]) low = i;
            }
            newsTitle.text = T("market.news." + day.news);
            newsSummary.text = T("market.newsDetail." + day.news) + "\n" +
                T("market.need.HighLow", T("market.need." + (Need)high), day.effects[high],
                    T("market.need." + (Need)low), day.effects[low]);
            buyerTitle.enabled = buyerStatus.enabled = thoughts.enabled = buyer != null;
            int count = Mathf.Min(3, buyer?.notes?.Count ?? 0);
            marketHud.offsetMin = new Vector2(-438, buyer == null ? -106 : -166 - 41 * count);
            if (buyer == null) return;
            buyerTitle.text = T("market.budget", T("market.class." + buyer.Profession), Currency(buyer.budget));
            int amount = buyer.price;
            if (buyer.phase == CustomerPhase.Checkout && buyer.payment != null)
                for (int i = 0; i < buyer.payment.Length; i++)
                    if ((buyer.collected & (1 << i)) != 0) amount -= buyer.payment[i];
            buyerStatus.text = buyer.phase == CustomerPhase.Leaving && amount == 0
                ? T("market.empty") : T("market.phase." + buyer.phase, Currency(amount));
            var lines = new System.Text.StringBuilder();
            for (int i = count - 1; i >= 0; i--)
            {
                var note = buyer.notes[buyer.notes.Count - count + i];
                if (i < count - 1) lines.AppendLine();
                lines.AppendLine(T("market.log", T("market.choice." + note.reason), ItemName(note.item), Currency(note.price)));
                lines.Append(T("market.weight", T("market.need." + note.need), note.classPercent, note.dayPercent));
            }
            thoughts.text = lines.ToString();
        }
    }
}
