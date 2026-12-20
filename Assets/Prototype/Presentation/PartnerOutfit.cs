using System.Collections.Generic;
using ModularCharacters;
using UnityEngine;

namespace DungeonsNShops
{
    // Equipment is a projection of the remote inventory. Never writes to replicated state.
    internal sealed class PartnerOutfit
    {
        private readonly CharacterWardrobe wardrobe;
        private readonly Transform model, pelvis, chest, head;
        private readonly Transform right, left, footR, footL, shield, helmet, crate;
        private readonly Dictionary<int, Transform> weapons = new();
        private Transform held;
        private readonly MedievalModels art;
        private readonly Transform arrow;
        private readonly CharacterMotion.Bowstring stringView;
        private int clothes = -1;
        private float guard, crouch;

        public PartnerOutfit(CharacterMotion motion, MedievalModels models)
        {
            art = models;
            wardrobe = motion.Wardrobe;
            model = motion.transform;
            Dictionary<string, Transform> bones = new();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            pelvis = bones["Pelvis"];
            chest = bones["Chest"];
            head = bones["Head"];
            right = bones["Hand.R"];
            left = bones["Hand.L"];
            footR = bones["Foot.R"];
            footL = bones["Foot.L"];

            Transform Mount(Item? item, float scale)
            {
                var socket = new GameObject(item?.ToString() ?? "Parcel").transform;
                socket.SetParent(model, false);
                socket.localScale = Vector3.one * scale;
                if (item.HasValue) models.ItemModel(socket, item.Value);
                else models.Crate(socket);
                return socket;
            }

            weapons[(int)Item.Bow] = Mount(Item.Bow, .85f);
            weapons[(int)Item.Bow].gameObject.SetActive(false);
            stringView = new CharacterMotion.Bowstring(weapons[(int)Item.Bow]);
            arrow = models.Prop(model, "Arrow");
            arrow.localScale = Vector3.one * .86f;
            helmet = Mount(Item.Helm, .56f);
            shield = Mount(Item.Shield, .61f);
            crate = Mount(null, 1);
            crate.localScale = new Vector3(.49f, .37f, .39f);
        }

        public void Apply(PlayerState player, float delta)
        {
            int mask = 0;
            foreach (var stack in player.inventory)
                if (stack.cell >= InventoryLayout.ArmorStart)
                    mask |= 1 << (stack.cell - InventoryLayout.ArmorStart);
            if (mask != clothes)
            {
                var items = new List<int> { 101, (mask & 2) != 0 ? 114 : 104, 107, 109 };
                if ((mask & 1) != 0) items.Add(105);
                if (player.HasCoat) { items.Add(102); items.Add(103); }
                wardrobe.Apply(items.ToArray());
                helmet.gameObject.SetActive((mask & 8) != 0);
                clothes = mask;
            }
            bool carrying = player.HoldingCrate;
            int weapon = carrying ? -1 : player.Weapon?.item ?? -1;
            bool heavy = weapon >= 0 && Catalog.Get(weapon).TwoHanded;
            bool goods = player.selected >= 2 && player.Main >= 0;
            int visual = goods ? player.Main : weapon;
            if (!weapons.TryGetValue(visual, out var blade) && visual >= 0)
            {
                blade = weapons[visual] = new GameObject("Selected goods").transform;
                blade.SetParent(model, false);
                if (goods) art.HeldGoods(blade, (Item)visual);
                else
                {
                    blade.localScale = Vector3.one * (visual == (int)Item.Greatblade ? 1.19f : .85f);
                    art.ItemModel(blade, (Item)visual);
                }
            }
            arrow.gameObject.SetActive(weapon == (int)Item.Bow && player.reload < .22f && player.Count((int)Item.Arrow) > 0);
            if (held != blade)
            {
                if (held) held.gameObject.SetActive(false);
                held = blade;
                if (held) held.gameObject.SetActive(true);
            }
            shield.gameObject.SetActive(player.HasShield && !heavy);
            crate.gameObject.SetActive(carrying);

            crouch = Mathf.MoveTowards(crouch, player.crouched ? 1 : 0, 7 * delta);
            guard = Mathf.MoveTowards(guard, player.guarding ? 1 : 0, 9 * delta);
            float strike = Mathf.Sin(Mathf.Clamp01(player.swing / .36f) * Mathf.PI);
            var forward = model.forward;
            var up = model.up;
            var side = model.right;
            if (crouch > 0)
            {
                var r = footR.position;
                var l = footL.position;
                pelvis.position -= (.36f * up + .08f * forward) * crouch;
                Bend(footR, r, forward + .25f * side);
                Bend(footL, l, forward - .25f * side);
            }
            chest.rotation = model.rotation * Quaternion.Euler(22 * crouch, -14 * strike, 0)
                * Quaternion.Inverse(model.rotation) * chest.rotation;
            helmet.SetPositionAndRotation(head.position + up * .085f + forward * .036f, model.rotation);
            var grip = chest.position + forward * .41f - up * .12f;
            if (carrying)
            {
                crate.SetPositionAndRotation(grip, model.rotation);
                Bend(right, grip + side * .24f + up * .09f, side - up);
                Bend(left, grip - side * .24f, -side - up);
                return;
            }
            if (goods)
            {
                Bend(right, grip + side * .18f + up * .04f, side - up);
                blade.SetPositionAndRotation(right.position, model.rotation);
            }
            else if (weapon == (int)Item.Bow)
            {
                Bend(left, grip - side * .16f + forward * .14f + up * .24f, -side - up);
                Bend(right, grip + side * .09f + up * .23f - forward * (.02f + player.draw * .31f), side);
                blade.SetPositionAndRotation(left.position, model.rotation * Quaternion.Euler(0, -88, 90));
                arrow.SetPositionAndRotation(left.position + up * .04f + forward * (.12f - .24f * player.draw), model.rotation * Quaternion.Euler(90, 0, 0));
                stringView.Follow(arrow);
                return;
            }
            else if (blade)
            {
                blade.rotation = model.rotation * Quaternion.Euler(0, 5 - 45 * strike, 69 - 81 * strike);
                var hold = grip + side * ((heavy ? .04f : .31f) - .21f * strike) + up * (.10f + .22f * strike);
                Bend(right, hold, side - up);
                blade.position = right.position - .132f * up + .024f * forward + blade.right * (MedievalModels.Grip((Item)weapon) * blade.localScale.x);
                if (heavy) Bend(left, right.position - blade.right * .15f, -side - up);
            }
            if (shield.gameObject.activeSelf)
            {
                var hold = grip - side * (.33f - .17f * guard) + up * (.32f * guard - .04f);
                Bend(left, hold, -side - up);
                shield.SetPositionAndRotation(left.position - .065f * up + .09f * forward,
                    model.rotation * Quaternion.Euler(-90, -28 + guard * 27, 0));
            }
        }

        // Two-joint IK keeps planted feet and hand contacts while preserving bone lengths.
        internal static void Bend(Transform tip, Vector3 target, Vector3 pole)
        {
            Transform mid = tip.parent, root = mid.parent;
            var rotation = tip.rotation;
            float a = Vector3.Distance(root.position, mid.position);
            float b = Vector3.Distance(mid.position, tip.position);
            var axis = target - root.position;
            float d = Mathf.Clamp(axis.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            axis.Normalize();
            float x = (a * a + d * d - b * b) / (2 * d);
            Vector3 offset = axis * x + Vector3.ProjectOnPlane(pole, axis).normalized * Mathf.Sqrt(Mathf.Max(0, a*a - x*x));
            root.rotation = Quaternion.FromToRotation(mid.position - root.position, offset) * root.rotation;
            mid.rotation = Quaternion.FromToRotation(tip.position - mid.position, root.position + d * axis - mid.position) * mid.rotation;
            tip.rotation = rotation;
        }
    }
}
