using UnityEngine;

namespace DungeonsNShops
{
    internal static class Archery
    {
        public static float FullDrawSeconds => Catalog.Get((int)Item.Bow).DrawSeconds;
        public const float ReloadSeconds = .45f;
        public const int ArcherLoot = 4;
        public const int MinPower = 7;
        public const float Gravity = 9.81f;

        public static float Speed(float draw) => Mathf.Lerp(7, 32, draw);
        public static int Power(float draw) => Mathf.RoundToInt(Mathf.Lerp(MinPower, Catalog.Get((int)Item.Bow).Damage, draw));
    }

    public sealed partial class GameWorld
    {
        private static string DrawBow(PlayerState player, Controls control)
        {
            if (player.drawing || player.reload > 0 || control.strikeDelay > 0 || control.blocking) return null;
            if (player.Count((int)Item.Arrow) == 0) return "error.arrows";
            if (player.sp < 12) return "error.drawStamina";
            player.drawing = true;
            player.draw = 0;
            return null;
        }

        private string ReleaseBow(PlayerState player, Controls control)
        {
            if (!player.drawing) return null;
            float draw = player.draw;
            player.LowerBow();
            var bow = player.Held;
            if (bow?.item != (int)Item.Bow || control.blocking || control.strikeDelay > 0 || player.reload > 0) return null;
            if (player.sp < 12) return "error.drawStamina";
            if (player.Count((int)Item.Arrow) == 0) return "error.arrows";

            InventoryLayout.Consume(player, (int)Item.Arrow, 1);
            Spend(player, control, 12);
            Launch(new Projectile
            {
                kind = Missile.Arrow, origin = player.position + Vector3.up * player.EyeHeight,
                velocity = Look(control, player) * Archery.Speed(draw), power = Archery.Power(draw),
                left = 3, coating = bow.coating
            });
            bow.coating = default;
            player.swing = .36f;
            player.reload = control.strikeDelay = Archery.ReloadSeconds;
            return null;
        }

        // Each component remains available if the pack has room for only one of them.
        private static bool LootArcher(PlayerState player, Enemy archer)
        {
            bool taken = false;
            if (!archer.looted && InventoryLayout.Add(player, (int)Item.Bow, 1, unsecured: true))
                archer.looted = taken = true;
            if (!archer.arrowsLooted && InventoryLayout.Add(player, (int)Item.Arrow, Archery.ArcherLoot, unsecured: true))
                archer.arrowsLooted = taken = true;
            return taken;
        }
    }
}
