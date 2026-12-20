using System;
using System.IO;
using UnityEngine;

namespace DungeonsNShops
{
    // Persist the table once per disk save. Network peers agree on the same table at handshake.
    public sealed partial class WorldState
    {
        public string[] itemIds;

        internal string SerializeForDisk()
        {
            itemIds = new string[Catalog.Count];
            for (int i = 0; i < itemIds.Length; i++) itemIds[i] = Catalog.Id(i);
            try { return JsonUtility.ToJson(this); }
            finally { itemIds = null; }
        }

        internal void ResolveItems()
        {
            if (itemIds == null || itemIds.Length == 0) return;
            if (market.Length != itemIds.Length) throw new IOException("Incomplete item index.");
            var map = new int[itemIds.Length];
            var prices = new int[Catalog.Count];
            for (int i = 0; i < prices.Length; i++) prices[i] = Catalog.Get(i).BaseValue;
            for (int i = 0; i < itemIds.Length; i++)
            {
                if (!Catalog.TryFind(itemIds[i], out int code)) map[i] = -1;
                else
                {
                    map[i] = code;
                    prices[code] = market[i];
                }
            }

            int Code(int old)
            {
                if (old < 0 || old >= map.Length) throw new IOException("Invalid item code " + old);
                if (map[old] < 0) throw new MissingItemException(itemIds[old]);
                return map[old];
            }

            void Box(Crate box)
            {
                if (box != null) box.item = box.count > 0 ? Code(box.item) : 0;
            }

            foreach (var p in players)
            {
                foreach (var stack in p.inventory) stack.item = Code(stack.item);
                Box(p.carriedCrate);
            }
            foreach (var piece in furniture)
                foreach (var stack in piece.contents) stack.item = Code(stack.item);
            foreach (var box in warehouse) Box(box);
            foreach (var box in dropped) Box(box);
            foreach (var delivery in deliveries) Box(delivery.crate);
            foreach (var line in shelf.stock) line.item = Code(line.item);
            if (customer?.id > 0)
            {
                foreach (var line in customer.cart) line.item = Code(line.item);
                foreach (var note in customer.notes) note.item = Code(note.item);
                if (customer.pickingKey >= map.Length) customer.pickingKey += Catalog.Count - map.Length;
                else if (customer.pickingKey >= 0) customer.pickingKey = Code(customer.pickingKey);
            }
            if (raid?.bonusLoot != null)
                foreach (var id in raid.bonusLoot)
                    if (!Catalog.TryFind(id, out _)) throw new MissingItemException(id);
            market = prices;
            itemIds = null;
        }
    }

    internal sealed class MissingItemException : IOException
    {
        public MissingItemException(string id) : base("Restore missing catalog item: " + id) { }
    }
}
