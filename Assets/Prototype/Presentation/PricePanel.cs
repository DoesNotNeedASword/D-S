using System;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonsNShops
{
    internal sealed partial class PrototypeUi
    {
        public int PriceKey { get; set; }
        private readonly InputField[] priceFields = new InputField[3];
        private readonly Button[] plus = new Button[3], minus = new Button[3];
        private static readonly int[] CoinValues = { Money.Gold, Money.Silver, Money.Copper };
        private static readonly string[] CoinKeys = { "money.goldName", "money.silverName", "money.copperName" };
        private static readonly Color[] CoinColors = { new(1,.80f,.36f), new(.84f,.91f,1), new(1,.64f,.43f) };
        private Text currentPrice, suggestion, supplyInfo;
        private Button savePrice;
        private int suggested, priceStamp;
        private bool editing;

        private ShelfStock PriceLine(WorldState world)
        {
            foreach (var line in world.shelf.stock)
                if (line.display == Display && line.Key == PriceKey && line.count > 0) return line;
            return null;
        }

        private void PricePanel(WorldState world, Action close)
        {
            var line = PriceLine(world);
            if (line == null) return;
            int key = line.Key;
            var header = ui.Rect(panel, "Product");
            UiFactory.Height(header.gameObject, 84);
            var portrait = ui.Box(header, "Inventory cell portrait", new Color(.22f, .16f, .10f));
            UiFactory.Anchor(portrait, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(84,0));
            ui.SetIcon(ui.ItemIcon(portrait, new Vector2(6,6), new Vector2(-6,-6)), line.item);
            var title = ui.Text(header, ItemName(line.item), 26);
            title.fontStyle = FontStyle.Bold;
            title.color = CoinColors[0];
            UiFactory.Anchor(title.rectTransform, Vector2.zero, Vector2.one, new Vector2(98,51), Vector2.zero);
            currentPrice = ui.Text(header, "", 17);
            UiFactory.Anchor(currentPrice.rectTransform, Vector2.zero, Vector2.one, new Vector2(98,26), new Vector2(0,-34));
            string detail = PotionEffects.IsBottle(line.item)
                ? Effects(PotionEffects.Bottle(line.item, line.formula))
                : T("item.dimensions", InventoryLayout.Size(line.item).x, InventoryLayout.Size(line.item).y,
                    Currency(Catalog.Get(line.item).BaseValue));
            var properties = ui.Text(header, detail, 15);
            properties.color = new Color(.87f, .78f, .63f);
            UiFactory.Anchor(properties.rectTransform, Vector2.zero, Vector2.one, new Vector2(98,0), new Vector2(0,-57));

            var advice = ui.Box(panel, "Market advice", new Color(.12f, .22f, .20f));
            UiFactory.Height(advice.gameObject, 60);
            suggestion = ui.Text(advice, "", 19);
            suggestion.color = new Color(.66f, .96f, .78f);
            suggestion.fontStyle = FontStyle.Bold;
            UiFactory.Anchor(suggestion.rectTransform, Vector2.zero, Vector2.one, new Vector2(12,28), new Vector2(-142,-3));
            supplyInfo = ui.Text(advice, "", 15);
            UiFactory.Anchor(supplyInfo.rectTransform, Vector2.zero, Vector2.one, new Vector2(12,3), new Vector2(-142,-29));
            var use = Button(advice, "price.fill", () => SetPrice(suggested));
            UiFactory.Anchor((RectTransform)use.transform, Vector2.right, Vector2.one, new Vector2(-138,9), new Vector2(-8,-9));
            use.targetGraphic.color = new Color(.23f,.43f,.34f);

            var controls = ui.Row(panel, 78);
            for (int i = 0; i < CoinValues.Length; i++)
            {
                int index = i;
                var group = ui.Rect(controls, CoinKeys[i]);
                group.gameObject.AddComponent<LayoutElement>().preferredWidth = 152;
                var name = ui.Text(group, T(CoinKeys[i]), 17, TextAnchor.MiddleCenter);
                name.color = CoinColors[i];
                UiFactory.Anchor(name.rectTransform, Vector2.up, Vector2.one, new Vector2(0,-28), Vector2.zero);
                minus[i] = ui.Button(group, "−", () => Nudge(index, -1));
                plus[i] = ui.Button(group, "+", () => Nudge(index, 1));
                UiFactory.Anchor((RectTransform)minus[i].transform, Vector2.zero, Vector2.zero, new Vector2(0,4), new Vector2(41,47));
                UiFactory.Anchor((RectTransform)plus[i].transform, Vector2.right, Vector2.right, new Vector2(-41,4), new Vector2(0,47));
                var field = priceFields[i] = ui.Field(group, "0", "0", true);
                field.characterLimit = 2;
                field.onValidateInput = (_, _, ch) => ch >= '0' && ch <= '9' ? ch : '\0';
                field.textComponent.alignment = TextAnchor.MiddleCenter;
                field.textComponent.fontSize = 22;
                field.textComponent.color = CoinColors[i];
                field.onValueChanged.AddListener(_ => UpdateDraft());
                field.onEndEdit.AddListener(text => { if (text.Length == 0) field.text = "0"; });
                UiFactory.Anchor((RectTransform)field.transform, Vector2.zero, Vector2.right, new Vector2(44,4), new Vector2(-44,47));
            }

            var actions = ui.Row(panel, 46);
            var market = ui.Button(actions, T("price.autoValue", Currency(world.market[line.item])),
                () => { command(ActionKind.Price, key, -Mathf.Max(1, line.manualPrice)); close(); }, 46);
            savePrice = ui.Button(actions, "", () =>
            {
                int amount = Draft();
                if (amount <= 0) return;
                command(ActionKind.Price, key, amount);
                close();
            }, 46);
            market.GetComponent<LayoutElement>().preferredWidth = savePrice.GetComponent<LayoutElement>().preferredWidth = 232;
            savePrice.targetGraphic.color = new Color(.21f,.42f,.32f);
            var footer = ui.Row(panel, 38);
            Button(footer, "price.retrieve", () => { command(ActionKind.Retrieve, key, 0); close(); });
            Button(footer, "panel.close", close);
            priceStamp = int.MinValue;
            SetPrice(GameWorld.ShelfPrice(world, line));
        }

        // Snapshots may change availability while the player types. Never replace their draft.
        private void RefreshPrice(WorldState world)
        {
            var line = PriceLine(world);
            if (line == null) return;
            var advice = new PriceAdvice(world, line);
            int stamp = HashCode.Combine(line.count, line.marketPrice, line.manualPrice, advice.Recommended,
                advice.Demand, advice.Lot);
            if (stamp == priceStamp) return;
            priceStamp = stamp;
            suggested = advice.Recommended;
            suggestion.text = T("price.suggest", Currency(suggested));
            supplyInfo.text = T(advice.Lot == 0 ? "price.brewSupply" : "price.supply", advice.Demand, advice.Lot);
            currentPrice.text = T("price.current", line.count, Currency(GameWorld.ShelfPrice(world, line)),
                T(line.marketPrice ? "price.auto" : "price.manual"));
        }

        private int Draft()
        {
            int value = 0;
            for (int i = 0; i < priceFields.Length; i++)
            {
                int.TryParse(priceFields[i].text, out int coins);
                value += Mathf.Clamp(coins, 0, 99) * CoinValues[i];
            }
            return value;
        }

        private void SetPrice(int value)
        {
            editing = true;
            for (int i = 0; i < priceFields.Length; i++)
                priceFields[i].text = (value / CoinValues[i] % 100).ToString();
            editing = false;
            UpdateDraft();
        }

        private void Nudge(int index, int sign) =>
            SetPrice(Mathf.Clamp(Draft() + sign * CoinValues[index], 0, Money.MaxPrice));

        private void UpdateDraft()
        {
            if (editing || !savePrice) return;
            int value = Draft();
            savePrice.interactable = value > 0;
            savePrice.GetComponentInChildren<Text>().text = value > 0 ? T("price.save", Currency(value)) : T("price.zero");
            for (int i = 0; i < priceFields.Length; i++)
            {
                plus[i].interactable = value + CoinValues[i] <= Money.MaxPrice;
                minus[i].interactable = value >= CoinValues[i];
            }
        }
    }
}
