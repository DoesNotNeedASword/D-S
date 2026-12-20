using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonsNShops
{
    public enum Item { Tonic, Herb, Blade, Shield, Coat, Trap, Greatblade, Ore, Ember, Focus, Boots, Leggings, Helm, Ward, Brew, Dagger, Club, Staff, Fang, Bow, ShardBomb, FireBomb, FrostBomb, GasBomb, Arrow }
    public enum ArmorSlot { Feet, Legs, Torso, Head }
    public enum DayPhase { Preparation, Trading, Night }
    public enum NightChoice { Free, Working, Raiding, Sleeping }
    public enum Zone { Shop, Raid }
    public enum Site { None, Shelf, Warehouse, Register, Supplier, Bank, Bench, Gate, Bed, Exit, Decor, Sign, Bin, Chest, Carpenter, Cabinet, Table }
    public enum CustomerPhase { Walking, Choosing, Checkout, Leaving, Carrying }
    public enum CraftStep { Mortar, Cauldron, Stir, Ingredients, Grind }
    public enum ReagentStage { Tray, Mortar, Ground, Pot }
    public enum EnemyPhase { Idle, Pursuit, Windup, Recovery, Defeated }
    public enum ActionKind
    {
        Stock, TakeCrate, Retrieve, Price, Open, Sell, Close, Order, Loan, Repay,
        BeginCraft, CraftZone, Stir, FinishCraft, CancelCraft, Enter, Exit, Sleep, Ready, Select,
        Offhand, Use, Strike, Loot, Decor, CarryCrate, PlaceCrate, SelectCrate, MoveInventory, GrindIngredient, AddIngredient, ExpandBelt, DropCrate, DiscardCrate, CoatWeapon, PackStock, TakeBrew, OpenBossGate,
        LiftFurniture, BuyFurniture, RotateFurniture, PlaceFurniture, CancelFurniture, TransferChest,
        ReleaseBow, CancelDraw, DepositItem, NextBatch
    }

    public readonly struct ItemDefinition
    {
        public readonly int BaseValue;
        public readonly int Damage;
        public readonly bool TwoHanded;
        public readonly int ShelfSize;

        public ItemDefinition(int value, int damage = 0, bool twoHanded = false, int shelfSize = 1)
        {
            BaseValue = value;
            Damage = damage;
            TwoHanded = twoHanded;
            ShelfSize = shelfSize;
        }
    }

    public static class Catalog
    {
        private static readonly ItemDefinition[] Items =
        {
            new(14), new(6), new(24, 24, shelfSize: 4), new(18, shelfSize: 3), new(25, shelfSize: 3),
            new(12, shelfSize: 2), new(42, 38, true, 6), new(10), new(36), new(24),
            new(16, shelfSize: 2), new(21, shelfSize: 3), new(19, shelfSize: 2), new(26), new(20),
            new(19, 17, shelfSize: 2), new(16, 21, shelfSize: 3), new(33, 30, true, 5), new(9),
            new(36, 21, true, 4), new(16), new(22), new(22), new(19), new(2)
        };

        public const int Count = (int)Item.Arrow + 1;
        public static bool CanUse(int item) => PotionEffects.IsBottle(item) || IsBomb(item) || item == (int)Item.Trap;
        public static bool IsBomb(int item) => item is >= (int)Item.ShardBomb and <= (int)Item.GasBomb;
        public static bool Valid(int item) => item >= 0 && item < Count;
        public static ItemDefinition Get(int item) => Items[item];
        public static bool IsIngredient(int item) => item is (int)Item.Herb or (int)Item.Ore or (int)Item.Ember;
        public static int ArmorPosition(int item) => (Item)item switch
        {
            Item.Boots => (int)ArmorSlot.Feet,
            Item.Leggings => (int)ArmorSlot.Legs,
            Item.Coat => (int)ArmorSlot.Torso,
            Item.Helm => (int)ArmorSlot.Head,
            _ => -1
        };
    }

    [Serializable]
    public sealed class Balance
    {
        [Range(0.1f, 4)] public float demandElasticity = 1.6f;
        [Min(0)] public int dailyTax = 4;
        [Min(0)] public int loanPayment = 8;
        [Range(1, 100)] public int shiftEnergy = 12;
        [Range(1, 100)] public int raidEnergy = 25;
        [Range(1, 100)] public int sleepEnergy = 60;
        [Min(1)] public float customerInterval = 9;
        [Min(1)] public float stirSeconds = 2;
    }

    [Serializable]
    public sealed class PlayerState
    {
        public string id;
        public bool online;
        public Zone zone;
        public NightChoice night;
        public bool ready;
        public bool workedShift;
        public float hp = 100, sp = 100;
        public int ep = 100;
        public Vector3 position;
        public float yaw, pitch;
        public bool crouched, guarding;
        public float swing, ward, fireWard, reload;
        public bool drawing;
        public float draw;
        public void LowerBow() { drawing = false; draw = 0; }
        public CombatState combat = CombatState.Adventurer();
        public int armorPower;
        public int selected;
        public int quickSlots = InventoryLayout.StartingSlots;
        public List<InventoryStack> inventory = new();
        public Crate carriedCrate;
        public bool crateActive;
        public long lastOperation;
        public string notice;
        public int noticeVersion;
        public int movingFurniture, furnitureTurns;

        public bool HoldingCrate => carriedCrate?.id > 0;
        public InventoryStack Quick(int index) => inventory.Find(s => s.cell == InventoryLayout.HotbarStart + index);
        public int Count(int item)
        {
            int count = 0;
            foreach (var stack in inventory) if (stack.item == item) count += stack.count;
            return count;
        }
        public InventoryStack Held => HoldingCrate || movingFurniture != 0 ? null : Quick(selected);
        public int Main => Held?.item ?? -1;
        public InventoryStack Weapon => selected >= 2 || HoldingCrate || movingFurniture != 0 ? null :
            selected == 1 && Quick(1) is { } secondary && Catalog.Get(secondary.item).Damage > 0 ? secondary : Quick(0);
        public int Offhand => Quick(1)?.item ?? -1;
        public bool HasShield => !HoldingCrate && movingFurniture == 0 && Offhand == (int)Item.Shield;
        public bool HasCoat => inventory.Exists(s => s.cell == InventoryLayout.ArmorStart + (int)ArmorSlot.Torso);
        public float EyeHeight => crouched ? 1.05f : 1.62f;
    }

    [Serializable]
    public sealed partial class Crate
    {
        public int id, item, count, unitCost, quality;
        public int rackSlot = -1;
        public PotionEffects formula;
        public Vector3 position, angles, velocity, spin;
    }

    [Serializable]
    public sealed class PendingDelivery
    {
        public Crate crate;
        public int morning, paid;
    }

    [Serializable]
    public sealed class ShopShelf
    {
        public const int Capacity = 12;
        public List<ShelfStock> stock = new();
        public int Used => UsedAt(-1);

        public int UsedAt(int display)
        {
            int used = 0;
            foreach (var line in stock)
                if (display < 0 || line.display == display) used += line.count * Catalog.Get(line.item).ShelfSize;
            return used;
        }
    }

    [Serializable]
    public sealed class ShelfStock
    {
        public int item, count, manualPrice, batch, display;
        public PotionEffects formula, coating;
        public int Key => batch > 0 ? Catalog.Count + batch : item;
        public bool marketPrice = true;
    }

    [Serializable]
    public sealed partial class PurchaseLine
    {
        public int item, count, unitPrice, batch;
        public PotionEffects coating;
        public int Key => batch > 0 ? Catalog.Count + batch : item;
    }

    [Serializable]
    public sealed partial class Customer
    {
        public int id, archetype, price, collected, checkout;
        public List<PurchaseLine> cart = new();
        public int[] payment;
        public CustomerPhase phase;
        public float remaining;
    }

    [Serializable]
    public sealed class CraftEvent
    {
        public CraftStep step;
        public int reagent;
        public float time;
    }

    [Serializable]
    public sealed class ReagentPiece
    {
        public int item, turns;
        public ReagentStage stage;
        public bool ground;
        public float nextTurn;
    }

    [Serializable]
    public sealed class StationSession
    {
        public int id, bench;
        public string owner;
        public CraftStep step = CraftStep.Ingredients;
        public float elapsed, stir;
        public float lastStirSample, boilStart;
        public int[] ingredients;
        public List<ReagentPiece> pieces = new();
        public System.Collections.Generic.List<CraftEvent> journal = new();
    }

    [Serializable]
    public sealed class Enemy
    {
        public Vector3 position;
        public float hp, maxHp, remaining, stun;
        public CombatState combat;
        public Vector3 home;
        public int patrol;
        public bool running;
        public float yaw, swing, ward;
        public int armorPower;
        public int kind;
        public EnemyPhase phase;
        public string target;
        public bool looted, arrowsLooted;
        public bool HasLoot => !looted || (kind == RaidSpecies.Archer && !arrowsLooted);
    }

    [Serializable]
    public sealed partial class RaidState
    {
        public int id;
        public Enemy[] enemies;
        public bool cacheTaken, bossUnlocked;
        public int veinsTaken;
        public System.Collections.Generic.List<Vector3> traps = new();
    }

    [Serializable]
    public sealed partial class WorldState
    {
        public const int CurrentVersion = 11;
        public int version = CurrentVersion;
        public int day = 1, money = 120, debt = 50, arrears, lastTax, lastPayment, nextId = 1;
        public DayPhase phase;
        public bool decorated, bossDefeated;
        public int[] market = new int[Catalog.Count];
        public ShopShelf shelf = new();
        public List<Furnishing> furniture = ShopLayout.Defaults();
        public int layoutRevision;
        public List<Crate> dropped = new();
        public System.Collections.Generic.List<Crate> warehouse = new();
        public System.Collections.Generic.List<PendingDelivery> deliveries = new();
        public System.Collections.Generic.List<PlayerState> players = new();
        public Customer customer;
        public List<StationSession> crafts = new();

        public StationSession CraftFor(string owner)
        {
            foreach (var session in crafts) if (session.owner == owner) return session;
            return null;
        }

        public StationSession CraftAt(int bench)
        {
            foreach (var session in crafts) if (session.bench == bench) return session;
            return null;
        }

        public CraftEvent[] lastCraft;
        public int craftQuality;
        public List<BenchDrop> benchBottles = new();
        public RaidState raid;
        public float nextCustomer;
    }

    [Serializable]
    public sealed class GameAction
    {
        public ActionKind kind;
        public int value, extra;
        public int[] ingredients;
        public long operation;
    }

    [Serializable]
    public sealed class MoveInput
    {
        public Vector2 axes;
        public float yaw, pitch;
        public bool sprint, jump, block, crouch;
    }
}
