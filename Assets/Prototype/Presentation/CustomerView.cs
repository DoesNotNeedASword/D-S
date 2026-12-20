using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class Blockout
    {
        private Transform customerTray, shopperChest, shopperRight, shopperLeft;
        private int visitorId, goodsCount;
        private readonly Transform[] shopperGoods = new Transform[3];

        private void RenderShopper(WorldState state, float dt)
        {
            var visitor = state.customer;
            RenderPayments(state, visitor);
            customer.SetActive(visitor?.id > 0);
            if (!customer.activeSelf) return;
            var motion = rigged[customer];
            bool fresh = visitor.id != visitorId || !customerTray;
            visitorId = visitor.id;
            if (lastArchetype != visitor.archetype)
            {
                motion.Wardrobe.UsePreset(visitor.Profession switch
                {
                    BuyerClass.Mage => "Field", BuyerClass.Rogue => "Courier", _ => "Market"
                });
                lastArchetype = visitor.archetype;
            }
            Vector3 feet = visitor.budget > 0 ? visitor.position : visitor.phase == CustomerPhase.Checkout
                ? CustomerRoute.Checkout : new Vector3(-2.5f, 0, 3.35f);
            var facing = Quaternion.Euler(0, visitor.budget > 0 ? visitor.yaw : 180, 0);
            var root = customer.transform;
            root.position = fresh || !customer.activeInHierarchy || (root.position - feet - Vector3.up).sqrMagnitude > 4
                ? feet + Vector3.up : Vector3.Lerp(root.position, feet + Vector3.up, 1 - Mathf.Exp(-20 * dt));
            root.rotation = fresh ? facing : Quaternion.RotateTowards(root.rotation, facing, dt * 420);
            motion.Sample(root.position, false, 0, 0, dt);

            if (!customerTray)
            {
                foreach (var bone in motion.GetComponentsInChildren<Transform>(true))
                {
                    if (bone.name == "Chest") shopperChest = bone;
                    if (bone.name == "Hand.R") shopperRight = bone;
                    if (bone.name == "Hand.L") shopperLeft = bone;
                }
                customerTray = Group("Shopping tray", root);
                models.Prop(customerTray, "Tray").localScale = new Vector3(.5f, .55f, .38f);
            }
            int count = Mathf.Min(shopperGoods.Length, visitor.cart.Count);
            if (fresh || goodsCount != count)
            {
                goodsCount = count;
                for (int i = 0; i < shopperGoods.Length; i++)
                {
                    if (shopperGoods[i])
                    {
                        shopperGoods[i].gameObject.SetActive(false);
                        Object.Destroy(shopperGoods[i].gameObject);
                    }
                    if (i >= count) continue;
                    var item = (Item)visitor.cart[i].item;
                    shopperGoods[i] = TrayItem(item, i, count);
                }
            }
            customerTray.gameObject.SetActive(count > 0);
            float reach = visitor.phase == CustomerPhase.Choosing && visitor.pickingKey >= 0
                ? Mathf.SmoothStep(0, 1, 1 - visitor.remaining / CustomerRoute.PickSeconds) : 0;
            if (count > 0)
            {
                Vector3 hold = shopperChest.position + root.forward * .42f - root.up * .075f - root.right * (.08f * reach);
                customerTray.SetPositionAndRotation(hold, root.rotation);
                PartnerOutfit.Bend(shopperRight, hold + root.right * .315f + root.up * .02f, root.right - root.up);
                PartnerOutfit.Bend(shopperLeft, hold - root.right * .315f + root.up * .02f, -root.right - root.up);
                shopperRight.rotation = Quaternion.AngleAxis(-58f * (1 - reach), root.forward) * shopperRight.rotation;
                shopperLeft.rotation = Quaternion.AngleAxis(58f, root.forward) * shopperLeft.rotation;
            }
            if (reach > 0)
            {
                // Animate the reach, but only the authoritative stock change puts an item on the tray.
                Vector3 destination = root.position + root.forward * .78f + root.up * .23f + root.right * .12f;
                PartnerOutfit.Bend(shopperRight, Vector3.Lerp(shopperRight.position, destination, reach), root.right - root.up);
            }
        }

        private Transform TrayItem(Item item, int index, int count)
        {
            Transform goods = Group("Purchased " + item, customerTray);
            models.ItemModel(goods, item);
            if (Catalog.Get((int)item).Damage > 0) goods.GetChild(0).localRotation = Quaternion.identity;
            var mesh = goods.GetComponentInChildren<MeshFilter>(true);
            Bounds box = mesh.sharedMesh.bounds;
            var transform = customerTray.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            Bounds local = new(transform.MultiplyPoint3x4(box.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
                local.Encapsulate(transform.MultiplyPoint3x4(new Vector3(
                    (corner & 1) == 0 ? box.min.x : box.max.x,
                    (corner & 2) == 0 ? box.min.y : box.max.y,
                    (corner & 4) == 0 ? box.min.z : box.max.z)));
            float width = .51f / count;
            float scale = Mathf.Min((width - .02f) / local.size.x, .27f / local.size.y, .24f / local.size.z);
            goods.localScale = Vector3.one * scale;
            goods.localPosition = new Vector3((index - (count - 1) * .5f) * width, .04f, 0)
                - new Vector3(local.center.x, local.min.y, local.center.z) * scale;
            return goods;
        }
    }
}
