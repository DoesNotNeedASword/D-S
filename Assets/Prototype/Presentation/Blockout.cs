using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonsNShops
{
    internal sealed partial class Blockout
    {
        private static readonly Color Stone = new(0.19f, 0.23f, 0.29f);
        private static readonly Color Wood = new(0.36f, 0.24f, 0.17f);
        private static readonly Color Gold = new(0.93f, 0.65f, 0.25f);
        private static readonly Color Teal = new(0.22f, 0.73f, 0.66f);
        private static readonly Color Blue = new(0.34f, 0.55f, 0.94f);
        private static readonly Color Threat = new(0.86f, 0.24f, 0.23f);
        private readonly Camera camera;
        private readonly Transform shop, raid, craft;
        private readonly GameObject customer, remote, heldCrate;
        private readonly Dictionary<int, (Renderer board, TextMesh caption)> signs = new();
        private readonly Dictionary<int, GameObject> decorations = new();
        private Localization language;
        private readonly PartnerOutfit equipment;
        private int lastArchetype = -1;
        private readonly GameObject[] traps = new GameObject[12];
        private readonly List<GameObject> brews = new(), stock = new(), crates = new(), payments = new();
        private readonly Dictionary<int, GameObject> looseCrates = new();
        private readonly List<int> removedCrates = new();
        private readonly Dictionary<Site, TextMesh> labels = new();
        private readonly MaterialPropertyBlock colorBlock = new();
        private readonly MedievalModels models = new();
        private readonly WorkbenchView workbench;
        private readonly Dictionary<GameObject, int> displayedItems = new();
        private readonly Dictionary<GameObject, GameObject> itemModels = new();
        private readonly Dictionary<GameObject, CharacterMotion> rigged = new();
        private readonly List<GameObject> serviceActors = new();
        private readonly Transform rightHand, leftHand;
        private readonly Dictionary<Item, GameObject> handWeapons = new();
        private GameObject heldWeapon;
        private Transform readyArrow;
        private CharacterMotion.Bowstring bowstring;
        private float shieldRaise;
        private Vector3 cameraPosition;
        private bool teleport = true;
        private Zone lastZone;
        private DayPhase displayedPhase = (DayPhase)(-1);

        public Blockout(Transform root, Camera camera)
        {
            this.camera = camera;
            shop = Group("Shop", root);
            raid = Group("Dungeon", root);
            craft = Group("Local alchemy", root);
            BuildShop();
            BuildRaid();
            heldCrate = Box(camera.transform, "Crate in hand", Vector3.zero, new Vector3(0.47f, 0.36f, 0.44f), Wood);
            heldCrate.transform.localPosition = new Vector3(0.35f, -0.32f, 0.64f);
            heldCrate.transform.localRotation = Quaternion.Euler(12, -12, 0);
            heldCrate.GetComponent<Collider>().enabled = false;
            models.Crate(heldCrate.transform);
            rightHand = Group("First person weapon arm", camera.transform);
            leftHand = Group("First person shield arm", camera.transform);
            models.Part(rightHand, "Glove palm", new Vector3(0, -.047f, -.014f),
                new Vector3(.159f, .115f, .16f), MedievalModels.Oak, PrimitiveType.Sphere);
            for (int i = 0; i < 4; i++)
            {
                var finger = models.Part(rightHand, "Glove grip", new Vector3((1.5f - i) * .034f, .003f, -.038f),
                    new Vector3(.034f, .062f, .048f), MedievalModels.Wood, PrimitiveType.Capsule);
                finger.transform.localRotation = Quaternion.Euler(-24, 0, 0);
            }
            models.Part(rightHand, "Thumb", new Vector3(.044f, .002f, -.067f),
                new Vector3(.055f, .056f, .05f), MedievalModels.Oak, PrimitiveType.Capsule, -36);
            Transform shield = Group("Equipped shield", leftHand);
            shield.localScale = Vector3.one * 0.53f;
            shield.localRotation = Quaternion.Euler(-90, 180, 0);
            models.ItemModel(shield, Item.Shield);

            customer = Actor(shop, "Customer", Gold);
            remote = Actor(root, "Partner", Blue);
            equipment = new PartnerOutfit(rigged[remote], models);
            for (int i = 0; i < traps.Length; i++)
            {
                traps[i] = Box(raid, "Trap", Vector3.zero, new Vector3(1.1f, 0.12f, 1.1f), Teal);
                DisplayItem(traps[i], (int)Item.Trap);
                var trapArt = itemModels[traps[i]].transform;
                trapArt.localScale = new Vector3(1, 5.9f, 1);
                trapArt.localPosition = Vector3.up * .42f;
            }

            workbench = new WorkbenchView(craft, camera, models);
            Hide();
        }

        public void Relabel(Localization language)
        {
            this.language = language;
            displayedPhase = (DayPhase)(-1);
            foreach (KeyValuePair<Site, TextMesh> entry in labels)
                entry.Value.text = language.Text("site." + entry.Key);
        }

        public void Hide()
        {
            shop.gameObject.SetActive(false);
            raid.gameObject.SetActive(false);
            craft.gameObject.SetActive(false);
            remote.SetActive(false);
            heldCrate.SetActive(false);
            rightHand.gameObject.SetActive(false);
            leftHand.gameObject.SetActive(false);
            workbench.Hide();
            teleport = true;
        }

        public void Render(WorldState state, PlayerState player, Vector2 aim, float delta, bool showHands)
        {
            var session = state.CraftFor(player.id);
            bool making = session != null;
            bool inRaid = player.zone == Zone.Raid;
            shop.gameObject.SetActive(!making && !inRaid);
            raid.gameObject.SetActive(!making && inRaid);
            craft.gameObject.SetActive(making);
            heldCrate.SetActive(showHands && !making && player.HoldingCrate);
            if (making)
            {
                workbench.Show(session);
                teleport = true;
            }
            else
            {
                workbench.Hide();
                float fallen = CharacterMotion.Fall(player.combat);
                Vector3 target = player.position + Vector3.up * Mathf.Lerp(player.EyeHeight, .39f, fallen);
                cameraPosition = teleport || lastZone != player.zone || (target - cameraPosition).sqrMagnitude > 16
                    ? target : Vector3.Lerp(cameraPosition, target, 1 - Mathf.Exp(-22 * delta));
                camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.Euler(aim.y - fallen * 12, aim.x, fallen * 34));
                lastZone = player.zone;
                teleport = false;
            }

            PlayerState partner = state.players.Find(p => p.online && p.id != player.id && p.zone == player.zone);
            remote.SetActive(!making && partner != null);
            if (remote.activeSelf)
            {
                remote.transform.position = partner.position + Vector3.up;
                remote.transform.rotation = Quaternion.Euler(0, partner.yaw, 0);
                rigged[remote].Sample(partner.position, false, 0, 0, delta);
                equipment.Apply(partner, delta);
                rigged[remote].Pose(partner.combat, 0);
            }

            RenderHands(player, showHands && !making && player.movingFurniture == 0 && !player.combat.Disabled, delta);
            if (making) return;
            if (inRaid && state.raid?.id > 0) RenderRaid(state.raid, delta);
            if (!inRaid)
            {
                RenderFurniture(state, player, aim);
                RenderShop(state, delta);
            }
        }

        private void RenderHands(PlayerState player, bool visible, float delta)
        {
            rightHand.gameObject.SetActive(visible && !player.HoldingCrate);
            leftHand.gameObject.SetActive(visible && player.HasShield);
            if (!visible) return;

            var weapon = player.Weapon;
            GameObject next = null;
            var held = player.Held;
            if (player.selected >= 2 && held != null)
            {
                var item = (Item)held.item;
                if (!handWeapons.TryGetValue(item, out next))
                    handWeapons[item] = next = models.HeldGoods(rightHand, item).gameObject;
            }
            else if (weapon != null && Catalog.Get(weapon.item).Damage > 0)
            {
                var item = (Item)weapon.item;
                if (!handWeapons.TryGetValue(item, out next)) handWeapons[item] = next = HandSword(item);
            }
            if (next != heldWeapon)
            {
                if (heldWeapon) heldWeapon.SetActive(false);
                heldWeapon = next;
                if (heldWeapon) heldWeapon.SetActive(true);
            }
            float swing = Mathf.Sin(Mathf.Clamp01(player.swing / 0.36f) * Mathf.PI);
            shieldRaise = Mathf.MoveTowards(shieldRaise, player.guarding ? 1 : 0, delta * 9);
            rightHand.localPosition = new Vector3(0.38f - swing * 0.45f, -0.39f + swing * 0.21f, 0.77f + swing * 0.28f);
            rightHand.localRotation = Quaternion.Euler(14 - swing * 37, 18 - swing * 85, 73 - swing * 105);
            if (player.selected >= 2)
            {
                rightHand.localPosition = new Vector3(.32f, -.27f + .1f * swing, .66f + .15f * swing);
                rightHand.localRotation = Quaternion.Euler(4, -18, -7);
            }
            else if (weapon?.item == (int)Item.Bow)
            {
                float loading = Mathf.Clamp01(player.reload / Archery.ReloadSeconds);
                float draw = player.draw;
                rightHand.localPosition = new Vector3(.35f - draw * .07f, -.26f + draw * .09f - loading * .1f, .82f + draw * .04f - swing * .10f);
                rightHand.localRotation = Quaternion.Euler(0, -130, 68 + 17 * draw - loading * 22);
                readyArrow.gameObject.SetActive(loading < .55f && player.Count((int)Item.Arrow) > 0);
                readyArrow.position = rightHand.position + camera.transform.TransformDirection(
                    new Vector3(-.029f, .084f, .145f - draw * .26f + loading * .12f));
                readyArrow.rotation = camera.transform.rotation * Quaternion.Euler(86, -14, 0);
                bowstring.Follow(readyArrow);
            }
            leftHand.localPosition = Vector3.Lerp(new Vector3(-0.47f, -0.51f, 0.80f),
                new Vector3(-0.32f, -0.20f, 0.89f), shieldRaise);
            leftHand.localRotation = Quaternion.Euler(-13 + shieldRaise * 11, -28 + shieldRaise * 25, 15 - shieldRaise * 11);
        }

        private GameObject HandSword(Item item)
        {
            Transform model = Group(item.ToString(), rightHand);
            float scale = item == Item.Greatblade ? 1.12f : .79f;
            model.localPosition = Vector3.right * (MedievalModels.Grip(item) * scale);
            model.localScale = Vector3.one * scale;
            models.ItemModel(model, item);
            if (item == Item.Bow)
            {
                bowstring = new CharacterMotion.Bowstring(model);
                readyArrow = models.Prop(model, "Arrow");
                readyArrow.localScale = Vector3.one * .97f;
            }
            return model.gameObject;
        }

        public void CraftPointer(Action<ActionKind, int> submit) => workbench.Pointer(submit);

        public void ReleaseDrag() => workbench.ResetGesture();
        public void FixedTick() => workbench.FixedTick();
        public void Dispose()
        {
            ClearCombatArt();
            workbench.Dispose();
            models.Dispose();
            if (previewPaint != null) UnityEngine.Object.Destroy(previewPaint);
        }

        private void BuildShop()
        {
            Box(shop, "Shop floor", new Vector3(0, -0.18f, 0), new Vector3(20, 0.35f, 20), new Color(0.34f, 0.34f, 0.32f));
            Box(shop, "West wall", new Vector3(-10, 1.4f, 0), new Vector3(0.4f, 2.8f, 20), Stone);
            Box(shop, "East wall", new Vector3(10, 1.4f, 0), new Vector3(0.4f, 2.8f, 20), Stone);
            Box(shop, "Rear wall", new Vector3(0, 1.4f, -10), new Vector3(20, 2.8f, 0.4f), Stone);
            Box(shop, "North wall", new Vector3(0, 1.4f, 10), new Vector3(20, 2.8f, 0.4f), Stone);
            for (int plank = 0; plank < 33; plank++)
                models.Part(shop, "Floorboard", new Vector3(-9.7f + plank * 0.60f, 0, 0), new Vector3(0.59f, 0.02f, 20),
                    Color.Lerp(MedievalModels.Oak, MedievalModels.Wood, (plank * 17 % 13) / 15f));
            for (int beam = -8; beam <= 8; beam += 4)
            {
                models.Part(shop, "North timber", new Vector3(beam, 1.4f, 9.74f), new Vector3(0.20f, 2.8f, 0.24f), MedievalModels.Oak);
                models.Part(shop, "West timber", new Vector3(-9.74f, 1.4f, beam), new Vector3(0.24f, 2.8f, 0.20f), MedievalModels.Oak);
                models.Part(shop, "East timber", new Vector3(9.74f, 1.4f, beam), new Vector3(0.24f, 2.8f, 0.20f), MedievalModels.Oak);
            }
            models.Part(shop, "Crossbeam", new Vector3(0, 2.36f, 9.73f), new Vector3(20, 0.21f, 0.23f), MedievalModels.Oak);
            Vector3 gatePosition = Map.SitePosition(Site.Gate);
            for (int i = -3; i <= 3; i++)
                models.Part(shop, "Gate board", gatePosition + new Vector3(i * 0.22f, 1.04f, 0.35f),
                    new Vector3(0.21f, 2.08f - Mathf.Abs(i) * 0.11f, 0.12f), MedievalModels.Wood);

            AddSite(Site.Supplier, Blue, true);
            AddSite(Site.Carpenter, Gold, true);
            AddSite(Site.Bank, Blue, true);
            AddSite(Site.Gate, Threat);
        }

        private void AddSite(Site site, Color tint, bool npc = false)
        {
            Transform parent = site == Site.Exit ? raid : shop;
            Vector3 point = Map.SitePosition(site);
            models.Part(parent, site + " woven runner", point + Vector3.up * 0.024f, new Vector3(1.7f, 0.035f, 1.1f),
                Color.Lerp(tint, MedievalModels.Oak, 0.58f));
            if (npc)
            {
                GameObject service = Actor(parent, site.ToString(), tint, site == Site.Supplier ? -2 : site == Site.Carpenter ? -3 : -1);
                service.transform.SetPositionAndRotation(point + Vector3.up, Quaternion.Euler(0, 225, 0));
                serviceActors.Add(service);
            }
            TextMesh text = Label(parent, site + " label", point + Vector3.up * (site == Site.Gate ? 2.55f : 2.13f), 0.035f);
            if (site == Site.Exit) text.transform.rotation = Quaternion.Euler(0, 180, 0);
            labels.Add(site, text);
        }

        private static TextMesh Label(Transform parent, string name, Vector3 position, float size)
        {
            GameObject label = new(name);
            label.transform.SetParent(parent, false);
            label.transform.position = position;
            TextMesh text = label.AddComponent<TextMesh>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.fontSize = 38;
            text.characterSize = size;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.97f, 0.96f, 0.91f);
            return text;
        }

        private void RenderShop(WorldState state, float delta)
        {
            foreach (GameObject service in serviceActors)
                rigged[service].Sample(service.transform.position, false, 0, 0, delta);
            if (displayedPhase != state.phase)
            {
                displayedPhase = state.phase;
                foreach (var sign in signs.Values)
                {
                    if (!sign.board) continue;
                    Tint(sign.board, state.phase == DayPhase.Trading ? AccentGreen : Threat);
                    sign.caption.text = language.Text(state.phase == DayPhase.Trading ? "sign.open" : "sign.closed");
                }
            }

            Grow(stock, state.shelf.Used, shop, "Shelf item", Vector3.one, Gold);
            int units = 0;
            foreach (var shelf in state.furniture)
            {
                if (shelf.kind != Site.Shelf || state.Moving(shelf.id)) continue;
                int used = 0;
                foreach (ShelfStock line in state.shelf.stock)
                {
                    if (line.display != shelf.rack) continue;
                    int size = Catalog.Get(line.item).ShelfSize;
                    for (int i = 0; i < line.count; i++)
                    {
                        GameObject product = stock[units++];
                        product.SetActive(true);
                        Bounds bounds = ShopTargets.Product(used, size);
                        product.transform.SetPositionAndRotation(shelf.Point(bounds.center), Quaternion.identity);
                        product.transform.localScale = bounds.size;
                        DisplayItem(product, line.item, true);
                        product.transform.rotation = shelf.Rotation;
                        used += size;
                    }
                }
            }
            for (int i = units; i < stock.Count; i++) stock[i].SetActive(false);

            while (crates.Count < state.warehouse.Count)
            {
                GameObject box = Box(shop, "Crate", Vector3.zero, ShopTargets.CrateSize, Wood);
                models.Crate(box.transform);
                crates.Add(box);
            }
            int visible = 0;
            foreach (Crate crate in state.warehouse)
            {
                if (crate.rackSlot < 0) continue;
                var rack = state.Piece(Site.Warehouse, ShopTargets.RackOf(crate.rackSlot));
                if (rack == null || state.Moving(rack.id)) continue;
                GameObject box = crates[visible++];
                box.SetActive(true);
                box.transform.SetPositionAndRotation(ShopTargets.StoredPosition(rack, crate.rackSlot), rack.Rotation);
            }
            for (int i = visible; i < crates.Count; i++) crates[i].SetActive(false);

            foreach (var crate in state.dropped)
            {
                if (!looseCrates.TryGetValue(crate.id, out GameObject box))
                {
                    box = Box(shop, "Dropped crate " + crate.id, crate.position, ShopTargets.CrateSize, Wood);
                    box.GetComponent<Collider>().enabled = false;
                    models.Crate(box.transform);
                    looseCrates.Add(crate.id, box);
                }
                box.transform.SetPositionAndRotation(crate.position, Quaternion.Euler(crate.angles));
            }
            removedCrates.Clear();
            foreach (var entry in looseCrates)
                if (!state.dropped.Exists(c => c.id == entry.Key)) removedCrates.Add(entry.Key);
            foreach (int id in removedCrates)
            {
                UnityEngine.Object.Destroy(looseCrates[id]);
                looseCrates.Remove(id);
            }
            while (brews.Count < state.benchBottles.Count)
            {
                var bottle = Group("Finished potion", shop);
                bottle.localScale = Vector3.one * .27f;
                models.ItemModel(bottle, Item.Brew);
                brews.Add(bottle.gameObject);
            }
            int shown = 0;
            if (state.benchBottles.Count > 0)
                foreach (var bottle in BenchDrop.VisibleBottles(state))
                {
                    brews[shown].SetActive(true);
                    brews[shown++].transform.position = bottle.point;
                }
            for (int i = shown; i < brews.Count; i++) brews[i].SetActive(false);
            RenderShopper(state, delta);
        }

        private static readonly Color AccentGreen = new(0.13f, 0.49f, 0.37f);
        private void RenderPayments(WorldState state, Customer buyer)
        {
            int count = buyer?.phase == CustomerPhase.Checkout ? buyer.payment?.Length ?? 0 : 0;
            while (payments.Count < count)
            {
                GameObject stack = models.Prop(shop, "CoinStack").gameObject;
                stack.name = "Coin stack";
                stack.AddComponent<BoxCollider>().size = Vector3.one;
                payments.Add(stack);
            }
            for (int i = 0; i < payments.Count; i++)
            {
                GameObject stack = payments[i];
                bool active = i < count && (buyer.collected & (1 << i)) == 0;
                stack.SetActive(active);
                if (!active) continue;
                int denomination = Money.Denomination(buyer.payment[i]);
                float height = 0.045f + 0.011f * (buyer.payment[i] / denomination);
                stack.transform.position = state.Piece(Site.Register, buyer.checkout).Point(ShopTargets.CoinPosition(i)) + Vector3.down * (0.07f - height / 2);
                stack.transform.localScale = new Vector3(0.135f, height, 0.135f);
                Tint(stack.GetComponentInChildren<MeshRenderer>(), denomination == Money.Gold ? new Color(1, .78f, .28f) : denomination == Money.Silver
                    ? new Color(0.72f, 0.80f, 0.85f) : new Color(0.72f, 0.34f, 0.16f));
            }
        }

        private void Grow(List<GameObject> list, int count, Transform parent, string name, Vector3 size, Color tint)
        {
            while (list.Count < count)
                list.Add(Box(parent, name, Vector3.zero, size, tint));
        }

        private void Footprint(Transform parent, Rect box, float height, Color tint) =>
            Box(parent, "Obstacle", new Vector3(box.center.x, height / 2, box.center.y),
                new Vector3(box.width, height, box.height), tint);

        private static Transform Group(string name, Transform parent)
        {
            Transform group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private GameObject Actor(Transform parent, string name, Color tint, int creature = -1)
        {
            GameObject actor = Primitive(PrimitiveType.Capsule, parent, name, Vector3.zero, Vector3.one, tint);
            actor.GetComponent<Renderer>().enabled = false;
            if (creature < 0)
            {
                string outfit = creature == -2 ? "Courier" : creature == -3 || name == "Partner" ? "Field" : "Ranger";
                rigged[actor] = CharacterMotion.Spawn(actor.transform, "Human", outfit, 1, 1.24f);
                return actor;
            }
            if (creature is RaidSpecies.Hunter or RaidSpecies.Shaman or RaidSpecies.Archer)
            {
                rigged[actor] = CharacterMotion.Spawn(actor.transform, "Goblin", creature == 1 ? "Shaman" : "Hunter", 1.14f, 1.01f);
                if (creature == RaidSpecies.Archer) rigged[actor].EquipBow(models);
                return actor;
            }
            rigged[actor] = creature == 3
                ? CharacterMotion.Spawn(actor.transform, "Wolf", "Base", 1, .5454f)
                : CharacterMotion.Spawn(actor.transform, "Ember", "Base", 1, 2.05f);
            return actor;
        }

        private void DisplayItem(GameObject root, int item, bool onShelf = false)
        {
            if (displayedItems.TryGetValue(root, out int current) && current == item) return;
            if (itemModels.TryGetValue(root, out GameObject previous))
            {
                previous.SetActive(false);
                UnityEngine.Object.Destroy(previous);
            }
            root.GetComponent<Renderer>().enabled = false;
            Transform model = Group("Item model", root.transform);
            models.ItemModel(model, (Item)item);
            if (onShelf) FitProduct(model, (Item)item);
            itemModels[root] = model.gameObject;
            displayedItems[root] = item;
        }

        // The shelf uses rectangular interaction volumes. Fit the art uniformly inside
        // the footprint and rest it on the counter without stretching it to fill a cell.
        private static void FitProduct(Transform model, Item item)
        {
            var size = model.parent.localScale;
            model.localScale = new Vector3(1/size.x, 1/size.y, 1/size.z);
            Transform art = model.GetChild(0);
            if (Catalog.Get((int)item).Damage > 0)
                art.localRotation = Quaternion.Euler(-90,0,0) * art.localRotation;
            else if (item is Item.Shield or Item.Coat or Item.Helm or Item.Leggings or Item.Herb or Item.Boots or Item.Ore or Item.Ember)
                art.localRotation = Quaternion.Euler(0,180,0);
            var renderer = model.GetComponentInChildren<MeshRenderer>();
            Vector3 extent = renderer.bounds.size;
            float fit = Mathf.Min(size.x / extent.x, size.z / extent.z);
            fit = Mathf.Min(fit, .31f / extent.y);
            model.localScale *= fit;
            Bounds bounds = renderer.bounds;
            model.position += new Vector3(model.position.x - bounds.center.x, .95f - bounds.min.y, model.position.z - bounds.center.z);
        }

        private GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Color tint) =>
            Primitive(PrimitiveType.Cube, parent, name, position, size, tint);

        private GameObject Primitive(PrimitiveType type, Transform parent, string name, Vector3 position, Vector3 size, Color tint)
        {
            GameObject obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.SetPositionAndRotation(position, Quaternion.identity);
            obj.transform.localScale = size;
            Tint(obj.GetComponent<Renderer>(), tint);
            return obj;
        }

        private void Tint(Renderer renderer, Color color)
        {
            colorBlock.Clear();
            colorBlock.SetColor("_BaseColor", color);
            colorBlock.SetColor("_Color", color);
            renderer.SetPropertyBlock(colorBlock);
        }
    }
}
