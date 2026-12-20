#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace DungeonsNShops
{
    public static class PrototypeSmoke
    {
        private const string PlayCheck = "PrototypeSmoke.PlayCheck";
        private const string BatchCheck = "PrototypeSmoke.BatchCheck";
        private static GameSession runtime;
        private static TestInput simulatedInput;
        private static Localization reviewText;
        private static int stage;
        private static double deadline;
        private static double holdUntil, gestureAt;
        private static (Ray ray, bool pressed, bool held) pointer;

        private sealed class TestInput : IPlayerInput
        {
            public Bind? next;
            public Bind? held;
            public int slot = -1;
            public MoveInput aim = new();
            public bool Attack { get; set; }
            public bool AttackReleased { get; set; }
            public int Slot
            {
                get
                {
                    int pressed = slot;
                    slot = -1;
                    return pressed;
                }
            }
            public void Orient(float yaw, float pitch) { }
            public MoveInput Sample() => aim;
            public bool Held(Bind action) => held == action;
            public bool Pressed(Bind action)
            {
                if (next != action) return false;
                next = null;
                return true;
            }
        }

        [MenuItem("Tools/Prototype/Validate rules, TCP and Play Mode")]
        private static void ValidateInEditor()
        {
            Domain();
            Wire();
            Debug.Log("PROTOTYPE RULES AND TCP PASSED: trade, crafting, late entry, reconnect, dawn, save");
            EditorSceneManager.OpenScene("Assets/Scenes/Prototype.unity");
            SessionState.SetBool(PlayCheck, true);
            ResumePlayCheck();
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Tools/Prototype/Validate rules, TCP and Play Mode", true)]
        private static bool CanValidateInEditor() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [InitializeOnLoadMethod]
        private static void ResumePlayCheck()
        {
            if (!SessionState.GetBool(PlayCheck, false)) return;
            stage = 0;
            gestureAt = 0;
            deadline = EditorApplication.timeSinceStartup + 75;
            EditorApplication.update += CheckPlay;
        }

        private static void CheckPlay()
        {
            if (!EditorApplication.isPlaying) return;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new InvalidOperationException("Play Mode validation timed out at stage " + stage);

                PrototypeGame game = UnityEngine.Object.FindAnyObjectByType<PrototypeGame>();
                if (game == null) return;
                if (stage == 0)
                {
                    reviewText = new Localization();
                    Check(HasButton("menu.solo"), "rendered start screen");
                    runtime = GameSession.Host(new Balance(), TestSave());
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(PrototypeGame).GetField("session", flags).SetValue(game, runtime);
                    typeof(PrototypeGame).GetMethod("StartPlaying", flags).Invoke(game, null);
                    simulatedInput = new TestInput
                    {
                        next = Bind.Interact,
                        aim = Aim(runtime.LocalPlayer, ShopTargets.CratePosition(0), new Vector3(-7, 0, 1.15f))
                    };
                    game.SetGameplayInput(simulatedInput);
                    stage++;
                }
                else if (stage == 1 && runtime.LocalPlayer.HoldingCrate)
                {
                    simulatedInput.aim = AimStation(runtime.LocalPlayer, Site.Shelf);
                    simulatedInput.next = Bind.Interact;
                    stage++;
                }
                else if (stage == 2 && runtime.State.shelf.Used == 1)
                {
                    simulatedInput.next = simulatedInput.held = Bind.Interact;
                    holdUntil = EditorApplication.timeSinceStartup + 1;
                    stage++;
                }
                else if (stage == 3 && runtime.State.shelf.Used == 8)
                {
                    simulatedInput.held = null;
                    runtime.Command(ActionKind.DropCrate);
                    Check(runtime.State.dropped.Count == 1 && !runtime.LocalPlayer.HoldingCrate, "throw frees both hands");
                    InventoryLayout.Add(runtime.LocalPlayer, (int)Item.Herb, 2);
                    InventoryLayout.Add(runtime.LocalPlayer, (int)Item.Blade, 1);
                    InventoryLayout.Add(runtime.LocalPlayer, (int)Item.Coat, 1);
                    InventoryLayout.Add(runtime.LocalPlayer, (int)Item.Ore, 3);
                    InventoryLayout.Add(runtime.LocalPlayer, (int)Item.Brew, 1, formula: new PotionEffects { health = 3, armor = 12 });
                    simulatedInput.aim = AimStation(runtime.LocalPlayer, Site.Bench);
                    simulatedInput.next = Bind.Interact;
                    stage++;
                }
                else if (stage == 3 && EditorApplication.timeSinceStartup > holdUntil)
                    throw new InvalidOperationException("Holding interact did not stock the crate.");
                else if (stage == 4 && HasButton("bench.begin"))
                {
                    UnityEngine.UI.Button plus = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>()
                        .First(b => b.interactable && b.GetComponentInChildren<UnityEngine.UI.Text>()?.text == "+");
                    plus.onClick.Invoke();
                    Check(!FindButton("bench.begin").interactable, "one ingredient cannot start a brew");
                    plus.onClick.Invoke();
                    FindButton("bench.begin").onClick.Invoke();
                    stage++;
                }
                else if (stage >= 5 && stage <= 10 && runtime.State.CraftAt(0) != null)
                {
                    WorkbenchView bench = Workbench(game);
                    bench.PointerOverride ??= () =>
                    {
                        var current = pointer;
                        pointer.pressed = false;
                        return current;
                    };
                    // Editor updates may run several times between player frames.
                    if (pointer.pressed) return;
                    StationSession brew = runtime.State.CraftAt(0);
                    if (stage == 5 || stage == 7 || stage == 8)
                    {
                        int index = stage == 8 ? 1 : 0;
                        ReagentStage expected = stage == 5 ? ReagentStage.Mortar : ReagentStage.Pot;
                        if (brew.pieces[index].stage == expected)
                        {
                            stage++;
                            gestureAt = 0;
                            return;
                        }

                        GameObject piece = GameObject.Find("Reagent " + index);
                        GameObject destination = GameObject.Find(stage == 5 ? "Mortar zone" : "Cauldron zone");
                        if (piece == null || destination == null || piece.transform.position.x < 45) return;
                        Vector3 target = destination.transform.position + Vector3.up * 0.31f;
                        if (gestureAt == 0)
                        {
                            gestureAt = Time.timeAsDouble;
                            pointer = (CameraRay(piece.transform.position), true, true);
                            if (Application.isBatchMode && stage == 5) Capture("PrototypeReagents");
                            return;
                        }

                        pointer = (CameraRay(target), false, Time.timeAsDouble - gestureAt < 0.74);
                        if (!pointer.held && Time.timeAsDouble - gestureAt > 1.6)
                            throw new InvalidOperationException($"Reagent {index} missed {destination.name}: {piece.transform.position}, target {target}.");
                    }
                    else if (stage == 6)
                    {
                        if (brew.pieces[0].stage == ReagentStage.Ground)
                        {
                            stage++;
                            gestureAt = 0;
                            pointer.held = false;
                            return;
                        }

                        GameObject pestle = GameObject.Find("Grinding pestle");
                        if (pestle == null) return;
                        if (gestureAt == 0)
                        {
                            gestureAt = Time.timeAsDouble;
                            pointer = (CameraRay(pestle.transform.position + Vector3.up * .30f), true, true);
                            if (Application.isBatchMode) Capture("PrototypeWorkbench");
                            return;
                        }

                        Vector3 center = GameObject.Find("Mortar zone").transform.position;
                        float time = (float)(Time.timeAsDouble - gestureAt);
                        float angle = (time - 1) * 7;
                        if (time < 1) Check(brew.pieces[0].turns == 0, "vertical strokes must not grind");
                        Vector3 handle = center + Vector3.up * .36f;
                        Vector3 orbit = new(time < 1 ? 0 : Mathf.Cos(angle) * .24f, Mathf.Sin(angle) * .24f, 0);
                        pointer = (CameraRay(handle + orbit), false, true);
                    }
                    else if (stage == 9 && FindButton("craft.finish") != null && GameObject.Find("Stirring paddle") != null)
                    {
                        GameObject paddle = GameObject.Find("Stirring paddle");
                        if (gestureAt == 0)
                        {
                            gestureAt = Time.timeAsDouble;
                            if (Application.isBatchMode)
                                Capture("PrototypeCauldron");
                            pointer = (CameraRay(paddle.transform.position + Vector3.up * 0.31f), true, true);
                            return;
                        }
                        Vector3 center = GameObject.Find("Cauldron zone").transform.position + Vector3.up * 0.23f;
                        float angle = (float)(Time.timeAsDouble - gestureAt) * 6f;
                        Vector3 cursor = center + new Vector3(Mathf.Cos(angle) * 0.27f, Mathf.Sin(angle) * 0.23f, 0);
                        pointer = (CameraRay(cursor), false, true);
                        if (brew.stir >= 2.1f)
                        {
                            pointer.held = false;
                            stage++;
                        }
                    }
                    else if (stage == 10 && FindButton("craft.finish")?.interactable == true)
                    {
                        FindButton("craft.finish").onClick.Invoke();
                        Check(runtime.State.CraftAt(0) == null && runtime.State.craftQuality >= 80 &&
                            runtime.LocalPlayer.Count((int)Item.Brew) == 2 && runtime.State.benchBottles.Count == 0,
                            "finished potion from physically moved paddle");
                        simulatedInput.next = Bind.Inventory;
                        stage++;
                    }
                }
                else if (stage == 11 && HasButton("panel.close"))
                {
                    InventoryCell[] cells = UnityEngine.Object.FindObjectsByType<InventoryCell>();
                    Check(cells.Length == 48, "40 backpack, four unlocked belt and four armor cells");
                    if (Application.isBatchMode)
                        Capture("PrototypeInventory");
                    InventoryCell trap = cells.First(c => c.Index < InventoryLayout.BackpackSize && c.Item == (int)Item.Trap);
                    trap.OnPointerEnter(null);
                    simulatedInput.slot = 3;
                    stage++;
                }
                else if (stage == 12 && runtime.LocalPlayer.Quick(3)?.item == (int)Item.Trap)
                {
                    InventoryCell[] cells = UnityEngine.Object.FindObjectsByType<InventoryCell>();
                    InventoryCell shortcut = cells.First(c => c.Index == InventoryLayout.HotbarStart + 3);
                    if (shortcut.Item < 0) return;
                    InventoryCell destination = cells.First(c => c.Index == 30);
                    destination.OnDrop(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                    {
                        pointerDrag = shortcut.gameObject
                    });
                    Check(runtime.LocalPlayer.Quick(3) == null && InventoryLayout.At(runtime.LocalPlayer, 39)?.item == (int)Item.Trap,
                        "hover key assigns and drop back clears shortcut");
                    FindButton("panel.close").onClick.Invoke();
                    holdUntil = EditorApplication.timeSinceStartup + 4.7;
                    stage = 100;
                }
                else if (stage == 100 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    var chest = runtime.State.Piece(Site.Chest);
                    simulatedInput.aim = Aim(runtime.LocalPlayer, chest.Bounds.center, chest.position + Vector3.back * 2);
                    simulatedInput.next = Bind.Interact;
                    stage = 101;
                }
                else if (stage == 101 && HasButton("panel.close"))
                {
                    var cells = UnityEngine.Object.FindObjectsByType<InventoryCell>();
                    if (cells.Length != GameWorld.StorageCells) return;
                    cells.First(c => c.Index == 40).OnDrop(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                    {
                        pointerDrag = cells.First(c => c.Index == 39).gameObject
                    });
                    holdUntil = EditorApplication.timeSinceStartup + .5;
                    stage++;
                }
                else if (stage == 102 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    var chest = runtime.State.Piece(Site.Chest);
                    Check(chest.contents.Single().item == (int)Item.Trap, "drag to storage from second row of footprint");
                    if (Application.isBatchMode) Capture("Chest");
                    FindButton("panel.close").onClick.Invoke();
                    simulatedInput.held = Bind.Furniture;
                    holdUntil = EditorApplication.timeSinceStartup + .25;
                    stage++;
                }
                else if (stage == 103 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(runtime.LocalPlayer.movingFurniture == 0, "short hold does not lift");
                    if (Application.isBatchMode) Capture("HoldFurniture");
                    stage++;
                }
                else if (stage == 104 && runtime.LocalPlayer.movingFurniture != 0)
                {
                    simulatedInput.held = null;
                    var bench = runtime.State.Piece(Site.Bench);
                    simulatedInput.aim = Aim(runtime.LocalPlayer, bench.position, bench.position + Vector3.back * 2.5f);
                    holdUntil = EditorApplication.timeSinceStartup + .55;
                    stage++;
                }
                else if (stage == 105 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(GameObject.Find("Furniture preview").GetComponentInChildren<MeshRenderer>().sharedMaterial.GetColor("_Tint").r > .9f,
                        "red preview over bench");
                    if (Application.isBatchMode) Capture("PlacementBlocked");
                    simulatedInput.next = Bind.Crate;
                    simulatedInput.aim = Aim(runtime.LocalPlayer, new Vector3(-2.5f, 0, -2), new Vector3(-2.5f, 0, -4.5f));
                    holdUntil = EditorApplication.timeSinceStartup + .55;
                    stage++;
                }
                else if (stage == 106 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(GameObject.Find("Furniture preview").GetComponentInChildren<MeshRenderer>().sharedMaterial.GetColor("_Tint").g > .9f,
                        "green preview over empty floor");
                    if (Application.isBatchMode) Capture("PlacementFree");
                    simulatedInput.next = Bind.Interact;
                    stage++;
                }
                else if (stage == 107 && runtime.LocalPlayer.movingFurniture == 0)
                {
                    var chest = runtime.State.Piece(Site.Chest);
                    Check(chest.turns == 1 && chest.position == new Vector3(-2.5f, 0, -2) && chest.contents.Count == 1,
                        "place rotated loaded chest via input");
                    var seller = Map.SitePosition(Site.Carpenter);
                    simulatedInput.aim = Aim(runtime.LocalPlayer, seller + Vector3.up * 1.3f, seller + new Vector3(-1.1f, 0, -1.55f));
                    simulatedInput.next = Bind.Interact;
                    holdUntil = EditorApplication.timeSinceStartup + .6;
                    stage++;
                }
                else if (stage == 108 && HasButton("panel.close") && EditorApplication.timeSinceStartup > holdUntil)
                {
                    var cabinet = reviewText.Text("site.Cabinet");
                    var button = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>().First(b =>
                        b.GetComponentInChildren<UnityEngine.UI.Text>().text.StartsWith(cabinet));
                    if (Application.isBatchMode) Capture("Carpenter");
                    int cash = runtime.State.money;
                    button.onClick.Invoke();
                    Check(runtime.LocalPlayer.movingFurniture == -(int)Site.Cabinet && cash == runtime.State.money, "try before paying");
                    simulatedInput.aim = Aim(runtime.LocalPlayer, new Vector3(4, 0, -5), new Vector3(4, 0, -7.75f));
                    simulatedInput.next = Bind.Interact;
                    holdUntil = EditorApplication.timeSinceStartup + .6;
                    stage++;
                }
                else if (stage == 109 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(runtime.State.Piece(Site.Cabinet)?.position == new Vector3(4, 0, -5) &&
                        runtime.State.money == 120 - ShopLayout.Price(Site.Cabinet), "placed paid cabinet");
                    var cabinet = runtime.State.Piece(Site.Cabinet);
                    simulatedInput.aim = Aim(runtime.LocalPlayer, cabinet.Bounds.center, new Vector3(3.25f, 0, -7.75f));
                    holdUntil = EditorApplication.timeSinceStartup + .4;
                    stage++;
                }
                else if (stage == 110 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    if (Application.isBatchMode) Capture("Cabinet");
                    var item = ShopTargets.Product(0, 1).center;
                    simulatedInput.aim = Aim(runtime.LocalPlayer, item, new Vector3(item.x, 0, 3.25f));
                    simulatedInput.next = Bind.Interact;
                    holdUntil = EditorApplication.timeSinceStartup + .5;
                    stage++;
                }
                else if (stage == 111 && HasButton("price.fill") && EditorApplication.timeSinceStartup > holdUntil)
                {
                    var cells = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.InputField>();
                    Check(cells.Length == 3, "single price tag");
                    if (Application.isBatchMode) Capture("PriceTag");
                    var copper = cells.Single(c => c.transform.parent.name == "money.copperName");
                    var silver = cells.Single(c => c.transform.parent.name == "money.silverName");
                    var gold = cells.Single(c => c.transform.parent.name == "money.goldName");
                    var buttons = copper.transform.parent.GetComponentsInChildren<UnityEngine.UI.Button>();
                    copper.text = "99";
                    buttons.Single(b => b.GetComponentInChildren<UnityEngine.UI.Text>().text == "+").onClick.Invoke();
                    Check(silver.text == "1" && copper.text == "0", "copper carry");
                    buttons.Single(b => b.GetComponentInChildren<UnityEngine.UI.Text>().text == "−").onClick.Invoke();
                    Check(copper.text == "99" && silver.text == "0", "silver borrow");
                    gold.text = silver.text = copper.text = "0";
                    Check(!FindButton("price.zero").interactable, "zero blocked");
                    FindButton("price.fill").onClick.Invoke();
                    var line = runtime.State.shelf.stock.First();
                    Check(copper.text == new PriceAdvice(runtime.State, line).Recommended.ToString(), "recommendation filled");
                    copper.text = "13";
                    var text = reviewText;
                    string label = text.Text("price.save", text.Text("money.copper", 13));
                    var save = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>().Single(b =>
                        b.GetComponentInChildren<UnityEngine.UI.Text>()?.text == label);
                    save.onClick.Invoke();
                    Check(!line.marketPrice && line.manualPrice == 13, "apply from actual item");
                    simulatedInput.next = Bind.Interact;
                    stage++;
                }
                else if (stage == 112 && HasButton("price.fill"))
                {
                    var line = runtime.State.shelf.stock.First();
                    var text = reviewText;
                    string auto = text.Text("price.autoValue", text.Text("money.copper", runtime.State.market[line.item]));
                    UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>().Single(b =>
                        b.GetComponentInChildren<UnityEngine.UI.Text>().text == auto).onClick.Invoke();
                    Check(line.marketPrice, "automatic price restored");
                    PlayerState player = runtime.LocalPlayer;
                    var box = new Crate { id = runtime.State.nextId++, rackSlot = 22, count = 1, item = (int)Item.Brew,
                        formula = new PotionEffects { health = 15 } };
                    runtime.State.warehouse.Add(box);
                    player.inventory.Add(new InventoryStack { cell = InventoryLayout.HotbarStart + 3, count = 2, item = (int)Item.Brew,
                        formula = new PotionEffects { health = -12, armor = 15 } });
                    simulatedInput.aim = Aim(player, ShopTargets.CratePosition(box.rackSlot), new Vector3(-7, 0, 6.25f));
                    simulatedInput.slot = 3;
                    stage++;
                }
                else if (stage == 113 && runtime.LocalPlayer.selected == 3)
                {
                    Check(runtime.LocalPlayer.Held?.count == 2, "select bottle without drinking");
                    simulatedInput.next = Bind.Crate;
                    stage++;
                }
                else if (stage == 114 && simulatedInput.next == null)
                {
                    var box = runtime.State.warehouse.Single(b => b.rackSlot == 22);
                    Check(box.Mixed && runtime.LocalPlayer.Held?.count == 1, "targeted deposit via input");
                    simulatedInput.next = Bind.Batch;
                    holdUntil = EditorApplication.timeSinceStartup + .5;
                    stage++;
                }
                else if (stage == 115 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(runtime.State.warehouse.Single(b => b.rackSlot == 22).formula.health == -12, "cycle formula via input");
                    if (Application.isBatchMode) Capture("MixedCrate");
                    simulatedInput.aim = AimStation(runtime.LocalPlayer, Site.Supplier);
                    simulatedInput.next = Bind.Interact;
                    holdUntil = EditorApplication.timeSinceStartup + .5;
                    stage++;
                }
                else if (stage == 116 && HasButton("panel.close") && EditorApplication.timeSinceStartup > holdUntil)
                {
                    var offers = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.RawImage>()
                        .Where(image => image.transform.parent.parent.name == "Product").ToArray();
                    int expected = Enumerable.Range(0, Catalog.Count).Count(code => Catalog.Get(code).Supplier);
                    Check(offers.Length == expected && offers.All(image => image.texture != null), "supplier catalog icons");
                    if (Application.isBatchMode) Capture("CatalogSupplier");
                    FindButton("panel.close").onClick.Invoke();
                    PlayerState player = runtime.LocalPlayer;
                    simulatedInput.slot = 0;
                    // Real pickup input with two different formulas on the same bench.
                    runtime.State.benchBottles.Add(new BenchDrop { id = runtime.State.nextId++, formula = new PotionEffects { fireResist = 30 } });
                    runtime.State.benchBottles.Add(new BenchDrop { id = runtime.State.nextId++, formula = new PotionEffects { armor = 12 } });
                    simulatedInput.aim = Aim(player, BenchDrop.Position(0), Map.SitePosition(Site.Bench) + Vector3.back * 1.6f);
                    holdUntil = EditorApplication.timeSinceStartup + .7;
                    stage = 13;
                }
                else if (stage == 13 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(GameObject.Find("Finished potion") != null, "full bag output visible on the shop bench");
                    if (Application.isBatchMode) Capture("BenchDrop");
                    simulatedInput.next = Bind.Interact;
                    stage++;
                }
                else if (stage == 14 && runtime.State.benchBottles.Count == 1)
                {
                    Check(runtime.LocalPlayer.inventory.Any(b => b.formula.fireResist == 30)
                        && runtime.State.benchBottles.Single().formula.armor == 12, "targeted blend retrieved via input");
                    var state = runtime.State;
                    state.shelf.stock.Add(new ShelfStock { item = (int)Item.Brew, count = 1, batch = state.nextId++,
                        formula = new PotionEffects { fireResist = 30 } });
                    state.demand.news = MarketEvent.Dragon;
                    state.demand.effects[(int)Need.Fire] = 185;
                    state.demand.effects[(int)Need.Healing] = 105;
                    runtime.Move(AimStation(runtime.LocalPlayer, Site.Sign));
                    runtime.Command(ActionKind.Open);
                    simulatedInput.aim = Aim(runtime.LocalPlayer, new Vector3(.1f, 1.15f, 5.44f), new Vector3(-.46f, 0, 3.42f));
                    stage++;
                }
                else if (stage == 15 && runtime.State.customer is { phase: CustomerPhase.Checkout, remaining: < 54.3f } buyer)
                {
                    Check(buyer.cart.Count == 2 && buyer.notes.Count >= 2 && runtime.State.shelf.Used == 7,
                        "market day, decisions, physical shopping and checkout");
                    if (Application.isBatchMode) Capture("MarketDay");
                    PlayerState player = runtime.LocalPlayer;
                    for (int i = 0; i < buyer.payment.Length; i++)
                    {
                        runtime.Move(Aim(player, ShopTargets.CoinPosition(i), new Vector3(-.46f, 0, 3.42f)));
                        runtime.Command(ActionKind.Sell, buyer.id, i);
                    }
                    Check(buyer.phase == CustomerPhase.Leaving, "settle market purchase");
                    runtime.Move(AimStation(player, Site.Sign));
                    runtime.Command(ActionKind.Close);
                    player.position = Map.SitePosition(Site.Gate);
                    runtime.Command(ActionKind.Enter);
                    player.position = runtime.State.raid.enemies[0].position - Vector3.forward * 4;
                    simulatedInput.aim = new MoveInput { crouch = true, block = true };
                    holdUntil = EditorApplication.timeSinceStartup + 0.6;
                    stage++;
                }
                else if (stage == 16 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    Check(runtime.LocalPlayer.crouched && runtime.LocalPlayer.guarding &&
                        Camera.main.transform.position.y < 1.25f && GameObject.Find("Equipped shield") != null,
                        "crouch lowers the camera and the equipped shield animates");
                    var settled = runtime.State.dropped.Single();
                    Check(settled.position.y < 1.25f && settled.velocity.sqrMagnitude < 0.01f, "rigidbody crate settles");
                    if (Application.isBatchMode) Capture("PrototypeRaid");
                    var player = runtime.LocalPlayer;
                    player.inventory.Clear();
                    player.inventory.Add(new InventoryStack { cell = InventoryLayout.HotbarStart, item = (int)Item.Bow, count = 1 });
                    InventoryLayout.Add(player, (int)Item.Arrow, 12);
                    player.position = Map.RaidSpawn + Vector3.forward * 3;
                    player.sp = 100;
                    simulatedInput.aim = new MoveInput { yaw = -35, pitch = 3 };
                    holdUntil = EditorApplication.timeSinceStartup + .4;
                    stage++;
                }
                else if (stage == 17 && EditorApplication.timeSinceStartup > holdUntil)
                {
                    simulatedInput.Attack = true;
                    stage++;
                }
                else if (stage == 18 && runtime.LocalPlayer.drawing)
                {
                    simulatedInput.Attack = false;
                    stage++;
                }
                else if (stage == 19 && runtime.LocalPlayer.draw > .76f)
                {
                    Check(runtime.LocalPlayer.Count((int)Item.Arrow) == 12, "no cost while holding");
                    if (Application.isBatchMode) Capture("BowDraw");
                    simulatedInput.AttackReleased = true;
                    stage++;
                }
                else if (stage == 20 && !runtime.LocalPlayer.drawing)
                {
                    simulatedInput.AttackReleased = false;
                    Check(runtime.LocalPlayer.Count((int)Item.Arrow) == 11, "release consumes arrow via input");
                    Debug.Log("PROTOTYPE PLAY PASSED: mixed crate, bow draw and release, circular grinding, stirring, inventory, chest transfer, hold to move, colored placement, carpenter, price tag, bench pickup, checkout, crouch and shield");
                    EndPlayCheck(true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EndPlayCheck(false);
            }
        }

        private static WorkbenchView Workbench(PrototypeGame game)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Blockout view = (Blockout)typeof(PrototypeGame).GetField("view", flags).GetValue(game);
            return (WorkbenchView)typeof(Blockout).GetField("workbench", flags).GetValue(view);
        }

        private static void Capture(string name)
        {
            Camera camera = Camera.main;
            Canvas canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            RenderTexture previous = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(1440, 900, 24);
            RenderTexture cameraTarget = camera.targetTexture;
            Texture2D frame = new(1440, 900, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + 0.04f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes(Path.GetFullPath("Logs/" + name + ".png"), frame.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                camera.targetTexture = cameraTarget;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(frame);
            }
        }

        private static Ray CameraRay(Vector3 point) =>
            new(Camera.main.transform.position, (point - Camera.main.transform.position).normalized);

        private static MoveInput Aim(PlayerState player, Vector3 point, Vector3 position)
        {
            player.position = position;
            Vector3 angles = Quaternion.LookRotation(point - position - Vector3.up * 1.62f).eulerAngles;
            return new MoveInput { yaw = angles.y, pitch = Mathf.DeltaAngle(0, angles.x) };
        }

        private static MoveInput AimStation(PlayerState player, Site site)
        {
            Vector3 point = ShopTargets.Station(site).center;
            return Aim(player, point, new Vector3(point.x, 0, point.z - 1.3f));
        }

        private static bool HasButton(string key) => FindButton(key) != null;
        private static UnityEngine.UI.Button FindButton(string key)
        {
            string title = reviewText.Text(key);
            return UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>()
                .FirstOrDefault(b => b.GetComponentInChildren<UnityEngine.UI.Text>()?.text == title);
        }

        private static void EndPlayCheck(bool passed)
        {
            EditorApplication.update -= CheckPlay;
            SessionState.EraseBool(PlayCheck);
            EditorApplication.isPlaying = false;
            if (SessionState.GetBool(BatchCheck, false))
            {
                SessionState.EraseBool(BatchCheck);
                EditorApplication.delayCall += () => EditorApplication.Exit(passed ? 0 : 1);
            }
        }

        public static void RunPlay()
        {
            SessionState.SetBool(BatchCheck, true);
            try { ValidateInEditor(); }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void Run()
        {
            try
            {
                Domain();
                Wire();
                var scene = EditorSceneManager.OpenScene("Assets/Scenes/Prototype.unity");
                Check(scene.GetRootGameObjects().Any(root => root.GetComponent<PrototypeGame>() != null), "scene bootstrap");
                Check(Camera.main != null, "main camera");
                Check(UnityEngine.InputSystem.InputSystem.actions.FindActionMap("Player") != null, "input configuration");
                Check(new Localization().Text("title") != "title", "localized resources");
                Debug.Log("PROTOTYPE SMOKE PASSED: trade, crafting, late entry, loot, dawn, round-trip save, TCP, scene wiring");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        private static void Domain()
        {
            CatalogChecks.Run();
            CustomerChecks.Run();
            RaidChecks.Run();
            CombatChecks.Run();
            HandChecks.Run();
            FurnitureChecks.Run();
            CheckStore();
            AlchemyOverflow();
            UnityEngine.Random.InitState(4821);
            Balance balance = new();
            GameWorld world = new(balance);
            Check(world.Connect("a", true) && world.Connect("b", false), "two players");
            var a = world.State.players[0];
            var b = world.State.players[1];
            WorldState state = world.State;

            void Go(PlayerState player, Site site) => player.position = Map.SitePosition(site);
            void Do(PlayerState player, ActionKind kind, int value = 0, int extra = 0, bool repeat = false,
                int[] ingredients = null) =>
                world.Execute(player.id, new GameAction { kind = kind, value = value, extra = extra,
                    operation = player.lastOperation + (repeat ? 0 : 1), ingredients = ingredients });
            void Advance(float seconds)
            {
                for (float elapsed = 0; elapsed < seconds; elapsed += 0.04f) world.Tick(0.04f);
            }

            void StirFor(int session, float seconds)
            {
                Advance(0.2f);
                for (int i = 0; i < Mathf.RoundToInt(seconds * 10); i++)
                {
                    Advance(0.1f);
                    Do(a, ActionKind.Stir, session, 100);
                }
            }

            Crate tonic = state.warehouse[0];
            Vector3 aisle = new(-7, 0, 1.15f);
            world.ReceiveMove(a.id, Aim(a, ShopTargets.CratePosition(tonic.rackSlot), aisle));
            world.ReceiveMove(b.id, Aim(b, ShopTargets.CratePosition(tonic.rackSlot), aisle));
            Do(a, ActionKind.CarryCrate, tonic.id);
            Do(b, ActionKind.CarryCrate, tonic.id);
            Check(a.HoldingCrate && !b.HoldingCrate && !state.warehouse.Contains(tonic), "crate pickup is exclusive");

            world.ReceiveMove(a.id, AimStation(a, Site.Shelf));
            Do(a, ActionKind.Stock, tonic.id, 1);
            Do(a, ActionKind.Stock, tonic.id, 1, true);
            Check(state.shelf.Used == 1, "short stock and duplicate operation");
            Do(a, ActionKind.Stock, tonic.id);
            Check(state.shelf.Used == 8 && tonic.count == 0, "hold stocks the remaining units");

            Vector3 rack = new(-8.22f, 0.6f, 1.15f);
            world.ReceiveMove(a.id, AimStation(a, Site.Bin));
            Do(a, ActionKind.DiscardCrate, tonic.id);
            Check(!a.HoldingCrate && a.carriedCrate == null, "discard bin removes the held crate");

            Crate sword = new() { id = state.nextId++, item = (int)Item.Blade, count = 2, rackSlot = 0 };
            state.warehouse.Add(sword);
            world.ReceiveMove(b.id, Aim(b, ShopTargets.CratePosition(sword.rackSlot), aisle));
            Do(b, ActionKind.CarryCrate, sword.id);
            world.ReceiveMove(b.id, AimStation(b, Site.Shelf));
            Do(b, ActionKind.Stock, sword.id);
            Check(state.shelf.Used == 12 && state.shelf.stock.Count == 2 && sword.count == 1, "mixed weighted shelf capacity");
            world.ReceiveMove(b.id, Aim(b, rack, aisle));
            Do(b, ActionKind.PlaceCrate, sword.id);
            Check(!b.HoldingCrate && state.warehouse.Contains(sword), "remaining goods stay in the returned crate");

            Go(a, Site.Shelf);
            ShelfStock display = state.shelf.stock.First(s => s.item == tonic.item);
            Do(a, ActionKind.Price, tonic.item, 13);
            Check(GameWorld.ShelfPrice(state, display) == 13, "manual price");
            Do(a, ActionKind.Price, tonic.item, -13);
            Check(GameWorld.ShelfPrice(state, display) == state.market[(int)Item.Tonic], "market price");

            world.ReceiveMove(a.id, AimStation(a, Site.Sign));
            Do(a, ActionKind.Open);
            Advance(20f);
            Check(state.customer?.phase == CustomerPhase.Checkout && state.customer.cart.Count == 2, "mixed cart at checkout");
            Customer customer = state.customer;
            int price = customer.price;
            Check(Money.Stacks(20).SequenceEqual(new[] { 10, 10 }) &&
                Money.Stacks(10205).SequenceEqual(new[] { Money.Gold, 2 * Money.Silver, 5 }), "currency and stacks");
            void AimAtStack(PlayerState collector, int index)
            {
                Vector3 point = ShopTargets.CoinPosition(index);
                world.ReceiveMove(collector.id, Aim(collector, point, new Vector3(point.x, 0, point.z - 0.65f)));
            }

            AimAtStack(a, 0);
            Do(a, ActionKind.Sell, customer.id);
            AimAtStack(b, 0);
            Do(b, ActionKind.Sell, customer.id);
            Check(customer.collected == 1 && state.money == 120 && state.shelf.Used == 7, "partial payment and duplicate stack");
            WorldState partialSave = WorldSave.Decode(JsonUtility.ToJson(state));
            Check(partialSave.customer.collected == 1 && partialSave.money == 120, "partial checkout persists");
            world.ReceiveMove(a.id, AimStation(a, Site.Sign));
            Do(a, ActionKind.Close);
            Check(state.phase == DayPhase.Trading, "partial payment prevents closing");
            for (int i = 1; i < customer.payment.Length; i++)
            {
                AimAtStack(a, i);
                Do(a, ActionKind.Sell, customer.id, i);
            }
            Check(state.money == 120 + price && state.shelf.Used == 7 && customer.phase == CustomerPhase.Leaving,
                "final stack commits money and cart exactly once");

            Go(a, Site.Supplier);
            Do(a, ActionKind.Order, (int)Item.Herb);
            Do(a, ActionKind.Order, (int)Item.Herb, 0, true);
            Check(state.deliveries.Count == 1 && state.deliveries[0].morning == 2, "pending paid delivery");
            int delivery = state.deliveries[0].crate.id;
            int paid = state.deliveries[0].paid;
            Check(state.money == 120 + price - paid, "paid exactly once");

            Crate herb = state.warehouse.Find(c => c.item == (int)Item.Herb);
            world.ReceiveMove(a.id, Aim(a, ShopTargets.CratePosition(herb.rackSlot),
                new Vector3(-7, 0, ShopTargets.CratePosition(herb.rackSlot).z)));
            Do(a, ActionKind.TakeCrate, herb.id);
            Do(a, ActionKind.TakeCrate, herb.id);
            int[] mix = new int[Catalog.Count];
            mix[(int)Item.Herb] = 2;
            Go(a, Site.Bench);
            Go(b, Site.Bench);
            Do(a, ActionKind.BeginCraft);
            Check(state.CraftAt(0) == null, "reject missing ingredients");
            Do(a, ActionKind.BeginCraft, ingredients: mix);
            Do(b, ActionKind.BeginCraft, ingredients: mix);
            Check(state.CraftAt(0).owner == a.id, "exclusive bench");
            world.Disconnect(a.id);
            Check(state.CraftAt(0) == null && a.Count((int)Item.Herb) == 2, "disconnect cancels craft");
            Check(world.Connect(a.id, true), "reconnect");
            Do(a, ActionKind.BeginCraft, ingredients: mix);
            int craft = state.CraftAt(0).id;
            Do(a, ActionKind.GrindIngredient, craft, 0);
            Check(state.CraftAt(0).pieces[0].turns == 0, "pestle needs a reagent in the mortar");
            Do(a, ActionKind.AddIngredient, craft, 0);
            Do(a, ActionKind.AddIngredient, craft, 0);
            Check(state.CraftAt(0).step == CraftStep.Ingredients, "each piece can only be added once");
            Do(a, ActionKind.AddIngredient, craft, 1);
            Do(a, ActionKind.FinishCraft, craft);
            Check(state.CraftAt(0) != null, "host verifies stir time");
            StirFor(craft, 2.1f);
            Do(a, ActionKind.FinishCraft, craft);
            Do(a, ActionKind.FinishCraft, craft);
            Check(state.CraftAt(0) == null && state.lastCraft.Length == 3 && a.Count((int)Item.Herb) == 0 &&
                a.inventory.Count(c => c.item == (int)Item.Brew && c.formula.energy == 20) == 1 && state.craftQuality == 100, "one crafted output");

            InventoryLayout.Add(a, (int)Item.Ore, 4);
            mix[(int)Item.Herb] = 0;
            mix[(int)Item.Ore] = 2;
            foreach (float duration in new[] { 0.5f, 2.1f })
            {
                Do(a, ActionKind.BeginCraft, ingredients: mix);
                craft = state.CraftAt(0).id;
                for (int i = 0; i < 2; i++)
                {
                    if (duration > 1)
                    {
                        Do(a, ActionKind.CraftZone, craft, i);
                        for (int turn = 0; turn < GameWorld.TurnsToGrind; turn++)
                        {
                            Advance(0.22f);
                            Do(a, ActionKind.GrindIngredient, craft, i);
                            Check(state.CraftAt(0).pieces[i].ground == (turn == GameWorld.TurnsToGrind - 1),
                                "three full turns are required");
                        }
                    }
                    Do(a, ActionKind.AddIngredient, craft, i);
                }
                StirFor(craft, duration);
                Do(a, ActionKind.FinishCraft, craft);
            }
            Check(a.inventory.Any(c => c.formula.health == -12) && a.inventory.Any(c => c.formula.armor == 24),
                "raw and ground ore have different effects");
            Check(!state.warehouse.Any(c => c.item == (int)Item.Brew), "completed potions never enter warehouse automatically");

            var mixed = PotionEffects.Mix(new[] { new ReagentPiece { item = (int)Item.Herb, ground = true },
                new ReagentPiece { item = (int)Item.Ore }, new ReagentPiece { item = (int)Item.Herb } }, 100);
            Check(mixed.health == 3 && mixed.energy == 10, "health cancels before scaling; independent effects survive");
            var bottle = a.inventory.Single(s => s.item == (int)Item.Brew && s.formula.health == -12);
            Do(a, ActionKind.CoatWeapon, bottle.cell);
            Check(a.Quick(0).coating.health == -12 && a.Count((int)Item.Brew) == 2, "one dose attaches to the equipped blade");
            Go(a, Site.Shelf);
            Do(a, ActionKind.Price, tonic.item, 17);
            world.ReceiveMove(a.id, AimStation(a, Site.Sign));
            Do(a, ActionKind.Close);
            Go(a, Site.Gate);
            Do(a, ActionKind.Enter);
            int raidId = state.raid.id;
            var enemy = state.raid.enemies[0];
            // Keep the three-strike timing test independent of the hunter's random knockdown.
            a.combat.prevention[(int)Status.Knockdown] = 100;
            a.position = enemy.position + Vector3.forward * 3.5f;
            world.ReceiveMove(a.id, new MoveInput { crouch = true, jump = true });
            Advance(0.05f);
            Check(a.crouched && a.EyeHeight < 1.62f && a.position.y == 0 &&
                !GameWorld.CanDetect(enemy, a, 3.5f) && GameWorld.CanDetect(enemy, a, 2f),
                "crouching lowers the player and hides outside close range behind a guard");
            a.position = enemy.position - Vector3.forward * 1.6f;
            world.ReceiveMove(a.id, new MoveInput());
            Advance(0.05f);
            for (int i = 0; i < 3; i++)
            {
                Do(a, ActionKind.Strike);
                Check(a.swing > 0, "accepted strike starts visible swing");
                if (i == 0) Check(enemy.hp == enemy.maxHp - 36 && a.Quick(0).coating.Empty, "one coated hit");
                Advance(0.66f);
            }
            Check(enemy.phase == EnemyPhase.Defeated, "authoritative melee");
            a.position = enemy.position;
            Do(a, ActionKind.Loot, 0);
            Do(a, ActionKind.Loot, 0);
            Check(a.Count((int)Item.Club) == 1 && a.inventory.Find(s => s.item == (int)Item.Club).unsecured == 1, "loot unique");
            Check(b.zone == Zone.Shop, "split party");
            Go(b, Site.Supplier);
            Do(b, ActionKind.Order, (int)Item.Herb);
            Go(b, Site.Gate);
            Do(b, ActionKind.Enter);
            Check(state.raid.id == raidId && enemy.looted && b.position == Map.RaidSpawn, "shared late entry");
            Go(a, Site.Exit);
            Do(a, ActionKind.Exit);
            Go(a, Site.Bed);
            Do(a, ActionKind.Sleep);
            Check(a.night == NightChoice.Raiding && !a.ready, "raid prevents sleep");
            Do(a, ActionKind.Ready);
            Check(state.day == 1, "no dawn with active explorer");
            Go(b, Site.Exit);
            Do(b, ActionKind.Exit);
            Do(b, ActionKind.Ready);
            Check(state.day == 2 && state.warehouse.Count(c => c.id == delivery) == 1 &&
                state.deliveries.Count == 0 && GameWorld.ShelfPrice(state, display) == 17, "single dawn, fixed price and delivery");

            WorldState restored = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(state));
            world = new GameWorld(balance, restored);
            Check(world.Connect(a.id, true), "load reconnect");
            Check(world.State.day == 2 && world.State.money == state.money && world.State.raid == null &&
                world.State.warehouse.Count(c => c.id == delivery) == 1, "save round trip");

            const string legacy = "{\"version\":1,\"day\":3,\"money\":107,\"nextId\":8,\"players\":[],\"warehouse\":[]," +
                "\"market\":[14,6,24,18,25,12,42,10,36,24],\"shelf\":{\"item\":2,\"count\":7,\"manualPrice\":31,\"marketPrice\":false}}";
            WorldState upgraded = WorldSave.Decode(legacy);
            Check(upgraded.version == WorldState.CurrentVersion && upgraded.money == 107 && upgraded.shelf.Used == 12 &&
                upgraded.shelf.stock[0].manualPrice == 31 && upgraded.warehouse.Single().count == 4, "version 1 shelf migrates without loss");
            a = world.State.players[0];
            InventoryLayout.Add(a, (int)Item.Boots, 1);
            int boots = a.inventory.Find(s => s.item == (int)Item.Boots).cell;
            int feet = InventoryLayout.ArmorStart + (int)ArmorSlot.Feet;
            Do(a, ActionKind.MoveInventory, boots, InventoryLayout.ArmorStart + (int)ArmorSlot.Head);
            Check(InventoryLayout.At(a, boots)?.item == (int)Item.Boots, "reject wrong armor slot");
            Do(a, ActionKind.MoveInventory, boots, feet);
            Do(a, ActionKind.MoveInventory, feet, 39);
            Check(InventoryLayout.At(a, feet)?.item == (int)Item.Boots, "two-cell boots cannot straddle grid edge");
            Do(a, ActionKind.MoveInventory, feet, 38);
            Check(InventoryLayout.At(a, 39)?.cell == 38 && a.Count((int)Item.Boots) == 1, "both squares represent one item");
            // The two bottled brews and the hunter's club now share the pack.
            Do(a, ActionKind.MoveInventory, 38, 32);
            Check(InventoryLayout.Add(a, (int)Item.Greatblade, 1), "make room for the full 2x5 blade");
            Do(a, ActionKind.MoveInventory, a.inventory.Find(s => s.item == (int)Item.Greatblade).cell, InventoryLayout.HotbarStart);
            Check(InventoryLayout.TwoHands(a) && !a.HasShield && a.Count((int)Item.Shield) == 1, "two hands safely stow the shield");
            Go(a, Site.Supplier);
            world.State.money = 200;
            Do(a, ActionKind.ExpandBelt);
            WorldState layoutSave = WorldSave.Decode(JsonUtility.ToJson(world.State));
            Check(layoutSave.players[0].quickSlots == 5 && world.State.money == 100, "purchased belt persists");

            // Migrating one old bag must not duplicate an item's former armor or shortcut references.
            const string oldPlayer = "{\"version\":4,\"day\":2,\"nextId\":9,\"market\":[14,6,24,18,25,12,42,10,36,24,16,21,19,26]," +
                "\"shelf\":{\"stock\":[]},\"warehouse\":[],\"players\":[{\"id\":\"old\",\"selected\":2,\"offhand\":3," +
                "\"bag\":[1,0,1,1,1,0,0,0,0,0,0,0,0,0],\"haul\":[0,0,0,0,0,0,0,2],\"hotbar\":[0,-1,2],\"equipment\":[-1,-1,4,-1]}]}";
            var migrant = WorldSave.Decode(oldPlayer).players.Single();
            Check(migrant.Count((int)Item.Ore) == 2 && migrant.Count((int)Item.Blade) == 1 && migrant.HasShield && migrant.HasCoat,
                "legacy equipment, mapped shortcuts and haul migrate into real stacks");
            var packed = new PlayerState();
            for (int i = 0; i < InventoryLayout.BackpackSize; i++)
                Check(InventoryLayout.Add(packed, (int)Item.Ore, 8), "fill the grid");
            InventoryLayout.Consume(packed, packed.inventory[0], 1);
            Check(!InventoryLayout.Add(packed, (int)Item.Ore, 2, true) && packed.inventory[0].count == 7 &&
                packed.inventory[0].unsecured == 0, "failed pickup rolls back partial merge");
            Go(a, Site.Warehouse);
            InventoryLayout.Add(a, (int)Item.Brew, 1, formula: mixed);
            int beforePacking = a.Count((int)Item.Brew);
            var merchandise = a.inventory.Find(s => s.item == (int)Item.Brew && s.formula.Equals(mixed));
            Do(a, ActionKind.PackStock, merchandise.cell);
            var box = world.State.warehouse.Find(c => c.formula.Equals(mixed));
            Check(a.Count((int)Item.Brew) == beforePacking - 1 && box != null, "pack recovered items for sale");
            world.ReceiveMove(a.id, Aim(a, ShopTargets.CratePosition(box.rackSlot),
                new Vector3(-7, 0, ShopTargets.CratePosition(box.rackSlot).z)));
            Do(a, ActionKind.CarryCrate, box.id);
            var bladeCell = a.Quick(0).cell;
            Do(a, ActionKind.MoveInventory, bladeCell, 1);
            Check(a.Quick(0)?.cell == bladeCell && a.HoldingCrate, "cargo locks equipment");
            world.ReceiveMove(a.id, AimStation(a, Site.Shelf));
            int used = world.State.shelf.Used;
            Do(a, ActionKind.Stock, box.id, 1);
            var line = world.State.shelf.stock.Single(s => s.formula.Equals(mixed));
            var point = ShopTargets.Product(used, 1).center;
            var aim = Aim(a, point, point + new Vector3(0, -point.y, -1.35f));
            var focus = ShopTargets.Find(world.State, a.position, aim.yaw, aim.pitch, false);
            Check(focus.Site == Site.Shelf && focus.Index == 1 && focus.Id == line.Key, "aim resolves the exact displayed blend");
            world.ReceiveMove(a.id, AimStation(a, Site.Bin));
            Do(a, ActionKind.DiscardCrate, box.id);
            Go(a, Site.Shelf);
            Do(a, ActionKind.Retrieve, line.Key);
            Check(line.count == 0 && world.State.warehouse.Exists(c => c.count == 1 && c.formula.Equals(mixed)), "shelf retrieval preserves formula");
            InventoryLayout.Add(a, (int)Item.Brew, 1, formula: mixed);
            var drink = a.inventory.Find(s => s.item == (int)Item.Brew && s.formula.Equals(mixed));
            Do(a, ActionKind.MoveInventory, drink.cell, InventoryLayout.HotbarStart + 3);
            a.hp = 49;
            a.ep = 22;
            Do(a, ActionKind.Select, 3);
            Check(a.hp == 49 && a.ep == 22 && a.Held == drink, "select holds brew without using it");
            Do(a, ActionKind.Use);
            Check(a.hp == 52 && a.ep == 32 && a.Quick(3) == null, "explicit use drinks all independent effects");

        }

        private static void CheckStore()
        {
            foreach (var code in new[] { "ru", "en" })
            {
                var text = new Localization(code);
                foreach (var offer in ShopLayout.Offers)
                    Check(ShopLayout.Price(offer) > 0 && text.Text("site." + offer) != "site." + offer, "offer " + offer);
            }
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "PrototypeSmoke"));
            string dir = Directory.CreateDirectory(Path.Combine(root, "Localization")).FullName;
            File.WriteAllText(Path.Combine(dir, "test.json"),
                "{\"code\":\"xx\",\"entries\":[{\"key\":\"price.edit\",\"text\":\"Test\"}]}");
            var pack = new Localization("xx", root);
            Check(pack.Text("price.edit") == "Test" && pack.Text("site.Sign") == "Shop sign", "pack and fallback");

            var world = new GameWorld(new Balance());
            var state = world.State;
            var item = new ShelfStock { item = (int)Item.Herb, count = 1 };
            state.shelf.stock.Add(item);
            state.market[item.item] = 100;
            state.demand.news = MarketEvent.Quiet;
            int normal = new PriceAdvice(state, item).Recommended;
            state.demand.news = MarketEvent.Caravan;
            int abundant = new PriceAdvice(state, item).Recommended;
            item.count = 6;
            Check(normal > abundant && abundant > new PriceAdvice(state, item).Recommended, "supplier and display supply");
            item.item = (int)Item.Brew;
            item.formula = new PotionEffects { fireResist = 30 };
            state.market[item.item] = 100;
            state.demand.effects[(int)Need.Fire] = 90;
            int low = new PriceAdvice(state, item).Recommended;
            state.demand.effects[(int)Need.Fire] = 180;
            Check(new PriceAdvice(state, item).Recommended > low, "effect demand");

            world.Connect("one", true);
            world.Connect("two", false);
            var second = new Furnishing { kind = Site.Bench, id = state.furniture.Count + 1, rack = 1, position = new Vector3(4, 0, -5) };
            state.furniture.Add(second);
            for (int i = 0; i < 2; i++)
            {
                var player = state.players[i];
                player.position = state.Piece(Site.Bench, i).position + Vector3.back;
                var quantities = new int[Catalog.Count];
                quantities[(int)Item.Ore] = 2;
                player.inventory.Clear();
                InventoryLayout.Add(player, (int)Item.Ore, 2);
                world.Execute(player.id, new GameAction { operation = 1, kind = ActionKind.BeginCraft, value = i, ingredients = quantities });
                Check(state.CraftAt(i)?.owner == player.id, "parallel bench " + i);
            }
            Check(state.crafts.Count == 2, "two workstations");
            world.Dispose();
        }

        private static void AlchemyOverflow()
        {
            var world = new GameWorld(new Balance());
            world.Connect("maker", true);
            var maker = world.State.players[0];
            maker.inventory.Clear();
            var quantities = new int[Catalog.Count];
            quantities[(int)Item.Ore] = 2;
            maker.position = Map.SitePosition(Site.Bench);
            Check(InventoryLayout.Add(maker, (int)Item.Ore, InventoryLayout.BackpackSize * 8), "fill before crafting");
            void Act(ActionKind kind, int value = 0, int extra = 0) =>
                world.Execute(maker.id, new GameAction { kind = kind, value = value, extra = extra,
                    operation = maker.lastOperation + 1, ingredients = quantities });
            Act(ActionKind.BeginCraft);
            int id = world.State.CraftAt(0).id;
            Act(ActionKind.AddIngredient, id, 0);
            Act(ActionKind.AddIngredient, id, 1);
            world.Tick(.25f);
            Act(ActionKind.Stir, id, 200);
            Act(ActionKind.FinishCraft, id);
            var drop = world.State.benchBottles.Single();
            Check(drop.formula.health == -12 && maker.Count((int)Item.Brew) == 0, "overflow bottle keeps strength");
            var state = WorldSave.Decode(JsonUtility.ToJson(world.State));
            world = new GameWorld(new Balance(), state);
            world.Connect("maker", true);
            maker = world.State.players[0];
            Check(state.benchBottles.Single().id == drop.id, "table survives save/reload");
            var eye = Map.SitePosition(Site.Bench) + Vector3.back * 1.5f;
            world.ReceiveMove(maker.id, Aim(maker, BenchDrop.Position(0), eye));
            Act(ActionKind.TakeBrew, drop.id);
            Check(state.benchBottles.Count == 1 && maker.notice == "error.capacity", "full pickup stays on table");
            InventoryLayout.Consume(maker, maker.inventory[0], maker.inventory[0].count);
            world.ReceiveMove(maker.id, new MoveInput { yaw = 180 });
            Act(ActionKind.TakeBrew, drop.id);
            Check(state.benchBottles.Count == 1, "host requires aiming at bottle");
            world.ReceiveMove(maker.id, Aim(maker, BenchDrop.Position(0), eye));
            Act(ActionKind.TakeBrew, drop.id);
            Act(ActionKind.TakeBrew, drop.id);
            Check(state.benchBottles.Count == 0 && maker.Count((int)Item.Brew) == 1 &&
                maker.inventory.Single(s => s.item == (int)Item.Brew).formula.Equals(drop.formula), "pickup exactly once");
            InventoryLayout.Consume(maker, (int)Item.Ore, maker.Count((int)Item.Ore) - 2);
            Act(ActionKind.BeginCraft);
            id = state.CraftAt(0).id;
            Act(ActionKind.AddIngredient, id, 0);
            Act(ActionKind.AddIngredient, id, 1);
            world.Tick(.25f);
            Act(ActionKind.Stir, id, 200);
            Act(ActionKind.FinishCraft, id);
            Check(maker.Count((int)Item.Brew) == 2 && maker.inventory.Count == 1, "identical formula stacks");
            world.Dispose();
        }

        private static WorldSave TestSave() => new(Guid.NewGuid().ToString("N"),
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "PrototypeSmoke")));

        private static void Wire()
        {
            WorldSave save = TestSave();
            string guestId = Guid.NewGuid().ToString("N");
            using GameSession host = GameSession.Host(new Balance(), save, new TcpTransport());
            using GameSession guest = GameSession.Join("127.0.0.1", guestId, new TcpTransport());
            void Until(GameSession client, Func<bool> passed, string context)
            {
                for (int i = 0; i < 350 && !passed(); i++)
                {
                    host.Tick(0.01f);
                    client?.Tick(0.01f);
                    Thread.Sleep(5);
                }
                Check(passed(), context);
            }

            Until(guest, () => guest.LocalPlayer != null, "network join and snapshot");
            PlayerState visitor = host.State.players.Single(p => p.id == guestId);
            Check(guest.State.demand.effects.SequenceEqual(host.State.demand.effects) &&
                guest.State.demand.news == host.State.demand.news, "host day modifiers replicated");
            host.State.benchBottles.Add(new BenchDrop { id = host.State.nextId++, formula = new PotionEffects { fireResist = 17 } });
            Until(guest, () => guest.State.benchBottles.Count == 1, "bench drop replicated");
            guest.Move(Aim(visitor, BenchDrop.Position(0), Map.SitePosition(Site.Bench) + Vector3.back * 1.4f));
            guest.Command(ActionKind.TakeBrew, guest.State.benchBottles[0].id);
            Until(guest, () => guest.State.benchBottles.Count == 0 && guest.LocalPlayer.inventory.Any(b => b.formula.fireResist == 17),
                "guest targets and receives the host bottle");
            var chest = host.State.Piece(Site.Chest);
            guest.Move(Aim(visitor, chest.Bounds.center, chest.position + Vector3.back * 2));
            guest.Command(ActionKind.LiftFurniture, chest.id);
            Until(guest, () => guest.LocalPlayer.movingFurniture == chest.id, "guest picks up chest");
            guest.Command(ActionKind.RotateFurniture);
            guest.Move(Aim(visitor, new Vector3(3, 0, -5), new Vector3(3, 0, -7)));
            guest.Command(ActionKind.PlaceFurniture);
            Until(guest, () => guest.State.Piece(Site.Chest).turns == 1 && chest.position == new Vector3(3, 0, -5),
                "replicated furniture placement");
            int brew = guest.LocalPlayer.inventory.Find(b => b.formula.fireResist == 17).cell;
            guest.Command(ActionKind.TransferChest, chest.id, GameWorld.StorageCode(chest.revision, brew, 40));
            Until(guest, () => guest.State.Piece(Site.Chest).contents.Count == 1 && chest.contents[0].formula.fireResist == 17,
                "guest deposits an individual potion");
            var mixed = new Crate { id = host.State.nextId++, item = (int)Item.Brew, count = 1,
                rackSlot = 22, formula = new PotionEffects { health = 15 } };
            host.State.warehouse.Add(mixed);
            visitor.inventory.Add(new InventoryStack { item = (int)Item.Brew, cell = InventoryLayout.HotbarStart + 3,
                count = 1, formula = new PotionEffects { health = -12 } });
            guest.Command(ActionKind.Select, 3);
            guest.Move(Aim(visitor, ShopTargets.CratePosition(mixed.rackSlot), new Vector3(-7, 0, 6.25f)));
            guest.Command(ActionKind.DepositItem, mixed.id, (int)ShopTargetKind.Crate);
            Until(guest, () => guest.State.warehouse.Any(c => c.id == mixed.id && c.Mixed && c.count == 2)
                && guest.LocalPlayer.Held == null, "guest deposits only the selected item");
            guest.Command(ActionKind.NextBatch, mixed.id);
            Until(guest, () => guest.State.warehouse.Any(c => c.id == mixed.id && c.formula.health == -12 &&
                c.other.Single().formula.health == 15), "guest sees both formulas after cycling");
            Crate crate = host.State.warehouse[0];
            guest.Move(Aim(visitor, ShopTargets.CratePosition(crate.rackSlot), new Vector3(-7, 0, 1.15f)));
            guest.Command(ActionKind.CarryCrate, crate.id);
            Until(guest, () => guest.LocalPlayer.HoldingCrate, "guest picks up replicated crate");
            guest.Move(AimStation(visitor, Site.Shelf));
            guest.Command(ActionKind.Stock, crate.id, 1);
            Until(guest, () => guest.State.shelf.Used == 1, "guest mutation through the session");
            host.Move(AimStation(host.LocalPlayer, Site.Sign));
            host.Command(ActionKind.Close);
            host.LocalPlayer.position = Map.SitePosition(Site.Gate);
            host.Command(ActionKind.Enter);
            int raidId = host.State.raid.id;
            host.State.raid.enemies[0].phase = EnemyPhase.Defeated;
            host.State.raid.enemies[0].looted = true;
            Until(guest, () => guest.State.raid?.id == raidId && guest.LocalPlayer.zone == Zone.Shop, "split zones");
            guest.Command(ActionKind.DropCrate);
            Until(guest, () => guest.State.dropped.Exists(c => c.id == crate.id), "thrown crate replicates to guest");
            visitor.position = Map.SitePosition(Site.Gate);
            guest.Command(ActionKind.Enter);
            Until(guest, () => guest.LocalPlayer.zone == Zone.Raid, "guest late entry");
            Check(guest.State.raid.id == raidId && guest.State.raid.enemies[0].looted &&
                guest.State.raid.seed == host.State.raid.seed && guest.State.raid.Plan.Walls().SequenceEqual(host.State.raid.Plan.Walls()),
                "same procedural layout and changed raid snapshot");

            Check(InventoryLayout.Add(visitor, (int)Item.Bow, 1) && InventoryLayout.Add(visitor, (int)Item.Arrow, 2), "guest ammunition");
            guest.Command(ActionKind.MoveInventory, visitor.inventory.Single(s => s.item == (int)Item.Bow).cell, InventoryLayout.HotbarStart);
            guest.Command(ActionKind.Select, 0);
            guest.Move(new MoveInput { pitch = 4 });
            guest.Command(ActionKind.Strike);
            Until(guest, () => guest.LocalPlayer.draw >= .55f && guest.LocalPlayer.Count((int)Item.Arrow) == 2, "guest drawing");
            guest.Command(ActionKind.ReleaseBow);
            Until(guest, () => !guest.LocalPlayer.drawing && guest.LocalPlayer.Count((int)Item.Arrow) == 1 &&
                guest.State.raid.projectiles.Any(s => s.kind == Missile.Arrow && s.power > Archery.MinPower), "guest arrow replicated");
            Until(guest, () => guest.LocalPlayer.reload <= 0 && guest.State.raid.projectiles.Count == 0, "guest arrow landed");
            visitor.combat.Apply(Status.Bleeding, 100);
            visitor.inventory.Add(new InventoryStack { item = (int)Item.GasBomb, count = 1, cell = InventoryLayout.HotbarStart + 3 });
            guest.Move(new MoveInput { pitch = 25 });
            guest.Command(ActionKind.Select, 3);
            Until(guest, () => guest.LocalPlayer.Main == (int)Item.GasBomb, "guest holds grenade");
            Check(guest.State.raid.projectiles.Count == 0, "guest selection does not throw");
            guest.Command(ActionKind.Use);
            Until(guest, () => guest.State.raid.hazards.Any(h => h.payload == Item.GasBomb)
                && guest.LocalPlayer.combat.Left(Status.Bleeding) > 0 && guest.LocalPlayer.Quick(3) == null,
                "guest grenade, status and consumption replicated");

            host.LocalPlayer.position = new Vector3(6, 0, 13.6f);
            host.Move(new MoveInput { axes = Vector2.up });
            Until(guest, () => guest.State.raid.wing == RaidWing.Wilds, "host commits party to wilds");
            host.Move(new MoveInput());
            visitor.position = new Vector3(-6, 0, 13.6f);
            guest.Move(new MoveInput { axes = Vector2.up });
            Until(guest, () => guest.LocalPlayer.position.z > 13, "guest approaches locked entrance");
            for (int i = 0; i < 12; i++) host.Tick(.02f);
            Check(visitor.position.z <= 13.75f, "second explorer cannot split into other route");
            visitor.position = Map.BossGate + Vector3.back;
            guest.Move(new MoveInput());
            guest.Command(ActionKind.OpenBossGate);
            Until(guest, () => guest.State.raid.bossUnlocked, "guest opens gate without clearing wing");
            guest.Dispose();
            Until(null, () => !visitor.online, "disconnect recognized");
            using GameSession reconnect = GameSession.Join("127.0.0.1", guestId, new TcpTransport());
            Until(reconnect, () => reconnect.LocalPlayer != null, "same guest reconnects");
            Check(reconnect.LocalPlayer.zone == Zone.Raid && reconnect.State.raid.id == raidId &&
                reconnect.State.raid.wing == RaidWing.Wilds && reconnect.State.raid.bossUnlocked, "reconnect preserves raid");
            visitor.position = Map.SitePosition(Site.Exit);
            reconnect.Command(ActionKind.Exit);
            Until(reconnect, () => reconnect.LocalPlayer.zone == Zone.Shop, "operation sequence resumes on reconnect");
            Check(save.Load() != null, "host writes checkpoint");
        }

        private static void Check(bool condition, string context)
        {
            if (!condition) throw new InvalidOperationException("Smoke failed: " + context);
        }
    }
}
#endif
