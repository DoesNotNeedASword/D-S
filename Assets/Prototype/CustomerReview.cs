#if UNITY_EDITOR
using System.IO;
using UnityEngine;

namespace DungeonsNShops
{
    // One simulation tick per editor frame so skinned characters actually advance.
    internal static class CustomerReview
    {
        private const float Step = 1f / 30;
        private const string Folder = "Logs/Customers";
        private static GameWorld world;
        private static int tick, shot, stack, paidFrame;
        private static Vector3 eye, focus;
        private static Texture2D still;

        private static void Begin(WorldState state, PlayerState player, Camera camera)
        {
            Directory.CreateDirectory(Folder + "/movie");
            player.zone = Zone.Shop;
            player.position = new Vector3(-3, 0, .35f);
            state.phase = DayPhase.Trading;
            state.demand = new MarketDay
            {
                news = MarketEvent.Dragon, effects = new[] { 88, 110, 105, 185, 90, 100, 100, 100 }
            };
            foreach (Item item in new[] { Item.Herb, Item.Brew, Item.Ore, Item.Tonic, Item.Focus, Item.Helm, Item.Ember, Item.Boots })
            {
                state.market[(int)item] = Catalog.Get((int)item).BaseValue;
                state.shelf.stock.Add(new ShelfStock
                {
                    item = (int)item, count = 1, batch = item == Item.Brew ? state.nextId++ : 0,
                    formula = item == Item.Brew ? new PotionEffects { fireResist = 30 } : default
                });
            }
            world = new GameWorld(new Balance(), state);
            world.Connect(player.id, true);
            var buyer = state.customer = new CustomerFactory().Create(state.nextId++);
            buyer.archetype = (int)BuyerClass.Warrior;
            tick = shot = stack = paidFrame = 0;
            var target = camera.targetTexture;
            still = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        }

        public static bool Capture(Blockout view, WorldState state, PlayerState player, Camera camera)
        {
            if (world?.State != state)
            {
                Begin(state, player, camera);
                view.Render(state, player, Vector2.zero, Step, false);
                foreach (var label in Object.FindObjectsByType<TextMesh>()) label.GetComponent<Renderer>().enabled = false;
                camera.transform.SetPositionAndRotation(CustomerRoute.Entrance + new Vector3(-2.1f, 2, -2.7f),
                    Quaternion.LookRotation(new Vector3(2.1f, -.84f, 2.7f)));
                camera.Render();
                return false;
            }
            if (tick > 600) throw new InvalidDataException("Customer did not complete the review route");
            var buyer = state.customer;
            world.Tick(Step);
            view.Render(state, player, Vector2.zero, Step, false);
            if (shot == 0 && buyer.phase == CustomerPhase.Choosing && buyer.pickingKey >= 0 && buyer.remaining < .16f)
            {
                Shot(camera, "Browse", new Vector3(-2.7f, 1.63f, .47f), new Vector3(-3.1f, 1.16f, 2.4f));
                shot++;
            }
            if (shot == 1 && buyer.cart.Count == 1 && buyer.remaining < .20f)
            {
                Shot(camera, "Picked", new Vector3(-3.76f, 1.72f, .60f), new Vector3(-3.01f, 1.23f, 2.5f));
                shot++;
            }
            if (shot == 2 && buyer.phase == CustomerPhase.Carrying && buyer.position.z > 4.52f)
            {
                Shot(camera, "Carrying", new Vector3(-1.04f, 1.70f, 7.01f), buyer.position + Vector3.up * 1.10f);
                CheckHands();
                shot++;
            }
            if (shot == 3 && buyer.phase == CustomerPhase.Checkout && buyer.remaining < 54.3f)
            {
                Shot(camera, "Checkout", new Vector3(-.46f, 1.71f, 3.42f), new Vector3(.1f, 1.15f, 5.44f));
                CheckHands();
                shot++;
            }
            Track(camera, buyer.position);
            if (buyer.phase == CustomerPhase.Checkout && buyer.remaining < 53.25f && tick % 11 == 0)
            {
                Vector3 coin = ShopTargets.CoinPosition(stack);
                player.position = new Vector3(coin.x, 0, coin.z - .7f);
                Vector3 aim = Quaternion.LookRotation(coin - player.position - Vector3.up * player.EyeHeight).eulerAngles;
                world.ReceiveMove(player.id, new MoveInput { pitch = aim.x, yaw = aim.y });
                world.Execute(player.id, new GameAction { kind = ActionKind.Sell, value = buyer.id, extra = stack,
                    operation = player.lastOperation + 1 });
                stack++;
                if (buyer.phase == CustomerPhase.Leaving) paidFrame = tick;
            }
            tick++;
            if (paidFrame == 0 || tick < paidFrame + 12) return false;
            if (shot != 4) throw new InvalidDataException("Missing customer review capture");
            File.WriteAllText(Folder + "/length.txt", tick.ToString());
            Object.Destroy(still);
            world.Dispose();
            world = null;
            return true;
        }

        private static void CheckHands()
        {
            var tray = GameObject.Find("Shopping tray").transform;
            foreach (Transform bone in tray.parent.GetComponentsInChildren<Transform>())
            {
                if (bone.name != "Hand.R" && bone.name != "Hand.L") continue;
                var local = tray.InverseTransformPoint(bone.position);
                Debug.Log($"SHOP CONTACT {bone.name} {local}");
                if (Mathf.Abs(local.y) > .20f || Mathf.Abs(local.z) > .21f)
                    throw new InvalidDataException("No hand contact with shopping tray");
            }
        }

        private static void Track(Camera camera, Vector3 feet)
        {
            float t = tick * Step;
            float Ease(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
            Vector3 desired = feet + new Vector3(-2.1f, 2.0f, -2.7f);
            var front = new Vector3(-2.48f - .81f * Ease(6f, 9f), 1.65f, .34f);
            desired = Vector3.Lerp(desired, front, Ease(2.4f, 5.6f));
            // Follow the outer aisle without crossing the shopper or the warehouse racks.
            float angle = (145 * Ease(8.45f, 11.12f) - 127 * Ease(11.2f, 14.1f)) * Mathf.Deg2Rad;
            var orbit = feet + new Vector3(-2.5f * Mathf.Sin(angle), 1.79f, -2.5f * Mathf.Cos(angle));
            orbit.x = Mathf.Max(-5.1f, orbit.x);
            desired = Vector3.Lerp(desired, orbit, Ease(8.45f, 9.5f));
            desired = Vector3.Lerp(desired, new Vector3(-.46f, 1.71f, 3.42f), Ease(12.4f, 14.35f));
            Vector3 look = Vector3.Lerp(feet + Vector3.up * 1.16f, new Vector3(.1f, 1.13f, 5.45f), Ease(12.25f, 14f));
            eye = tick == 0 ? desired : Vector3.Lerp(eye, desired, .19f);
            focus = tick == 0 ? look : Vector3.Lerp(focus, look, .24f);
            Shot(camera, $"movie/img{tick:D4}", eye, focus);
        }

        private static void Shot(Camera camera, string name, Vector3 origin, Vector3 look)
        {
            camera.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(look - origin));
            var previous = RenderTexture.active;
            var target = camera.targetTexture;
            try
            {
                camera.Render();
                RenderTexture.active = target;
                still.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes($"{Folder}/{name}.jpg", still.EncodeToJPG(95));
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
#endif
