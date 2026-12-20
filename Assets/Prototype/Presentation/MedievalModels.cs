using UnityEngine;

namespace DungeonsNShops
{
    internal sealed partial class MedievalModels
    {
        public static readonly Color Oak = new(0.29f, 0.15f, 0.085f);
        public static readonly Color Wood = new(0.45f, 0.25f, 0.13f);
        public static readonly Color Brass = new(0.75f, 0.50f, 0.21f);
        public static readonly Color Iron = new(0.25f, 0.31f, 0.34f);
        public static readonly Color Cloth = new(0.23f, 0.34f, 0.31f);
        private readonly MaterialPropertyBlock colors = new();

        public GameObject Part(Transform parent, string name, Vector3 localPosition, Vector3 size, Color color,
            PrimitiveType primitive = PrimitiveType.Cube, float roll = 0)
        {
            GameObject piece = GameObject.CreatePrimitive(primitive);
            piece.name = name;
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = localPosition;
            piece.transform.localScale = size;
            piece.transform.localRotation = Quaternion.Euler(0, 0, roll);
            Object.Destroy(piece.GetComponent<Collider>());
            Renderer renderer = piece.GetComponent<Renderer>();
            Paint(renderer, color);
            return piece;
        }

        public void Paint(Renderer renderer, Color color)
        {
            colors.Clear();
            colors.SetColor("_BaseColor", color);
            colors.SetColor("_Color", color);
            renderer.SetPropertyBlock(colors);
        }

        private static GameObject Group(Transform parent, string name, Vector3 position)
        {
            GameObject group = new(name);
            group.transform.SetParent(parent, false);
            group.transform.localPosition = position;
            return group;
        }

        public void Table(Transform parent, Vector3 position, Vector3 size, bool bench)
        {
            Transform table = PlaceModel(parent, bench ? "Workbench" : "Counter");
            table.localPosition = position;
            table.localScale = size;
        }

        public void Shelf(Transform parent, Vector3 center, Vector3 size, bool alongDepth)
        {
            Transform panel = PlaceModel(parent, "Shelf");
            panel.localPosition = center;
            panel.localScale = size;
            if (alongDepth) panel.localRotation = Quaternion.Euler(0,90,0);
        }

        internal Transform Prop(Transform parent, string name) => PlaceModel(parent, name);

        public void Crate(Transform parent)
        {
            if (parent.TryGetComponent<Renderer>(out var shell)) shell.enabled = false;
            PlaceModel(parent, "CargoBox");
        }

        public void Bin(Transform parent, Vector3 position)
        {
            PlaceModel(parent, "SalvageBin").localPosition = position;
        }

        public Transform HeldGoods(Transform parent, Item item)
        {
            var grip = Group(parent, item + " in hand", Vector3.zero).transform;
            ItemModel(grip, item);
            float scale = item switch
            {
                Item.Arrow => .67f,
                Item.Trap or Item.Coat or Item.Leggings => .36f,
                Item.Helm or Item.Boots => .44f,
                _ => .235f
            };
            grip.localScale = Vector3.one * scale;
            grip.localPosition = Vector3.up * (item == Item.Arrow ? 0 : .098f);
            if (item == Item.Arrow) grip.GetChild(0).localRotation = Quaternion.Euler(42, 0, -17);
            return grip;
        }

        // Local distance from the grip to the pivot of the exported mesh.
        internal static float Grip(Item item) => item switch
        {
            Item.Bow => 0, Item.Blade => .405f, Item.Dagger => .165f, Item.Club => .205f, Item.Staff => .25f,
            _ => .29f
        };

        public void ItemModel(Transform parent, Item item)
        {
            switch (item)
            {
                case Item.Tonic:
                case Item.Focus:
                case Item.Ward:
                case Item.Brew:
                    PlaceModel(parent, "CorkedFlask", item);
                    break;
                case Item.Arrow:
                case Item.Bow:
                case Item.Blade:
                case Item.Greatblade:
                case Item.Club:
                case Item.Staff:
                case Item.Dagger:
                    PlaceModel(parent, item == Item.Blade ? "Longsword" : item.ToString()).localRotation = Quaternion.Euler(0, 0, -90);
                    break;
                case Item.Shield:
                    PlaceModel(parent, "KiteShield").localRotation = Quaternion.Euler(90, 0, 0);
                    break;
                default:
                    string asset = item switch
                    {
                        Item.ShardBomb or Item.GasBomb or Item.FireBomb or Item.FrostBomb => item.ToString(),
                        Item.Fang => "WolfFang", Item.Herb => "HerbalBundle", Item.Helm => "VisoredHelm", Item.Ore => "IronOre",
                        Item.Ember => "CoalHeart", Item.Trap => "SpringTrap", Item.Coat => "FieldCoat",
                        Item.Boots => "Boots", Item.Leggings => "Breeches", _ => throw new System.ArgumentOutOfRangeException(nameof(item))
                    };
                    PlaceModel(parent, asset);
                    break;
            }
        }

        public GameObject Tool(Transform parent, string name, Vector3 position, string asset)
        {
            var pivot = Group(parent, name, position);
            PlaceModel(pivot.transform, asset);
            return pivot;
        }

        public void Dispose()
        {
            foreach (Material material in paintedMaterials.Values) Object.Destroy(material);
        }
    }
}
